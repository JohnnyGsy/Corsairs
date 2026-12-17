using System;
using System.IO;
using System.Globalization;
using UnityEngine;

public sealed class DeckCrew : MonoBehaviour
{
    // One sailor per stretch or lookout. The stair landing (37) belongs to one route.
    static readonly int[][] Zones={
        new[]{0,1,2},new[]{9,10,11},new[]{34},new[]{23},
        new[]{58,57,56,37},new[]{60,59,61},new[]{24,22},new[]{25,26,27},
        new[]{18,19,20},new[]{5,78,6},new[]{8,79,7},new[]{3,4,32,33},
        new[]{12,13,31},new[]{16,17,30},new[]{14,15},new[]{21},
        new[]{28,29},new[]{36,35},new[]{63},new[]{64},new[]{65},new[]{67},
        new[]{68},new[]{69},new[]{41},new[]{42},new[]{43},new[]{44},
        new[]{49},new[]{50},new[]{51},new[]{52}
    };
    const float PlayerRadius=.62f;
    SeaTrial.CrewMode lastMode;
    SeaTrial trial;
    int active;
    readonly System.Random random=new System.Random(621);
    readonly Mesh[] meshes=new Mesh[6];
    byte[][] models;
    const int Bones=27;
    readonly int[] parent=new int[Bones];
    readonly Vector3[] offset=new Vector3[Bones];
    readonly Quaternion[,] rotation=new Quaternion[29,Bones];
    readonly Vector3[] root=new Vector3[29];
    readonly Vector3[] points=new Vector3[80];
    readonly Sailor[] sailors=new Sailor[32];
    DeckSurface deck;
    Material cloth;
    Texture2D atlas;

    sealed class Sailor {
        public Transform body;
        public Transform[] joints=new Transform[Bones];
        public float speed,blend,nextPose,restIn,run,yaw,blocked;
        public int[] route;
        public int index,step=1;
        public float phase,wait;
    }

    static Vector3 Vec(BinaryReader r)=>new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());

    void ReadMotion(byte[] bytes){
        using var r=new BinaryReader(new MemoryStream(bytes));
        int frames=r.ReadInt32();
        r.ReadInt32();
        r.ReadSingle();
        for(int i=0;i<Bones;i++) parent[i]=r.ReadInt32();
        for(int i=0;i<Bones;i++) offset[i]=Vec(r);
        long start=r.BaseStream.Position;
        // Stand is the GM bind pose. Walk frames 120..135 loop back at 136. Run uses 137..148.
        for(int k=0;k<=28;k++){
            int frame=k==0?0:k<=16?119+k:137+k-17;
            r.BaseStream.Position=start+12*frame;
            root[k]=Vec(r);
            for(int i=0;i<Bones;i++){
                r.BaseStream.Position=start+12*frames+16*(i*frames+frame);
                rotation[k,i]=new Quaternion(r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle()).normalized;
            }
        }
    }

    void Pose(Sailor s){
        int a=1+(int)s.phase, b=1+((int)s.phase+1)%16;
        float u=s.phase-(int)s.phase;
        float f=s.phase*.75f;
        int r=17+(int)f, t=17+((int)f+1)%12;
        float v=f-(int)f;
        var hip=Vector3.Lerp(Vector3.Lerp(root[a],root[b],u),Vector3.Lerp(root[r],root[t],v),s.run);
        s.joints[0].localPosition=Vector3.Lerp(root[0],hip,s.blend);
        for(int i=0;i<Bones;i++){
            var walk=Quaternion.Slerp(rotation[a,i],rotation[b,i],u);
            var motion=s.run>0 ? Quaternion.Slerp(walk,Quaternion.Slerp(rotation[r,i],rotation[t,i],v),s.run) : walk;
            s.joints[i].localRotation=Quaternion.Slerp(rotation[0,i],motion,s.blend);
        }
    }

    static Mesh ReadModel(byte[] bytes,Matrix4x4[] bind){
        using var r=new BinaryReader(new MemoryStream(bytes));
        int[] h=new int[11];
        for(int i=0;i<h.Length;i++) h[i]=r.ReadInt32();
        r.BaseStream.Position=72+h[2]+4*(h[3]+h[4])+56*h[5]+108*h[7]+104*h[8];
        var tri=new int[h[9]*3];
        for(int i=0;i<tri.Length;i++) tri[i]=r.ReadUInt16();
        Array.Reverse(tri);
        r.ReadInt32();
        int count=r.ReadInt32()/44;
        var vertices=new Vector3[count];
        var normals=new Vector3[count];
        var uv=new Vector2[count];
        var weights=new BoneWeight[count];
        for(int i=0;i<count;i++){
            vertices[i]=Vec(r);
            float w=r.ReadSingle();
            int ids=r.ReadInt32();
            weights[i]=new BoneWeight{boneIndex0=ids&255,boneIndex1=(ids>>8)&255,weight0=w,weight1=1-w};
            normals[i]=Vec(r);
            r.ReadInt32();
            uv[i]=new Vector2(r.ReadSingle(),r.ReadSingle());
        }
        return new Mesh{vertices=vertices,normals=normals,uv=uv,triangles=tri,bindposes=bind,boneWeights=weights};
    }

    // SHA-256 of the nine length-prefixed entries written by CrewImport.
    public static bool ValidCrewData(byte[] bytes){
        if(bytes==null || bytes.Length!=335144) return false;
        using var sha=System.Security.Cryptography.SHA256.Create();
        return string.Equals(BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-",""),
            "ac5f991a60d9e5797c1b12bb7ddb6d70b58202b648d3b62f7272acd7871926fe",
            StringComparison.OrdinalIgnoreCase);
    }

    void Start(){
        var data=Resources.Load<TextAsset>("LocalCrew");
        var path=Resources.Load<TextAsset>("manowar1_path");
        var payload=data ? data.bytes : null;
        if(!path || !ValidCrewData(payload)){
            enabled=false;
            return;
        }
        deck=new DeckSurface(path.bytes);
        using var reader=new BinaryReader(new MemoryStream(payload));
        byte[] Next()=>reader.ReadBytes(reader.ReadInt32());
        models=new byte[6][];
        for(int i=0;i<6;i++) models[i]=Next();
        ReadMotion(Next());
        byte[] tx=Next();
        atlas=new Texture2D(256,256,TextureFormat.DXT1,false);
        var pixels=new byte[32768];
        Buffer.BlockCopy(tx,24,pixels,0,pixels.Length);
        atlas.LoadRawTextureData(pixels);
        atlas.Apply(false,true);
        cloth=new Material(Shader.Find("Universal Render Pipeline/Lit"));
        cloth.SetTexture("_BaseMap",atlas);
        cloth.SetFloat("_Smoothness",.1f);
        foreach(string line in System.Text.Encoding.ASCII.GetString(Next()).Split('\n')){
            if(!line.StartsWith("point ",StringComparison.Ordinal)) continue;
            var fields=line.Split('=',',');
            float Value(int k)=>float.Parse(fields[k],CultureInfo.InvariantCulture);
            points[int.Parse(fields[0].Substring(6))]=new Vector3(Value(1),Value(2),Value(3));
        }
        for(int n=63;n<=69;n++) if(n!=66) points[n].x=n<66?-4.6f:4.6f;
        points[44].x=-4.4f;
        points[49].x=4.4f;
        points[50].x=4.85f;
        points[51].x=4.65f;
        points[11].x=3.8f;
        trial=GetComponent<SeaTrial>();
        if(!trial) enabled=false;
    }

    float Rand(float min,float max)=>Mathf.Lerp(min,max,(float)random.NextDouble());

    Sailor Spawn(int i){
        var route=Zones[i];
        int index=0;
        var s=new Sailor{route=route,index=index,speed=Rand(1.09f,1.48f),
            wait=Rand(0,1.8f),restIn=Rand(6,22),phase=Rand(0,15)};
        s.body=new GameObject("Sailor "+(i+1)).transform;
        s.body.SetParent(transform,false);
        for(int k=0;k<Bones;k++){
            var t=s.joints[k]=new GameObject("Joint "+k).transform;
            t.SetParent(k==0?s.body:s.joints[parent[k]],false);
            t.localPosition=offset[k];
        }
        Pose(s);
        var bind=new Matrix4x4[Bones];
        for(int k=0;k<Bones;k++) bind[k]=s.joints[k].worldToLocalMatrix*s.body.localToWorldMatrix;
        var skin=s.body.gameObject.AddComponent<SkinnedMeshRenderer>();
        int variant=i%6;
        if(!meshes[variant]) meshes[variant]=ReadModel(models[variant],bind);
        skin.sharedMesh=meshes[variant];
        skin.bones=s.joints;
        skin.sharedMaterial=cloth;
        skin.localBounds=new Bounds(Vector3.up*.9f,new Vector3(2,2.3f,2));
        var p=points[route[index]];
        if(deck.Floor(p.x,p.z,p.y,out float y)) p.y=y;
        s.body.localPosition=p;
        s.yaw=i==2?0:i==3 || i==15?180:Mathf.Sign(p.x)*90;
        s.body.localRotation=route.Length==1 ? Quaternion.Euler(0,s.yaw,0) : Facing(Target(s)-p);
        return s;
    }

    Vector3 Target(Sailor s)=>points[s.route[(s.index+s.step+s.route.Length)%s.route.Length]];
    static Quaternion Facing(Vector3 delta)=>Quaternion.LookRotation(new Vector3(delta.x,0,delta.z));

    // Called from the same local deck movement loop as the player's floor test.
    internal bool AllowsPlayer(Vector3 p,Vector3 next){
        for(int i=0;i<active;i++){
            var other=sailors[i].body.localPosition;
            if(Mathf.Abs(other.y-next.y)>1.1f) continue;
            var a=new Vector2(p.x-other.x,p.z-other.z);
            var b=new Vector2(next.x-other.x,next.z-other.z);
            if(b.sqrMagnitude<PlayerRadius*PlayerRadius && b.sqrMagnitude<a.sqrMagnitude) return false;
        }
        return true;
    }

    // Only reject steps that decrease separation, so an overlap can clear.
    bool Clear(Sailor s,Vector3 p,Vector3 next){
        bool Blocked(Vector3 other,float radius){
            if(Mathf.Abs(other.y-p.y)>1.1f) return false;
            other.y=p.y;
            float d=(next-other).sqrMagnitude;
            return d<radius*radius && d<(p-other).sqrMagnitude;
        }
        if(trial.PlayerOnDeck && Blocked(trial.PlayerFoot,PlayerRadius)) return false;
        for(int i=0;i<active;i++)
            if(sailors[i]!=s && Blocked(sailors[i].body.localPosition,.62f)) return false;
        return true;
    }

    bool TryStep(Sailor s,Vector3 p,Vector3 delta,bool passing){
        Vector3 next=p+delta;
        if(!Clear(s,p,next) || !deck.Floor(next.x,next.z,p.y,out float y)) return false;
        if(passing){
            // Leave shoulder room at edges and stay within reach of the route.
            var from=points[s.route[s.index]];
            var segment=Target(s)-from;
            segment.y=0;
            var offset=next-from;
            offset.y=0;
            if((offset-segment*Mathf.Clamp01(Vector3.Dot(offset,segment)/segment.sqrMagnitude)).sqrMagnitude>1f)
                return false;
            const float margin=.22f;
            if(!deck.Floor(next.x+margin,next.z,y,out _) || !deck.Floor(next.x-margin,next.z,y,out _) ||
               !deck.Floor(next.x,next.z+margin,y,out _) || !deck.Floor(next.x,next.z-margin,y,out _)) return false;
        }
        next.y=y;
        s.body.localPosition=next;
        return true;
    }

    float Advance(Sailor s,float dt,bool alarm,bool storm){
        if(s.route.Length==1){
            float yaw=s.yaw+(storm?150:0);
            s.body.localRotation=Quaternion.RotateTowards(s.body.localRotation,
                Quaternion.Euler(0,yaw+Mathf.Sin(Time.time*(alarm?1.8f:.44f)+s.phase)*(alarm?65:20),0),dt*135);
            return 0;
        }
        if(!alarm && s.wait>0){ s.wait-=dt; return 0; }
        if(!alarm && (s.restIn-=dt)<=0){
            s.restIn=Rand(12,28);
            s.wait=storm?Rand(.3f,.75f):Rand(1,3);
            return 0;
        }
        var p=s.body.localPosition;
        var d=Target(s)-p;
        d.y=0;
        if(d.sqrMagnitude<.0064f){
            s.index=(s.index+s.step+s.route.Length)%s.route.Length;
            if((s.index==0 || s.index==s.route.Length-1)){
                s.step=-s.step;
                s.wait=alarm?0:Rand(1,3);
            }
            return 0;
        }
        var face=Facing(d);
        s.body.localRotation=Quaternion.RotateTowards(s.body.localRotation,face,dt*(alarm?360:230));
        if(Quaternion.Angle(s.body.localRotation,face)>35) return 0;
        float distance=Mathf.Min(d.magnitude,dt*s.speed*(alarm?2.15f:storm ? .48f:1f));
        var forward=d.normalized*distance;
        if(TryStep(s,p,forward,false)){ s.blocked=0; return distance; }
        s.blocked+=dt;
        if(s.blocked>.65f){
            // Swap ends of this segment; avoid waiting forever on an occupied goal.
            s.index+=s.step;
            s.step=-s.step;
            s.blocked=0;
            return 0;
        }
        // Wait for an occupied waypoint instead of circling it indefinitely.
        if(d.sqrMagnitude<.64f) return 0;
        var right=Vector3.Cross(Vector3.up,forward);
        if(TryStep(s,p,right,true) || TryStep(s,p,-right,true)) return distance;
        return 0;
    }

    void Update(){
        int count=trial.OriginalDeck?Mathf.Clamp(trial.visibleSailors,0,32):0;
        while(active>count) sailors[--active].body.gameObject.SetActive(false);
        while(active<count){
            if(sailors[active]==null) sailors[active]=Spawn(active);
            sailors[active].body.gameObject.SetActive(true);
            sailors[active].wait=0;
            active++;
        }
        float dt=Mathf.Min(.06f,Time.deltaTime);
        if(dt<=0) return;
        bool alarm=trial.BattleAlarm || trial.crewMode==SeaTrial.CrewMode.Alarm;
        bool storm=trial.crewMode==SeaTrial.CrewMode.Storm ||
            (!alarm && trial.crewMode==SeaTrial.CrewMode.Automatic && trial.seaState>=1.6f);
        var mode=alarm?SeaTrial.CrewMode.Alarm:storm?SeaTrial.CrewMode.Storm:SeaTrial.CrewMode.Sailing;
        bool changed=lastMode!=mode;
        lastMode=mode;
        var eye=trial.orbit?trial.orbit.transform.position:transform.position;
        for(int i=0;i<active;i++){
            var s=sailors[i];
            if(changed){
                s.wait=s.blocked=s.nextPose=0;
                s.restIn=Rand(6,22);
            }
            float moved=0;
            int steps=Mathf.CeilToInt(dt/.03f);
            for(int j=0;j<steps;j++) moved+=Advance(s,dt/steps,alarm,storm);
            s.run=Mathf.MoveTowards(s.run,alarm?1:0,dt*5);
            s.phase=(s.phase+moved*Mathf.Lerp(15f/1.3f,16f/2.2f,s.run))%16f;
            s.blend=Mathf.MoveTowards(s.blend,moved>0?1:0,dt*6);
            float sq=(eye-s.body.position).sqrMagnitude;
            if(sq>1600 && Time.time<s.nextPose) continue;
            s.nextPose=Time.time+(sq>10000 ? .125f:sq>1600 ? .05f:0f);
            Pose(s);
        }
    }

    void OnDestroy(){
        foreach(var s in sailors) if(s!=null && s.body) Destroy(s.body.gameObject);
        foreach(var mesh in meshes) if(mesh) Destroy(mesh);
        if(cloth) Destroy(cloth);
        if(atlas) Destroy(atlas);
    }
}

using System;
using System.IO;
using System.Globalization;
using UnityEngine;

public sealed class DeckCrew : MonoBehaviour
{
    // One clockwise circuit, three shuttles and two fixed watches.
    static readonly int[] Circuit={25,26,27,16,17,30,0,1,2,3,4,32,33,5,37,8,35,36,9,10,11,12,13,31,14,15,18,19,20,21};
    static readonly int[] Stairs={58,57,56,37,8,79,7};
    static readonly int[] Below={60,59,61};
    static readonly int[] Stern={24,22};
    static readonly int[] BowWatch={34}, SternWatch={23};
    // Progressive distribution keeps existing sailors in place when count changes.
    static readonly int[] Slots={0,15,7,22,11,26,4,18,9,24,2,16,13,28,6,20,1,14,8,23,3,17,10,25,5,19,12};
    SeaTrial trial;
    int active;
    readonly System.Random random=new System.Random(621);
    readonly Mesh[] meshes=new Mesh[6];
    byte[][] models;
    const int Bones=27;
    readonly int[] parent=new int[Bones];
    readonly Vector3[] offset=new Vector3[Bones];
    readonly Quaternion[,] rotation=new Quaternion[17,Bones];
    readonly Vector3[] root=new Vector3[17];
    readonly Vector3[] points=new Vector3[80];
    readonly Sailor[] sailors=new Sailor[32];
    DeckSurface deck;
    Material cloth;
    Texture2D atlas;

    sealed class Sailor {
        public Transform body;
        public Transform[] joints=new Transform[Bones];
        public float speed,blend,nextPose,restIn;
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
        // Stand is the GM bind pose. Walk frames 120..135 loop back at 136.
        for(int k=0;k<=16;k++){
            int frame=k==0?0:119+k;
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
        s.joints[0].localPosition=Vector3.Lerp(root[0],Vector3.Lerp(root[a],root[b],u),s.blend);
        for(int i=0;i<Bones;i++)
            s.joints[i].localRotation=Quaternion.Slerp(rotation[0,i],Quaternion.Slerp(rotation[a,i],rotation[b,i],u),s.blend);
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

    void Start(){
        var data=Resources.Load<TextAsset>("LocalCrew");
        var path=Resources.Load<TextAsset>("manowar1_path");
        if(!data || !path){ enabled=false; return; }
        deck=new DeckSurface(path.bytes);
        using var reader=new BinaryReader(new MemoryStream(data.bytes));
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
        trial=GetComponent<SeaTrial>();
        if(!trial) enabled=false;
    }

    float Rand(float min,float max)=>Mathf.Lerp(min,max,(float)random.NextDouble());

    Sailor Spawn(int i){
        var route=i==2?BowWatch:i==3?SternWatch:i==4?Stairs:i==5?Below:i==6?Stern:Circuit;
        int index=route==Circuit?Slots[i<2?i:i-5]:0;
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
        s.body.localRotation=route.Length==1 ? Quaternion.Euler(0,i==2?0:180,0) : Facing(Target(s)-p);
        return s;
    }

    Vector3 Target(Sailor s)=>points[s.route[(s.index+s.step+s.route.Length)%s.route.Length]];
    static Quaternion Facing(Vector3 delta)=>Quaternion.LookRotation(new Vector3(delta.x,0,delta.z));

    // Only reject steps that decrease separation, so an overlap can clear.
    bool Clear(Sailor s,Vector3 p,Vector3 next){
        bool Blocked(Vector3 other,float radius){
            if(Mathf.Abs(other.y-p.y)>1.1f) return false;
            other.y=p.y;
            float d=(next-other).sqrMagnitude;
            return d<radius*radius && d<(p-other).sqrMagnitude;
        }
        if(trial.PlayerOnDeck && Blocked(trial.PlayerFoot,.74f)) return false;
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
            float yaw=s.route==BowWatch?0:180;
            s.body.localRotation=Quaternion.Euler(0,yaw+Mathf.Sin(Time.time*.44f+s.phase)*(alarm?55:26),0);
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
            if(s.route!=Circuit && (s.index==0 || s.index==s.route.Length-1)){
                s.step=-s.step;
                s.wait=alarm?0:Rand(1,3);
            }
            return 0;
        }
        var face=Facing(d);
        s.body.localRotation=Quaternion.RotateTowards(s.body.localRotation,face,dt*(alarm?360:230));
        if(Quaternion.Angle(s.body.localRotation,face)>35) return 0;
        float distance=Mathf.Min(d.magnitude,dt*s.speed*(alarm?1.32f:storm ? .78f:1f));
        var forward=d.normalized*distance;
        if(TryStep(s,p,forward,false)) return distance;
        // Wait for an occupied waypoint instead of circling it indefinitely.
        if(d.sqrMagnitude<.64f) return 0;
        var right=Vector3.Cross(Vector3.up,forward);
        if(TryStep(s,p,right,true) || TryStep(s,p,-right,true)) return distance;
        return 0;
    }

    void Update(){
        int count=Mathf.Clamp(trial.visibleSailors,0,32);
        while(active>count) sailors[--active].body.gameObject.SetActive(false);
        while(active<count){
            if(sailors[active]==null) sailors[active]=Spawn(active);
            sailors[active].body.gameObject.SetActive(true);
            active++;
        }
        float dt=Mathf.Min(.06f,Time.deltaTime);
        if(dt<=0) return;
        bool alarm=trial.crewMode==SeaTrial.CrewMode.Alarm;
        bool storm=trial.crewMode==SeaTrial.CrewMode.Storm ||
            (trial.crewMode==SeaTrial.CrewMode.Automatic && trial.seaState>=1.6f);
        var eye=trial.orbit?trial.orbit.transform.position:transform.position;
        for(int i=0;i<active;i++){
            var s=sailors[i];
            float moved=Advance(s,dt,alarm,storm);
            s.phase=(s.phase+moved*(15f/1.3f))%16f;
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

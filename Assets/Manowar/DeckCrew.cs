using System;
using System.IO;
using System.Globalization;
using UnityEngine;

public sealed class DeckCrew : MonoBehaviour
{
    // Disjoint chains from Manowar1.ini, two aft, two amidships, two forward.
    static readonly int[][] Routes={
        new[]{25,26,27,16,17}, new[]{0,1,2,3,4}, new[]{20,19,18,15,14},
        new[]{13,12,11,10,9}, new[]{5,37,8}, new[]{6,34,7}
    };
    const int Bones=27;
    readonly int[] parent=new int[Bones];
    readonly Vector3[] offset=new Vector3[Bones];
    readonly Quaternion[,] rotation=new Quaternion[17,Bones];
    readonly Vector3[] root=new Vector3[17];
    readonly Vector3[] points=new Vector3[80];
    readonly Sailor[] sailors=new Sailor[6];
    DeckSurface deck;
    Material cloth;
    Texture2D atlas;

    sealed class Sailor {
        public Transform body;
        public Transform[] joints=new Transform[Bones];
        public Mesh mesh;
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

    void Pose(Sailor s,bool moving){
        int a=moving?1+(int)s.phase:0, b=moving?1+((int)s.phase+1)%16:0;
        float u=s.phase-(int)s.phase;
        s.joints[0].localPosition=Vector3.Lerp(root[a],root[b],u);
        for(int i=0;i<Bones;i++)
            s.joints[i].localRotation=Quaternion.Slerp(rotation[a,i],rotation[b,i],u);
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
        var models=new byte[6][];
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
        for(int i=0;i<6;i++){
            var s=sailors[i]=new Sailor{route=Routes[i],wait=i*.43f};
            s.body=new GameObject("Sailor "+(i+1)).transform;
            s.body.SetParent(transform,false);
            for(int k=0;k<Bones;k++){
                var t=s.joints[k]=new GameObject("Joint "+k).transform;
                t.SetParent(k==0?s.body:s.joints[parent[k]],false);
                t.localPosition=offset[k];
            }
            Pose(s,false);
            var bind=new Matrix4x4[Bones];
            for(int k=0;k<Bones;k++) bind[k]=s.joints[k].worldToLocalMatrix*s.body.localToWorldMatrix;
            var skin=s.body.gameObject.AddComponent<SkinnedMeshRenderer>();
            skin.sharedMesh=s.mesh=ReadModel(models[i],bind);
            skin.bones=s.joints;
            skin.sharedMaterial=cloth;
            skin.localBounds=new Bounds(Vector3.up*.9f,new Vector3(2,2.3f,2));
            s.body.localPosition=Ground(points[s.route[0]]);
            s.body.localRotation=Facing(points[s.route[1]]-s.body.localPosition);
        }
    }

    Vector3 Ground(Vector3 p){
        if(deck.Floor(p.x,p.z,p.y,out float y)) p.y=y;
        return p;
    }
    static Quaternion Facing(Vector3 delta)=>Quaternion.LookRotation(new Vector3(delta.x,0,delta.z));

    void Update(){
        foreach(var s in sailors){
            if(s.wait>0){ s.wait-=Time.deltaTime; continue; }
            var goal=Ground(points[s.route[s.index+s.step]]);
            var delta=goal-s.body.localPosition;
            if(delta.sqrMagnitude<.0025f){
                s.index+=s.step;
                s.body.localPosition=goal;
                if(s.index==0 || s.index==s.route.Length-1){
                    s.step=-s.step;
                    s.wait=2f+s.route.Length*.25f;
                    Pose(s,false);
                }
                continue;
            }
            var face=Facing(delta);
            s.body.localRotation=Quaternion.RotateTowards(s.body.localRotation,face,315*Time.deltaTime);
            if(Quaternion.Angle(s.body.localRotation,face)>30) continue;
            s.body.localPosition=Ground(Vector3.MoveTowards(s.body.localPosition,goal,1.3f*Time.deltaTime));
            s.phase=(s.phase+15*Time.deltaTime)%16;
            Pose(s,true);
        }
    }

    void OnDestroy(){
        foreach(var s in sailors) if(s!=null){
            if(s.body) Destroy(s.body.gameObject);
            if(s.mesh) Destroy(s.mesh);
        }
        if(cloth) Destroy(cloth);
        if(atlas) Destroy(atlas);
    }
}

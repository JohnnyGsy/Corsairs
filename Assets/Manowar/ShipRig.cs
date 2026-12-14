using System;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
using System.IO;
#endif

[DisallowMultipleComponent]
public class ShipRig : MonoBehaviour
{
    [Range(0,2)] public float wind = 1;
    [Range(-180,180)] public float direction = 15;
    [Serializable] public struct Panel { public Vector3 a,b,c,d; public bool flag; }
    [SerializeField] Panel[] panels;
    [SerializeField] Vector3[] lines;
    [SerializeField] Material source;
    const int N=10;
    readonly List<Mesh> meshes = new();
    readonly List<Material> paints = new();
    Vector3[] points = new Vector3[(N+1)*(N+1)];

#if UNITY_EDITOR
    [MenuItem("Tools/Manowar/Prepare rig")]
    static void Prepare()
    {
        var root=Selection.activeTransform;
        if (!root || !root.Find("manowar1"))
            throw new InvalidOperationException("Select Manowar1 prefab root in Hierarchy.");
        var ends=new Dictionary<string,Vector3>();
        var surfaces=new List<Panel>();
        foreach(var t in root.GetComponentsInChildren<Transform>(true))
        {
            string file="Assets/Manowar/Editor/Data/"+t.name+".bytes";
            if(!t.name.StartsWith("manowar1") || !File.Exists(file)) continue;
            var bytes=File.ReadAllBytes(file);
            int I(int p)=>BitConverter.ToInt32(bytes,p);
            float F(int p)=>BitConverter.ToSingle(bytes,p);
            string Label(int p){
                int s=72+I(p);
                return System.Text.Encoding.ASCII.GetString(bytes,s,Array.IndexOf(bytes,(byte)0,s)-s).ToLowerInvariant();
            }
            int start=72+I(8)+4*(I(12)+I(16))+56*I(20);
            var groups=new Dictionary<string,Dictionary<string,Vector3>>();
            for(int j=0;j<I(28);j++){
                int p=start+j*108;
                string group=Label(p), id=Label(p+4);
                var v=root.InverseTransformPoint(t.TransformPoint(new Vector3(F(p+60),F(p+64),F(p+68))));
                if(id.StartsWith("rope") || id.StartsWith("fal")) ends.Add(id,v);
                if(!group.StartsWith("sail") && !group.StartsWith("flag")) continue;
                if(!groups.ContainsKey(group)) groups[group]=new();
                groups[group][id]=v;
            }
            foreach(var pair in groups){
                bool flag=pair.Key.StartsWith("flag");
                string prefix=flag?"f":"sail";
                var q=pair.Value;
                surfaces.Add(new Panel{a=q[prefix+"1"],b=q[prefix+"2"],c=q[prefix+"3"],
                    d=q.TryGetValue(prefix+"4",out var last)?last:q[prefix+"3"],flag=flag});
            }
        }
        var ropes=new List<Vector3>();
        foreach(var pair in ends){
            int k=pair.Key.StartsWith("rope")?4:3;
            if(pair.Key[k]!='b') continue;
            ropes.Add(pair.Value);
            ropes.Add(ends[pair.Key.Substring(0,k)+"e"+pair.Key.Substring(k+1)]);
        }
        if(surfaces.Count!=19 || ropes.Count!=154) throw new InvalidDataException($"Found {surfaces.Count} panels and {ropes.Count/2} lines");
        var rig=root.GetComponent<ShipRig>() ?? Undo.AddComponent<ShipRig>(root.gameObject);
        Undo.RecordObject(rig,"Prepare ship rig");
        rig.panels=surfaces.ToArray();
        rig.lines=ropes.ToArray();
        rig.source=root.GetComponentInChildren<MeshRenderer>().sharedMaterial;
        PrefabUtility.RecordPrefabInstancePropertyModifications(rig);
        EditorUtility.SetDirty(rig);
        Debug.Log("Rig ready. Press Play and view the Scene tab.",rig);
    }
#endif

    Material Paint(Color color){
        var m=new Material(source.shader);
        m.color=color;
        m.SetFloat("_Cull",0);
        m.SetFloat("_Smoothness",0.08f);
        paints.Add(m);
        return m;
    }

    // The two Manowar courses have clews well aft and below deck level.
    // Correct runtime copies only, including the sheets sharing each clew.
    static bool Course(Panel p) => !p.flag && Mathf.Abs(p.b.x-p.a.x)>34f
        && p.a.y<34f && p.a.y>29f;

    void SetClew(ref Vector3 corner, Vector3 head){
        var old=corner;
        corner.y=Mathf.Max(17f,corner.y);
        corner.z=head.z;
        for(int j=0;j<lines.Length;j++)
            if((lines[j]-old).sqrMagnitude<.0001f) lines[j]=corner;
    }

    void Start(){
        if(!source || panels==null){Debug.LogError("Run Tools/Manowar/Prepare rig first",this);enabled=false;return;}
        panels=(Panel[])panels.Clone();
        lines=(Vector3[])lines.Clone();
        for(int i=0;i<panels.Length;i++){
            var p=panels[i];
            if(!Course(p)) continue;
            SetClew(ref p.c,p.b);
            SetClew(ref p.d,p.a);
            panels[i]=p;
        }
        var cloth=Paint(new Color(.92f,.83f,.64f));
        var banner=Paint(new Color(.62f,.08f,.04f));
        var rope=Paint(new Color(.16f,.095f,.055f));
        var indices=new List<int>();
        for(int y=0;y<N;y++) for(int x=0;x<N;x++){
            int a=y*(N+1)+x,b=a+N+1;
            indices.AddRange(new[]{a,b,a+1,a+1,b,b+1});
        }
        foreach(var panel in panels){
            var go=new GameObject(panel.flag?"Flag":"Sail");
            go.transform.SetParent(transform,false);
            var mesh=new Mesh();
            mesh.MarkDynamic();
            mesh.vertices=points;
            mesh.SetTriangles(indices,0);
            meshes.Add(mesh);
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial=panel.flag?banner:cloth;
        }
        for(int i=0;i<lines.Length;i+=2){
            var go=new GameObject("Line");
            go.transform.SetParent(transform,false);
            var line=go.AddComponent<LineRenderer>();
            line.sharedMaterial=rope;
            line.useWorldSpace=false;
            line.startWidth=line.endWidth=.085f;
            line.positionCount=3;
            line.SetPositions(new[]{lines[i],(lines[i]+lines[i+1])*.5f-Vector3.up*.14f,lines[i+1]});
        }
    }

    void Update(){
        var flow=Quaternion.Euler(0,direction,0)*Vector3.forward;
        for(int i=0;i<meshes.Count;i++){
            var p=panels[i];
            bool course=Course(p);
            var normal=Vector3.Cross(p.b-p.a,p.d-p.a).normalized;
            float pressure=Vector3.Dot(normal,flow)*wind;
            float size=Mathf.Min(3,(p.b-p.a).magnitude*.1f);
            for(int y=0;y<=N;y++) for(int x=0;x<=N;x++){
                float u=x/(float)N,v=y/(float)N;
                var pos=Vector3.Lerp(Vector3.Lerp(p.a,p.b,u),Vector3.Lerp(p.d,p.c,u),v);
                float wave=Mathf.Sin(Time.time*4+u*9-v*3+i);
                if(course){
                    float arch=4*u*(1-u);
                    pos.y+=2f*v*arch;
                    // Maintain clearance even in a headwind. Leave both clews fixed.
                    float fullness=Mathf.Max(0,flow.z+.05f*wave)*wind;
                    pos.z+=arch*(.55f+1.6f*v+4*v*(1-v)*1.65f*fullness);
                }
                else pos+=p.flag ? Vector3.right*(v*wave*wind) :
                    normal*(16*u*(1-u)*v*(1-v)*size*(pressure+.07f*wave*wind));
                points[y*(N+1)+x]=pos;
            }
            meshes[i].vertices=points;
            meshes[i].RecalculateNormals();
            meshes[i].RecalculateBounds();
        }
    }

    void OnDestroy(){
        foreach(var m in meshes) Destroy(m);
        foreach(var m in paints) Destroy(m);
    }
}

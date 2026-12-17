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
    const int N=16;
    [Range(0,1)] public float sailArea=1;
    [Range(0,.4f)] public float gusts=.16f;
    [SerializeField] Vector3[] shrouds;
    [SerializeField] Shader fabric;
    float bearing, area, previousArea=-1;
    Mesh cordage;
    readonly List<Mesh> meshes = new();
    readonly List<Material> paints = new();
    Vector3[] points = new Vector3[(N+1)*(N+1)];

#if UNITY_EDITOR
    [MenuItem("Tools/Manowar/Prepare rig")]
    public static void Prepare()
    {
        var root=Selection.activeTransform;
        if (!root || !root.Find("manowar1"))
            throw new InvalidOperationException("Select Manowar1 prefab root in Hierarchy.");
        BuildRig(root,"manowar1",null,19,77);
    }

    public static void BuildRig(Transform root,string idPrefix,Dictionary<string,byte[]> files,int expectedPanels,int expectedLines){
        var anchors=new Dictionary<string,Vector3>();
        var ends=new Dictionary<string,Vector3>();
        var surfaces=new List<Panel>();
        foreach(var t in root.GetComponentsInChildren<Transform>(true))
        {
            string file="Assets/Manowar/Editor/Data/"+t.name+".bytes";
            if(!t.name.StartsWith(idPrefix)) continue;
            byte[] bytes;
            if(files!=null){
                if(!files.TryGetValue(t.name+".gm",out bytes)) continue;
            }else{
                if(!File.Exists(file)) continue;
                bytes=File.ReadAllBytes(file);
            }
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
                if(idPrefix=="corvette1" && id=="faleb21") id="falb21";
                var v=root.InverseTransformPoint(t.TransformPoint(new Vector3(F(p+60),F(p+64),F(p+68))));
                if(group.StartsWith("vants")) anchors[id]=v;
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
        if(surfaces.Count!=expectedPanels || ropes.Count!=2*expectedLines) throw new InvalidDataException($"Found {surfaces.Count} panels and {ropes.Count/2} lines");
        var rig=root.GetComponent<ShipRig>() ?? Undo.AddComponent<ShipRig>(root.gameObject);
        if(files==null) Undo.RecordObject(rig,"Prepare ship rig");
        rig.shrouds=new Vector3[18];
        for(int j=0;j<18;j++) rig.shrouds[j]=anchors["vant"+(1+j/3)+"lru"[j%3]];
        rig.fabric=Shader.Find("Corsairs/Sailcloth");
        rig.panels=surfaces.ToArray();
        rig.lines=ropes.ToArray();
        rig.source=root.GetComponentInChildren<MeshRenderer>().sharedMaterial;
        if(files!=null) return;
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
        corner.y=Mathf.Max(16.5f,corner.y);
        corner.z=head.z;
        for(int j=0;j<lines.Length;j++)
            if((lines[j]-old).sqrMagnitude<.0001f) lines[j]=corner;
    }

    bool opponent,runner;
    internal void MarkOpponent(bool fast){ opponent=true; runner=fast; }
    internal ShipRig CopyForDuel(GameObject ship,bool fast){
        var other=ship.AddComponent<ShipRig>();
        other.panels=panels;
        other.lines=lines;
        other.shrouds=shrouds;
        other.source=source;
        other.fabric=fabric;
        other.wind=wind;
        other.gusts=gusts;
        other.direction=direction;
        other.opponent=true;
        other.runner=fast;
        return other;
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
        area=sailArea;
        bearing=direction;
        Material Cloth(Color tint){
            if(!fabric) return Paint(tint);
            var material=new Material(fabric);
            material.SetColor("_Tint",tint);
            paints.Add(material);
            return material;
        }
        var cloth=Cloth(new Color(.88f,.86f,.79f));
        var banner=Cloth(runner?new Color(1f,.66f,.015f):opponent?new Color(.03f,.18f,.85f):new Color(.62f,.08f,.04f));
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
            var uv=new Vector2[points.Length];
            for(int k=0;k<uv.Length;k++) uv[k]=new Vector2(k%(N+1),k/(N+1))/N;
            mesh.uv=uv;
            mesh.SetTriangles(indices,0);
            meshes.Add(mesh);
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial=panel.flag?banner:cloth;
        }
        var cables=new GameObject("Standing and running rigging");
        cables.transform.SetParent(transform,false);
        cordage=new Mesh {name="Cordage"};
        cables.AddComponent<MeshFilter>().sharedMesh=cordage;
        cables.AddComponent<MeshRenderer>().sharedMaterial=rope;
    }

    readonly List<Vector3> vertices=new();
    readonly List<int> faces=new();
    void Tube(Vector3 a,Vector3 b,float radius){
        Vector3 axis=(b-a).normalized;
        if(axis.sqrMagnitude<.5f) return;
        var x=Vector3.Cross(axis,Mathf.Abs(axis.y)>.95f?Vector3.right:Vector3.up).normalized;
        var y=Vector3.Cross(axis,x);
        int first=vertices.Count;
        for(int j=0;j<6;j++){
            float angle=j*Mathf.PI/3;
            var delta=radius*(x*Mathf.Cos(angle)+y*Mathf.Sin(angle));
            vertices.Add(a+delta); vertices.Add(b+delta);
            int k=first+2*j,l=first+2*((j+1)%6);
            faces.Add(k);faces.Add(l);faces.Add(k+1);
            faces.Add(l);faces.Add(l+1);faces.Add(k+1);
        }
    }
    Vector3 Sheet(Vector3 end){
        foreach(var p in panels){
            if(p.flag) continue;
            if((p.d-end).sqrMagnitude<.0001f) return Vector3.Lerp(p.a,p.d,area);
            if((p.c-end).sqrMagnitude<.0001f) return Vector3.Lerp(p.b,p.c,area);
        }
        return end;
    }
    void Cables(){
        vertices.Clear(); faces.Clear();
        for(int i=0;i<lines.Length;i+=2){
            var a=Sheet(lines[i]); var b=Sheet(lines[i+1]);
            var mid=(a+b)*.5f-Vector3.up*.14f;
            float r=Vector3.Distance(a,b)>22?.067f:.045f;
            Tube(a,mid,r); Tube(mid,b,r);
        }
        if(shrouds!=null) for(int i=0;i+2<shrouds.Length;i+=3){
            var a=shrouds[i]; var b=shrouds[i+1]; var top=shrouds[i+2];
            var spread=(b-a)*.09f;
            for(int j=0;j<=7;j++)
                Tube(Vector3.Lerp(a,b,j/7f),top+spread*(2*j/7f-1),.082f);
            int steps=Mathf.CeilToInt((top.y-a.y)/.64f);
            for(int j=1;j<steps;j++)
                Tube(Vector3.Lerp(a,top-spread,j/(float)steps),Vector3.Lerp(b,top+spread,j/(float)steps),.036f);
        }
        cordage.Clear();
        cordage.SetVertices(vertices);
        cordage.SetTriangles(faces,0);
        cordage.RecalculateNormals();
    }

    void Update(){
        float time=Time.time;
        area=Mathf.MoveTowards(area,sailArea,Time.deltaTime*.6f);
        if(previousArea!=area){ Cables(); previousArea=area; }
        bearing=Mathf.MoveTowardsAngle(bearing,direction,Time.deltaTime*65);
        var flow=Quaternion.Euler(0,bearing-transform.eulerAngles.y,0)*Vector3.forward;
        float breeze=wind*(1+gusts*Mathf.Sin(.85f*time)*Mathf.Cos(.31f*time));
        for(int i=0;i<meshes.Count;i++){
            var p=panels[i];
            bool course=Course(p);
            var normal=Vector3.Cross(p.b-p.a,p.d-p.a).normalized;
            float pressure=Vector3.Dot(normal,flow)*breeze;
            float size=Mathf.Min(3,(p.b-p.a).magnitude*.14f);
            for(int y=0;y<=N;y++) for(int x=0;x<=N;x++){
                float u=x/(float)N,v=y/(float)N;
                float wave=Mathf.Sin(time*4-v*8+u*.8f+i);
                Vector3 pos;
                if(p.flag){
                    float stretch=Mathf.Clamp01(breeze*1.3f);
                    float length=Vector3.Distance(p.a,p.b);
                    pos=Vector3.Lerp(p.a,p.d,u)+v*length*Vector3.Lerp(Vector3.down,flow,stretch)
                        +Vector3.Cross(Vector3.up,flow)*(v*(wave+.42f*Mathf.Sin(14*v-6*time+i))*breeze*.75f)
                        +Vector3.up*(v*(.56f*breeze*Mathf.Sin(time*3-v*6+i)-.38f*v));
                }else{
                    float h=v*area;
                    pos=Vector3.Lerp(Vector3.Lerp(p.a,p.b,u),Vector3.Lerp(p.d,p.c,u),h);
                    float arch=4*u*(1-u);
                    float belly=arch*4*v*(1-v)*area;
                    if(course){
                        pos.y+=2.5f*h*arch;
                        pos.z+=arch*(.55f+1.6f*h)+belly*1.65f*Mathf.Max(0,flow.z+.05f*wave)*breeze;
                    }else{
                        bool square=Mathf.Abs(p.b.x-p.a.x)>5;
                        float load=square?Mathf.Max(0,flow.z)*breeze:pressure;
                        pos+=(square?Vector3.forward:normal)*(belly*size*(load+.055f*wave*breeze));
                    }
                }
                if(!p.flag){
                    float edge=Mathf.Sin(Mathf.PI*u)*Mathf.Sin(Mathf.PI*v);
                    pos+=normal*(area*edge*(.11f*Mathf.Sin(42*u+2*v+wave*.3f)+.05f*Mathf.Sin(78*u-v)));
                }
                points[y*(N+1)+x]=pos;
            }
            meshes[i].vertices=points;
            meshes[i].RecalculateNormals();
            meshes[i].RecalculateBounds();
        }
    }

    void OnDestroy(){
        if(cordage) Destroy(cordage);
        foreach(var m in meshes) Destroy(m);
        foreach(var m in paints) Destroy(m);
    }
}

using UnityEngine;
using UnityEngine.InputSystem;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

[RequireComponent(typeof(ShipRig))]
public sealed class SeaTrial : MonoBehaviour
{
    [Range(0,2)] public float seaState=1;
    [Range(-3,4)] public float waterline=0;
    public Camera orbit;
    public Shader seaShader;
    ShipRig rig;
    Mesh surface;
    Material ocean;
    Texture2D ripple;
    GameObject water;
    Vector3 origin;
    float yaw=-62, pitch=12, radius=122, heading, clock;
    readonly Vector4[] waves=new Vector4[4];
    readonly float[] lengths={83,42,21,10};
    readonly float[] heights={1.04f,.55f,.32f,.16f};
    readonly float[] offsets={0,34,-48,72};

#if UNITY_EDITOR
    [MenuItem("Tools/Corsairs/Create Ocean Test")]
    static void CreateTrial(){
        if(EditorApplication.isPlaying) return;
        var ship=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Manowar/Hull1/Manowar1.prefab");
        var shader=Shader.Find("Corsairs/OpenSea");
        if(!ship || !shader || !Shader.Find("Corsairs/Sailcloth"))
            throw new System.InvalidOperationException("Check Hull1 prefab and shader imports.");
        if(!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var scene=EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects,NewSceneMode.Single);
        var root=(GameObject)PrefabUtility.InstantiatePrefab(ship);
        Selection.activeGameObject=root;
        ShipRig.Prepare();
        var trial=root.AddComponent<SeaTrial>();
        trial.seaShader=shader;
        trial.orbit=Camera.main;
        trial.orbit.farClipPlane=3500;
        trial.orbit.nearClipPlane=.3f;
        trial.orbit.fieldOfView=51;
        trial.orbit.allowHDR=true;
        trial.orbit.allowMSAA=true;
        trial.View();
        var sun=Object.FindFirstObjectByType<Light>();
        if(sun){
            sun.transform.rotation=Quaternion.Euler(32,-38,0);
            sun.color=new Color(1,.925f,.8f);
            sun.intensity=1.35f;
            sun.shadows=LightShadows.Soft;
        }
        RenderSettings.fog=true;
        RenderSettings.fogMode=FogMode.Linear;
        RenderSettings.fogStartDistance=200;
        RenderSettings.fogEndDistance=1250;
        RenderSettings.fogColor=new Color(.71f,.82f,.89f);
        var path=AssetDatabase.GenerateUniqueAssetPath("Assets/Scenes/OceanTest.unity");
        if(!EditorSceneManager.SaveScene(scene,path)) Debug.LogError("Could not save "+path);
        else Debug.Log("Created "+path+" — press Play.");
    }
#endif

    void Start(){
        rig=GetComponent<ShipRig>();
        origin=transform.position;
        heading=rig.direction;
        water=new GameObject("Ocean");
        water.transform.position=new Vector3(origin.x,0,origin.z);
        surface=Grid();
        water.AddComponent<MeshFilter>().sharedMesh=surface;
        ocean=new Material(seaShader);
        ripple=Ripples();
        ocean.SetTexture("_Ripple",ripple);
        var renderer=water.AddComponent<MeshRenderer>();
        renderer.sharedMaterial=ocean;
        renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    // Dense around the hull, progressively coarser towards the horizon.
    static Mesh Grid(){
        const int side=241;
        var verts=new Vector3[side*side];
        var tris=new int[6*(side-1)*(side-1)];
        float Coord(int i){
            float u=(i-120)/120f;
            return 100*u+1750*Mathf.Pow(Mathf.Abs(u),10)*Mathf.Sign(u);
        }
        int t=0;
        for(int z=0;z<side;z++) for(int x=0;x<side;x++){
            int a=x+side*z;
            verts[a]=new Vector3(Coord(x),0,Coord(z));
            if(x==side-1||z==side-1) continue;
            tris[t++]=a; tris[t++]=a+side; tris[t++]=a+1;
            tris[t++]=a+1; tris[t++]=a+side; tris[t++]=a+side+1;
        }
        return new Mesh{vertices=verts,triangles=tris,bounds=new Bounds(Vector3.zero,new Vector3(3720,32,3720))};
    }

    static Texture2D Ripples(){
        const int n=256;
        var tex=new Texture2D(n,n,TextureFormat.RGBA32,true,true);
        var pixels=new Color[n*n];
        var random=new System.Random(347);
        for(int i=0;i<pixels.Length;i++) pixels[i]=new Color(.5f,.5f,0,1);
        for(int j=0;j<22;j++){
            int a=random.Next(-12,13),b=random.Next(5,36);
            float phase=(float)random.NextDouble()*6.28f;
            for(int y=0;y<n;y++) for(int x=0;x<n;x++){
                float w=.003f*Mathf.Sin((a*x+b*y)*(2*Mathf.PI/n)+phase);
                pixels[y*n+x].r+=a*w;
                pixels[y*n+x].g+=b*w;
            }
        }
        tex.SetPixels(pixels); tex.filterMode=FilterMode.Trilinear;
        tex.Apply(true,true);
        return tex;
    }

    // Invert horizontal Gerstner displacement before sampling elevation.
    float Height(float x,float z){
        var target=new Vector2(origin.x+x,origin.z+z);
        var q=target;
        float height=0;
        for(int pass=0;pass<5;pass++){
            Vector2 drift=Vector2.zero;
            height=0;
            foreach(var w in waves){
                var d=new Vector2(w.x,w.y);
                float angle=w.z*Vector2.Dot(q,d)-Mathf.Sqrt(9.81f*w.z)*clock;
                drift+=d*(.58f*w.w*Mathf.Cos(angle));
                height+=w.w*Mathf.Sin(angle);
            }
            q=target-drift;
        }
        return height;
    }

    void Update(){
        clock=Time.time;
        heading=Mathf.MoveTowardsAngle(heading,rig.direction,Time.deltaTime*7);
        for(int j=0;j<4;j++){
            float a=(heading+offsets[j])*Mathf.Deg2Rad;
            waves[j]=new Vector4(Mathf.Sin(a),Mathf.Cos(a),2*Mathf.PI/lengths[j],heights[j]*seaState);
        }
        ocean.SetVectorArray("_Waves",waves);
        ocean.SetFloat("_Clock",clock);
        float port=0,starboard=0,fore=0,aft=0;
        for(int i=-1;i<=1;i++){
            float l=Height(-6,6+24*i), r=Height(6,6+24*i);
            port+=l; starboard+=r;
            if(i==1) fore=(l+r)*.5f;
            if(i==-1) aft=(l+r)*.5f;
        }
        float blend=1-Mathf.Exp(-3*Time.deltaTime);
        float slope=(fore-aft)/48;
        float y=(port+starboard)/6-6*slope-waterline;
        transform.position=Vector3.Lerp(transform.position,new Vector3(origin.x,y,origin.z),blend);
        var tilt=Quaternion.Euler(-Mathf.Atan(slope)*Mathf.Rad2Deg,0,Mathf.Atan((starboard-port)/36)*Mathf.Rad2Deg);
        transform.rotation=Quaternion.Slerp(transform.rotation,tilt,blend);
    }

    void LateUpdate(){
        var mouse=Mouse.current;
        if(mouse!=null && Application.isFocused){
            if(mouse.rightButton.isPressed){
                var d=mouse.delta.ReadValue();
                yaw+=d.x*.2f;
                pitch=Mathf.Clamp(pitch-d.y*.2f,-5,78);
            }
            radius=Mathf.Clamp(radius-mouse.scroll.ReadValue().y*.055f,53,230);
        }
        View();
    }

    void View(){
        var pivot=transform.position+new Vector3(0,29,7);
        var rotation=Quaternion.Euler(pitch,yaw,0);
        orbit.transform.SetPositionAndRotation(pivot-rotation*Vector3.forward*radius,rotation);
    }

    void OnDestroy(){
        if(water) Destroy(water);
        if(surface) Destroy(surface);
        if(ocean) Destroy(ocean);
        if(ripple) Destroy(ripple);
    }
}

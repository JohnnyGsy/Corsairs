using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine;
using UnityEngine.InputSystem;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

[RequireComponent(typeof(ShipRig))]
public sealed class SeaTrial : MonoBehaviour
{
    [Range(0,2)] public float seaState=1.3f;
    [Range(-3,4)] public float waterline=2;
    public Camera orbit;
    public Shader seaShader;
    public bool reflections=true;
    public Shader skyShader, timberShader;
    Camera mirror;
    RenderTexture image;
    Texture2D beam;
    Material sky,oldSky,timber;
    VolumeProfile profile;
    [Range(0,1)] public float foamAmount=.58f;
    [Range(0,1)] public float mirrorStrength=.72f;
    [Range(0,3)] public float lowSpeedAssist=1.6f;
    [Range(0,1)] public float turnDrag=.18f;
    [Range(1,18)] public float maxKnots=11;
    public bool showInstruments=true;
    float course, speed, helm, turn, heel, travel, lookX, lookY;
    bool deck;
    Quaternion lean=Quaternion.identity;
    Quaternion level=Quaternion.identity;
    float targetYaw=-62,targetPitch=12,targetRadius=122;
    ShipRig rig;
    Mesh surface;
    Material ocean;
    Texture2D ripple;
    GameObject water;
    Vector3 origin;
    float yaw=-62, pitch=12, radius=122, heading, clock;
    readonly Vector4[] waves=new Vector4[12];
    readonly float[] lengths={89,53,37,28,20,15,12,9,7.3f,6.2f,5.4f,4.6f};
    readonly float[] heights={.86f,.49f,.33f,.23f,.17f,.12f,.088f,.065f,.046f,.034f,.025f,.018f};
    readonly float[] offsets={0,24,-38,55,-16,8,-68,32,82,-42,19,-27};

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
        trial.skyShader=Shader.Find("Corsairs/TradeSky");
        trial.timberShader=Shader.Find("Corsairs/Timber");
        root.GetComponent<ShipRig>().direction=35;
        root.GetComponent<ShipRig>().wind=1.3f;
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
            sun.intensity=1.55f;
            sun.shadowBias=.045f;
            sun.shadowNormalBias=.25f;
            sun.shadowStrength=.84f;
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
        water.layer=4;
        surface=Grid();
        water.AddComponent<MeshFilter>().sharedMesh=surface;
        ocean=new Material(seaShader);
        ripple=Ripples();
        ocean.SetTexture("_Ripple",ripple);
        var renderer=water.AddComponent<MeshRenderer>();
        renderer.sharedMaterial=ocean;
        ConfigureGraphics();
        renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    void ConfigureGraphics(){
        oldSky=RenderSettings.skybox;
        if(!skyShader) skyShader=Shader.Find("Corsairs/TradeSky");
        if(!timberShader) timberShader=Shader.Find("Corsairs/Timber");
        if(skyShader){
            sky=new Material(skyShader);
            RenderSettings.skybox=sky;
        }
        var data=orbit.GetUniversalAdditionalCameraData();
        data.renderPostProcessing=true;
        data.antialiasing=AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        data.antialiasingQuality=AntialiasingQuality.High;
        var volume=gameObject.AddComponent<Volume>();
        volume.isGlobal=true;
        volume.priority=10;
        profile=ScriptableObject.CreateInstance<VolumeProfile>();
        volume.sharedProfile=profile;
        profile.Add<Tonemapping>().mode.Override(TonemappingMode.ACES);
        var glow=profile.Add<Bloom>();
        glow.threshold.Override(1.1f);
        glow.intensity.Override(.16f);
        profile.Add<ColorAdjustments>().postExposure.Override(.18f);
        var hull=transform.Find("manowar1/manowar1_0");
        if(!hull) throw new System.InvalidOperationException("Missing Manowar hull mesh");
        var skin=hull.GetComponent<MeshRenderer>();
        if(timberShader){
            timber=new Material(timberShader);
            timber.SetTexture("_BaseMap",skin.sharedMaterial.mainTexture);
            skin.sharedMaterial=timber;
        }
        beam=HullProfile(hull.GetComponent<MeshFilter>().sharedMesh);
        ocean.SetTexture("_Beam",beam);
        mirror=new GameObject("Sea reflection").AddComponent<Camera>();
        mirror.CopyFrom(orbit);
        mirror.depth=orbit.depth-2;
        mirror.cullingMask=orbit.cullingMask & ~(1<<water.layer);
        mirror.useOcclusionCulling=false;
        mirror.allowMSAA=false;
        mirror.GetUniversalAdditionalCameraData().renderPostProcessing=false;
        image=new RenderTexture(960,540,24,RenderTextureFormat.DefaultHDR);
        image.wrapMode=TextureWrapMode.Clamp;
        mirror.targetTexture=image;
        ocean.SetTexture("_Mirror",image);
    }

    // Rasterise the outer half-beam at each height and longitudinal station.
    static Texture2D HullProfile(Mesh hull){
        const int W=360,H=80;
        var pixels=new Color[W*H];
        var mesh=hull.vertices;
        var idx=hull.triangles;
        for(int i=0;i<idx.Length;i+=3){
            var a=mesh[idx[i]];var b=mesh[idx[i+1]];var c=mesh[idx[i+2]];
            float lo=Mathf.Min(a.y,b.y,c.y),hi=Mathf.Max(a.y,b.y,c.y);
            for(int row=Mathf.Max(0,Mathf.CeilToInt((lo+10)*4-.5f));row<H && row+.5f<=(hi+10)*4;row++){
                float y=(row+.5f)*.25f-10;
                Vector3 left=default,right=default;
                int hits=0;
                void Cut(Vector3 p,Vector3 q){
                    if((p.y>y)==(q.y>y)) return;
                    var h=Vector3.Lerp(p,q,(y-p.y)/(q.y-p.y));
                    if(hits++==0) left=h; else right=h;
                }
                Cut(a,b);Cut(b,c);Cut(c,a);
                if(hits!=2) continue;
                if(left.z>right.z) (left,right)=(right,left);
                for(int col=Mathf.Max(0,Mathf.CeilToInt((left.z+36)*4-.5f));col<W && col+.5f<=(right.z+36)*4;col++){
                    float t=Mathf.InverseLerp(left.z,right.z,(col+.5f)*.25f-36);
                    int j=row*W+col;
                    pixels[j].r=Mathf.Max(pixels[j].r,Mathf.Abs(Mathf.Lerp(left.x,right.x,t))/16);
                }
            }
        }
        var map=new Texture2D(W,H,TextureFormat.RGBA32,false,true);
        map.wrapMode=TextureWrapMode.Clamp;
        map.SetPixels(pixels);map.Apply(false,true);return map;
    }

    void Reflect(){
        mirror.enabled=reflections;
        ocean.SetFloat("_Reflect",reflections?1:0);
        if(!reflections) return;
        var cam=orbit.transform;
        mirror.transform.SetPositionAndRotation(Vector3.Reflect(cam.position,Vector3.up),
            Quaternion.LookRotation(Vector3.Reflect(cam.forward,Vector3.up),Vector3.Reflect(cam.up,Vector3.up)));
        mirror.aspect=orbit.aspect;
        mirror.fieldOfView=orbit.fieldOfView;
        mirror.ResetProjectionMatrix();
        var view=mirror.worldToCameraMatrix;
        var normal=view.MultiplyVector(Vector3.up);
        var point=view.MultiplyPoint(new Vector3(0,-.15f,0));
        mirror.projectionMatrix=mirror.CalculateObliqueMatrix(new Vector4(normal.x,normal.y,normal.z,-Vector3.Dot(point,normal)));
        ocean.SetMatrix("_MirrorVP",mirror.projectionMatrix*view);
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
        var samplePosition=origin+level*new Vector3(x,0,z);
        var target=new Vector2(samplePosition.x,samplePosition.z);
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

    // Direction measures the world bearing towards which the wind blows.
    void Sail(float dt){
        var keys=Keyboard.current;
        float rudder=0;
        if(keys!=null && Application.isFocused){
            float sheet=(keys.wKey.isPressed?1:0)-(keys.sKey.isPressed?1:0);
            rig.sailArea=Mathf.Clamp01(rig.sailArea+sheet*.35f*dt);
            rudder=(keys.dKey.isPressed?1:0)-(keys.aKey.isPressed?1:0);
            if(keys.tabKey.wasPressedThisFrame){ deck=!deck; lookX=lookY=0; }
            if(keys.hKey.wasPressedThisFrame) showInstruments=!showInstruments;
        }
        helm=Mathf.MoveTowards(helm,rudder,dt*.83f);
        float angle=(rig.direction-course)*Mathf.Deg2Rad;
        float drive=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.72f,.62f,Mathf.Cos(angle)));
        float gust=1+rig.gusts*Mathf.Sin(.85f*clock)*Mathf.Cos(.31f*clock);
        float windPower=Mathf.Clamp01(rig.wind*gust*.77f)*rig.sailArea;
        float desired=maxKnots*.514444f*windPower*drive*(1-turnDrag*helm*helm);
        // Ease towards the equilibrium speed; coasting is slower than braking into wind.
        float response=desired>speed ? .14f : .085f+.13f*(1-drive)*windPower;
        speed=Mathf.Lerp(speed,desired,1-Mathf.Exp(-response*dt));
        if(desired==0 && speed<.01f) speed=0;
        float authority=Mathf.Clamp01(speed/3);
        float rate=Mathf.Lerp(lowSpeedAssist*windPower,5.8f,authority);
        turn=Mathf.Lerp(turn,helm*rate,1-Mathf.Exp(-dt*.8f));
        course=Mathf.Repeat(course+turn*dt,360);
        level=Quaternion.Euler(0,course,0);
        heel=Mathf.Clamp(-Mathf.Sin(angle)*rig.wind*rig.sailArea*4+turn*.5f,-10,10);
        travel+=speed*dt;
        origin+=level*Vector3.forward*(speed*dt);
        water.transform.position=new Vector3(origin.x,0,origin.z);
        ocean.SetFloat("_FoamAmount",foamAmount);
        ocean.SetFloat("_MirrorStrength",mirrorStrength);
        ocean.SetFloat("_Speed",speed);
        ocean.SetFloat("_Run",travel);
    }

    void OnGUI(){
        if(!showInstruments || !rig) return;
        const string rose="N NE E SE S SW W NW";
        string compass=rose.Split(' ')[Mathf.RoundToInt(course/45)%8];
        GUI.Box(new Rect(14,14,260,92),
            $"HEADING   {Mathf.Repeat(Mathf.Round(course),360):000}°  {compass}     {speed/.514444f:F1} kn\n"+
            $"WIND TO   {Mathf.Repeat(rig.direction,360):000}°    SAIL   {rig.sailArea:P0}\n"+
            $"RUDDER   {helm*100:+0;-0;0}%     {(deck?"DECK":"ORBIT")}\n"+
            "W/S sails    A/D helm    Tab view    H HUD");
    }

    void Update(){
        clock=Time.time;
        Sail(Time.deltaTime);
        heading=Mathf.MoveTowardsAngle(heading,rig.direction,Time.deltaTime*7);
        for(int j=0;j<waves.Length;j++){
            float a=(heading+offsets[j])*Mathf.Deg2Rad;
            waves[j]=new Vector4(Mathf.Sin(a),Mathf.Cos(a),2*Mathf.PI/lengths[j],heights[j]*seaState);
        }
        ocean.SetVectorArray("_Waves",waves);
        ocean.SetFloat("_Clock",clock);
        if(timber){
            timber.SetVectorArray("_Waves",waves);
            timber.SetFloat("_Clock",clock);
        }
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
        transform.position=new Vector3(origin.x,Mathf.Lerp(transform.position.y,y,blend),origin.z);
        var tilt=Quaternion.Euler(-Mathf.Atan(slope)*Mathf.Rad2Deg,0,Mathf.Atan((starboard-port)/36)*Mathf.Rad2Deg+heel);
        lean=Quaternion.Slerp(lean,tilt,blend);
        transform.rotation=level*lean;
    }

    void LateUpdate(){
        var mouse=Mouse.current;
        if(mouse!=null && Application.isFocused){
            if(mouse.rightButton.isPressed){
                var d=mouse.delta.ReadValue();
                if(deck){ lookX+=d.x*.18f; lookY=Mathf.Clamp(lookY-d.y*.18f,-80,80); }
                else {
                targetYaw+=d.x*.2f;
                targetPitch=Mathf.Clamp(targetPitch-d.y*.2f,-5,78);
                }
            }
            targetRadius=Mathf.Clamp(targetRadius-mouse.scroll.ReadValue().y*.055f,53,230);
        }
        float smooth=1-Mathf.Exp(-11*Time.deltaTime);
        yaw=Mathf.LerpAngle(yaw,targetYaw,smooth);
        pitch=Mathf.Lerp(pitch,targetPitch,smooth);
        radius=Mathf.Lerp(radius,targetRadius,smooth);
        View();
        ocean.SetMatrix("_ShipLocal",transform.worldToLocalMatrix);
        Reflect();
    }

    void View(){
        if(deck){
            orbit.transform.SetPositionAndRotation(transform.TransformPoint(new Vector3(2.8f,16.5f,-24)),
                transform.rotation*Quaternion.Euler(lookY,lookX,0));
            return;
        }
        var pivot=transform.position+level*new Vector3(0,29,7);
        var rotation=Quaternion.Euler(pitch,yaw,0);
        orbit.transform.SetPositionAndRotation(pivot-rotation*Vector3.forward*radius,rotation);
    }

    void OnDestroy(){
        if(mirror) Destroy(mirror.gameObject);
        if(image) Destroy(image);
        if(timber) Destroy(timber);
        if(beam) Destroy(beam);
        if(sky){ if(RenderSettings.skybox==sky) RenderSettings.skybox=oldSky; Destroy(sky); }
        if(profile){ foreach(var component in profile.components) Destroy(component); Destroy(profile); }
        if(water) Destroy(water);
        if(surface) Destroy(surface);
        if(ocean) Destroy(ocean);
        if(ripple) Destroy(ripple);
    }
}

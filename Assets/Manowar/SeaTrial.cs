using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine;
using UnityEngine.InputSystem;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

[RequireComponent(typeof(ShipRig))]
public sealed partial class SeaTrial : MonoBehaviour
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
    [Header("Visible crew")]
    [Range(0,32)] public int visibleSailors=16;
    public enum CrewMode { Automatic, Sailing, Storm, Alarm }
    public CrewMode crewMode=CrewMode.Automatic;
    internal bool PlayerOnDeck=>deck;
    internal Vector3 PlayerFoot=>foot;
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
        deckCrew=GetComponent<DeckCrew>();
        if(!deckCrew) deckCrew=gameObject.AddComponent<DeckCrew>();
        outerFov=orbit.fieldOfView; outerNear=orbit.nearClipPlane;
        rig=GetComponent<ShipRig>();
        originalRig=rig;
        origin=transform.position;
        LoadHud();
        lastMark=origin;
        hudScale=Mathf.Clamp(PlayerPrefs.GetFloat(ScaleKey,hudScale),.6f,1.4f);
        english=PlayerPrefs.GetInt(LangKey,english?1:0)!=0;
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
        mirror.enabled=false;
        mirror.eventMask=0;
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
        var cam=orbit.transform;
        // Skip the pass when the full view points above the sea, including telescope zoom.
        float halfY=Mathf.Tan(.5f*orbit.fieldOfView*Mathf.Deg2Rad);
        float lowest=cam.forward.y-halfY*(Mathf.Abs(cam.up.y)+orbit.aspect*Mathf.Abs(cam.right.y));
        bool render=reflections && mirrorStrength>0 && cam.position.y>.2f && lowest<.05f;
        mirror.enabled=render;
        ocean.SetFloat("_Reflect",render?1:0);
        if(!render){
            ocean.SetMatrix("_MirrorVP",Matrix4x4.identity);
            return;
        }
        mirror.transform.SetPositionAndRotation(Vector3.Reflect(cam.position,Vector3.up),
            Quaternion.LookRotation(Vector3.Reflect(cam.forward,Vector3.up),Vector3.Reflect(cam.up,Vector3.up)));
        mirror.aspect=orbit.aspect;
        mirror.fieldOfView=orbit.fieldOfView;
        mirror.ResetProjectionMatrix();
        var view=mirror.worldToCameraMatrix;
        // Keep a regular frustum at steep deck angles. Timber clips the submerged hull.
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
        return SeaAt(origin+level*new Vector3(x,0,z));
    }
    float SeaAt(Vector3 samplePosition){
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
    [Header("Deck walking")]
    [Range(55,100)] public float deckFov=78;
    [Range(.02f,.5f)] public float deckSensitivity=.13f;
    [Range(0,1)] public float horizonStability=.55f;
    DeckCrew deckCrew;
    DeckSurface surfacePath;

    bool TryWalk(Vector3 delta){
        Vector3 next=foot;
        surfacePath.Move(ref next,delta);
        if(next==foot || (deckCrew && !deckCrew.AllowsPlayer(foot,next))) return false;
        foot=next;
        return true;
    }

    void WalkDeck(Vector3 delta){
        int steps=Mathf.Max(1,Mathf.CeilToInt(delta.magnitude/.05f));
        delta/=steps;
        for(int i=0;i<steps;i++){
            if(TryWalk(delta)) continue;
            if(delta.x!=0 && TryWalk(new Vector3(delta.x,0,0))) continue;
            if(delta.z!=0) TryWalk(new Vector3(0,0,delta.z));
        }
    }
    Vector3 foot=new Vector3(3.55f,12.8f,-24.5f);
    static readonly Vector3 Wheel=new Vector3(0,12.8f,-24.5f);
    float jump, verticalSpeed, eye=1.73f, outerFov, outerNear;
    bool steering, released, zooming;
    bool NearWheel=>Vector3.Distance(foot,Wheel)<1.65f && jump<=0;

    bool PrepareWalk(){
        if(surfacePath!=null) return true;
        var bytes=Resources.Load<TextAsset>("manowar1_path");
        if(!bytes){ Debug.LogError("Missing manowar1_path.bytes in Resources"); return false; }
        try {
            var path=new DeckSurface(bytes.bytes);
            if(!path.Floor(foot.x,foot.z,foot.y,out float y))
                throw new System.IO.InvalidDataException("Invalid deck spawn");
            foot.y=y;
            surfacePath=path;
            return true;
        } catch(System.Exception error){ Debug.LogException(error,this); return false; }
    }

    void DeckCursor(bool capture){
        Cursor.lockState=capture ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible=!capture;
    }

    void OnDisable(){
        if(deck){
            DeckCursor(false);
            if(orbit){orbit.fieldOfView=outerFov; orbit.nearClipPlane=outerNear;}
            deck=false;
        }
    }

    void OnApplicationFocus(bool focus){
        if(!focus && deck){released=true; DeckCursor(false);}
    }

    void DeckInput(Keyboard keys,float dt){
        if(!options && keys.tabKey.wasPressedThisFrame && (deck || PrepareWalk())){
            deck=!deck;
            if(!deck) DeckCursor(false);
            released=steering=zooming=false;
            lookX=lookY=jump=verticalSpeed=0;
            eye=1.73f;
            orbit.nearClipPlane=deck ? .055f : outerNear;
            orbit.fieldOfView=deck ? deckFov : outerFov;
        }
        if(!deck) return;
        if(keys.escapeKey.wasPressedThisFrame) released=true;
        if(!options && Mouse.current!=null && Mouse.current.leftButton.wasPressedThisFrame) released=false;
        DeckCursor(!options && !released);
        bool active=!options && !released;
        if(active && keys.eKey.wasPressedThisFrame && (steering || NearWheel)){
            steering=!steering;
            if(steering){foot=Wheel; lookX=lookY=0;}
        }
        bool crouch=active && !steering && (keys.leftCtrlKey.isPressed || keys.rightCtrlKey.isPressed);
        eye=Mathf.MoveTowards(eye,crouch ? 1.06f : 1.73f,dt*4);
        if(active && !steering){
            float x=(keys.dKey.isPressed?1:0)-(keys.aKey.isPressed?1:0);
            float z=(keys.wKey.isPressed?1:0)-(keys.sKey.isPressed?1:0);
            float pace=crouch ? 1.45f : (keys.leftShiftKey.isPressed || keys.rightShiftKey.isPressed ? 5.4f : 2.8f);
            var step=Quaternion.Euler(0,lookX,0)*Vector3.ClampMagnitude(new Vector3(x,0,z),1);
            WalkDeck(step*(pace*Mathf.Min(dt,.1f)));
            if(keys.spaceKey.wasPressedThisFrame && !crouch && jump<=0) verticalSpeed=3.4f;
        }
        verticalSpeed-=9.81f*dt;
        jump=Mathf.Max(0,jump+verticalSpeed*dt);
        if(jump<=0) verticalSpeed=0;
        if(foot.y<9 && foot.z>-.5f && foot.z<20) jump=Mathf.Min(jump,.34f);
    }

    void DeckPrompt(float w,float h){
        string hint;
        if(released) hint=english?"Click to resume":"ЛКМ — вернуться";
        else if(steering) hint=english?"E · Leave helm":"E · Отойти от штурвала";
        else if(NearWheel) hint=english?"E · Take helm":"E · Взять штурвал";
        else hint=english?"WASD · Walk    RMB · Spyglass    Tab · Ship":"WASD · Ходьба    ПКМ · Труба    Tab · Корабль";
        Rim(w/2-206,h-50,412,36,12);
        Caption(w/2-206,h-50,412,36,hint,16,Ivory);
        if(!steering && !NearWheel && !released){
            var d=Wheel-foot;
            float angle=Mathf.DeltaAngle(lookX,Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg);
            string side=angle>20?">":angle< -20?"<":"^";
            string label=(english?"Helm ":"Штурвал ")+Mathf.RoundToInt(d.magnitude)+(english?" m ":" м ")+side;
            Rim(w/2-79,h-84,158,30,10);
            Caption(w/2-79,h-84,158,30,label,16,Brass);
        }
    }

    void Sail(float dt){
        var keys=Keyboard.current;
        float rudder=0;
        if(keys!=null && Application.isFocused){
            if(keys[Controls[5]].wasPressedThisFrame){
                options=!options;
                if(!options) PlayerPrefs.Save();
            }
            if(OriginalDeck) DeckInput(keys,dt);
            if(!options && (!deck || (steering && !released))){
                float sheet=(keys.wKey.isPressed?1:0)-(keys.sKey.isPressed?1:0);
                rig.sailArea=Mathf.Clamp01(rig.sailArea+sheet*.35f*dt);
                rudder=(keys.dKey.isPressed?1:0)-(keys.aKey.isPressed?1:0);
            }
            if(keys.hKey.wasPressedThisFrame) showInstruments=!showInstruments;
        }
        helm=Mathf.MoveTowards(helm,rudder,dt*.83f);
        float angle=(rig.direction-course)*Mathf.Deg2Rad;
        float drive=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.72f,.62f,Mathf.Cos(angle)));
        float gust=1+rig.gusts*Mathf.Sin(.85f*clock)*Mathf.Cos(.31f*clock);
        float windPower=Mathf.Clamp01(rig.wind*gust*.77f)*rig.sailArea;
        float desired=sailCondition*hullCondition*maxKnots*.514444f*windPower*drive*(1-turnDrag*helm*helm);
        // Ease towards the equilibrium speed; coasting is slower than braking into wind.
        float response=desired>speed ? .14f : .085f+.13f*(1-drive)*windPower;
        speed=Mathf.Lerp(speed,desired,1-Mathf.Exp(-response*dt));
        if(desired==0 && speed<.01f) speed=0;
        float authority=Mathf.Clamp01(speed/3);
        float rate=Mathf.Lerp(lowSpeedAssist*windPower,5.8f,authority)*Mathf.Sqrt(Turning[chosen]/25f);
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

    [Header("Naval HUD")]
    [Range(.6f,1.4f)] public float hudScale=.85f;
    public bool english;
    [Range(0,1)] public float hullCondition=1;
    [Range(0,1)] public float sailCondition=1;
    [Min(0)] public int crew=320;
    [Min(1)] public int crewCapacity=320;
    bool options;
    const string ScaleKey="Corsairs.Hud.Scale", LangKey="Corsairs.Hud.English";
    static readonly Color Brass=new Color(1,.77f,.39f);
    static readonly Color Ink=new Color(.018f,.075f,.12f,.88f);
    static readonly Color Ivory=new Color(1,.94f,.77f);
    static readonly string[] Ru={"С","СВ","В","ЮВ","Ю","ЮЗ","З","СЗ"};
    static readonly string[] En={"N","NE","E","SE","S","SW","W","NW"};
    readonly System.Collections.Generic.Queue<Vector3> trail=new();
    Vector3 lastMark;
    GUIStyle lettering;
    static void Fill(float x,float y,float w,float h,Color tint,float radius=0){
        GUI.DrawTexture(new Rect(x,y,w,h),Texture2D.whiteTexture,ScaleMode.StretchToFill,true,0,tint,0,radius);
    }
    static void Stroke(Vector2 a,Vector2 b,float width,Color tint){
        var before=GUI.matrix;
        var d=b-a;
        // Transform the local segment into HUD space before applying screen scale.
        if(d.sqrMagnitude<.000001f) return;
        var rotation=Quaternion.Euler(0,0,Mathf.Atan2(d.y,d.x)*Mathf.Rad2Deg);
        GUI.matrix=before*Matrix4x4.TRS(new Vector3(a.x,a.y,0),rotation,Vector3.one);
        try {
            Fill(0,-width*.5f,d.magnitude,width,tint);
        } finally {
            GUI.matrix=before;
        }
    }
    void Caption(float x,float y,float w,float h,string value,int size,Color color){
        lettering.fontSize=size;
        lettering.normal.textColor=color;
        GUI.Label(new Rect(x,y,w,h),value,lettering);
    }
    static Vector2 Bearing(float degrees){
        float a=degrees*Mathf.Deg2Rad;
        return new Vector2(Mathf.Sin(a),-Mathf.Cos(a));
    }
    static int Degrees(float angle)=>Mathf.RoundToInt(Mathf.Repeat(angle,360))%360;

    Texture2D medallion;
    readonly float[] blocks=new float[5];
    static readonly string[] BlockNames={"Ship","Compass","Map","Commands","Speed"};
    static readonly string[] BlockRu={"Корабль","Компас","Карта","Команды","Скорость и руль"};
    static readonly string[] TipsRu={"Руль влево","Раскрыть паруса","Убрать паруса","Руль вправо","Сменить камеру","Настройки интерфейса"};
    static readonly string[] TipsEn={"Turn to port","Set sails","Furl sails","Turn to starboard","Switch camera","HUD settings"};
    static string Pref(int index)=>ScaleKey+"."+BlockNames[index];

    void LoadHud(){
        medallion=Resources.Load<Texture2D>("ShipMedallion");
        for(int i=0;i<blocks.Length;i++) blocks[i]=Mathf.Clamp(PlayerPrefs.GetFloat(Pref(i),1),.8f,1.3f);
    }

    static void Rim(float x,float y,float w,float h,float radius){
        Fill(x,y+2,w,h,new Color(0,0,0,.33f),radius);
        Fill(x,y,w,h,new Color(.81f,.59f,.27f,.96f),radius);
        Fill(x+1.45f,y+1.45f,w-2.9f,h-2.9f,new Color(.018f,.077f,.132f,.99f),radius-1);
    }

    void Gauge(float y,string title,float amount,string number,Color tint){
        Rim(65,y,250,25,10);
        Caption(95,y,70,24,title,16,Ivory);
        Fill(167,y+8,85,8,new Color(.04f,.18f,.23f),4);
        Fill(167,y+8,85*Mathf.Clamp01(amount),8,tint,4);
        Caption(253,y,56,24,number,16,Ivory);
    }

    void ShipBadge(){
        if(medallion){
            GUI.DrawTexture(new Rect(10,10,88,88),medallion,ScaleMode.ScaleToFit,true);
            return;
        }
        Fill(12,12,84,84,Brass,42);
        Fill(14,14,80,80,Ink,40);
        for(int i=0;i<3;i++){
            float x=36+17*i,top=i==1?26:34;
            Fill(x,top,2,65-top,Brass);
            for(int tier=0;tier<2;tier++){
                float y=top+4+tier*12;
                Fill(x-7,y,16,1.5f,Brass);
                Fill(x-6,y+2,14,8,Ivory,2);
            }
        }
        Stroke(new Vector2(29,62),new Vector2(79,62),3,Brass);
        Stroke(new Vector2(32,64),new Vector2(75,64),4,Brass);
        Fill(37,66,34,5,Brass,2);
        Fill(32,75,44,1,Ivory);
    }

    void Compass(float mid,float width){
        Rim(mid-width/2,12,width,47,13);
        Fill(mid-width/2+12,42,width-24,1,Brass);
        int span=width<240?15:(width<420?30:60);
        int start=Mathf.FloorToInt(course/5)*5;
        for(int deg=start-span;deg<=start+span+5;deg+=5){
            float offset=deg-course;
            if(Mathf.Abs(offset)>span) continue;
            float x=mid+offset*(width-54)/(2*span);
            int mark=(deg+360)%360;
            bool major=mark%15==0;
            Fill(x,39,major?2:1,major?13:7,Brass);
            if(major) Caption(x-21,14,42,23,mark%45==0?(english?En:Ru)[mark/45]:mark.ToString("000"),15,Ivory);
        }
        Fill(mid-1.5f,35,3,22,Color.white);
        Rim(mid-32,53,64,26,10);
        Caption(mid-32,52,64,25,Degrees(course).ToString("000")+"°",17,Brass);
    }

    void Chart(float right){
        Vector2 center=new Vector2(right-77,77);
        Rim(center.x-66,11,132,132,66);
        Fill(center.x-63,14,126,126,new Color(.015f,.17f,.21f,.95f),63);
        var grid=new Color(.84f,.82f,.58f,.26f);
        for(int i=-2;i<=2;i++){
            float u=i*16, reach=Mathf.Sqrt(44*44-u*u);
            Fill(center.x+u,center.y-reach,1,2*reach,grid);
            Fill(center.x-reach,center.y+u,2*reach,1,grid);
        }
        for(int j=0;j<36;j++){
            Vector2 spoke=Bearing(j*10);
            Stroke(center+spoke*(j%3==0?55:59),center+spoke*62,1.3f,Brass);
        }
        for(int j=0;j<8;j++){
            var axis=Bearing(j*45);
            var edge=center+axis*(j%2==0?39:28);
            Stroke(center+Bearing(j*45-90)*5,edge,1.5f,grid);
            Stroke(center+Bearing(j*45+90)*5,edge,1.5f,grid);
        }
        for(int j=0;j<4;j++){
            Vector2 p=center+Bearing(j*90)*51;
            Caption(p.x-10,p.y-10,20,20,(english?En:Ru)[j*2],14,Ivory);
        }
        foreach(var mark in trail){
            Vector3 d=mark-transform.position;
            Vector2 p=new Vector2(d.x,-d.z)*.32f;
            if(p.sqrMagnitude<44*44) Fill(center.x+p.x,center.y+p.y,3,3,Ivory,1.5f);
        }
        var headingDir=Bearing(course);
        for(int side=-1;side<=1;side+=2)
            Stroke(center+headingDir*10,center+Bearing(course+side*145)*9,3,Ivory);
        Vector2 windDir=Bearing(rig.direction);
        Vector2 tip=center+windDir*41;
        Stroke(center+windDir*18,tip,2,Brass);
        for(int side=-1;side<=1;side+=2)
            Stroke(tip,tip+Bearing(rig.direction+side*145)*8,2,Brass);
        Contact(center);
        Rim(center.x-56,143,112,24,10);
        Caption(center.x-56,143,112,23,(english?"Wind ":"Ветер ")+Degrees(rig.direction).ToString("000")+"°",14,Ivory);
    }

    // The same physical keys drive input and the labels below each icon.
    static readonly Key[] Controls={Key.A,Key.W,Key.S,Key.D,Key.Tab,Key.F2};
    static readonly string[] Caps={"A","W","S","D","Tab","F2"};
    void Commands(float center,float bottom,Vector2 pointer){
        var keyboard=Keyboard.current;
        float y=bottom-51;
        Rim(center-149,y-18,298,63,15);
        for(int i=0;i<Controls.Length;i++){
            float x=center+(i-2.5f)*48;
            bool down=keyboard!=null && keyboard[Controls[i]].isPressed;
            bool hover=!options && new Rect(x-23,y-17,46,60).Contains(pointer);
            if(hover){
                Fill(x-21,y-15,42,56,new Color(1,.75f,.3f,.19f),6);
                Rim(center-123,y-54,246,30,9);
                Caption(center-123,y-54,246,30,Caps[i]+"  ·  "+(english?TipsEn:TipsRu)[i],16,Ivory);
            }
            Color gold=down?Color.white:Brass;
            var p=new Vector2(x,y);
            if(i==0 || i==3){
                // Helm and turn pointer.
                Fill(x-9,y-9,18,18,gold,9);
                Fill(x-7,y-7,14,14,Ink,7);
                for(int j=0;j<6;j++) Stroke(p,p+Bearing(60*j)*12,1.5f,gold);
                float side=i==0?-1:1;
                var tip=p+Vector2.right*side*20;
                Stroke(tip,p+new Vector2(side*15,-5),2,gold);
                Stroke(tip,p+new Vector2(side*15,5),2,gold);
            }else if(i<3){
                // Sail with a hoist or lower arrow.
                Fill(x-6,y-11,2,22,gold);
                for(int row=0;row<9;row++) Fill(x-4,y-9+2*row,2+row*1.35f,2,gold);
                Fill(x-13,y+10,21,2,gold);
                float side=i==1?-1:1;
                Fill(x+13,y-8,2,16,gold);
                var tip=p+new Vector2(14,side*9);
                Stroke(tip,p+new Vector2(9,side*4),2,gold);
                Stroke(tip,p+new Vector2(19,side*4),2,gold);
            }else if(i==4){
                Fill(x-14,y-8,28,16,gold,8);
                Fill(x-6,y-6,12,12,Ink,6);
                Fill(x-2,y-2,4,4,gold,2);
            }else{
                for(int row=-1;row<=1;row++){
                    Fill(x-11,y+row*8,22,2,gold);
                    Fill(x+(row==0?3:-8),y+row*8-2,6,6,gold,3);
                }
            }
            Fill(x-17,y+17,34,23,down?Brass:new Color(.15f,.24f,.3f),5);
            Caption(x-17,y+17,34,23,Caps[i],15,down?Ink:Ivory);
        }
    }

    void OnGUI(){
        if(choosing){ FleetWindow(); return; }
        if(!rig || (!showInstruments && !options)) return;
        var saved=GUI.matrix;
        float zoom=Mathf.Min(Screen.width/1500f,Screen.height/850f)*hudScale;
        float w=Screen.width/zoom, h=Screen.height/zoom;
        Vector2 pointer=Event.current.mousePosition;
        void Scale(int i){
            float value=zoom*blocks[i];
            GUI.matrix=saved*Matrix4x4.Scale(new Vector3(value,value,1));
        }
        if(showInstruments && Event.current.type==EventType.Repaint){
            lettering??=new GUIStyle(GUI.skin.label){alignment=TextAnchor.MiddleCenter,wordWrap=false,padding=new RectOffset(),margin=new RectOffset()};
            if(!deck || steering){
            Scale(0);
            Gauge(15,english?"Hull":"Корпус",hullCondition,Mathf.RoundToInt(100*hullCondition)+"%",new Color(.32f,.81f,.5f));
            Gauge(42,english?"Sails":"Паруса",sailCondition,Mathf.RoundToInt(100*sailCondition)+"%",new Color(.31f,.72f,.96f));
            Gauge(69,english?"Crew":"Команда",crew/(float)Mathf.Max(1,crewCapacity),crew.ToString(),Brass);
            ShipBadge();
            Scale(1);
            float freeWidth=w-2*(315*blocks[0]+12);
            Compass(w*.5f/blocks[1],Mathf.Min(630,freeWidth/blocks[1]));
            Scale(2);
            Chart(w/blocks[2]);
            BattleHud(w/blocks[2],h/blocks[2]);
            Scale(3);
            if(!deck) Commands(w*.5f/blocks[3],h/blocks[3],pointer/(zoom*blocks[3]));
            Scale(4);

            w/=blocks[4]; h/=blocks[4];
            Rim(w-175,h-97,160,81,15);
            string knots=(speed/.514444f).ToString("F1",System.Globalization.CultureInfo.InvariantCulture);
            Caption(w-175,h-95,160,31,english?knots+" kn":knots.Replace('.',',')+" уз.",23,Ivory);
            Caption(w-175,h-64,160,20,(english?"Rudder ":"Руль ")+helm.ToString("+0%;-0%;0%"),15,Brass);
            Caption(w-175,h-43,160,20,(english?"Canvas ":"Раскрыто ")+Mathf.RoundToInt(100*rig.sailArea)+"%",15,Ivory);
            }
            if(deck && !options){
                GUI.matrix=saved*Matrix4x4.Scale(new Vector3(zoom,zoom,1));
                DeckPrompt(Screen.width/zoom,Screen.height/zoom);
            }
        }
        GUI.matrix=saved;
        if(!options) return;
        float panelScale=Mathf.Min(1.5f,Mathf.Min(Screen.width/416f,Screen.height/436f));
        float x=(Screen.width/panelScale-390)*.5f,y=(Screen.height/panelScale-410)*.5f;
        GUI.matrix=saved*Matrix4x4.Scale(new Vector3(panelScale,panelScale,1));
        Rim(x,y,390,410,15);
        GUI.Label(new Rect(x+20,y+12,350,24),english?"NAVAL HUD":"МОРСКОЙ ИНТЕРФЕЙС");
        for(int i=-1;i<blocks.Length;i++){
            float row=y+43+(i+1)*48;
            string title=i<0?(english?"Overall scale":"Общий масштаб"):(english?BlockNames:BlockRu)[i];
            float value=i<0?hudScale:blocks[i];
            GUI.Label(new Rect(x+20,row,260,22),title);
            GUI.Label(new Rect(x+318,row,60,22),Mathf.RoundToInt(value*100)+"%");
            float next=GUI.HorizontalSlider(new Rect(x+21,row+23,348,18),value,i<0 ? .6f : .8f,i<0?1.4f:1.3f);
            if(next==value) continue;
            if(i<0) hudScale=next; else blocks[i]=next;
            PlayerPrefs.SetFloat(i<0?ScaleKey:Pref(i),next);
        }
        if(GUI.Button(new Rect(x+20,y+330,198,29),english?"Язык — Русский":"Language — English")){
            english=!english;
            PlayerPrefs.SetInt(LangKey,english?1:0);
        }
        if(GUI.Button(new Rect(x+228,y+330,142,29),english?"Reset scale":"Сброс масштаба")){
            hudScale=.85f; PlayerPrefs.SetFloat(ScaleKey,hudScale);
            for(int i=0;i<blocks.Length;i++){ blocks[i]=1; PlayerPrefs.SetFloat(Pref(i),1); }
        }
        if(GUI.Button(new Rect(x+20,y+367,350,30),english?"Close · F2":"Закрыть · F2")){
            options=false; PlayerPrefs.Save();
        }
        GUI.matrix=saved;
    }

    void Update(){
        FleetKey();
        if(choosing) return;
        suppressShot=options || (deck && released);
        clock=Time.time;
        Sail(Time.deltaTime);
        if((origin-lastMark).sqrMagnitude>=25){
            trail.Enqueue(lastMark);
            if(trail.Count>48) trail.Dequeue();
            lastMark=origin;
        }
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
        float scaleHull=SizeFactor[chosen];
        float port=0,starboard=0,fore=0,aft=0;
        for(int i=-1;i<=1;i++){
            float l=Height(-6*scaleHull,(6+24*i)*scaleHull), r=Height(6*scaleHull,(6+24*i)*scaleHull);
            port+=l; starboard+=r;
            if(i==1) fore=(l+r)*.5f;
            if(i==-1) aft=(l+r)*.5f;
        }
        float blend=1-Mathf.Exp(-3*Time.deltaTime);
        float slope=(fore-aft)/(48*scaleHull);
        float y=(port+starboard)/6-6*scaleHull*slope-Draft(chosen);
        transform.position=new Vector3(origin.x,Mathf.Lerp(transform.position.y,y,blend),origin.z);
        var tilt=Quaternion.Euler(-Mathf.Atan(slope)*Mathf.Rad2Deg,0,Mathf.Atan((starboard-port)/(36*scaleHull))*Mathf.Rad2Deg+heel);
        lean=Quaternion.Slerp(lean,tilt,blend);
        transform.rotation=level*lean;
        BattleTick(Time.deltaTime);
    }

    void LateUpdate(){
        if(choosing) return;
        var mouse=Mouse.current;
        zooming=deck && !released && !options && Application.isFocused && mouse!=null && mouse.rightButton.isPressed;
        if(deck){
            orbit.fieldOfView=Mathf.Lerp(orbit.fieldOfView,zooming?17f:deckFov,1-Mathf.Exp(-12*Time.deltaTime));
            if(!released && !options && Application.isFocused && mouse!=null && Cursor.lockState==CursorLockMode.Locked){
                var motion=mouse.delta.ReadValue()*deckSensitivity*(orbit.fieldOfView/deckFov);
                lookX=Mathf.Repeat(lookX+motion.x,360);
                lookY=Mathf.Clamp(lookY-motion.y,-82,82);
            }
        }else if(!options && mouse!=null && Application.isFocused){
            if(mouse.rightButton.isPressed){
                var d=mouse.delta.ReadValue();
                targetYaw+=d.x*.2f;
                targetPitch=Mathf.Clamp(targetPitch-d.y*.2f,-5,78);
            }
            targetRadius=Mathf.Clamp(targetRadius-mouse.scroll.ReadValue().y*.055f,53,230);
        }
        float smooth=1-Mathf.Exp(-11*Time.deltaTime);
        yaw=Mathf.LerpAngle(yaw,targetYaw,smooth);
        pitch=Mathf.Lerp(pitch,targetPitch,smooth);
        radius=Mathf.Lerp(radius,targetRadius,smooth);
        View();
        AimGuns();
        ocean.SetMatrix("_ShipLocal",Matrix4x4.Scale(Vector3.one/SizeFactor[chosen])*transform.worldToLocalMatrix);
        Reflect();
    }

    void View(){
        if(deck){
            var frame=Quaternion.Slerp(transform.rotation,level,horizonStability);
            orbit.transform.SetPositionAndRotation(transform.TransformPoint(foot+Vector3.up*(eye+jump)),
                frame*Quaternion.Euler(lookY,lookX,0));
            return;
        }
        var pivot=transform.position+level*new Vector3(0,29,7)*SizeFactor[chosen];
        var rotation=Quaternion.Euler(pitch,yaw,0);
        orbit.transform.SetPositionAndRotation(pivot-rotation*Vector3.forward*(radius*SizeFactor[chosen]),rotation);
    }

    void OnDestroy(){
        ClearBattle();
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

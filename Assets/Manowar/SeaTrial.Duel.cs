using UnityEngine;
using UnityEngine.InputSystem;

public sealed partial class SeaTrial
{
    [Header("Training duel")]
    [Range(7,30)] public float broadsideReload=10;
    public bool fastOpponent=true;
    [Range(13,24)] public float fastKnots=19;
    sealed class Enemy {
        public int model;
        public ShipRig rig;
        public Vector3 pos;
        public float heading,hull=1,sails=1,recoil,knots;
    }
    Enemy[] foes;
    float kick;
    int selected,locked=-1;
    Vector3 sight;
    bool suppressShot;
    static readonly Vector3[] Axes={Vector3.left,Vector3.right,Vector3.forward,Vector3.back};
    static readonly string[] GunsRu={"Левый борт","Правый борт","Нос","Корма"};
    static readonly string[] GunsEn={"Port","Starboard","Bow","Stern"};
    float savedHull,savedSails;
    readonly float[] readyIn=new float[8];
    readonly Round[] volley=new Round[80];
    ParticleSystem mist;
    Material mistMat;
    int result;
    bool Fighting=>foes!=null && result==0;
    internal bool BattleAlarm=>Fighting && crewMode==CrewMode.Automatic;

    struct Round {
        public bool active, hostile;
        public int owner,bank;
        public Vector3 goal;
        public float delay,age,station,aimScale;
        public Vector3 position,velocity;
    }

    static Vector3 Flat(Vector3 d){ d.y=0; return d; }

    void BeginBattle(){
        var shader=Resources.Load<Shader>("DuelMist");
        if(!shader){ Debug.LogError("Missing Resources/DuelMist.shader"); return; }
        var hull=transform.Find("manowar1");
        if(!hull){ Debug.LogError("Missing Manowar1/manowar1"); return; }
        LoadFleet();
        savedHull=hullCondition;
        savedSails=sailCondition;
        foes=new Enemy[fastOpponent?2:1];
        for(int i=0;i<foes.Length;i++){
            bool fast=i==1;
            var e=foes[i]=new Enemy();
            e.heading=course+(fast?155:0);
            e.pos=origin+level*(fast?new Vector3(-95,0,126):Vector3.right*112);
            e.model=fast?1:2;
            if(!fleet[e.model]) e.model=0;
            e.pos.y=SeaAt(e.pos)-Draft(e.model);
            var rotation=Quaternion.Euler(0,e.heading,0);
            if(e.model!=0){
                e.rig=Instantiate(fleet[e.model],e.pos,rotation);
                e.rig.MarkOpponent(fast);
                e.rig.name="Opponent "+ShipIds[e.model];
            }else{
                var ship=new GameObject(fast?"Opponent — Runner":"Opponent — Manowar");
                ship.transform.SetPositionAndRotation(e.pos,rotation);
                Instantiate(hull,ship.transform,false).gameObject.SetActive(true);
                e.rig=originalRig.CopyForDuel(ship,fast);
            }
            readyIn[4+i*2]=readyIn[5+i*2]=fast?12:7;
        }
        var fx=new GameObject("Duel particles");
        mist=fx.AddComponent<ParticleSystem>();
        mist.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        var main=mist.main;
        main.simulationSpace=ParticleSystemSimulationSpace.World;
        main.maxParticles=1800;
        main.loop=true;
        var emission=mist.emission;
        emission.enabled=false;
        var shape=mist.shape;
        shape.enabled=false;
        var fade=mist.colorOverLifetime;
        fade.enabled=true;
        var gradient=new Gradient();
        gradient.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
            new[]{new GradientAlphaKey(1,0),new GradientAlphaKey(.75f,.35f),new GradientAlphaKey(0,1)});
        fade.color=new ParticleSystem.MinMaxGradient(gradient);
        mistMat=new Material(shader);
        mist.GetComponent<ParticleSystemRenderer>().sharedMaterial=mistMat;
        mist.Play();
    }

    void ClearBattle(){
        if(foes!=null){
            foreach(var e in foes) if(e.rig) Destroy(e.rig.gameObject);
            hullCondition=savedHull;
            sailCondition=savedSails;
        }
        foes=null;
        locked=-1;
        if(mist) Destroy(mist.gameObject);
        if(mistMat) Destroy(mistMat);
        System.Array.Clear(volley,0,volley.Length);
        System.Array.Clear(readyIn,0,readyIn.Length);
        kick=0;
        result=0;
    }

    void Puff(Vector3 p,Vector3 velocity,float size,float life,Color color){
        var e=new ParticleSystem.EmitParams{position=p,velocity=velocity,startSize=size,
            startLifetime=life,startColor=color};
        mist.Emit(e,1);
    }

    int Acquire(Vector3 direction,float cone){
        int best=-1;
        float score=cone;
        for(int i=0;i<foes.Length;i++){
            var d=Flat(foes[i].pos-transform.position);
            if(foes[i].hull<=0 || d.magnitude>205) continue;
            float angle=Vector3.Angle(direction,d);
            if(angle<score){ score=angle; best=i; }
        }
        return best;
    }

    // Called after View so the shot and the sight use the same camera frame.
    void AimGuns(){
        if(!Fighting || options || !Application.isFocused || (deck && (!steering || released))) return;
        var look=Flat(orbit.transform.forward).normalized;
        var local=Quaternion.Inverse(level)*look;
        selected=Mathf.Abs(local.x)>Mathf.Abs(local.z)?(local.x>0?1:0):(local.z>=0?2:3);
        locked=Acquire(look,12);
        sight=locked>=0?foes[locked].pos:transform.position+look*125;
        var mouse=Mouse.current;
        var keys=Keyboard.current;
        if(mouse!=null && mouse.leftButton.wasPressedThisFrame && !suppressShot)
            Fire(-1,selected,sight);
        else if(keys!=null){
            int bank=keys.qKey.wasPressedThisFrame?0:keys.fKey.wasPressedThisFrame?1:-1;
            if(bank<0) return;
            var dir=level*Axes[bank];
            int target=Acquire(dir,28);
            Fire(-1,bank,target<0?transform.position+dir*125:foes[target].pos);
        }
    }

    void Fire(int owner,int bank,Vector3 goal){
        bool hostile=owner>=0;
        int slot=hostile?4+owner*2+bank:bank;
        if(readyIn[slot]>0) return;
        for(int j=0;j<10;j++) if(volley[slot*10+j].active) return;
        int model=hostile?foes[owner].model:chosen;
        int count=bank<2?(model==1?6:model==2?8:owner==1?6:10):(bank==2 && model==0?4:2);
        float aimScale=SizeFactor[chosen];
        if(!hostile){
            aimScale=1;
            foreach(var e in foes) if((goal-e.pos).sqrMagnitude<.01f) aimScale=SizeFactor[e.model];
        }
        readyIn[slot]=broadsideReload*(hostile?1.55f:bank<2?1:.65f);
        for(int i=0;i<count;i++)
            volley[slot*10+i]=new Round{active=true,hostile=hostile,owner=owner,bank=bank,
                goal=goal,aimScale=aimScale,delay=.052f*i,station=(i-(count-1)*.5f)*(bank<2?(model==1?4f:4.4f):2f)};
    }

    void Launch(ref Round ball){
        var ship=ball.hostile?foes[ball.owner].rig.transform:transform;
        var axis=Axes[ball.bank];
        int model=ball.hostile?foes[ball.owner].model:chosen;
        float size=SizeFactor[model];
        var muzzle=ball.bank<2?axis*(model==1?4.6f:model==2?5.5f:7.6f)+Vector3.forward*ball.station:
            axis*((ball.bank==2?32:30)*size)+Vector3.right*ball.station;
        var p=ship.TransformPoint(muzzle+Vector3.up*(model==1?3.4f:model==2?5.3f:8f));
        var delta=Flat(ball.goal-p);
        float range=Mathf.Clamp(delta.magnitude,25,225);
        var aim=Vector3.RotateTowards(Flat(ship.TransformDirection(axis)).normalized,delta.normalized,1.36f,0);
        aim=Quaternion.Euler(0,Random.Range(-4f,4f),0)*aim;
        float time=range/75;
        float height=Random.value<.24f?24:6;
        float dy=ball.goal.y+(height+Random.Range(-5f,5f))*ball.aimScale-p.y;
        ball.position=p;
        ball.velocity=aim*75+Vector3.up*(dy/time+5*time);
        if(ball.hostile) foes[ball.owner].recoil=axis.x;
        else kick=axis.x;
        Puff(p,aim*4,5,.15f,new Color(4,1.5f,.2f));
        for(int j=0;j<14;j++)
            Puff(p,aim*Random.Range(1f,5f)+Random.insideUnitSphere*1.6f+Vector3.up,
                Random.Range(2f,5f),Random.Range(1f,3f),new Color(.7f,.68f,.62f,.6f));
    }

    static bool Crosses(Bounds box,Vector3 a,Vector3 b){
        var d=b-a;
        return box.Contains(a) || (box.IntersectRay(new Ray(a,d.normalized),out float t) && t<=d.magnitude);
    }

    void Flight(ref Round ball,float dt){
        if(!ball.active) return;
        if(ball.delay>=0){
            if(ball.hostile && foes[ball.owner].hull<=0){ ball.active=false; return; }
            ball.delay-=dt;
            if(ball.delay>=0) return;
            Launch(ref ball);
            dt=-ball.delay;
        }
        ball.age+=dt;
        var p=ball.position;
        var next=p+ball.velocity*dt-Vector3.up*(5*dt*dt);
        ball.velocity.y-=10*dt;
        Enemy hit=null;
        bool wood=false, canvas=false;
        for(int j=0;j<(ball.hostile?1:foes.Length);j++){
            var candidate=ball.hostile?null:foes[j];
            if(candidate!=null && candidate.hull<=0) continue;
            var victim=ball.hostile?transform:candidate.rig.transform;
            var a=victim.InverseTransformPoint(p);
            var b=victim.InverseTransformPoint(next);
            float size=SizeFactor[ball.hostile?chosen:candidate.model];
            a/=size; b/=size;
            wood=Crosses(new Bounds(new Vector3(0,5,0),new Vector3(14,12,56)),a,b);
            for(int m=-1;m<=1 && !wood;m++)
                canvas|=Crosses(new Bounds(new Vector3(0,25,m*16),new Vector3(24,28,4)),a,b);
            if(wood || canvas){ hit=candidate; break; }
        }
        float sea=SeaAt(next);
        if(wood || canvas){
            int victimId=ball.hostile?chosen:hit.model;
            float damage=(ball.hostile ? .018f:.032f)*Mathf.Sqrt(Strength[0]/(float)Strength[victimId]);
            if(ball.hostile){
                if(wood) hullCondition=Mathf.Max(0,hullCondition-damage);
                else sailCondition=Mathf.Max(0,sailCondition-damage*2);
            }else{
                if(wood) hit.hull=Mathf.Max(0,hit.hull-damage);
                else hit.sails=Mathf.Max(0,hit.sails-damage*2);
            }
            for(int i=0;i<12;i++) Puff(next,Random.insideUnitSphere*4,.85f,.6f,wood?new Color(.6f,.33f,.13f):Color.white);
        }else if(next.y<=sea){
            next.y=sea;
            for(int i=0;i<20;i++) Puff(next,Random.insideUnitSphere*2+Vector3.up*Random.Range(2f,9f),
                Random.Range(.45f,1.7f),.8f,new Color(.7f,.92f,1,.85f));
        }else{
            if(ball.age>6){ ball.active=false; return; }
            ball.position=next;
            Puff(next,ball.velocity,.62f,.055f,Color.black);
            return;
        }
        ball.active=false;
    }

    void Navigate(int i,float dt){
        var e=foes[i];
        if(e.hull<=0) return;
        bool fast=i==1;
        var d=Flat(transform.position-e.pos);
        var dir=d.normalized;
        float range=d.magnitude;
        float bearing=Mathf.Atan2(dir.x,dir.z)*Mathf.Rad2Deg;
        float desired=bearing+(fast?-1:1)*Mathf.Clamp(90+((fast?90:120)-range)*.9f,0,155);
        e.heading=Mathf.MoveTowardsAngle(e.heading,desired,dt*(fast?16:8));
        var turnFrame=Quaternion.Euler(0,e.heading,0);
        e.knots=(fast?fastKnots:8)*e.sails;
        e.pos+=turnFrame*Vector3.forward*(e.knots*.514444f*dt);
        if(range<76) e.pos-=dir*(76-range);
        if(foes.Length==2 && foes[1-i].hull>0){
            var gap=Flat(e.pos-foes[1-i].pos);
            if(gap.magnitude<76) e.pos+=gap.normalized*(76-gap.magnitude);
        }
        var bow=turnFrame*Vector3.forward*20;
        float front=SeaAt(e.pos+bow),back=SeaAt(e.pos-bow);
        e.pos.y=Mathf.Lerp(e.pos.y,(front+back)*.5f-Draft(e.model),dt*3);
        e.rig.transform.SetPositionAndRotation(e.pos,turnFrame*Quaternion.Euler((back-front)*1.43f,0,e.recoil*2));
        e.rig.direction=rig.direction;
        e.rig.wind=rig.wind;
        e.rig.sailArea=e.sails;
        float side=Vector3.Dot(dir,turnFrame*Vector3.right);
        if(range<195 && Mathf.Abs(side)>.91f) Fire(i,side>0?1:0,transform.position);
        e.recoil=Mathf.MoveTowards(e.recoil,0,dt*2);
    }

    void BattleTick(float dt){
        var keys=Keyboard.current;
        if(keys!=null && Application.isFocused && !options && (!deck || (steering && !released)) && keys.bKey.wasPressedThisFrame){
            if(foes!=null) ClearBattle(); else BeginBattle();
            return;
        }
        if(!Fighting || dt<=0) return;
        for(int i=0;i<readyIn.Length;i++) readyIn[i]=Mathf.Max(0,readyIn[i]-dt);
        for(int i=0;i<foes.Length;i++) Navigate(i,dt);
        int steps=Mathf.CeilToInt(dt/.025f);
        for(int j=0;j<steps;j++)
            for(int i=0;i<volley.Length;i++) Flight(ref volley[i],dt/steps);
        transform.rotation*=Quaternion.Euler(0,0,kick*2);
        kick=Mathf.MoveTowards(kick,0,dt*2);
        bool alive=false;
        foreach(var e in foes){
            if(e.hull>0) alive=true;
            else e.rig.gameObject.SetActive(false);
        }
        if(hullCondition<=0 || !alive){
            result=hullCondition<=0?-1:1;
            System.Array.Clear(volley,0,volley.Length);
        }
    }

    Color Marker(int i)=>i==0?new Color(.34f,.7f,1):new Color(1,.75f,.15f);
    void Contact(Vector2 center){
        if(foes==null) return;
        for(int i=0;i<foes.Length;i++){
            if(foes[i].hull<=0) continue;
            var d=foes[i].pos-transform.position;
            var p=center+Vector2.ClampMagnitude(new Vector2(d.x,-d.z)*.32f,46);
            Fill(p.x-6,p.y-6,12,12,Color.black,6);
            Fill(p.x-4,p.y-4,8,8,Marker(i),4);
        }
    }

    void BattleHud(float width,float bottom){
        string T(string ru,string en)=>english?en:ru;
        float y=bottom-105;
        if(foes==null){
            Rim(14,bottom-44,210,29,9);
            Caption(14,bottom-44,210,29,T("[B] Учебный бой","[B] Training battle"),16,Brass);
            return;
        }
        Rim(14,y,324,90,9);
        string title=result==0?T("Корпус / Паруса","Hull / Sails"):result>0?T("Победа","Victory"):T("Поражение","Defeat");
        Caption(14,y,324,26,title+"     [B] "+T("Выход","Exit"),16,Ivory);
        for(int i=0;i<foes.Length;i++){
            var e=foes[i];
            string name=e.model!=0?(english?NamesEn:NamesRu)[e.model]:i==0?T("Линейный","Manowar"):T("Быстрый","Runner");
            string state=e.hull<=0?T("Выведен из боя","Disabled"):
                Mathf.RoundToInt(Flat(e.pos-transform.position).magnitude)+T(" м"," m")+"   "+
                e.knots.ToString("0.0")+T(" уз."," kn")+"   "+e.hull.ToString("0%")+" / "+e.sails.ToString("0%");
            Caption(14,y+27+26*i,324,24,name+"   "+state,15,Marker(i));
        }
        if(!Fighting || options || (deck && released)) return;
        var screen=orbit.WorldToViewportPoint(sight+Vector3.up*6);
        bool visible=screen.z>0 && screen.x>.04f && screen.x<.96f && screen.y>.1f && screen.y<.92f;
        var tint=readyIn[selected]>0?new Color(1,.46f,.19f):locked>=0?new Color(.4f,1,.6f):Ivory;
        if(visible){
            var point=new Vector2(screen.x*width,(1-screen.y)*bottom);
            for(int j=0;j<4;j++){
                var v=Bearing(j*90);
                Stroke(point+v*6,point+v*17,4,Color.black);
                Stroke(point+v*6,point+v*17,2,tint);
            }
        }
        else {
            Caption(width*.5f-108,bottom-143,216,22,T("Прицел вне кадра","Aim outside view"),15,Brass);
        }
        float mid=width*.5f;
        Rim(mid-147,bottom-117,294,32,9);
        string status=readyIn[selected]>0?readyIn[selected].ToString("0.0")+T(" с"," s"):
            locked>=0?(locked==0?T("Синий","Blue"):T("Жёлтый","Yellow")):T("Без цели","Free aim");
        Caption(mid-147,bottom-117,294,32,T("[ЛКМ] ","[LMB] ")+(english?GunsEn:GunsRu)[selected]+"  ·  "+status,16,tint);
        for(int i=0;i<4;i++)
            Fill(mid-136+i*69,bottom-89,65*Mathf.Clamp01(1-readyIn[i]/(broadsideReload*(i<2?1:.65f))),3,i==selected?tint:Brass);
    }
}

using UnityEngine;
using UnityEngine.InputSystem;

public sealed partial class SeaTrial
{
    [Header("Training duel")]
    [Range(7,30)] public float broadsideReload=10;
    ShipRig rival;
    Vector3 enemyPos;
    float enemyYaw, enemyHull, enemySails, kick, enemyKick;
    float savedHull,savedSails;
    readonly float[] readyIn=new float[4];
    readonly Round[] volley=new Round[40];
    ParticleSystem mist;
    Material mistMat;
    int result;
    bool Fighting=>rival && result==0;
    internal bool BattleAlarm=>Fighting && crewMode==CrewMode.Automatic;

    struct Round {
        public bool active, hostile;
        public int side;
        public float delay,age,station;
        public Vector3 position,velocity;
    }

    static Vector3 Flat(Vector3 d){ d.y=0; return d; }

    void BeginBattle(){
        var shader=Resources.Load<Shader>("DuelMist");
        if(!shader){ Debug.LogError("Missing Resources/DuelMist.shader"); return; }
        var hull=transform.Find("manowar1");
        if(!hull){ Debug.LogError("Missing Manowar1/manowar1"); return; }
        savedHull=hullCondition;
        savedSails=sailCondition;
        enemyHull=enemySails=1;
        enemyYaw=course;
        enemyPos=origin+level*Vector3.right*112;
        enemyPos.y=SeaAt(enemyPos)-waterline;
        var ship=new GameObject("Opponent — Manowar");
        ship.transform.SetPositionAndRotation(enemyPos,level);
        Instantiate(hull,ship.transform,false);
        rival=rig.CopyForDuel(ship);
        readyIn[2]=readyIn[3]=7;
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
        if(rival){
            Destroy(rival.gameObject);
            hullCondition=savedHull;
            sailCondition=savedSails;
        }
        rival=null;
        if(mist) Destroy(mist.gameObject);
        if(mistMat) Destroy(mistMat);
        System.Array.Clear(volley,0,volley.Length);
        System.Array.Clear(readyIn,0,4);
        kick=enemyKick=0;
        result=0;
    }

    void Puff(Vector3 p,Vector3 velocity,float size,float life,Color color){
        var e=new ParticleSystem.EmitParams{position=p,velocity=velocity,startSize=size,
            startLifetime=life,startColor=color};
        mist.Emit(e,1);
    }

    void Fire(bool hostile,int side){
        int bank=(hostile?2:0)+(side>0?1:0);
        if(readyIn[bank]>0) return;
        for(int i=0;i<10;i++) if(volley[bank*10+i].active) return;
        readyIn[bank]=broadsideReload*(hostile?1.45f:1);
        for(int i=0;i<10;i++)
            volley[bank*10+i]=new Round{active=true,hostile=hostile,side=side,
                delay=.052f*i,station=-19+4.4f*i};
    }

    void Launch(ref Round ball){
        var ship=ball.hostile?rival.transform:transform;
        var target=ball.hostile?transform:rival.transform;
        var outwards=Flat(ship.right).normalized*ball.side;
        var p=ship.TransformPoint(new Vector3(ball.side*7.6f,8,ball.station));
        var delta=Flat(target.position-p);
        float range=Mathf.Clamp(delta.magnitude,35,205);
        var aim=Vector3.RotateTowards(outwards,delta.normalized,.49f,0);
        aim=Quaternion.Euler(0,Random.Range(-5f,5f),0)*aim;
        float time=range/75;
        float height=Random.value<.24f?24:6;
        float dy=target.position.y+height-p.y+Random.Range(-5f,5f);
        ball.position=p;
        ball.velocity=aim*75+Vector3.up*(dy/time+5*time);
        if(ball.hostile) enemyKick=ball.side;
        else kick=ball.side;
        Puff(p,outwards*4,5,.15f,new Color(4,1.5f,.2f));
        for(int j=0;j<14;j++)
            Puff(p,outwards*Random.Range(1f,5f)+Random.insideUnitSphere*1.6f+Vector3.up,
                Random.Range(2f,5f),Random.Range(1f,3f),new Color(.7f,.68f,.62f,.6f));
    }

    static bool Crosses(Bounds box,Vector3 a,Vector3 b){
        var d=b-a;
        return box.Contains(a) || (box.IntersectRay(new Ray(a,d.normalized),out float t) && t<=d.magnitude);
    }

    void Flight(ref Round ball,float dt){
        if(!ball.active) return;
        if(ball.delay>=0){
            ball.delay-=dt;
            if(ball.delay>=0) return;
            Launch(ref ball);
            dt=-ball.delay;
        }
        ball.age+=dt;
        var p=ball.position;
        var next=p+ball.velocity*dt-Vector3.up*(5*dt*dt);
        ball.velocity.y-=10*dt;
        var victim=ball.hostile?transform:rival.transform;
        var a=victim.InverseTransformPoint(p);
        var b=victim.InverseTransformPoint(next);
        bool wood=Crosses(new Bounds(new Vector3(0,5,0),new Vector3(14,12,56)),a,b);
        bool canvas=false;
        for(int m=-1;m<=1 && !wood;m++)
            canvas|=Crosses(new Bounds(new Vector3(0,25,m*16),new Vector3(24,28,4)),a,b);
        float sea=SeaAt(next);
        if(wood || canvas){
            float damage=ball.hostile ? .018f:.032f;
            if(ball.hostile){
                if(wood) hullCondition=Mathf.Max(0,hullCondition-damage);
                else sailCondition=Mathf.Max(0,sailCondition-damage*2);
            }else{
                if(wood) enemyHull=Mathf.Max(0,enemyHull-damage);
                else enemySails=Mathf.Max(0,enemySails-damage*2);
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

    void BattleTick(float dt){
        var keys=Keyboard.current;
        bool control=keys!=null && Application.isFocused && !options && (!deck || (steering && !released));
        if(control && keys.bKey.wasPressedThisFrame){
            if(rival) ClearBattle(); else BeginBattle();
            return;
        }
        if(!Fighting || dt<=0) return;
        for(int i=0;i<4;i++) readyIn[i]=Mathf.Max(0,readyIn[i]-dt);
        if(control){
            if(keys.qKey.wasPressedThisFrame) Fire(false,-1);
            if(keys.fKey.wasPressedThisFrame) Fire(false,1);
        }
        var toPlayer=Flat(transform.position-enemyPos);
        float range=toPlayer.magnitude;
        var dir=toPlayer.normalized;
        float bearing=Mathf.Atan2(dir.x,dir.z)*Mathf.Rad2Deg;
        float desired=bearing+Mathf.Clamp(90+(112-range)*.8f,0,150);
        enemyYaw=Mathf.MoveTowardsAngle(enemyYaw,desired,dt*9);
        var yaw=Quaternion.Euler(0,enemyYaw,0);
        enemyPos+=yaw*Vector3.forward*((3.6f+speed*.28f)*enemySails*dt);
        if(range<78) enemyPos-=dir*(78-range);
        var bow=yaw*Vector3.forward*20;
        float front=SeaAt(enemyPos+bow),back=SeaAt(enemyPos-bow);
        enemyPos.y=Mathf.Lerp(enemyPos.y,(front+back)*.5f-waterline,dt*3);
        rival.transform.SetPositionAndRotation(enemyPos,yaw*Quaternion.Euler((back-front)*1.43f,0,enemyKick*2));
        rival.direction=rig.direction;
        rival.wind=rig.wind;
        rival.sailArea=enemySails;
        float side=Vector3.Dot(dir,yaw*Vector3.right);
        if(range<195 && Mathf.Abs(side)>.91f) Fire(true,side>0?1:-1);
        int steps=Mathf.CeilToInt(dt/.025f);
        for(int j=0;j<steps;j++)
            for(int i=0;i<volley.Length;i++) Flight(ref volley[i],dt/steps);
        transform.rotation*=Quaternion.Euler(0,0,kick*2);
        kick=Mathf.MoveTowards(kick,0,dt*2);
        enemyKick=Mathf.MoveTowards(enemyKick,0,dt*2);
        if(hullCondition<=0 || enemyHull<=0){
            result=hullCondition<=0?-1:1;
            System.Array.Clear(volley,0,volley.Length);
        }
    }

    void Contact(Vector2 center){
        if(!rival) return;
        var d=rival.transform.position-transform.position;
        var p=center+Vector2.ClampMagnitude(new Vector2(d.x,-d.z)*.32f,46);
        Fill(p.x-6,p.y-6,12,12,Color.black,6);
        Fill(p.x-4,p.y-4,8,8,new Color(1,.22f,.11f),4);
    }

    void BattleHud(float bottom){
        float y=bottom-92;
        Rim(14,y,300,rival?78:29,9);
        string T(string ru,string en)=>english?en:ru;
        if(!rival){
            Caption(14,y,300,29,T("[B]  Учебный бой","[B]  Training duel"),16,Brass);
            return;
        }
        float distance=Flat(rival.transform.position-transform.position).magnitude;
        string title=T("Противник","Enemy")+"  "+distance.ToString("0")+T(" м"," m");
        if(result!=0) title=result>0?T("Победа","Victory"):T("Поражение","Defeat");
        Caption(14,y,300,24,title+"    [B] "+T("Выход","Exit"),15,Ivory);
        Caption(14,y+23,300,23,T("Корпус ","Hull ")+enemyHull.ToString("0%")+"    "+
            T("Паруса ","Sails ")+enemySails.ToString("0%"),15,Ivory);
        for(int i=0;i<2;i++){
            string label=i==0?T("[Q] Лев.","[Q] Port"):T("[F] Прав.","[F] Stbd");
            string state=readyIn[i]>0?Mathf.CeilToInt(readyIn[i])+T(" с"," s"):T("Готов","Ready");
            Caption(14+i*150,y+46,150,26,label+" "+(result==0?state:"—"),15,Brass);
            Fill(26+i*150,y+71,126*Mathf.Clamp01(1-readyIn[i]/broadsideReload),3,Brass);
        }
    }
}

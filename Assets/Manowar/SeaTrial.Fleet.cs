using UnityEngine;
using UnityEngine.InputSystem;

public sealed partial class SeaTrial
{
    static readonly string[] ShipIds={"Manowar1","Corvette1","Frigate1"};
    static readonly string[] NamesRu={"Мановар","Корвет","Фрегат"};
    static readonly string[] NamesEn={"Manowar","Corvette","Frigate"};
    // Reference values from ships_init.c, separate from current scene tuning.
    static readonly int[] Guns={102,32,46}, Capacity={6800,2250,3000}, Complement={800,200,300};
    static readonly int[] Strength={10500,3450,4400}, Turning={25,55,38};
    static readonly float[] Rates={9.5f,16.2f,14.3f};
    readonly ShipRig[] fleet=new ShipRig[3];
    ShipRig originalRig;
    static readonly float[] SizeFactor={1f,.56f,.81f};
    static readonly float[] DeckOffset={0f,-1.6f,-1.1f};
    float Draft(int id)=>waterline+DeckOffset[id];
    bool choosing;
    int chosen;
    float oldSpeed;
    int oldCrew,oldCapacity;
    internal bool OriginalDeck=>chosen==0;

    void FleetKey(){
        var k=Keyboard.current;
        if(!Application.isFocused || k==null || options || deck || foes!=null) return;
        if(choosing && k.escapeKey.wasPressedThisFrame){ choosing=false; return; }
        if(!k.f3Key.wasPressedThisFrame) return;
        choosing=!choosing;
        if(!choosing) return;
        LoadFleet();
    }

    void LoadFleet(){
        for(int i=1;i<3;i++){
            var prefab=Resources.Load<GameObject>("Fleet/"+ShipIds[i]);
            fleet[i]=prefab && !prefab.GetComponent<SeaTrial>() ? prefab.GetComponent<ShipRig>() : null;
        }
    }

    void ChangeShip(int id){
        choosing=false;
        if(id==chosen || (id!=0 && !fleet[id])) return;
        var old=rig;
        if(chosen==0){
            oldSpeed=maxKnots;
            oldCrew=crew;
            oldCapacity=crewCapacity;
            originalRig.enabled=false;
            foreach(Transform child in transform)
                if(child.name=="manowar1" || child.name=="Sail" || child.name=="Flag" ||
                   child.name=="Standing and running rigging") child.gameObject.SetActive(false);
        }else{
            old.gameObject.SetActive(false);
            Destroy(old.gameObject);
        }
        if(id==0){
            rig=originalRig;
            foreach(Transform child in transform)
                if(child.name=="manowar1" || child.name=="Sail" || child.name=="Flag" ||
                   child.name=="Standing and running rigging") child.gameObject.SetActive(true);
            rig.enabled=true;
        }else{
            rig=Instantiate(fleet[id],transform,false);
            rig.transform.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
            rig.gameObject.SetActive(true);
        }
        rig.direction=old.direction;
        rig.wind=old.wind;
        rig.sailArea=old.sailArea;
        maxKnots=id==0?oldSpeed:Rates[id];
        crew=id==0?oldCrew:Complement[id];
        crewCapacity=id==0?oldCapacity:Complement[id];
        chosen=id;
        speed=turn=helm=0;
    }

    void FleetWindow(){
        string L(string ru,string en)=>english?en:ru;
        Matrix4x4 saved=GUI.matrix;
        Color bg=GUI.backgroundColor;
        float factor=Mathf.Min(Screen.width/940f,Screen.height/490f);
        GUI.matrix=Matrix4x4.TRS(new Vector3(Screen.width*.5f,Screen.height*.5f,0),
            Quaternion.identity,Vector3.one*factor);
        var text=new GUIStyle(GUI.skin.label){alignment=TextAnchor.MiddleCenter,fontSize=17};
        var button=new GUIStyle(GUI.skin.button){fontSize=17};
        void Label(float x,float y,float w,string str,int size,Color color){
            text.fontSize=size;
            text.normal.textColor=color;
            GUI.Label(new Rect(x,y,w,34),str,text);
        }
        var dark=new Color(.025f,.09f,.135f,.98f);
        Fill(-451,-222,902,444,dark,16);
        Label(-400,-209,800,L("ВЫБОР КОРАБЛЯ","SELECT SHIP"),24,Brass);
        Label(-400,-171,800,L("Характеристики из ГПК","Original game specifications"),15,Ivory);
        for(int i=0;i<3;i++){
            float x=-430+292*i;
            bool available=i==0 || fleet[i];
            Fill(x,-126,276,274,i==chosen?new Color(.06f,.24f,.26f):new Color(.045f,.14f,.19f),12);
            Label(x,-116,276,(english?NamesEn:NamesRu)[i],23,Brass);
            Label(x,-82,276,L("Класс ","Class ")+(i==1?3:i==2?2:1)+"   ·   "+Guns[i]+L(i==2?" орудий":" орудия"," guns"),16,Ivory);
            Label(x,-47,276,L("Скорость  ","Speed  ")+Rates[i].ToString("0.0")+L(" уз."," kn"),17,Ivory);
            Label(x,-17,276,L("Манёвренность  ","Handling  ")+Turning[i],17,Ivory);
            Label(x,13,276,L("Прочность  ","Hull  ")+Strength[i],17,Ivory);
            Label(x,43,276,L("Экипаж  ","Crew  ")+Complement[i]+L("   Трюм  ","   Hold  ")+Capacity[i],16,Ivory);
            GUI.enabled=available;
            string title=i==chosen?L("На борту","Current"):available?L("Выбрать","Select"):L("Нет модели","Model missing");
            if(GUI.Button(new Rect(x+20,91,236,38),title,button)) ChangeShip(i);
            GUI.enabled=true;
        }
        if(GUI.Button(new Rect(-113,166,226,38),L("Закрыть  ·  F3","Close  ·  F3"),button)) choosing=false;
        GUI.backgroundColor=bg;
        GUI.matrix=saved;
    }
}

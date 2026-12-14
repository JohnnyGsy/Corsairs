using System;
using System.IO;
using UnityEngine;

// All coordinates are relative to the moving Manowar root, in metres.
internal sealed class DeckSurface
{
    struct Face
    {
        public Vector3 a,b,c;
        public float inverse;
        public Face(Vector3 origin,Vector3 second,Vector3 third){
            a=origin; b=second-origin; c=third-origin;
            float det=b.x*c.z-b.z*c.x;
            inverse=Mathf.Abs(det)<.000001f ? 0 : 1/det;
        }
        public bool Sample(float x,float z,out float y){
            float dx=x-a.x,dz=z-a.z;
            float u=(dx*c.z-dz*c.x)*inverse;
            float v=(dz*b.x-dx*b.z)*inverse;
            y=a.y+u*b.y+v*c.y;
            return inverse!=0 && u>=-.00001f && v>=-.00001f && u+v<=1.00001f;
        }
    }

    readonly Face[] faces;
    public DeckSurface(byte[] data){
        // Static GM: one object, one vertex buffer, 36 byte stride.
        int I(int p)=>BitConverter.ToInt32(data,p);
        float F(int p)=>BitConverter.ToSingle(data,p);
        if(data.Length<72 || I(0)!=825110581 || I(24)!=0 || I(32)!=1 || I(40)!=1 || I(36)!=181)
            throw new InvalidDataException("Unexpected Manowar deck mesh");
        int obj=72+I(8)+4*(I(12)+I(16))+56*I(20)+108*I(28);
        int first=obj+104, buffer=first+6*I(36);
        if(I(buffer)!=0 || I(obj+32)!=I(36) || I(obj+36)!=0 || I(obj+44)!=0 || I(obj+28)!=0)
            throw new InvalidDataException("Unsupported deck layout");
        Vector3 Read(int i){
            int index=BitConverter.ToUInt16(data,first+i*2);
            if(index>=I(obj+40)) throw new InvalidDataException("Invalid deck index");
            int v=buffer+8+index*36;
            return new Vector3(F(v),F(v+4),F(v+8));
        }
        faces=new Face[I(36)];
        for(int i=0;i<faces.Length;i++) faces[i]=new Face(Read(3*i),Read(3*i+1),Read(3*i+2));
    }

    public bool Floor(float x,float z,float reference,out float height){
        height=reference;
        float best=.23f;
        bool found=false;
        foreach(var face in faces){
            if(!face.Sample(x,z,out float y)) continue;
            float gap=Mathf.Abs(y-reference);
            if(gap>=best) continue;
            found=true; best=gap; height=y;
        }
        return found;
    }

    bool Step(ref Vector3 foot,float x,float z){
        if(!Floor(x,z,foot.y,out float y)) return false;
        // Keep shoulders inside the navigation surface. Cut-outs surround the masts.
        const float r=.165f;
        if(!Floor(x+r,z,y,out _) || !Floor(x-r,z,y,out _) ||
           !Floor(x,z+r,y,out _) || !Floor(x,z-r,y,out _)) return false;
        if(Mathf.Abs(x)<1.15f && Mathf.Abs(z+22.9f)<.62f) return false;
        foot=new Vector3(x,y,z);
        return true;
    }

    public void Move(ref Vector3 foot,Vector3 delta){
        int count=Mathf.Max(1,Mathf.CeilToInt(delta.magnitude/.08f));
        delta/=count;
        for(int i=0;i<count;i++){
            if(Step(ref foot,foot.x+delta.x,foot.z+delta.z)) continue;
            if(delta.x!=0) Step(ref foot,foot.x+delta.x,foot.z);
            if(delta.z!=0) Step(ref foot,foot.x,foot.z+delta.z);
        }
    }
}

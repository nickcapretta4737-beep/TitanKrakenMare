// Unit-scale joints, with the same parent-local composition and ZXY Euler
// order as the Unity character. Tests exercise the actual late-pose code.
global using UnityEngine;
using V=System.Numerics.Vector3;
using Q=System.Numerics.Quaternion;
namespace UnityEngine;

internal record struct Vector3(float x,float y,float z)
{
    internal static Vector3 zero=>default;
    internal static Vector3 up=>new(0,1,0);
    internal static Vector3 down=>-up;
    internal static Vector3 right=>new(1,0,0);
    internal static Vector3 forward=>new(0,0,1);
    internal static Vector3 one=>new(1,1,1);
    internal float sqrMagnitude=>x*x+y*y+z*z;
    internal float magnitude=>MathF.Sqrt(sqrMagnitude);
    internal Vector3 normalized=>sqrMagnitude<1e-12f?zero:this*(1f/magnitude);
    internal void Normalize()=>this=normalized;
    internal static Vector3 Lerp(Vector3 a,Vector3 b,float t)=>a+(b-a)*Mathf.Clamp01(t);
    internal static Vector3 Scale(Vector3 a,Vector3 b)=>new(a.x*b.x,a.y*b.y,a.z*b.z);
    internal static float Distance(Vector3 a,Vector3 b)=>(b-a).magnitude;
    internal static float Dot(Vector3 a,Vector3 b)=>a.x*b.x+a.y*b.y+a.z*b.z;
    internal static Vector3 Cross(Vector3 a,Vector3 b)=>V.Cross(a,b);
    internal static float Angle(Vector3 a,Vector3 b)=>MathF.Acos(Math.Clamp(Dot(a.normalized,b.normalized),-1,1))*Mathf.Rad2Deg;
    internal static Vector3 ClampMagnitude(Vector3 a,float n)=>a.sqrMagnitude>n*n?a.normalized*n:a;
    internal static Vector3 ProjectOnPlane(Vector3 v,Vector3 n)=>v-n.normalized*Dot(v,n.normalized);
    internal static Vector3 RotateTowards(Vector3 a,Vector3 b,float angle,float delta)=>
        Quaternion.RotateTowards(Quaternion.identity,Quaternion.FromToRotation(a,b),angle*Mathf.Rad2Deg)*a;
    public static implicit operator Vector3(V v)=>new(v.X,v.Y,v.Z);
    public static implicit operator V(Vector3 v)=>new(v.x,v.y,v.z);
    public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
    public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
    public static Vector3 operator -(Vector3 a)=>a*(-1);
    public static Vector3 operator *(Vector3 a,float k)=>new(a.x*k,a.y*k,a.z*k);
    public static Vector3 operator /(Vector3 a,float k)=>a*(1f/k);
    public override string ToString()=>$"({x:F4},{y:F4},{z:F4})";
}

internal readonly record struct Quaternion(Q q)
{
    internal static Quaternion identity=>new(Q.Identity);
    internal static Quaternion Euler(Vector3 a)=>Euler(a.x,a.y,a.z);
    internal static Quaternion Euler(float x,float y,float z)=>new(Q.CreateFromYawPitchRoll(y*Mathf.Deg2Rad,x*Mathf.Deg2Rad,z*Mathf.Deg2Rad));
    internal static Quaternion Inverse(Quaternion p)=>new(Q.Inverse(p.q));
    internal static Quaternion AngleAxis(float deg,Vector3 n)=>new(Q.CreateFromAxisAngle(n,deg*Mathf.Deg2Rad));
    internal static Quaternion Lerp(Quaternion a,Quaternion b,float k)=>new(Q.Lerp(a.q,b.q,Mathf.Clamp01(k)));
    internal static Quaternion FromToRotation(Vector3 a,Vector3 b){
        a.Normalize();b.Normalize();
        float dw=1f+Vector3.Dot(a,b);
        return dw<1e-6f?AngleAxis(180,Vector3.Cross(a,Vector3.up).normalized):new(Q.Normalize(new Q(Vector3.Cross(a,b),dw)));
    }
    internal static Quaternion LookRotation(Vector3 z,Vector3 y){
        var x=Vector3.Cross(y,z);
        return new(Q.CreateFromRotationMatrix(new(x.x,x.y,x.z,0,y.x,y.y,y.z,0,z.x,z.y,z.z,0,0,0,0,1)));
    }
    internal static Quaternion RotateTowards(Quaternion a,Quaternion b,float deg){
        float angle=2*MathF.Acos(MathF.Min(MathF.Abs(Q.Dot(a.q,b.q)),1))*Mathf.Rad2Deg;
        return new(Q.Slerp(a.q,b.q,angle<.0001f?1:Mathf.Clamp01(deg/angle)));
    }
    public static Vector3 operator *(Quaternion a,Vector3 v)=>V.Transform(v,a.q);
    public static Quaternion operator *(Quaternion a,Quaternion b)=>new(Q.Normalize(a.q*b.q));
}

internal static class Mathf
{
    internal const float PI=MathF.PI,Deg2Rad=PI/180,Rad2Deg=180/PI;
    internal static float Abs(float x)=>MathF.Abs(x);
    internal static float Max(float x,float y)=>MathF.Max(x,y);
    internal static float Min(float x,float y)=>MathF.Min(x,y);
    internal static float Clamp(float x,float a,float b)=>Math.Clamp(x,a,b);
    internal static float Clamp01(float x)=>Math.Clamp(x,0,1);
    internal static float Exp(float x)=>MathF.Exp(x);
    internal static float Sin(float x)=>MathF.Sin(x);
    internal static float Cos(float x)=>MathF.Cos(x);
    internal static float Sqrt(float x)=>MathF.Sqrt(x);
    internal static float Acos(float x)=>MathF.Acos(x);
    internal static float Lerp(float a,float b,float t)=>a+(b-a)*Clamp01(t);
    internal static float MoveTowards(float a,float b,float d)=>a+Clamp(b-a,-d,d);
}

internal class Object
{
    public static implicit operator bool(Object thing)=>thing!=null;
}

internal sealed class Transform : Object
{
    internal Transform parent;
    internal readonly string name;
    private readonly List<Transform> children=new();
    internal Vector3 localPosition;
    internal Vector3 localScale=Vector3.one;
    internal Quaternion localRotation=Quaternion.identity;
    internal Vector3 lossyScale=>localScale;
    internal Transform(Transform owner=null,string label="",Vector3 at=default){
        parent=owner;name=label;localPosition=at;owner?.children.Add(this);
    }
    internal int childCount=>children.Count;
    internal Transform GetChild(int n)=>children[n];
    internal Transform Find(string key)=>children.Find(c=>c.name==key);
    internal Quaternion rotation{
        get=>parent?parent.rotation*localRotation:localRotation;
        set=>localRotation=parent?Quaternion.Inverse(parent.rotation)*value:value;
    }
    internal Vector3 position{
        get=>parent?parent.TransformPoint(localPosition):localPosition;
        set=>localPosition=parent?parent.InverseTransformPoint(value):value;
    }
    internal Vector3 TransformPoint(Vector3 v)=>position+rotation*v;
    internal Vector3 InverseTransformPoint(Vector3 v)=>Quaternion.Inverse(rotation)*(v-position);
    internal void SetLocalPositionAndRotation(Vector3 p,Quaternion r){localPosition=p;localRotation=r;}
    internal void SetPositionAndRotation(Vector3 p,Quaternion r){position=p;rotation=r;}
}

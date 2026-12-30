using System;
using System.Diagnostics;
using UnityEngine;
namespace KrakenMare;

internal sealed partial class AlienVisuals
{
    private sealed partial class Shape
    {
        internal int ThroatFaces()
        {
            int first=0,faces=0;
            foreach(var span in spans){
                if(span.bone==Throat)
                    for(int i=0;i<Indices.Length;i+=3)
                        if(Indices[i]>=first && Indices[i]<span.end)faces++;
                first=span.end;
            }
            return faces;
        }
    }
    // Independent full scan against posed triangles. The production test runs
    // the ray in local space and skips entire sections outside the ray.
    static void VerifyTrace(Shape s,int kind)
    {
        var m=new Matrix4x4[MaxBones];var b=new Matrix4x4[MaxBones];
        float scale=AlienRules.Size(kind);
        float skull=kind==AlienRules.Flyer ? 2.4f : 1.9f;
        for(int j=0;j<MaxBones;j++){
            float length=j<3 ? 1 : .14f+j*.012f;
            float angle=.14f*j;
            float cs=MathF.Cos(angle),sn=MathF.Sin(angle);
            b[j]=Matrix4x4.identity;
            b[j].m00=cs/scale;b[j].m02=sn/(length*scale);
            b[j].m20=-sn/scale;b[j].m22=cs/(length*scale);
            b[j].m11=1f/scale;
            m[j]=Matrix4x4.identity;
            m[j].m00=cs*scale;m[j].m02=sn*length*scale;
            m[j].m20=-sn*scale;m[j].m22=cs*length*scale;
            m[j].m11=scale;
            m[j].m03=j>3 ? (j%2==0 ? .62f : -.62f)*scale : 0;
            m[j].m13=(j==Skull || j==Jaw ? skull : j<4 ? .9f : .19f)*scale;
        }
        var p=new Vector3[s.Points.Length];
        s.Pose(m,b,p,new Vector3[p.Length]);
        int hits=0,heads=0,misses=0;
        var rng=new System.Random(238+kind);
        for(int j=0;j<150;j++){
            float Next()=>(float)rng.NextDouble()*2-1;
            var target=new Vector3(.42f*Next(), j%3==0 ? skull : .9f+.8f*Next(),.045f*Next())*scale;
            var dir=j%5==0 ? Vector3.forward : new Vector3(Next(),.18f*Next(),1).normalized;
            var origin=target-dir*(j%4==0?125f:6f);
            float nearest=float.PositiveInfinity;
            for(int i=0;i<s.Indices.Length;i+=3){
                var a=p[s.Indices[i]];var ab=p[s.Indices[i+1]]-a;var ac=p[s.Indices[i+2]]-a;
                var normal=Vector3.Cross(ab,ac);
                float angle=Vector3.Dot(normal,dir);
                if(Math.Abs(angle)<1e-11f)continue;
                float t=Vector3.Dot(a-origin,normal)/angle;
                if(t<=0 || t>=nearest)continue;
                var q=origin+t*dir-a;
                if(Vector3.Dot(Vector3.Cross(ab,q),normal)<0 ||
                    Vector3.Dot(Vector3.Cross(q,ac),normal)<0 ||
                    Vector3.Dot(Vector3.Cross(ac-ab,q-ab),normal)<0)continue;
                nearest=t;
            }
            float hit=s.Hit(m,b,origin,dir,out bool head);
            if(nearest!=hit && !(Math.Abs(nearest-hit)<.001f))
                throw new Exception($"Hunter {kind} ray {j} expected {nearest}, got {hit}");
            if(float.IsPositiveInfinity(nearest)){misses++;continue;}
            float y=(origin+dir*nearest).y;
            if(head!=(y>(kind==AlienRules.Flyer ? 1.8f : 1.47f)*scale))
                throw new Exception($"Hunter {kind} ray {j} head classification at y {y}");
            if(head)heads++;else hits++;
        }
        if(misses==0 || heads==0 || hits==0)throw new Exception("Insufficient shot coverage");
        Console.WriteLine($"Hunter {kind} rays against full mesh passed, {heads} head, {hits} body, {misses} clear.");
    }

    private static void VerifyWings(Shape s)
    {
        var m=new Matrix4x4[MaxBones];var b=new Matrix4x4[MaxBones];
        for(int i=0;i<MaxBones;i++)m[i]=b[i]=Matrix4x4.identity;
        float width=0f;
        for(int side=0;side<2;side++)
        for(int frame=0;frame<64;frame++)
        for(int fold=0;fold<=4;fold++)
        {
            int start=Wings+side*WingBones;
            float dead=fold/4f;
            var chest=new Vector3(0,1.5f+.103f*Mathf.Sin(Mathf.PI*frame/32f+1.24f),-.05f);
            var wing=new Wing(chest,side==0 ? -1 : 1,Mathf.PI*frame/32f,1f,0f,dead);
            if(wing.Tip.y<.08f)throw new Exception("Flyer wing below ground");
            wing.Membranes(start,m,b);
            if(dead==0f)width=Math.Max(width,2f*Math.Abs(wing.Tip.x));
            if(dead==1f && (Math.Abs(wing.Tip.x)>2.8f || wing.Tip.y>.12f))
                throw new Exception("Flyer wing did not fold down");
            for(int i=start+6;i<start+12;i++)
            {
                // Verify the inverse transpose on the sheared membrane,
                // especially when its leading spar is folded back.
                for(int a=0;a<3;a++)
                for(int c=0;c<3;c++)
                {
                    float dot=m[i][0,a]*b[i][0,c]+m[i][1,a]*b[i][1,c]+m[i][2,a]*b[i][2,c];
                    if(!(Math.Abs(dot-(a==c?1f:0f))<.0001f))throw new Exception("Degenerate wing basis");
                }
            }
            if(fold!=0 || frame%8!=0)continue;
            var centre=(wing.Wrist+wing.Tip+wing.Outer)/3f;
            var normal=Vector3.Cross(wing.Tip-wing.Wrist,wing.Outer-wing.Wrist).normalized;
            foreach(float face in new[]{-1f,1f})
            {
                float range=s.Hit(m,b,centre+normal*face,-normal*face,out bool head);
                if(!(range>.9f && range<1.1f) || head)throw new Exception("Flyer membrane ray");
            }
        }
        if(width<8.5f || width>9.1f)throw new Exception("Flyer span "+width);
        Console.WriteLine($"Flyer wingbeat, fold and two-sided rays passed. Span {width:F2} m.");
    }
    internal static void CheckSurfaces()
    {
        static void Require(bool ok,string what)
        {
            if(!ok)throw new Exception("Hunter surface check failed for "+what);
        }
        Require(AlienRules.Size(0)==1f && AlienRules.Size(1)==1f && AlienRules.Size(2)==3f &&
            Math.Abs(AlienRules.Height(2)-3.3f)<.0001f && AlienRules.PoseRadius(2)==9f, "Burrower world size");
        Require(Detail(13*13,false,1)==0 && Detail(16*16,false,0)==0 &&
            Detail(17*17,false,0)==1 && Detail(15*15,false,1)==1, "near boundary");
        Require(Detail(51*51,false,1)==1 && Detail(51*51,false,2)==2 &&
            Detail(44*44,false,2)==1 && Detail(60*60,false,1)==2, "far boundary");
        Require(Detail(60*60,true,2)==0 && Detail(190*190,true,2)==1 &&
            Detail(320*320,true,1)==2,"5x scope");
        var transforms=new Matrix4x4[MaxBones];
        var bases=new Matrix4x4[MaxBones];
        for(int j=0;j<MaxBones;j++){
            float length=j<3 || (j>=12 && j%4==3) ? 1f : j<5 ? .42f : j<12 ? .15f : .43f;
            transforms[j]=Matrix4x4.identity;
            transforms[j].m03=j*.01f;
            transforms[j].m22=length;
            bases[j]=Matrix4x4.identity;
            bases[j].m22=1f/length;
        }
        for(int k=0;k<AlienRules.KindCount;k++){
            int previous=int.MaxValue;
            for(int lod=0;lod<3;lod++){
                var s=ModelFor(k,lod);
                int n=s.Points.Length, triangles=s.Indices.Length/3;
                Require(ReferenceEquals(s,ModelFor(k,lod)),"shared geometry");
                Require(s.Normals.Length==n && s.UV.Length==n && n<65535,"16-bit vertex streams");
                Require(s.Indices.Length%3==0 && triangles<previous,"detail budget");
                if(lod==0 && k==AlienRules.Flyer){
                    Require(triangles>20000 && triangles<70000,"flyer detail budget");
                    VerifyWings(s);
                }
                else if(lod==0){
                    int extra=s.ThroatFaces();
                    Require(k==2 ? extra==0 : extra is >0 and <3000,"caller throat geometry");
                    Require(triangles-extra==new[]{43736,29488,47672}[k],"original body outside caller throat");
                }
                if(lod==0)VerifyTrace(s,k);
                previous=triangles;
                var p=new Vector3[n];var d=new Vector3[n];
                s.Pose(transforms,bases,p,d);
                int eyes=0;
                for(int i=0;i<n;i++){
                    Require(float.IsFinite(p[i].sqrMagnitude) && Math.Abs(d[i].sqrMagnitude-1)<.00001f,"posed vertices and normals");
                    var u=s.UV[i];
                    Require(u.x>0 && u.y>0 && u.x<1 && u.y<1,"atlas bounds");
                    if(u.x>.75f && u.y>.75f)eyes++;
                }
                Require(eyes>0,"glowing eyes");
                for(int i=0;i<s.Indices.Length;i+=3){
                    int a=s.Indices[i],b=s.Indices[i+1],c=s.Indices[i+2];
                    var area=Vector3.Cross(p[b]-p[a],p[c]-p[a]);
                    Require(area.sqrMagnitude>1e-22f,"degenerate triangle");
                    if(Vector3.Dot(area,d[a]+d[b]+d[c])<=0)throw new Exception($"triangle winding {k}/{lod}/{i}");
                }
                // Timings are advisory. Warm the implementation first and use
                // the median batch so one busy CPU interval cannot dominate.
                const int repeats=40;
                var timings=new double[5];
                for(int j=0;j<20;j++)s.Pose(transforms,bases,p,d);
                var timer=new Stopwatch();
                long start=GC.GetAllocatedBytesForCurrentThread();
                for(int batch=0;batch<timings.Length;batch++){
                    timer.Restart();
                    for(int j=0;j<repeats;j++)s.Pose(transforms,bases,p,d);
                    timer.Stop();
                    timings[batch]=timer.Elapsed.TotalMilliseconds*1000/repeats;
                }
                long allocated=GC.GetAllocatedBytesForCurrentThread()-start;
                Array.Sort(timings);
                Require(allocated==0,"pose allocated "+allocated);
                Console.WriteLine($"Hunter {k}, level {lod}, {n} vertices, {triangles} triangles, {timings[2]:F0} us/pose, {allocated} B allocated");
            }
        }
    }
}

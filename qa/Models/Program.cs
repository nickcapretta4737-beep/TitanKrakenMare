using KrakenMare;
using System.Text.Json;
using UnityEngine;

var all=new List<object>();
float[] XYZ(Vector3 v)=>new[]{v.x,v.y,v.z};
// Test the actual meshes from the aiming eye in millimetres. Include every
// surface, so opaque glass, a moving slide or a rail can block the sight.
static Coating? FirstHit(WeaponShape model,Vector3 eye,Vector3 target)
{
    var ray=(target-eye).normalized;
    float nearest=float.PositiveInfinity;
    Coating? result=null;
    foreach(var piece in new[]{model.Body,model.Motion,model.Feed})
    for(int c=0;c<piece.I.Length;c++){
        var indices=piece.I[c];
        for(int i=0;i<indices.Count;i+=3){
            var a=piece.P[indices[i]]*1000;
            var ab=piece.P[indices[i+1]]*1000-a;
            var ac=piece.P[indices[i+2]]*1000-a;
            var p=Vector3.Cross(ray,ac);
            float det=Vector3.Dot(ab,p);
            if(Math.Abs(det)<1e-6f)continue;
            float u=Vector3.Dot(eye-a,p)/det;
            if(u<-.00001f || u>1.00001f)continue;
            var q=Vector3.Cross(eye-a,ab);
            float v=Vector3.Dot(ray,q)/det;
            if(v<-.00001f || u+v>1.00001f)continue;
            float d=Vector3.Dot(ac,q)/det;
            if(d>0 && d<nearest){nearest=d;result=(Coating)c;}
        }
    }
    return result;
}

static void CheckSight(WeaponShape model,Firearm id)
{
    var (depth,height,front)=id switch {
        Firearm.Sidearm=>(405,48.5f,-123), Firearm.SMG=>(205,78f,-253),
        Firearm.Pump=>(193,62.5f,-474), Firearm.Arc=>(405,67.5f,-146),
        Firearm.Storm=>(205,92f,-292), _=>throw new ArgumentOutOfRangeException()
    };
    foreach(int x in new[]{depth,depth==405?385:186}){
        var eye=new Vector3(x,height,0);
        if(FirstHit(model,eye,new(front,height,0)) is {} hit)
            throw new Exception($"{id} centre blocked by {hit} at eye X {x}");
        if(FirstHit(model,eye,new(front,height-4,0))!=Coating.Diode)
            throw new Exception($"{id} front insert hidden at eye X {x}");
    }
}

foreach(var id in Enum.GetValues<Firearm>()){
    var model=new WeaponShape(id);
    if(id!=Firearm.Rifle)CheckSight(model,id);
    var parts=new List<object>();
    int count=0;
    float[] muzzles={-.173f,-.340f,-.530f,-.840f,-.243f,-.405f};
    foreach(var piece in new[]{model.Body,model.Motion,model.Feed}){
        if(piece.P.Count==0 || piece.P.Count>65535 || piece.N.Count!=piece.P.Count)
            throw new Exception($"Vertex count on {id}");
        if(piece.N.Any(n=>!(Math.Abs(n.magnitude-1)<.0001f)))throw new Exception($"Invalid normal on {id}");
        if(piece.P.Any(v=>!(v.sqrMagnitude<1)))throw new Exception($"Invalid scale on {id}");
        for(int c=0;c<piece.I.Length;c++){
            var triangles=piece.I[c];if(triangles.Count==0)continue;
            count+=triangles.Count/3;
            for(int j=0;j<triangles.Count;j+=3){
                int a=triangles[j],b=triangles[j+1],d=triangles[j+2];
                var cross=Vector3.Cross((piece.P[b]-piece.P[a])*1000,(piece.P[d]-piece.P[a])*1000);
                if(!(cross.sqrMagnitude>.000001f) || Vector3.Dot(cross,piece.N[a])<=0)
                    throw new Exception($"Invalid triangle {id} {(Coating)c} {j} {piece.P[a]}");
            }
            if(args.Length==0)continue;
            var rgb=WeaponMetal.Surface[c];
            var map=triangles.Distinct().ToArray();
            var lookup=map.Select((index,n)=>(index,n)).ToDictionary(t=>t.index,t=>t.n);
            parts.Add(new{name=((Coating)c).ToString(),p=map.SelectMany(i=>XYZ(piece.P[i])),n=map.SelectMany(i=>XYZ(piece.N[i])),
                i=triangles.Select(i=>lookup[i]),color=new[]{(rgb.RGB>>16)/255f,((rgb.RGB>>8)&255)/255f,(rgb.RGB&255)/255f},
                metal=rgb.Metal,smooth=rgb.Gloss,glow=c==(int)Coating.Diode,texture=false});
        }
    }
    if(Math.Abs(model.Body.P.Min(p=>p.x)-muzzles[(int)id])>.0005f)throw new Exception($"Muzzle position {id}");
    if(count>16000)throw new Exception($"Triangle budget {id}");
    Console.WriteLine($"{id} {count} triangles, {model.Body.P.Count} body vertices");
    all.Add(new{parts});
}
if(args.Length>0)File.WriteAllText(args[0],JsonSerializer.Serialize(all));
Console.WriteLine("PASS six firearm meshes, five clear iron sights and visible front inserts, coordinates, normals, winding and muzzle locations.");

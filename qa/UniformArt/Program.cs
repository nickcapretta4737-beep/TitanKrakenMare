using KrakenMare;
using UnityEngine;
using static KrakenMare.AuroraUniformWeave;
using static KrakenMare.AuroraUniformPrint;

static void Check(bool yes,string detail){if(!yes)throw new InvalidOperationException(detail);}
var fill=Icon();
Check(fill.Length==IconSize*IconSize && fill[0].a==0 && fill[^1].a==0,"icon alpha");
Check(fill.Count(p=>p.a==255)>IconSize*IconSize/3 && fill.Count(p=>p.a is >0 and <255)>64,"stamp shape");
Check(fill.Count(p=>p.b>200 && p.g>160 && p.r<100)>40,"cooling marks");
Check(Tone(0,654,110,false)==9 && Tone(40,110,-24,true)==9,"regulators");
foreach(var packed in new[]{false,true}){
    var used=new HashSet<byte>();
    for(int y=0;y<850;y+=5)
    for(int x=0;x<320;x+=5)
    for(int z=-130;z<=150;z+=10){
        byte t=Tone(x,y,z,packed);
        Check(t==Tone(-x,y,z,packed) && t<12,"mirrored UV mismatch");
        used.Add(t);
    }
    Check(used.Count>=10,"insufficient colour contrast");
}
Vector3[] points={new(-.17f,.5f,.106f),new(.17f,.5f,.106f),new(.17f,.82f,.106f),new(-.17f,.82f,.106f)};
Vector2[] uv={new(0,0),new(1,0),new(1,1),new(0,1)};
int[] tris={0,1,2,0,2,3};
const int size=512;
var pixels=Project(points,uv,tris,size,false);
Check(pixels.SequenceEqual(Project(points,uv,new[]{0,2,1,0,3,2},size,false)),"UV winding");
Check(pixels.All(p=>p<12) && pixels.Count(p=>p>=AuroraMesh.Glow)>3000,"unexpected atlas");
var off=Project(points,uv.Select(v=>v*.5f+new Vector2(.25f,.25f)).ToArray(),tris,64,false);
Check(off[32*64+13]==1 && off[32*64+14]==off[32*64+16],"island fill");
var blank=Project(points,uv,new[]{0,0,1},16,false);
Check(blank.All(p=>p==1),"empty triangles");
if(args.Length==1){
    using var preview=File.Create(args[0]);
    for(int y=IconSize-1;y>=0;--y)for(int x=0;x<IconSize;x++){
        var p=fill[y*IconSize+x];
        preview.Write(new[]{p.r,p.g,p.b,p.a});
    }
}
Console.WriteLine("PASS Aurora Flow regulator, stamp, mirrored dye, winding, UV padding and degenerate triangles.");

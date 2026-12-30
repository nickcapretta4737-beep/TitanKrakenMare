using KrakenMare;
using static KrakenMare.SeaBasin;
if(!Source(0,128) || !Source(-96,268) || Source(1364,-1620) || Source(0,0) || Source(-736,-532) || Source(720,704) || Source(72,34) || Source(-1130,840)) throw new Exception("site coverage");
foreach(var n in new[] { -4096f,-2048.001f,2048f,float.PositiveInfinity,float.NegativeInfinity,float.NaN})
    if(Source(n,128) || Source(0,n)) throw new Exception("edge leak");
int total=0, first=-1;
for(int z=-2048;z<2048;z++)for(int x=-2048;x<2048;x++) {
    bool wet=Source(x,z);
    if(wet!=Source(x+.499f,z+.499f)||wet!=Source(x+.999f,z+.999f))throw new Exception("off by one");
    if(wet)total++;
    if(first<0&&wet&&x==0&&z>0)first=z;
}
Console.WriteLine($"Total {total}; closest wet column on +z is {first}");
if(total!=6502068)throw new Exception("Unexpected area");
OreCheck.Run();

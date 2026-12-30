using static KrakenMare.CategoryFiveProtection;

int total=0;
void Check(bool ok,string label)
{
    if(!ok) throw new Exception(label);
    total++;
}
void Near(float actual,float expected,string label) =>
    Check(Math.Abs(actual-expected)<.001f,$"{label}: got {actual}, expected {expected}");

Check(Protected(new LandingPadTaxiTile()),"taxi tile");
Check(Protected(new LandingPadTaxiThreshold()),"taxi threshold");
Check(Protected(new Waypoint()),"waypoint");
Check(!Protected(new LandingPadCenter()),"trading centre");
Check(!Protected(new Structure()),"ordinary device");
Check(Protected(new Cable{CableType=Cable.Type.heavy}),"heavy");
Check(Protected(new Cable{CableType=Cable.Type.superHeavy}),"superheavy");
Check(Protected(new Cable{CableNetwork=null}),"no network");
Check(Protected(new Cable{RupturedPrefab=false}),"no ruptured prefab");

var grid=GridController.World;
var wire=new Cable{CenterPosition=new(2.2f,1,1)};
var frame=new Frame();
Check(!Protected(wire),"exposed normal wire");
grid.Frames[new(10,10,10)]=frame;
Check(Protected(wire),"touches neighbouring sealed frame");
frame.CanAirPass=true; Check(!Protected(wire),"unsealed frame");
frame.CanAirPass=false; frame.IsBroken=true; Check(!Protected(wire),"broken frame");
frame.IsBroken=false; frame.DamageState.Brute=100; Check(!Protected(wire),"destroyed frame");
frame.DamageState.Brute=80; Check(Protected(wire),"worn but intact seal");
wire.CenterPosition=new(2.3f,1,1); Check(!Protected(wire),"outside seam");
wire.IsStraight=true; wire.StraightUnitLength=4;
wire.ThingTransformPosition=new(1.25f,1.25f,1.25f);
wire.GridBounds=new(){_gridsSmall=[new(0,0,0),new(5,0,0),new(10,0,0),new(15,0,0)]};
Check(!Protected(wire),"exposed end of long wire");
grid.Frames[new(30,10,10)]=frame;
Check(Protected(wire),"fully sealed run");
wire.ThingTransformRotation=new(){Turn=true};
Check(!Protected(wire),"rotated exposed end");
grid.Frames[new(10,10,30)]=frame;
Check(Protected(wire),"rotated covered run");
wire.StraightUnitLength=5; Check(!Protected(wire),"incomplete bounds");
grid.Frames.Clear();

var roller=new Door{PrefabName="CompositeRollCover",Position=new(1,1,0)};
grid.Faces[new(10,10,0)]=[roller];
wire=new(){ThingTransformPosition=new(1,1,0),CenterPosition=new(1,1,.2f)};
Check(Protected(wire),"closed roller");
roller.IsOpen=true; Check(!Protected(wire),"open roller");
roller.IsOpen=false; roller.IsBroken=true; Check(!Protected(wire),"broken roller");
roller.IsBroken=false; wire.ThingTransformPosition=new(1,1,.01f);
Check(!Protected(wire),"off backing plane");
wire.ThingTransformPosition=new(1.9f,1,0); Check(!Protected(wire),"beyond roller edge");

var mount=new LaunchMount{Position=new(-3,25,-1)};
var ground=VoxelTerrain.Samples;
Check(!Protected(mount),"unanchored");
ground[new(-4,24,-2)]=126f/255; Check(!Protected(mount),"sub-threshold voxels");
ground[new(-4,24,-2)]=127f/255; Check(Protected(mount),"live floor contact");
ground.Clear(); ground[new(-3,23,-1)]=1; Check(Protected(mount),"other footprint corner and lower sample");
Cell.Cabin=true; Check(!Protected(mount),"inside module");
Cell.Cabin=false; PlanetaryAtmosphereSimulation.Space=true; Check(!Protected(mount),"in space");
PlanetaryAtmosphereSimulation.Space=false;
ground.Clear();ground[new(-3,22,-1)]=1; Check(!Protected(mount),"below allowed contact");
ground[new(-2,24,-1)]=1; Check(!Protected(mount),"beside foot");

foreach(bool shell in new[]{true,false})
{
    var item=new Thing();
    var d=item.DamageState;
    Impact.wear.Clear(); Impact.step++;
    Impact.Hit(item,shell,1);
    Near(d.Total,shell?2.4f:3.2f,"one full load");
    Impact.Hit(item,shell,1); Check(d.Calls==1,"same step deduplicated");
    void Event(){for(int i=0;i<40;i++){Impact.step++; Impact.Hit(item,shell,1);}}
    Event();
    Near(d.Total,shell?35:45,"single storm limit");
    Impact.wear.Clear();Event(); Impact.wear.Clear();Event();
    Near(d.Total,80,"lifetime cap");
    d.MaxDamage=200; d.Brute=1; d.Other=158;
    Impact.wear.Clear();Event(); Near(d.Brute,2,"clip to remaining room"); Near(d.Other,158,"preserve other channels");
    int calls=d.Calls; d.Other=190; Impact.wear.Clear();Event();
    Check(d.Calls==calls && d.Total==192,"no repair above cap");
}
Console.WriteLine($"PASS {total} Category 5 supplemental protections and live wear assertions");

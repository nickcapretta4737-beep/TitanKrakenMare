using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Util;
using Jets = Assets.Scripts.Objects.Items.Jetpack.Emission;
using UnityEngine;
namespace KrakenMare;
internal class Test {
 static void Assert(bool ok,string test){if(!ok)throw new Exception(test);}
 public static void Main(){
  NetworkManager.NetworkRole=NetworkRole.Server; MoleHelper.Initialize(); GameManager.MainThreadId=0;
  var grid=GridController.World;
  var air=AtmosphericsController.World;
  Grid3 P(int i)=>new Grid3(10+i*20,90,10);
  const int length=16;
  for(int i=0;i<=length;i++) {grid.Open.Add(P(i));air.cells[P(i)]=new(){Grid=P(i)};}
  var fc=typeof(Inundation);
  var model=Activator.CreateInstance(fc,BindingFlags.Instance|BindingFlags.NonPublic,null,[grid],null);
  fc.GetField("current",BindingFlags.Static|BindingFlags.NonPublic).SetValue(null,model);
  var run=fc.GetMethod("Run",BindingFlags.Instance|BindingFlags.NonPublic);
  var unseal=fc.GetMethod("Unseal",BindingFlags.Static|BindingFlags.NonPublic);
  void Tick(int t){
   Titan.front=new Front(t,20);
   run.Invoke(model,[air,Titan.front]);
  }
  // 16 submerged cells. The final cell was never part of a room.
  for(int i=1;i<length;i++) {
   grid.RoomController.rooms.Add(P(i));
   unseal.Invoke(null,[grid.RoomController,new WorldGrid(P(i))]);
   grid.RoomController.rooms.Remove(P(i));
  }
  Tick(1);
  Assert(Inundation.PhysicalFlood(P(1)) && !Inundation.Wet(P(2)),"Entry must fill first");
  for(int t=2;t<25;t++) Tick(t);
  int filled=Enumerable.Range(1,length-1).Count(i=>Inundation.PhysicalFlood(P(i)) && air.cells[P(i)].Litres>0);
  Console.WriteLine($"Flood reached {Enumerable.Range(1,length).Count(i=>Inundation.Wet(P(i)))} cells, physically filled {filled} of {length-1} former room cells.");
  Assert(filled==length-1,"Long room should fill behind advancing front");
  Assert(Inundation.Wet(P(length)) && !Inundation.PhysicalFlood(P(length)) && air.cells[P(length)].Litres==0,"Dug channels stay virtual");
  double trapped=air.cells[P(13)].Litres;
  // Mid-subdivision the live octree can return a null child. Lose just the
  // upper sample so treating it as empty or probing lower would leak through.
  var tree=VoxelTerrain.Octree;
  tree.Missing=Vector3Int.FloorToInt(P(4).ToVector3())+Vector3Int.up+TerrainSystem.VoxelConstants.OriginOffsetInt;
  Tick(25);
  Assert(Inundation.Wet(P(3)) && !Inundation.Wet(P(4)) && !Inundation.Wet(P(13)) &&
      air.cells[P(13)].Litres==trapped,"Incomplete terrain cuts supply without interrupting adjacent cells");
  tree.Missing=null;
  for(int t=26;t<=40;t++)Tick(t);
  Assert(Inundation.PhysicalFlood(P(13)) && Inundation.Wet(P(length)),"Terrain recovery restores room markers without a new breach");
  trapped=air.cells[P(13)].Litres;
  grid.RoomController.rooms.Add(P(4)); Tick(41);
  Assert(!Inundation.Wet(P(13)) && !Inundation.PhysicalFlood(P(13)) && air.cells[P(13)].Litres==trapped,"Bulkhead stops replenishment");
  Assert(Math.Abs(PlanetaryAtmosphereSimulation.displaced+air.cells.Values.Sum(a=>a.GasMixture.GetTotalMolesGasses.ToDouble())-(length+1)*300)<1e-4,"Displaced gas accounted");
  Inundation.Reset();
  Assert(!Inundation.Wet(P(1))&&!Inundation.PhysicalFlood(P(1)),"World unload");
  tree.Leaf.IsModified=false;
  Assert(Sea.AirAt(P(1).ToVector3())==null,"Missing partner is unavailable");
  tree.Leaf.PartnerNode=new TerrainSystem.PartnerNode(0,0,0);
  VoxelTerrain.ReadOnlyOctree.Leaf.Density=255;
  Assert(Sea.AirAt(P(1).ToVector3())==false,"Unmodified terrain reads the original density");
  tree.Leaf.IsModified=true;
  Assert(Sea.AirAt(P(1).ToVector3())==true,"Excavation overrides original density");
  CheckFloodWork();
  Vector3 Drag(Vector3 v,Jets jets,float eff=1f)=>JetpackOcean.DragVelocity(v,Vector3.forward,Vector3.right,jets,eff);
  bool Near(float a,float b)=>Math.Abs(a-b)<.0001f;
  Assert(Near(Drag(new(0,0,6),Jets.Backward).z,2.4f),"60% relief at 6 m/s");
  Assert(Near(Drag(new(0,0,10),Jets.Backward).z,10f),"Full drag at 10 m/s");
  Assert(Near(Drag(new(0,0,-5),Jets.Backward).z,-5f),"Braking drag preserved");
  Assert(Near(Drag(new(1,0,4),Jets.Backward).x,1f),"Cross-drift drag preserved");
  Assert(Near(Drag(new(0,4,0),Jets.Down,.5f).y,2.8f),"Vertical efficiency");
  Assert(Near(Drag(new(0,-1,0),0).y,-1f),"Idle drag preserved");
  float speed=0;
  for(int i=0;i<300;i++)speed+=.02f*(-1.354293f+SlowSink.Vertical(speed,-1.354293f));
  Assert(Math.Abs(speed+.219f)<.001f,"Idle sink rate");
  Console.WriteLine($"Jetpack and drag checks passed, idle vertical speed {speed:F4} m/s.");
  new Visuals().CheckWaterViews();
  Console.WriteLine("Ocean checks passed.");
 }
 static void CheckFloodWork()
 {
  var fc=typeof(Inundation);
  Action<AtmosphericsController,Front> Start(int rise)
  {
   Titan.Rise=rise;
   GridController.Rings=GridController.Checks=Sea.Shafts=0;
   var grid=GridController.World=new GridController();
   var model=Activator.CreateInstance(fc,BindingFlags.Instance|BindingFlags.NonPublic,null,[grid],null);
   fc.GetField("current",BindingFlags.Static|BindingFlags.NonPublic).SetValue(null,model);
   return fc.GetMethod("Run",BindingFlags.Instance|BindingFlags.NonPublic)
    .CreateDelegate<Action<AtmosphericsController,Front>>(model);
  }
  var air=AtmosphericsController.World;
  var run=Start(0);
  // Normal Titan's 26 m landing pad. Check both layers straddling the deck.
  for(int x=0;x<24;x++)for(int z=0;z<24;z++)
   foreach(int y in new[]{250,270})Inundation.Notice(new Grid3(x*20+10,y,z*20+10));
  for(int i=1;i<=20;i++)run(air,new Front(i,20.9f));
  Console.WriteLine($"Dry deck (1,152 edits): {GridController.Rings} neighbour rings, {GridController.Checks} atmosphere probes.");
  Assert(GridController.Rings==0 && GridController.Checks==0,"No flood retries on the dry landing pad");

  // The first ring below a dry edit still reaches a marginal shoreline.
  var shore=new Grid3(30,210,10);
  foreach(int rise in new[]{0,20})
  {
   run=Start(rise);
   GridController.World.Open.Add(shore);
   GridController.World.Open.Add(shore+Grid3.West);
   Inundation.Notice(shore+Grid3.Up);
   run(air,new Front(1,20.9f+rise));
   Assert(Inundation.Wet(shore),"Neighbour just below the high-water mark is still admitted");
  }
  var deepCell=new Grid3(30,390,10);
  GridController.World.Open.Add(deepCell);
  GridController.World.Open.Add(deepCell+Grid3.West);
  Inundation.Notice(deepCell+Grid3.Up);
  run(air,new Front(2,40.9f));
  Assert(Inundation.Wet(deepCell),"Deep map retains the 41 m ring");

  // A wide connected cut past the retry period, open sea at x=10.
  run=Start(0);
  const int size=32;
  for(int x=0;x<size;x++)for(int z=0;z<size;z++)
  {
   var g=new Grid3(10+x*20,90,10+z*20);
   GridController.World.Open.Add(g);
   if(x==1)Inundation.Notice(g);
  }
  for(int i=1;i<=size;i++)run(air,new Front(i,20));
  int filled=GridController.World.Open.Count(g=>Inundation.Wet(g));
  Assert(filled==size*(size-1),"Every connected inland cell reached");
  GridController.Checks=Sea.Shafts=0;
  run(air,new Front(size+1,20));
  Console.WriteLine($"Flood pass ({filled} wet cells): {GridController.Checks} atmosphere probes, {Sea.Shafts} shaft tests.");
  Assert(Sea.Shafts==size*size,"One shaft test per open cell during each solver pass");
  GridController.World.Dam.UnionWith(GridController.World.Open.Where(g=>g.x==10).Select(g=>g.Middle(g+Grid3.East)));
  run(air,new Front(size+2,20));
  Assert(!GridController.World.Open.Any(g=>Inundation.Wet(g)),"Next pass sees freshly installed barriers");
  Inundation.Reset();
  Titan.Rise=0;
 }
}

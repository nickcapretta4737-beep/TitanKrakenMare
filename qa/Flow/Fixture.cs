using Assets.Scripts.Util;
using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using UnityEngine;
namespace KrakenMare;
internal class Test {
 public static void Main() {
  NetworkManager.NetworkRole=NetworkRole.Server; MoleHelper.Initialize(); GameManager.MainThreadId=0;
  var grid=GridController.World;
  var air=AtmosphericsController.World;
  Grid3 P(int i)=>new Grid3(10+i*20,90,10);
  for(int i=0;i<=8;i++) {grid.Open.Add(P(i));air.cells[P(i)]=new();}
  var fc=typeof(Inundation);
  var model=Activator.CreateInstance(fc,BindingFlags.Instance|BindingFlags.NonPublic,null,[grid],null);
  fc.GetField("current",BindingFlags.Static|BindingFlags.NonPublic).SetValue(null,model);
  var run=fc.GetMethod("Run",BindingFlags.Instance|BindingFlags.NonPublic);
  void Tick(int t) {
   var f=new Front(t,20);
   Titan.front=f;
   run.Invoke(model,[air,f]);
   if(t==1 && Inundation.Wet(P(1)) || t==11 && !Inundation.Wet(P(8)) || t==14 && Inundation.Wet(P(1)))
    throw new Exception($"Incorrect propagation after dam change at {t}");
   Console.WriteLine(t+" wet="+string.Concat(Enumerable.Range(0,9).Select(i=>Inundation.Wet(P(i))?"#":"."))+" litres="+string.Join(",",Enumerable.Range(1,8).Select(i=>air.cells[P(i)].Litres.ToString("F0")))+" displaced="+PlanetaryAtmosphereSimulation.displaced);
  }
  Console.WriteLine("Test cell: "+new WorldGrid(P(1)).Value.x+", "+new WorldGrid(P(1)).Value.y+", "+new WorldGrid(P(1)).Value.z);
  var dam=P(1).Middle(P(0));
  grid.Dam.Add(dam); Inundation.Notice(P(1)); Tick(1);
  grid.Dam.Clear();Inundation.Notice(P(1));for(int t=2;t<12;t++)Tick(t);
  grid.Dam.Add(dam);for(int t=12;t<15;t++)Tick(t);
  grid.Dam.Clear();Inundation.Notice(P(1)); Tick(15);
  grid.RoomController.rooms.Add(P(3)); Tick(16); Tick(17); Tick(18);
  double mass=PlanetaryAtmosphereSimulation.displaced+air.cells.Values.Sum(a=>a.GasMixture.GetTotalMolesGasses.ToDouble());
  if(!Inundation.Wet(P(1)) || !Inundation.Wet(P(2)) || Inundation.Wet(P(3)) || Inundation.Wet(P(8)) ||
      Math.Abs(mass-2700)>1e-4 || air.cells.Values.Any(a=>a.Litres>0))
   throw new Exception("Flood crossed a sealed room, created physical liquid in a tunnel or changed total gas.");
  Console.WriteLine($"PASS resealed passage and mass conservation, {mass} mol.");
 }
}



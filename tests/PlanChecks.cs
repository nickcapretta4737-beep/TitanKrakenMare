using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using static KrakenMare.SitesPlan;

namespace KrakenMare;

internal static class PlanChecks
{
    internal static void Check()
    {
        static void Assert(bool condition, string what)
        {
            if(!condition) throw new Exception("Blackwater HQ check failed for "+what);
        }
        var bays=SitesHeadquarters.Bays.SelectMany((row,r) =>
            row.Select((kind,c)=>(x:2*c-8,z:6-2*r,kind))).Where(t=>t.kind!='.').ToList();
        Assert(bays.Count==49 && bays.Count(b=>b.kind=='#')==24 && bays.Count(b=>b.kind=='x')==11,"footprint");
        var plan=Layout(1,20);
        bool Frame(int x,int z,int y=-1) => plan.Any(p=>p.X==x && p.Y==y && p.Z==z && p.Id=="StructureFrame");
        bool Face(int x,int y,int z) => plan.Any(p=>p.X==x && p.Y==y && p.Z==z &&
            (p.Id=="StructureWallIron" || p.Id=="StructureReinforcedWallPaddedWindowThin" || p.Id=="StructureAirlock") && p.Stage<0);
        bool Wreck(int x,int z) => plan.Any(p=>p.X==x && p.Z==z && p.Y==-1 && p.Id=="StructureFrame" && p.Broken);
        foreach(var b in bays){
            var floor=plan.Single(p=>p.X==b.x&&p.Z==b.z&&p.Y==-1&&p.Id=="StructureFrame");
            Assert(floor.Broken==(b.kind!='#') && floor.Stage==(b.kind=='#'?2:b.kind=='*'?1:0),"frame condition "+b);
        }
        int skirt=0;
        for(int x=-14;x<=14;x+=2)
        for(int z=-14;z<=14;z+=2){
            if(bays.Any(b=>b.x==x&&b.z==z))continue;
            bool required=bays.Any(b=>Math.Abs(x-b.x)<=4&&Math.Abs(z-b.z)<=4);
            if(required)skirt++;
            bool collapsed=(x,z) is (-12,2) or (-8,8) or (10,-6) or (10,4);
            Assert(Frame(x,z)==required && Wreck(x,z)==collapsed,"deck "+(x,z));
        }
        Assert(skirt==84,"apron size");
        Assert(plan.Count(p=>p.Broken && p.Id=="StructureFrame" && p.Y==-1)==29,"scrappable deck wrecks");
        foreach(var p in plan.Where(p=>p.Id=="StructureRailing")){
            int x=(int)p.X,z=(int)p.Z;
            Assert(Frame(x+1,z)||Frame(x-1,z)||Frame(x,z-1)||Frame(x,z+1),"unsupported railing "+(x,z));
        }
        Assert(Frame(-2,-12) && !plan.Any(p=>p.X==-2 && p.Z==-13 && p.Id=="StructureRailing") &&
            plan.Any(p=>p.X==0 && p.Z==-13 && p.Id=="StructureLadder"),"clear dock beside sea ladder");
        foreach(int rise in new[]{0,20}){
            var bridge=SitesBridgePlan.Layout(rise);
            var hq=Locations[1];
            var station=Layout(1,rise);
            int deck=hq.Deck+rise;
            Assert((hq.X,hq.Z,hq.Deck,hq.Ground,hq.DeepGround)==(7,71,26,12,16),"landing bay survey");
            foreach(var (x,z,oldFoot,deepFoot) in new[]{(-8,0,14,28),(8,0,16,36),(-4,6,14,26),
                (4,6,16,30),(-2,-8,16,36),(2,-8,18,36)}){
                int bottom=rise==0?oldFoot:deepFoot;
                var ys=station.Where(p=>p.Id=="StructureFrame" && p.X==x && p.Z==z && p.Y<0)
                    .Select(p=>p.Y+deck).OrderBy(y=>y);
                Assert(ys.SequenceEqual(Enumerable.Range(0,(deck-bottom)/2).Select(i=>bottom+1+2f*i)),
                    "continuous pile to surveyed bed "+(x,z,rise));
            }
            var spine=bridge.Where(p=>p.Id=="StructureFrame" && p.X==-2 && p.Y==-1).ToArray();
            Assert(spine.Length==16 && spine.First().Z+hq.Z==57 && spine.Last().Z+hq.Z==21 &&
                spine.All(p=>p.X+hq.X==5) && spine.Last().Stage==2 && deck==26+rise,
                "38 m bridge level with Kraken Landing");
            Assert(bridge.All(p=>p.Z+hq.Z is >=21 and <=57 and not (>46 and <52)),
                "approach clears landing rows and leaves the six metre gap open");
            Assert(spine.Count(p=>p.Broken)==2 && spine.All(p=>p.Broken==(p.Z+hq.Z is 45 or 53)),
                "scrappable bridge lips");
            foreach(var (north,foot) in new[]{(35,22),(43,18),(55,18)}){
                var ys=bridge.Where(p=>p.Id=="StructureFrame" && p.X==-2 && p.Z+hq.Z==north)
                    .Select(p=>p.Y+deck).OrderBy(y=>y);
                Assert(ys.SequenceEqual(Enumerable.Range(0,(26-foot)/2).Select(i=>foot+rise+1+2f*i)),
                    "bridge support "+(north,rise));
            }
            bool WreckSite(string id,float x,float y,float z) =>
                SitesHeadquarters.IsWreckSite(id,x,y,z,rise);
            Assert(spine.All(p=>p.Broken==WreckSite(p.Id,hq.X+p.X,deck+p.Y,hq.Z+p.Z)) &&
                station.Where(p=>p.Broken && p.Id!="StructurePipeStraight").All(p=>WreckSite(p.Id,hq.X+p.X,deck+p.Y,hq.Z+p.Z)) &&
                !WreckSite("StructureActiveVent",hq.X-1,deck+1,hq.Z-8.5f) &&
                WreckSite("StructureGrowLight",13.5f,deck+1.5f,76),"new world join wrecks");
            Assert(new[]{101,113,179,189}.All(z=>WreckSite("StructureFrame",-97,23+rise,z)) &&
                WreckSite("StructureFrame",-95,23+rise,269) &&
                WreckSite("StructureGrowLight",-88.5f,25.5f+rise,274) &&
                WreckSite("StructureCompositeWindow",-86,25+rise,277) &&
                WreckSite("StructureCompositeWindow",-87,26+rise,277),"old world join wrecks");
            Assert(!WreckSite("StructureFrame",5,23+rise,45) && !WreckSite("StructureFrame",-97,23+rise,53) &&
                !WreckSite("StructureFrame",5,25+rise,101) && !WreckSite("StructureFrame",-97,25+rise,101),
                "join recovery limited to the matching site and deck");
            var mesh=bridge.Where(p=>p.Id=="StructureCompositeFloorGrating").ToArray();
            Assert(mesh.Length==6 && mesh.All(p=>p.Pitch==-90 && p.Y==0 && p.X==-2 &&
                spine.Any(s=>s.Z==p.Z && !s.Broken && s.Stage==0)),"walkable grates on open steel");
            var ladders=bridge.Where(p=>p.Id=="StructureLadder").ToArray();
            Assert(ladders.Length==7 && ladders.Count(p=>p.X+hq.X==4 && p.Z+hq.Z==43 && p.Y>=-5)==3 &&
                ladders.Count(p=>p.X+hq.X==6 && p.Z+hq.Z==55 && p.Y>=-7)==4 &&
                bridge.Count(p=>p.Id=="StructureSign2x1")==3,"rescue ladders and refuge signs");
            Assert(bridge.All(p=>p.Y+hq.Deck+rise>=3) &&
                bridge.Select(p=>(p.X,p.Y,p.Z)).Distinct().Count()==bridge.Count,"clear bridge pivots");
        }
        Assert(plan.Count(p=>p.Id=="StructureAirlock" && p.Stage<0 && !p.Broken)==2 &&
            plan.Count(p=>p.Id=="StructureActiveVent")==2 &&
            plan.Count(p=>p.Id=="StructurePassiveVent" && !p.Broken)==2 &&
            plan.Single(p=>p.Id=="StructureConsole").Stage==0 &&
            SitesHeadquarters.AirlockBoard=="CircuitboardAdvAirlockControl","advanced lock");
        Assert(Cargo(1).Single(c=>c.Id=="ItemKitPipe").Quantity==2 &&
            Cargo(1).Single(c=>c.Id=="ItemActiveVent").Quantity==1,"airlock repair stock");
        foreach(int side in new[]{-1,1}){
            string color=side<0?"Blue":"Orange";
            var line=plan.Where(p=>p.Color==color && p.Id is "StructurePipeStraight" or "StructurePipeCorner"
                or "StructureActiveVent" or "StructurePassiveVent").ToArray();
            var active=line.Single(p=>p.Id=="StructureActiveVent");
            var passive=line.Single(p=>p.Id=="StructurePassiveVent");
            Assert(active.X==side && active.Yaw==(side<0?90:270) && active.Broken==(side>0) &&
                passive.Yaw==0 && (passive.X,passive.Y,passive.Z)==(side<0?(-2f,1.5f,-7f):(2f,1f,-9f)),
                color+" chamber and return faces");
            Assert(line.Count(p=>p.Broken && p.Id=="StructurePipeStraight")==1 &&
                line.All(p=>!plan.Any(c=>c.Id.StartsWith("StructureCable") && (c.X,c.Y,c.Z)==(p.X,p.Y,p.Z))),
                color+" rupture clear of cabling");
            CheckCircuit(line);
        }
        const string burnt="StructureCableStraightHBurnt";
        Assert(plan.Count(p=>p.Id=="StructureKrakenRod")==1,"retain the HQ lightning rod");
        Assert(plan.All(p=>p.Id is not ("StructureWindTurbine" or "StructureWeatherStation") &&
            !p.Id.Contains("Dish")),"HQ requires new generators and weather equipment");
        Assert(plan.Count(p=>p.Id==burnt)==6 && Cargo(1).Single(c=>c.Id=="ItemCableCoilHeavy").Quantity>=6,"repair supply");
        foreach(int side in new[]{-1,1}){
            Assert(Frame(10*side,0),"vacant turbine mounting bay");
            foreach(float z in new[]{-1.5f,-2,-2.5f,-3,-3.5f})
                Assert(plan.Any(p=>p.X==side*10&&p.Z==z&&p.Y==0&&p.Id==(z==-2.5f?burnt:"StructureCableStraightH")),"turbine feed");
            Assert(plan.Any(p=>p.Id==burnt&&p.X==side*8&&p.Z==-6) &&
                plan.Any(p=>p.Id==burnt&&p.X==side*4.5f&&p.Z==-8),"burnt return path");
        }
        // SitesGarden checks the deck for obstructions before adding the enclosure.
        var garden=SitesHeadquarters.Nursery;
        Part Surface(int x,int y,int z) => garden.Single(p=>p.X==x && p.Y==y && p.Z==z);
        Assert(!plan.Any(p=>p.X>=5 && p.X<=9 && p.Z>=5 && p.Z<=9 && p.Y>=0 && p.Y<=3),
            "nursery clearance before placement");
        foreach(var (x,z) in new[]{(6,6),(8,6),(6,8),(8,8)}){
            var floor=plan.Single(p=>p.Id=="StructureFrame" && p.X==x && p.Y==-1 && p.Z==z);
            var roof=Surface(x,2,z);
            Assert(!floor.Broken && floor.Stage>=2 && roof.Pitch==-90 && roof.Stage<0 && !roof.Unfinished &&
                !roof.Broken && roof.Id=="StructureWallIron","nursery floor and roof "+(x,z));
        }
        foreach(var (x,z) in new[]{(5,8),(9,6),(9,8),(6,5),(8,5),(6,9),(8,9)}){
            var panel=Surface(x,1,z);
            Assert(panel.Stage<0 && !panel.Unfinished && !panel.Broken && panel.Pitch==0 && panel.Id=="StructureWallIron",
                "nursery perimeter "+(x,z));
        }
        Assert(garden.All(p=>!p.Id.Contains("Window") && !p.Id.Contains("Door") && !p.Id.Contains("Hatch")),
            "windowless indoor nursery");
        Assert(Frame(4,6) && !Wreck(4,6) && Wreck(2,4) && Surface(4,2,6).Stage==0 &&
            !plan.Concat(garden).Any(p=>p.X>=3 && p.X<=5 && p.Y==1 && p.Z==6),"open passage from bridge");
        var reserve=SitesHeadquarters.SeedLockers;
        Assert(reserve.Length==2 && reserve.Select(p=>p.X).SequenceEqual(new[]{7.5f,8.5f}) &&
            reserve.All(p=>p.Id==Locker && p.Z==8.5f && p.Y==0 && p.Yaw==180),"seed lockers facing the aisle");
        Assert(Locker=="StructureLockerSmall" && Face(2,1,-9) && Frame(2,-10) &&
            plan.Count(p=>p.Id==Locker && p.Z==-9.5f && p.Y==0 && p.Yaw==180)==2,"backed entry lockers");
        Assert(plan.Count(p=>p.Id==Locker)*4>=Cargo(1).Length,"HQ locker capacity");
        foreach(var site in new[]{0,2})
        foreach(int rise in new[]{0,20})
        {
            var origin=Locations[site];
            var ruins=Layout(site,rise);
            Assert(Cargo(site).Length==0 && ruins.Count(p=>p.Y==-1)>=25 &&
                ruins.All(p=>p.Id=="StructureFrame" && p.Broken && p.Stage is 0 or 1 &&
                    IsOutpostWreck(p.Id,origin.X+p.X,origin.Deck+rise+p.Y,origin.Z+p.Z,rise)),
                "wrecked outpost with no working gear or loot "+site);
        }
        var crops=SitesHeadquarters.NurseryCrops;
        var packets=SitesHeadquarters.SeedPackets;
        Assert(packets.Length==reserve.Length && packets[0].Length==3 && packets[1].Length==2 &&
            packets.SelectMany(row=>row).Distinct().Count()==5 &&
            new[]{"SeedBag_Potato","SeedBag_Soybean","SeedBag_Wheet"}.All(id=>packets[0].Contains(id)) &&
            crops.All(c=>packets.Any(row=>row.Contains(c.Id))),"staples in A and two extra varieties in B");
        Assert(crops.Length==6 && crops.Select(c=>c.Id).Distinct().Count()==5 &&
            crops.Select(c=>(c.X,c.Z)).Distinct().Count()==6 &&
            crops.All(c=>(c.X is 6 or 6.5f or 7) && (c.Z is 5.5f or 6)),"six trays with clear aisles");
        var wet=crops.Select(c=>new Part("StructureHydroponicsTray",c.X,0,c.Z,"White",SitesHeadquarters.TrayYaw))
            .Concat(SitesHeadquarters.Irrigation).ToArray();
        Assert(wet.Count(p=>p.Id=="StructureLiquidTankStorage")==1 && wet.All(p=>p.Y==0 && p.Z<=6),
            "one canister inlet clear of the locker aisle");
        CheckCircuit(wet);
        var lamp=garden.Single(p=>p.Id=="StructureGrowLight");
        Assert(lamp.Broken && lamp.Pitch==0 && lamp.Yaw==0 && lamp.X==6.5f && lamp.Y==1.5f && lamp.Z==5 &&
            Surface(6,1,5).Yaw==180 && garden.Count(p=>p.Broken)==1,"broken lamp facing in from south wall");
        Assert(garden.Any(p=>p.Id=="StructureActiveVent") && garden.Any(p=>p.Id=="StructureGasSensor"),
            "nursery equipment");
        int missing=0;
        foreach(var bay in new[]{(0,-8),(0,-6),(-2,-6),(0,-4),(-2,-4)}){
            var (x,z)=bay;
            Assert(Face(x,2,z)&&plan.Any(p=>p.X==x&&p.Y==-1&&p.Z==z&&p.Stage==2),"roof or floor");
            foreach(var (i,j) in new[]{(1,0),(-1,0),(0,1),(0,-1)}){
                if(!new[]{(0,-8),(0,-6),(-2,-6),(0,-4),(-2,-4)}.Contains((x+2*i,z+2*j))&&!Face(x+i,1,z+j)){
                    Assert(x+i==0&&z+j==-3,"unexpected hull opening");
                    missing++;
                }
            }
        }
        Assert(missing==1&&Face(-3,1,4),"salvage patch");
        Console.WriteLine($"Blackwater HQ passed. {plan.Count} parts, {bays.Count} bays, {skirt} platform positions, {plan.Count(p=>p.Id=="StructureRailing")} rails, two severed feeds, one breach in refuge.");
    }

    // Use the local socket axes of the stock prefabs. Every port must face a
    // reciprocal socket half a metre away, including the two replaceable pipes.
    private static void CheckCircuit(Part[] parts)
    {
        var x=Vector3.UnitX;
        var y=Vector3.UnitY;
        var z=Vector3.UnitZ;
        var ports=new Dictionary<Vector3,Vector3[]>();
        foreach(var p in parts)
        {
            Vector3[] local=p.Id switch {
                "StructureHydroponicsTray" or "StructurePipeStraight" => new[]{-z,z},
                "StructurePipeCorner" or "StructureInsulatedPipeLiquidCorner" => new[]{-x,-z},
                "StructureInsulatedPipeLiquidTJunction" => new[]{-x,-z,z},
                "StructureLiquidTankStorage" => new[]{z},
                "StructureActiveVent" or "StructurePassiveVent" => new[]{-y},
                _ => throw new Exception("Unknown plumbing part "+p.Id)
            };
            const float rad=MathF.PI/180;
            var rotation=Quaternion.CreateFromYawPitchRoll(p.Yaw*rad,p.Pitch*rad,p.Roll*rad);
            var cell=new Vector3(p.X,p.Y,p.Z)*2;
            ports.Add(cell,local.Select(axis=>{
                var d=Vector3.Transform(axis,rotation);
                return cell+new Vector3(MathF.Round(d.X),MathF.Round(d.Y),MathF.Round(d.Z));
            }).ToArray());
        }
        var seen=new HashSet<Vector3>();
        var queue=new Queue<Vector3>();
        queue.Enqueue(ports.Keys.First());
        while(queue.TryDequeue(out var cell)){
            if(!seen.Add(cell))continue;
            foreach(var adjacent in ports[cell]){
                if(!ports.TryGetValue(adjacent,out var ends) || !ends.Contains(cell))
                    throw new Exception($"Unmatched port from {cell/2} to {adjacent/2}");
                queue.Enqueue(adjacent);
            }
        }
        if(seen.Count!=parts.Length)throw new Exception("Disconnected Blackwater plumbing");
    }
}

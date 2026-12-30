namespace KrakenMare;

internal sealed partial class WindInfill
{
    private const int Seed=2026;
    private const VoxelNodeType Soil=VoxelNodeType.Macro|VoxelNodeType.Dirt;
    private static int assertions;
    private static void Check(bool ok,string name)
    {
        if(!ok)throw new Exception("FAIL "+name);
        assertions++;
    }

    private static Sample Cut(Vector3Int p,byte before=0,byte target=255,VoxelNodeType material=Soil)
    {
        VoxelTerrain.Octree.Leaves[p+VoxelConstants.OriginOffsetInt]=new Node{Density=before,NodeType=material};
        return new Sample(p,before,target,material);
    }

    private static void Prepare(Front f)
    {
        Reset();
        surveyed.Clear();
        Titan.Current=f;
        VoxelTerrain.Octree=new();
        VoxelTerrain.Writes.Clear();
        Vein.Mineral=null;
    }

    private static void CheckWeather(Front f)
    {
        Prepare(f);
        var point=f.InCyclone ? new Vector3Int((int)f.EyeX,64,(int)f.EyeZ) : new Vector3Int(0,64,0);
        var sample=Cut(point);
        surveyed.Enqueue(sample);
        Tick(f);
        Check(active!=null && VoxelTerrain.Writes.Count==0,f.Name+" starts without banked credit");
        var same=active;
        for(int i=1;i<=8 && VoxelTerrain.Writes.Count==0;i++)
            Tick(Titan.Current=new Front(f.Seconds+.125*i,Seed));
        Check(active==same && VoxelTerrain.Writes.Count==1 && VoxelTerrain.Writes[0]==(point,true),
            f.Name+" restores one queued sample with the same worker");
        var live=VoxelTerrain.GetNodeInfoWorldSpace(point);
        Check(live.Density==sample.Target && live.NodeType==sample.Material && !depositing,
            f.Name+" writes authored density and material");
        // Rewind to this storm's own warning, preserving the storm ID.
        Front warning=new(f.Seconds-f.StormAge-60,Seed);
        sample=Cut(point);
        Titan.Current=warning;
        Check(warning.Mode==1 && warning.StormSeed==f.StormSeed && !same.AddMissingSoil(sample),
            f.Name+" same-seed warning blocks a pending write");
        Tick(warning);
        Check(active==null && VoxelTerrain.Writes.Count==1,f.Name+" warning retires worker");
    }

    private static void CheckFinalGuard(Front storm)
    {
        Prepare(storm);
        Tick(storm);
        var model=active;
        Vector3Int p=new(0,64,0);
        var soil=Cut(p);
        var leaf=VoxelTerrain.GetNodeInfoWorldSpace(p);
        void Denied(string name,Sample sample)
        {
            Check(!model.AddMissingSoil(sample) && VoxelTerrain.Writes.Count==0 && model.dirtyChunks.Count==0,
                name+" cannot write or reserve chunk");
        }
        Titan.Current=new Front(storm.Seconds,Seed+1);
        Check(Titan.Current.StormSeed!=storm.StormSeed && Titan.Current.InfillRate>0,"alternate storm is also windy");
        Denied("new storm seed",soil);
        Titan.Current=storm;
        Titan.Available=false;Denied("unloaded world",soil);Titan.Available=true;
        NetworkManager.IsClient=true;Denied("client",soil);NetworkManager.IsClient=false;
        GameManager.RunSimulation=false;Denied("no simulation",soil);GameManager.RunSimulation=true;
        model.cancelled=true;Denied("cancelled survey",soil);model.cancelled=false;
        GridController.World=new();Denied("new grid",soil);GridController.World=model.world;
        VoxelTerrain.Octree=new();Denied("new octree",soil);VoxelTerrain.Octree=model.terrain;
        leaf.IsModified=false;Denied("untouched node",soil);leaf.IsModified=true;
        leaf.Density=1;Denied("stale density",soil);leaf.Density=0;
        Vein.Mineral=p;Denied("active vein",soil);Vein.Mineral=null;
        Denied("seabed",Cut(new(0,5,128)));
        Denied("drained ocean column",Cut(new(0,64,128)));
        Denied("invalid original ore",new Sample(p,0,255,VoxelNodeType.Macro|VoxelNodeType.Iron));
        leaf.NodeType=VoxelNodeType.Iron;leaf.Density=32;
        Denied("live mineral residue",new Sample(p,32,255,Soil));
        leaf.NodeType=Soil;leaf.Density=0;
        Denied("submerged ground",Cut(new(1,5,1)));
        Denied("already at authored density",new Sample(p,0,0,Soil));
        var partial=Cut(new(3,64,0),32,150);
        var branch=VoxelTerrain.GetNodeInfoWorldSpace(partial.Point);
        branch.Parent=new Node{Children=[branch,new Node{Children=[new Node()]}]};
        Denied("merge would flatten neighboring detail",partial);
        Check(model.AddMissingSoil(soil) && model.AddMissingSoil(Cut(new(7,64,1))) &&
            model.AddMissingSoil(Cut(new(8,64,1))) && model.AddMissingSoil(Cut(new(-1,64,1))) &&
            VoxelTerrain.Writes.Select(w=>w.Dirty).SequenceEqual([true,false,true,true]),
            "first successful edit per aligned chunk invalidates the mesh");
        Tick(Titan.Current=new Front(storm.Seconds+.1,Seed));
        Check(model.AddMissingSoil(Cut(new(4,64,1))) && VoxelTerrain.Writes.Last().Dirty,
            "chunk invalidation resets on the next tick");
        Tick(Titan.Current=new Front(storm.Seconds,Seed+1));
        Check(active!=null && active!=model && active.storm==Titan.Current.StormSeed,"new storm replaces worker");
    }

    internal static void Main()
    {
        // Select a fully developed example of each kind from the real
        // forecast. Keep the cyclone close to the central part of its path.
        var fronts=new Front[12];
        for(int t=0;t<24*1200;t++){
            var f=new Front(t,Seed);
            if(f.Mode!=2 || (f.InCyclone && Math.Abs(f.StormAge-250)>1))continue;
            if(fronts[f.Kind].Mode==0 || f.Wind>fronts[f.Kind].Wind)fronts[f.Kind]=f;
        }
        foreach(var f in fronts.Skip(1)){
            Check(f.Mode==2,"forecast includes every type");
            if(f.Kind!=2)CheckWeather(f);
        }
        var cyclone=fronts[11];
        Prepare(cyclone);
        Tick(cyclone);
        var worker=active;
        var far=Cut(new((int)cyclone.EyeX+900,64,(int)cyclone.EyeZ));
        Check(!worker.AddMissingSoil(far) && worker.dirtyChunks.Count==0,"cyclone misses a distant dig");
        var near=Cut(new((int)cyclone.EyeX,64,(int)cyclone.EyeZ));
        Titan.Current=new Front(cyclone.Seconds+120,Seed);
        Check(Titan.Current.InCyclone && Titan.Current.StormSeed==cyclone.StormSeed &&
            !worker.AddMissingSoil(near),"same cyclone moves off the surveyed cut");
        Titan.Current=cyclone;
        Check(worker.AddMissingSoil(near) && VoxelTerrain.Writes.Single().Dirty,"local cyclone writes and invalidates");
        Tick(Titan.Current=fronts[2]);
        Check(active==null && !new WindInfill(fronts[2]).AddMissingSoil(Cut(new(5,64,5))),
            "an inversion cannot start or finish restoration");
        Tick(Titan.Current=new Front(0,Seed));
        Check(active==null,"no restoration in ordinary weather");
        CheckFinalGuard(fronts[5]);
        Console.WriteLine($"{assertions} terrain infill checks passed across 10 windy storms and inversion.");
    }
}

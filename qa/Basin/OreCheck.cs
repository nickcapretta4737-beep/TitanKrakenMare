using System.IO.Compression;
using Assets.Scripts;
using TerrainSystem;
using UnityEngine;

// Read an actual square kilometre of each bundled world. Keep only the
// density samples up to mean sea level, where ocean roots can occur.
namespace KrakenMare
{
    internal static class Abyss {internal static void Seed(Vector3Int origin){}}
    internal static class OreCheck
    {
        private static readonly byte[] Density = new byte[1024*1024*40];
        internal static byte Original(Vector3Int p) => Density[(p.y*1024+p.z)*1024+p.x];
        private static void Load(string set)
        {
            string file = Path.Combine(AppContext.BaseDirectory,
                "../../../../../Mod/GameData/Worlds/KrakenMare", set, "Terrain40.dat");
            using var tile = File.OpenRead(file);
            using var stream = new GZipStream(tile, CompressionMode.Decompress);
            using var raw = new MemoryStream();
            stream.CopyTo(raw);
            var bytes = raw.GetBuffer();
            int cursor = 4;
            void Read(int x, int y, int z, int size)
            {
                byte flag = bytes[cursor++];
                if (flag == 1)
                {
                    byte density = bytes[cursor++];
                    cursor++;
                    for (int yy=y; yy<Math.Min(40,y+size); ++yy)
                    for (int zz=z; zz<z+size; ++zz)
                        Array.Fill(Density,density,(yy*1024+zz)*1024+x,size);
                    return;
                }
                Check(flag==0 && size>1,"invalid tile");
                int half=size/2;
                for(int i=0;i<8;++i) Read(x+(i&1)*half,y+((i>>1)&1)*half,z+(i>>2)*half,half);
            }
            Read(0,0,0,1024);
            Check(cursor==raw.Length-4,"tile length");
        }

        private static void Check(bool ok,string message)
        {
            if(!ok)throw new Exception("Seafloor ore: "+message);
        }

        private static void Seed()
        {
            for(int z=0;z<1024;z+=32)
            for(int x=0;x<1024;x+=32)
            {
                Check(!SeafloorOre.BeforeSeed(new(x,-32,z)),"negative origin shadows bed");
                Check(SeafloorOre.BeforeSeed(new(x,0,z)),"lost native pass");
                Check(SeafloorOre.BeforeSeed(new(x,32,z)),"lost top pass");
            }
        }

        private static void CheckMap(string name,int rise)
        {
            Titan.Rise=rise;
            Load(name);
            Vein.All.Clear();
            AsteroidOres.Reserved=null;
            VoxelTerrain.Octree.Edit=null;
            Seed();
            int exposed=0,buried=0,caps=0,cover=0;
            var keys = Vein.All.Keys.ToHashSet();
            foreach(var vein in Vein.All.Values)
            {
                bool crown=false;
                var used=new HashSet<Vector3Int>();
                foreach(var node in vein.Nodes)
                {
                    var p=node.WorldPositionInt(vein.VeinWorldPosition);
                    Check(used.Add(p),"duplicate coordinate");
                    Check(node.IsActive && p.y>=2 && p.y<20+rise,"in air or bedrock");
                    Check(SeaBasin.Source(p.x,p.z) && Original(p)>=128,"stranded or floating");
                    if(vein.Buried)
                    {
                        Check(Original(new(p.x,p.y+2,p.z))>=128,"uncovered deep seam");
                        cover++;
                    }
                    else if(Original(p)<=147){caps++;crown=true;}
                }
                if(vein.Buried)buried++;
                else if(crown)exposed++;
            }
            Check(exposed>120 && buried>60,"sparse map");
            var saved=Vein.All.Values.First(v=>!v.Buried && v.Nodes.Length>5);
            saved.IsModified=true;
            saved.Nodes=Array.ConvertAll(saved.Nodes,Minable.Mined);
            var other=Vein.All.Values.First(v=>v!=saved && v.Nodes.Length>5);
            var edit=other.Nodes[0].WorldPositionInt(other.VeinWorldPosition);
            Vein.All.Clear();
            Vein.Register(saved);
            VoxelTerrain.Octree.Edit=edit;
            AsteroidOres.Reserved=other.Nodes[2].WorldPositionInt(other.VeinWorldPosition);
            Seed();
            Check(keys.SetEquals(Vein.All.Keys),"mining rerolled positions");
            Check(!Vein.All[saved.VeinWorldPosition].Nodes.Any(m=>m.IsActive),"restored depleted root");
            Check(!Vein.All[other.VeinWorldPosition].Nodes[0].IsActive,"refilled an excavation");
            Check(!Vein.All[other.VeinWorldPosition].Nodes.Any(
                m=>m.WorldPositionInt(other.VeinWorldPosition)==AsteroidOres.Reserved),"overlapped a saved neighbour");
            Console.WriteLine($"{name}: {exposed} surface sites ({caps} crowns), {buried} buried seams ({cover} nodes). Saved roots and excavations preserved.");
        }
        internal static void Run()
        {
            CheckMap("Terrain",0);
            CheckMap("DeepTerrain",20);
            var below=new Vein(new(1,1,1),[new Minable(127,127,127,0,true)],false);
            WorldManager.CurrentWorldId="Mars";
            SeafloorOre.Protect(below);
            Check(below.Nodes[0].IsActive,"changed another world");
            WorldManager.CurrentWorldId="Titan";
            SeafloorOre.Protect(below);
            Check(!below.Nodes[0].IsActive,"mineable bedrock");
        }
    }

    internal static class Titan
    {
        internal static bool IsWorld(string id)=>id=="Titan";
        internal static int Rise;
    }
    internal static class AsteroidOres
    {
        internal static Vector3Int? Reserved;
        internal static bool SavedNode(Vector3Int p)=>p==Reserved;
        internal static bool HasRoot(Vector3Int p)=>Vein.All.ContainsKey(p);
        internal static Vein CreateVein(VeinGenerationData data, Vector3Int p, Minable[] nodes)=>new(p,nodes,data.Buried);
        internal static Minable[] Nodes(Vein v)=>v.Nodes;
    }
}

namespace Assets.Scripts
{
    internal static class WorldManager
    {
        internal static string CurrentWorldId="Titan";
        internal static int Seed=9741;
    }
    internal class WorldSetting
    {
        internal static readonly WorldSetting Current=new();
        internal WorldSetting Data=>this;
        internal readonly MinablesGenerationData[] MinablesData=[new("KrakenMareShoreDeposits"),new("KrakenMareShelfDeposits")];
    }
}

namespace UnityEngine
{
    internal readonly record struct Vector3Int(int x,int y,int z)
    {
        public static Vector3Int operator +(Vector3Int a,Vector3Int b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
    }
}

namespace TerrainSystem
{
    internal readonly record struct Minable(byte X,byte Y,byte Z,byte Parent,bool IsActive)
    {
        internal Vector3Int WorldPositionInt(Vector3Int p)=>new(p.x+X-127,p.y+Y-127,p.z+Z-127);
        internal static Minable Mined(Minable m)=>m with {IsActive=false};
    }
    internal static class VoxelConstants {internal static Vector3Int OriginOffsetInt=>default;}
    internal static class VoxelTerrain
    {
        internal static readonly object ReadOnlyOctree=new();
        internal static readonly Tree Octree=new();
        internal static byte GetReadonlyDensityWorldSpace(Vector3Int p)=>KrakenMare.OreCheck.Original(p);
    }
    internal record Node(bool IsModified,bool IsLeaf,byte Density);
    internal class Tree
    {
        internal Vector3Int? Edit;
        internal Node Get(Vector3Int p,out Node node,out Vector3Int local)
        {
            local=p;
            return node=new(p==Edit,true,0);
        }
    }
    internal record VeinGenerationData(bool Buried);
    internal record MinablesGenerationData(string Id)
    {
        internal float TotalWeight=>100;
        internal float OreDensity=>1;
        internal static VeinGenerationData GetRandomVeinType(MinablesGenerationData p,Random r)
        {
            r.NextDouble(); // One weighted choice in the native pool.
            return new(p.Id.Contains("Shelf"));
        }
    }
    internal enum VeinClusterStatus {Partial}
    internal class VeinCluster
    {
        internal VeinClusterStatus Status=>VeinClusterStatus.Partial;
        internal static bool GetCluster(Vector3Int p,out VeinCluster c){c=new();return true;}
    }
    internal class Vein(Vector3Int root,Minable[] nodes,bool buried)
    {
        internal static readonly Dictionary<Vector3Int,Vein> All=new();
        internal bool IsModified;
        internal Vector3Int ClusterPosition=>new(root.x&~31,root.y&~31,root.z&~31);
        internal Vector3Int VeinWorldPosition=>root;
        internal Minable[] Nodes=nodes;
        internal bool Buried=>buried;
        internal static void Register(Vein v)
        {
            KrakenMare.SeafloorOre.Protect(v);
            All.Add(v.VeinWorldPosition,v);
        }
    }
}

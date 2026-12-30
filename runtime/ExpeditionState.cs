using System.IO;
using Assets.Scripts.Networking;

namespace KrakenMare;

internal sealed partial class MissionState
{
    internal readonly ExpeditionState Expedition=new();
}

// World discoveries are shared across contracts and respawns. No per-player
// inventories, unlocks or prices are accepted from a client.
internal sealed class ExpeditionState
{
    internal const int Physiology=0, Chitin=1, Light=2, Tissue=3, Sense=4, Queen=5;
    internal readonly struct Study
    {
        internal readonly string Name, Benefit, Item, Material, Price;
        internal string Requires=>Parent<0?"No prior study":"Needs "+Studies[Parent].Name;
        internal readonly int Cost, Parent;
        internal Study(string name,string benefit,string item,string material,int cost,int parent=-1)
        {
            Name=name; Benefit=benefit; Item=item; Material=material; Cost=cost; Parent=parent;
            Price=cost+" × "+material;
        }
    }
    private const string Organic="ItemKrakenAlienOrganics", TissueName="Alien Organic Material";
    // Bit positions are persistent IDs. UI order is independent of save order.
    internal static readonly Study[] Studies=BuildStudies();
    private static Study[] BuildStudies()
    {
        var list=new Study[30];
        list[0]=new("Alien physiology","Injectors revive a crewmate at 75% health.",Organic,TissueName,5);
        list[1]=new("Chitin plating","A suit absorbs an extra 25% of claw damage.",Organic,TissueName,12);
        list[2]=new("Bioluminescence","Make a green light that burns for 15 minutes.",Organic,TissueName,6);
        list[3]=new("Regenerative tissue","Bandages heal 40% of maximum health.",Organic,TissueName,18,0);
        list[4]=new("Hunter senses","Any helmet detects nearby hunters within 85 m.",Organic,TissueName,15);
        list[5]=new("Queen tissue","Arc weapons draw 25% less power. Hold a Hive Heart in your other hand.",Organic,TissueName,30);
        list[6]=new("Fast feed I","Printers craft 20% faster.","ItemIronOre","Iron ore",15);
        list[7]=new("Fast feed II","Printers craft 40% faster.","ItemNickelOre","Nickel ore",25,6);
        list[8]=new("Fine cutting I","Printer recipes use 5% less material.","ItemCopperOre","Copper ore",20,6);
        list[9]=new("Fine cutting II","Printer recipes use 10% less material.","ItemCobaltOre","Cobalt ore",12,8);
        list[10]=new("Root culture I","Healthy plants grow 15% faster. Light and water still matter.","ItemPotato","Potatoes",5);
        list[11]=new("Root culture II","Healthy plants grow 30% faster without ageing faster.","ItemSoybean","Soybeans",8,10);
        list[12]=new("Idle recovery I","Printers use 15% less energy per job.","ItemSiliconOre","Silicon ore",20,8);
        list[13]=new("Idle recovery II","Printers use 30% less energy per job.","ItemGoldOre","Gold ore",15,12);
        list[14]=new("Blade pitch I","Wind turbines produce 5% more power at the same wind speed.","ItemIronOre","Iron ore",25,10);
        list[15]=new("Blade pitch II","Wind turbines produce 10% more power at the same wind speed.","ItemNickelOre","Nickel ore",30,14);
        list[16]=new("Low light I","Surface solar panels produce 20% more power in available light.","ItemSiliconOre","Silicon ore",16,10);
        list[17]=new("Low light II","Surface solar panels produce 40% more power in available light.","ItemSilverOre","Silver ore",18,16);
        list[18]=new("Long watch I","Wired Guard and Arc turrets track and shoot 25% farther.","ItemCopperOre","Copper ore",15);
        list[19]=new("Long watch II","Wired Guard and Arc turrets track and shoot 50% farther.","ItemGoldOre","Gold ore",20,18);
        list[20]=new("Overdrive I","Guard and Arc sentry hits deal 20% more damage.","ItemLeadOre","Lead ore",20,18);
        list[21]=new("Overdrive II","Guard and Arc sentry hits deal 40% more damage.","ItemCobaltOre","Cobalt ore",15,20);
        list[22]=new("Quick change I","Reloads and Arc Cell swaps take 10% less time.","ItemIronOre","Iron ore",20,18);
        list[23]=new("Quick change II","Reloads and Arc Cell swaps take 20% less time.","ItemNickelOre","Nickel ore",18,22);
        list[24]=new("Cartography I","Each explorer charts ground within 50 m instead of 40 m.","ItemSiliconOre","Silicon ore",10);
        list[25]=new("Cartography II","Each explorer charts ground within 60 m.","ItemSilverOre","Silver ore",15,24);
        list[26]=new("Clean cut I","Recover one extra unit of organic material per hunter with the grinder.","ItemWheat","Wheat",5,24);
        list[27]=new("Clean cut II","Recover two extra units of organic material per hunter with the grinder.","ItemSoybean","Soybeans",10,26);
        list[28]=new("Repair mesh I","Armoured suits and helmets recover 7.5% durability per day.","ItemCopperOre","Copper ore",25,24);
        list[29]=new("Repair mesh II","Armoured suits and helmets recover 10% durability per day.","ItemCobaltOre","Cobalt ore",18,28);
        return list;
    }
    internal int Files, Research, LabX, LabZ;
    internal bool LabPlaced, Search, LabVisited;
    internal bool OldDrill,ScheduleLoaded;
    internal string Notice="";
    internal bool CaseSolved=>Files==15;
    internal bool ReadFile(int index)=>index is >=0 and <4 && (Files&(1<<index))!=0;
    internal bool Knows(int index)=>(uint)index<Studies.Length && (Research&(1<<index))!=0;
    private bool Prerequisite(int index)=>Studies[index].Parent<0 || Knows(Studies[index].Parent);
    internal bool CanStudy(int index,bool heart)=>(uint)index<Studies.Length && !Knows(index)
        && Prerequisite(index) && (index!=Queen || heart && CaseSolved);
    private bool ValidTree(){
        if((uint)Research>=(1u<<Studies.Length) || Knows(Queen) && !CaseSolved)return false;
        for(int i=0;(Research>>i)!=0;i++)if(Knows(i) && !Prerequisite(i))return false;
        return true;
    }
    internal bool ValidSnapshot()=>Files is >=0 and <=15 && ValidTree()
        && (!LabPlaced || LabX is >=-2048 and <2048 && LabZ is >=-2048 and <2048)
        && Notice is {Length:<=150};

    private int Flags=>(LabPlaced?1:0)|(Search?2:0)|(LabVisited?4:0)|(OldDrill?8:0);
    private void Unpack(int bits){
        if(bits is <0 or >15)throw new InvalidDataException("Invalid expedition flags.");
        OldDrill=(bits&8)!=0;ScheduleLoaded=true;
        LabPlaced=(bits&1)!=0;Search=(bits&2)!=0;LabVisited=(bits&4)!=0;
    }
    internal void Save(BinaryWriter w)
    {
        w.Write((byte)2);
        w.Write((byte)Files);w.Write(Research);w.Write((byte)Flags);
        w.Write(LabX);w.Write(LabZ);
    }
    internal void Load(BinaryReader r)
    {
        if(r.BaseStream.Position==r.BaseStream.Length)return;
        int version=r.ReadByte();
        if(version!=1 && version!=2)throw new InvalidDataException("Unknown expedition record.");
        var next=new ExpeditionState{Files=r.ReadByte(),Research=version==1?r.ReadByte():r.ReadInt32()};
        if(version==1 && next.Research>63)throw new InvalidDataException("Invalid legacy studies.");
        next.Unpack(r.ReadByte());
        next.LabX=r.ReadInt32();next.LabZ=r.ReadInt32();
        if(!next.ValidSnapshot())throw new InvalidDataException("Invalid expedition record.");
        Files=next.Files;Research=next.Research;Unpack(next.Flags);LabX=next.LabX;LabZ=next.LabZ;
    }
    internal void Write(RocketBinaryWriter w)
    {
        w.WriteInt32(Files);w.WriteInt32(Research);w.WriteInt32(Flags);
        w.WriteInt32(LabX);w.WriteInt32(LabZ);w.WriteString(Notice);
    }
    internal void Read(RocketBinaryReader r)
    {
        Files=r.ReadInt32();Research=r.ReadInt32();Unpack(r.ReadInt32());
        LabX=r.ReadInt32();LabZ=r.ReadInt32();Notice=r.ReadString();
    }
}

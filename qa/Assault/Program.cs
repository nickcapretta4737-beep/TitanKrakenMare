using static KrakenMare.HuntNotice;
using Phase=KrakenMare.AssaultRecord.Stage;

namespace KrakenMare;

// Run the production host state machine. Only the Unity scene, clock, cards
// and outbound messages are supplied by the fixture.
internal static partial class AlienDirector
{
    private const int Day=1200;
    private static int checks;
    private static void Check(bool ok,string name)
    {
        if(!ok)throw new Exception("Assault check failed: "+name);
        checks++;
    }
    private static Human Join(ulong account,long id)
    {
        var h=new Human{OwnerClientId=account,ReferenceId=id};
        Human.AllHumans.Add(h);
        return h;
    }
    private static bool Tick(double age,bool occupied=false)
    {
        surfaceAge=age;
        return TickAssault(age+40000d,Day,0,occupied || animals.Any(h=>h!=null));
    }
    private static Human Fresh()
    {
        ResetAssault();
        GridController.World=new();
        Human.AllHumans.Clear();
        AlienLink.Sent.Clear();
        Array.Clear(animals);
        AlienTerrain.Flooded=AlienTerrain.SkyBlocked=retreat=survey=false;
        waitForCrew=nextHunt=0;
        var player=Join(50,500);
        Tick(0);
        return player;
    }
    private static void Start()
    {
        Tick(raid.Due);
        Check(raid.Phase==Phase.Incoming,"incoming");
        Tick(raid.End);
        Check(AssaultActive && defenders.Count>0,"deployed");
    }
    private static void Kill(int slot)
    {
        var h=animals[slot];
        h.Health=0;
        AssaultDeath(h);
        AssaultDeath(h);
    }
    private static void ClearWave()
    {
        for(int i=0;i<Count;i++)if(animals[i] is {Health:>0})Kill(i);
        Tick(surfaceAge+1d);
    }
    private static AssaultRecord RoundTrip()
    {
        using var stream=new MemoryStream();
        using var writer=new BinaryWriter(stream);
        raid.Write(writer);
        writer.Flush();
        stream.Position=0;
        using var reader=new BinaryReader(stream);
        var copy=AssaultRecord.Read(reader);
        Check(stream.Position==stream.Length,"save cursor at next record");
        return copy;
    }
    private static void Reload()
    {
        var prior=raid;
        var loaded=RoundTrip();
        Check(prior.Defenders.SetEquals(loaded.Defenders) &&
              prior.Owed.OrderBy(p=>p.Key).SequenceEqual(loaded.Owed.OrderBy(p=>p.Key)) &&
              prior.Killed==loaded.Killed && prior.Sequence==loaded.Sequence && prior.Site==loaded.Site &&
              prior.Due==loaded.Due && prior.End==loaded.End && prior.Phase==loaded.Phase &&
              prior.AbsentSince==loaded.AbsentSince,"phase, timer, roster and debts round-trip");
        raid=loaded;
        defenders.Clear();
        nextWarning=checkBaseAt=settleAt=0;
    }
    private static void Schedule()
    {
        var player=Fresh();
        Check(!Tick(Day-1) && !AssaultReserved && AlienLink.Sent.Count==0,"first day grace");
        var days=Enumerable.Range(0,128).Select(i=>AssaultRecord.Days(WorldManager.Seed,i)).ToHashSet();
        Check(days.SetEquals([5,6,7,8]) && raid.Due==Day*AssaultRecord.Days(WorldManager.Seed,0),"5-8 day schedule");
        Check(!Tick(raid.Due-.01d) && !Tick(raid.Due,true) && !AssaultReserved,"early and already occupied");
        survey=true;
        Tick(raid.Due+1);
        Check(!AssaultReserved,"survey defers attack");
        survey=false;
        var grid=GridController.World;
        grid.RoomController.Sealed=false;
        for(int i=0;i<5;i++)
            grid.Cells[new(player.CenterPosition+new Vector3(i-2,0,0)*2f)]=new(new Structure(),new Structure());
        Tick(raid.Due+10);
        Check(!AssaultReserved,"ten structures on five cells do not qualify");
        grid.Cells[new(player.CenterPosition+Vector3.forward*2)]=new(new Structure());
        Check(Tick(raid.Due+19) && raid.Phase==Phase.Incoming,"six cells qualify");
        Check(AlienLink.Sent.Single()==(AssaultWarning,player.CenterPosition,45d),"warning before spawn");
        Tick(surfaceAge+4);
        Check(AlienLink.Sent.Count==1,"no duplicate per tick");
        Reload();
        Tick(raid.End-2);
        Check(AlienLink.Sent.Last().Seconds==2 && !AssaultActive,"reloaded warning retains remaining time");
        Tick(raid.End);
        Check(AssaultActive && AlienLink.Sent.Last().Event==AssaultStarted && answered && SkyAnswered,"one start and no reinforcements");
        var team=animals.Where(h=>h!=null).Select(h=>h.Kind).Order().ToArray();
        Check(team.SequenceEqual([0,0,1,1,2,3]) && LivingPack(),"six attackers from four species");
        for(int i=0;i<Count;i++)if(animals[i]!=null)
            Check(AlienRules.FitsSlot(animals[i].Kind,i) && (positions[i]-raid.Site).sqrMagnitude>=625,"roster and spawn clearance");
        Kill(0);
        Reload();
        Join(2,200);
        ClearWave();
        Check(!AssaultReserved && raid.Owed.Count==1 && raid.Owed[50]==2000 && !retreat,"no payout for late join");
        double win=surfaceAge;
        Check(raid.Sequence==1 && raid.Due==win+Day*AssaultRecord.Days(WorldManager.Seed,1),"next scheduled from victory");
        Check(Tick(win+Day-.01) && !Tick(win+Day) && player.Card.Currency==2000,"one protected day");
        Check(AlienLink.Sent.Count(n=>n.Event==AssaultWon)==1,"one victory");
    }
    private static void Settlement()
    {
        var last=Fresh();
        var first=Join(10,100);
        var middle=Join(20,200);
        var bank=last.Card;
        last.Card=null;
        first.Card.Currency=CreditCard.MAX_CURRENCY-17;
        Start();
        ClearWave();
        Check(raid.Owed.Count==3 && raid.Owed[10]==667 && raid.Owed[20]==667 && raid.Owed[50]==666,
              "exact 2000 split in account order");
        Reload();
        Tick(surfaceAge+3);
        Check(first.Card.Currency==CreditCard.MAX_CURRENCY && raid.Owed[10]==650 &&
              middle.Card.Currency==667 && !raid.Owed.ContainsKey(20) && raid.Owed[50]==666,
              "partial card, paid card and cardless balances");
        first.Card=new();
        last.Card=bank;
        last.OrganBrain.IsOnline=false;
        Tick(surfaceAge+3);
        Check(first.Card.Currency==650 && bank.Currency==0 && raid.Owed.Count==1,"offline balance retained");
        Reload();
        Human.AllHumans.Remove(last);
        var reconnect=Join(50,501);
        reconnect.Card.Currency=float.NaN;
        Tick(surfaceAge+3);
        Check(raid.Owed[50]==666,"invalid card deferred");
        reconnect.Card=bank;
        Tick(surfaceAge+3);
        Check(bank.Currency==666 && raid.Owed.Count==0,"cardless payout after reconnect");
        Reload();
        for(int i=0;i<10;i++)Tick(surfaceAge+3);
        Check(bank.Currency+first.Card.Currency+middle.Card.Currency+17==2000 &&
              raid.Sequence==1 && AlienLink.Sent.Count(n=>n.Event==AssaultWon)==1,"no replay after reload");
    }
    private static void IdentityAndPersistence()
    {
        var player=Fresh();
        var second=Join(40,400);
        var leaving=Join(30,300);
        var duplicate=Join(40,401);
        var outside=Join(20,200);
        outside.CenterPosition+=Vector3.forward*101;
        Start();
        Check(defenders.Count==3 && !raid.Defenders.Contains(outside.ReferenceId),"distinct accounts in radius");
        leaving.IsDead=true;
        outside.CenterPosition=player.CenterPosition;
        ClearWave();
        Check(raid.Owed.Count==2 && raid.Owed[40]==1000 && raid.Owed[50]==1000,"only original surviving defenders");
        Tick(surfaceAge+3);
        Check(second.Card.Currency+duplicate.Card.Currency==1000 &&
              leaving.Card.Currency==0 && outside.Card.Currency==0,"no duplicate or walk-in claims");
        var pure=new AssaultRecord();
        pure.Begin(player.CenterPosition,5000);
        pure.Fight(5045);
        foreach(int slot in new[]{4,6,7,8,9,10,11})pure.Hit(slot);
        Check(pure.Killed==0,"unrelated bodies cannot count");
        foreach(string error in new[]{"phase","slots","timer","id","credit"}){
            raid=new AssaultRecord();
            switch(error){
                case "phase":raid.Phase=(Phase)55;break;
                case "slots":raid.Killed=1<<6;break;
                case "timer":raid.End=double.NaN;break;
                case "id":raid.Defenders.Add(-5);break;
                case "credit":raid.Owed[123]=-1;break;
            }
            bool rejected=false;
            try{RoundTrip();}catch(InvalidDataException){rejected=true;}
            Check(rejected,"reject invalid save "+error);
        }
    }
    private static void Losses()
    {
        foreach(string reason in new[]{"flood","blocked","empty"}){
            var h=Fresh();
            Tick(raid.Due);
            AlienTerrain.Flooded=reason=="flood";
            AlienTerrain.SkyBlocked=reason=="blocked";
            if(reason=="empty")Human.AllHumans.Clear();
            Tick(raid.End);
            Check(!AssaultReserved && raid.Due>surfaceAge && raid.Owed.Count==0 &&
                  animals.All(a=>a==null) && h.Card.Currency==0,"no partial wave or free victory on "+reason);
        }
        foreach(string reason in new[]{"timeout","despawn","respawn","abandon"}){
            var h=Fresh();
            Start();
            if(reason=="timeout")Tick(raid.End);
            if(reason=="despawn"){animals[0]=null;Tick(surfaceAge+1);}
            if(reason is "respawn" or "abandon"){
                if(reason=="respawn"){h.IsDead=true;Join(50,501);}
                else h.CenterPosition+=Vector3.forward*101;
                ClearWave();
                Reload();
                Tick(surfaceAge+64);
                Check(AssaultActive,"temporary absence grace");
                Tick(surfaceAge+1);
            }
            Check(!AssaultReserved && retreat && raid.Owed.Count==0 && h.Card.Currency==0 &&
                  AlienLink.Sent.Last().Event==AssaultLost,"failed defense on "+reason);
        }
        var survivor=Fresh();
        Start();
        Kill(3);
        Reload();
        Human.AllHumans.Clear();
        waitForCrew=surfaceAge+40030;
        Tick(surfaceAge+8);
        Check(raid.AbsentSince<0 && AssaultActive,"reload grace while joining");
        Human.AllHumans.Add(survivor);
        survivor.State=EntityState.Unconscious;
        ClearWave();
        Check(AssaultActive && raid.Owed.Count==0,"downed defender cannot settle");
        survivor.State=EntityState.Alive;
        Tick(surfaceAge+40);
        Tick(surfaceAge+3);
        Check(survivor.Card.Currency==2000 && raid.Owed.Count==0,"revival within grace");
    }
    private static void Rewind()
    {
        var player=Fresh();
        var card=player.Card;
        player.Card=null;
        Start();
        ClearWave();
        var due=raid.Due;
        var quiet=peaceUntil;
        ResetAssault(sameWorld:true);
        Array.Clear(animals);
        Check(raid.Due==due && peaceUntil==quiet && raid.Owed[50]==2000,"rewind retains unpaid reward and quiet day");
        player.Card=card;
        Tick(surfaceAge-5);
        Tick(surfaceAge+3);
        Check(card.Currency==2000 && raid.Owed.Count==0,"rewound award settles once");
        Start();
        ResetAssault(sameWorld:true);
        Check(!AssaultReserved && raid.Due>surfaceAge && raid.Owed.Count==0,"rewound battle cannot pay out");
        raid.Owed[50]=123;
        Fresh();
        Check(raid.Owed.Count==0 && peaceUntil==0 && raid.Sequence==0,"no transfer to a new world");
    }
    public static void Main()
    {
        Schedule();
        Settlement();
        IdentityAndPersistence();
        Losses();
        Rewind();
        Console.WriteLine($"PASS {checks} assault checks.");
    }
}

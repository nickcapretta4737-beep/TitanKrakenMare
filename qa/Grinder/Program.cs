using static KrakenMare.AlienDirector;
using static KrakenMare.AlienGrinder;
namespace KrakenMare;

internal static class Program
{
    private static int checks;
    private static AngleGrinder tool=>Thing.Active;
    private static Human user=>tool.RootParentHuman;
    private static readonly Vector3 ahead=new(0,0,1);
    private static void Check(bool ok,string label)
    {
        if(!ok)throw new Exception("FAIL "+label);
        checks++;
    }
    private static void Prepare()
    {
        Reset();
        Time.timeAsDouble=40;
        Client.Peer=new();
        WorldManager.CurrentWorldId="Titan";
        Thing.Active=new AngleGrinder{ReferenceId=1L<<37};
        user.RightHandSlot.Item=tool;
        tool.Battery.ReferenceId=tool.ReferenceId+1;
        tool.Battery.ParentSlot=tool.BatterySlot;
        animals=[new(31,2),new(32,2.9f)];
        Awards=0;
        Allow=true;
        AlienWorldHit.Wall=100;
        AlienWaterHit.Wet=false;
        CursorManager.MaxInteractDistance=4;
        Tick();
    }
    private static void Send(bool finish=false,Action<BlackwaterGrind> edit=null,long sender=51)
    {
        var message=new BlackwaterGrind{Serial=31,Seed=123,Deep=WorldManager.CurrentWorldId=="Deep",
            Tool=tool.ReferenceId,Cell=tool.Battery.ReferenceId,Point=ahead*2,Finish=finish};
        edit?.Invoke(message);
        using var bytes=new MemoryStream();
        message.Serialize(new RocketBinaryWriter(bytes));
        bytes.Position=0;
        var incoming=new BlackwaterGrind();
        incoming.Deserialize(new RocketBinaryReader(bytes));
        if(bytes.Position!=bytes.Length || incoming.Seed!=message.Seed || incoming.Serial!=message.Serial ||
           incoming.Point!=message.Point || incoming.Finish!=message.Finish || incoming.Deep!=message.Deep ||
           incoming.Cell!=message.Cell || incoming.Tool!=message.Tool)throw new Exception("Grinder packet round trip");
        incoming.Process(sender);
        Tick();
    }
    private static bool Paid(int expected)=>Awards==expected && tool.Used==expected && tool.Sounds==expected;
    private static void Main()
    {
        Prepare();
        int Sight()=>GrinderContact(user,default,ahead,out _);
        Check(GrinderContact(user,default,ahead,out var p)==31 && p==ahead*2,"nearest matching remains and contact");
        animals[0].Feet=ahead*3;
        Check(Sight()==32,"nearest wins independent of slot");
        animals[1]=null;
        Check(Sight()==31,"exact three metre boundary");
        animals[0].Feet=ahead*3.01f;
        Check(Sight()==0,"outside grinder reach");
        animals[0].Kind=AlienRules.Burrower;
        animals[0].Feet=ahead*6.5f;
        animals[0].LimbOffset=ahead*-4f;
        Check(Sight()==31,"large remains in reach with distant centre");
        animals[0].Feet=ahead*7.01f;
        Check(Sight()==0,"large remains obey contact distance");
        animals[0].Kind=AlienRules.Stalker;
        animals[0].LimbOffset=default;
        animals[0].Feet=ahead*2;
        CursorManager.MaxInteractDistance=1.9f;
        Check(Sight()==0,"native interaction cap");
        CursorManager.MaxInteractDistance=4;
        Check(GrinderContact(user,ahead*2.5f,ahead*-1,out _)==0 && GrinderContact(user,default,ahead*2,out _)==0,
            "detached camera and malformed aim");
        animals[1]=new(32,1){Health=1,Death=0};
        Check(Sight()==0,"living hunter blocks a corpse");
        animals[1].Burrow=1;
        Check(Sight()==31,"buried hunter leaves a clear path");

        Prepare();
        WorldManager.CurrentWorldId="Deep";
        user.RightHandSlot.Item=null;user.LeftHandSlot.Item=tool;
        Send();Time.timeAsDouble+=1.5;Send(true);Send(true);
        Check(Paid(1),"left hand Deep cut with duplicate finish charges once");
        Prepare();
        tool.Speed=2;
        Send();Time.timeAsDouble+=.75;Send(true);
        Check(Paid(1),"right hand speed upgrade");
        Prepare();
        Send(true);
        Check(Paid(0),"unsolicited finish");
        foreach(double elapsed in new[]{.8,3.6}){
            Prepare();Send();Time.timeAsDouble+=elapsed;Send(true);
            Check(Paid(0),"premature or expired finish");
        }
        foreach(var (label,edit) in new (string,Action<BlackwaterGrind>)[]{
            ("seed",m=>m.Seed++),("planet",m=>m.Deep=true),("tool",m=>m.Tool++),("battery",m=>m.Cell++),
            ("serial",m=>m.Serial++),("zero serial",m=>m.Serial=0),("invalid contact",m=>m.Point=new(float.NaN,0,2)),
            ("distant contact",m=>m.Point=ahead*20),("off target",m=>m.Point=new(2,0,0))}){
            Prepare();Send(false,edit);Time.timeAsDouble+=1.5;Send(true);
            Check(Paid(0),"wrong start "+label);
            Prepare();Send();Time.timeAsDouble+=1.5;Send(true,edit);
            Check(Paid(0),"wrong finish "+label);
        }
        foreach(var (label,change) in new (string,Action)[]{
            ("wall",()=>AlienWorldHit.Wall=1),("water",()=>AlienWaterHit.Wet=true),
            ("range",()=>animals[0].Feet=ahead*4),("collapsed pose",()=>animals[0].Death=.5f),
            ("paid",()=>animals[0].CorpseState=0),("already removed",()=>animals[0].CorpseState=2),
            ("buried",()=>animals[0].Burrow=.5f),("hand",()=>user.RightHandSlot.Item=null),
            ("disconnected",()=>user.OrganBrain.IsOnline=false),("owner",()=>user.OwnerClientId++),
            ("loading",()=>Client.Peer.state=ClientState.Loading),("broken",()=>tool.IsBroken=true),
            ("battery removed",()=>tool.Battery.ParentSlot=null),("no charge",()=>tool.Battery.PowerStored=0),
            ("head moved",()=>user.HeadBone.position=new(0,0,5)),("loot rejected",()=>Allow=false)}){
            Prepare();Send();Time.timeAsDouble+=1.5;change();Send(true);
            Check(Paid(0),"finish rechecks "+label);
        }
        Prepare();tool.Speed=float.NaN;Send();tool.Speed=1;Time.timeAsDouble+=1.5;Send(true);
        Check(Paid(0),"nonfinite duration");
        Prepare();Send();Time.timeAsDouble+=1.5;tool.Battery.PowerStored=0;Send(true);
        tool.Battery.PowerStored=50;Send(true);
        Check(Paid(0),"a rejected finish consumes the pending cut");
        Prepare();Send();Time.timeAsDouble+=1.5;Send(true,sender:99);
        Check(Paid(0),"unrecognized peer");
        Prepare();Send();Reset();Tick();Time.timeAsDouble+=1.5;Send(true);
        Check(Paid(0),"world change clears pending cuts");
        Console.WriteLine($"{checks} grinder checks passed.");
    }
}

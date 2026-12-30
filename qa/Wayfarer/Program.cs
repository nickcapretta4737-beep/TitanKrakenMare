using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Networks;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Pipes;

namespace KrakenMare;

internal static class Program
{
    // Simulate the two native GetUsedPower reads per circuit. Exercise the
    // real patches without booting a world or compiling edited source copies.
    private delegate void ReadLoad(SatelliteDish dish,CableNetwork grid,ref float result);
    private static T Hook<T>(string name) where T:Delegate =>
        typeof(Wayfarer).GetMethod(name,BindingFlags.Static|BindingFlags.NonPublic).CreateDelegate<T>();
    private static readonly Action<CableNetwork> Begin=Hook<Action<CableNetwork>>("Begin");
    private static readonly ReadLoad Demand=Hook<ReadLoad>("Demand");
    private static readonly Action<CableNetwork> End=Hook<Action<CableNetwork>>("End");

    private static void Check(bool condition,string name)
    {
        if(!condition)throw new Exception(name);
    }

    private static float Tick(SatelliteDish dish,float supply=100000,float? native=null)
    {
        var grid=dish.PowerCableNetwork;
        Begin(grid);
        float required=native??dish.UsedPower,actual=required;
        Demand(dish,grid,ref required);
        Demand(dish,grid,ref actual);
        Check(actual==required,"Demand changed during an electrical solve");
        grid.PotentialLoad=supply;
        grid.RequiredLoad=required;
        grid.CurrentLoad=Math.Min(actual,supply);
        End(grid);
        return required;
    }

    private static MissionState Reload(MissionState state)
    {
        using var stream=new MemoryStream();
        state.Link.Save(new BinaryWriter(stream));
        stream.Position=0;
        var loaded=new MissionState{StoryJob=state.StoryJob};
        loaded.Link.Load(new BinaryReader(stream));
        Check(stream.Position==stream.Length,"Unread bytes in save");
        Wayfarer.Reset();
        Wayfarer.Poll(loaded);
        return loaded;
    }

    private static void WeatherChecks()
    {
        var pool=Device.AllDevices;
        var d=new SatelliteDish{ReferenceId=80,Setting=0,UsedPower=10,Position=new(720,25,704)};
        pool.Add(d);
        WeatherRelay.Reset();
        WeatherRelay.Poll(false,0);
        Check(!WeatherRelay.Live && pool.Searches==0,"locked forecasts must not scan");
        Check(WeatherRelay.Check(out _) && !WeatherRelay.Live,"check alone does not unlock");
        WeatherRelay.Poll(true,1,true);
        Check(WeatherRelay.Live && Tick(d)==10,"small idle receiver adds no power transfer");
        int before=pool.Searches;
        for(int i=0;i<3600;i++)WeatherRelay.Poll(true,1+i/120d);
        Check(pool.Searches==before,"stationary receiver never rescans the base");
        int time=35;
        void Fails(string why){
            WeatherRelay.Poll(true,time+=4);
            Check(!WeatherRelay.Live && !WeatherRelay.Check(out _),why);
        }
        d.Horizontal=0;Fails("reset heading");
        d.Horizontal=120d/360;d.Vertical=0;Fails("reset elevation");
        d.Vertical=40d/90;d.IsBroken=true;Fails("broken");
        d.IsBroken=false;d.Powered=false;Fails("unpowered");
        d.Powered=true;d.OnOff=false;Fails("off");
        d.OnOff=true;d.IsStructureCompleted=false;Fails("packed up");
        d.IsStructureCompleted=true;d.IsBeingDestroyed=true;Fails("destroying");
        d.IsBeingDestroyed=false;d.RotatableBehaviour.IsMoving=true;Fails("slewing");
        d.RotatableBehaviour.IsMoving=false;
        d.InterrogatingContact=new(){Contacted=false};
        WeatherRelay.Poll(true,time+=4);
        Check(WeatherRelay.Live,"restore automatically even while in use");
        d.IsBeingDestroyed=true;
        pool.Add(new SatelliteDish{ReferenceId=81,Horizontal=0});
        pool.Add(new SatelliteDish{ReferenceId=82,Horizontal=122d/360,Vertical=38d/90});
        WeatherRelay.Poll(true,time+=4);
        Check(WeatherRelay.Live && MissionLedger.Payments==0,"aligned replacement, no repeat payout");
        WeatherRelay.Reset();
        pool.Clear();
        Check(!WeatherRelay.Live,"world reset");
        Console.WriteLine("PASS passive weather reception, loss, restoration, replacement, idle load and lookup budget.");
    }

    public static void Main()
    {
        WeatherChecks();
        MissionRadio.CheckCalls();
        var state=new MissionState();
        var dish=new SatelliteDish{ReferenceId=3,Position=new(8,0,0)};
        var second=new SatelliteDish{ReferenceId=4,Position=new(15,0,0),PowerCableNetwork=dish.PowerCableNetwork};
        var devices=Device.AllDevices;
        devices.Add(new SatelliteDish{ReferenceId=1,IsBroken=true});
        devices.Add(new SatelliteDish{ReferenceId=2,Position=new(100.1f,0,0)});
        devices.Add(new SatelliteDish{ReferenceId=7,IsCursor=true});
        void Link()=>Wayfarer.Act(state,WayfarerState.Connect,default);
        void Idle(string name)=>Check(Tick(dish)==dish.UsedPower && state.Link.KWh==0,name);
        Link();
        Check(!state.Link.Armed,"Unavailable before first check-in");
        state.StoryJob=12;
        Link();
        Check(!state.Link.Armed,"Invalid or out of range dishes");
        var boundary=new SatelliteDish{ReferenceId=8,Position=new(60,0,-80)};
        devices.Add(boundary);
        Link();
        Check(state.Link.Armed && state.Link.DishId==8,"Dish at exactly 100 m");
        Wayfarer.Act(state,WayfarerState.Disconnect,default);
        devices.Remove(boundary);
        devices.AddRange([second,dish]);
        Link();
        Check(state.Link.DishId==3,"Nearest intact dish");
        second.Position=default;
        Link();
        Check(state.Link.DishId==3 && Tick(second)==50,"Binding stable with closer dish on same grid");
        devices.Remove(dish);
        Wayfarer.Poll(state);
        Check(state.Link.DishId==3 && Tick(second)==50 && Tick(dish)==50,
            "Missing dish cannot silently move power demand to another circuit");
        devices.Add(dish);
        Wayfarer.Poll(state);
        dish.PowerCableNetwork.Valid=false; Idle("Invalid cable network"); dish.PowerCableNetwork.Valid=true;
        NetworkManager.IsClient=true; Idle("Client credit"); NetworkManager.IsClient=false;
        GameManager.RunSimulation=false; Idle("Simulation stopped"); GameManager.RunSimulation=true;
        WorldManager.IsGamePaused=true; Idle("Paused"); WorldManager.IsGamePaused=false;
        GameManager.GameState=GameState.Loading; Idle("Loading"); GameManager.GameState=GameState.Running;
        WorldManager.CurrentWorldId="Mars"; Idle("Other planet"); WorldManager.CurrentWorldId="Titan";
        dish.IsBroken=true; Idle("Broken"); dish.IsBroken=false;
        dish.OnOff=false; Idle("Off"); dish.OnOff=true;
        dish.Powered=false; Idle("No power"); dish.Powered=true;
        dish.Error=1; Idle("Error"); dish.Error=0;
        dish.RotatableBehaviour.IsMoving=true; Idle("Slewing"); dish.RotatableBehaviour.IsMoving=false;
        dish.Horizontal=123d/360; Idle("Wrong bearing"); dish.Horizontal=120d/360;
        dish.Vertical=37d/90; Idle("Wrong elevation"); dish.Vertical=40d/90;
        Check(WayfarerState.Aligned(118,42) && WayfarerState.Aligned(122,38) &&
            !WayfarerState.Aligned(double.NaN,40),"Dial boundaries");
        dish.InterrogatingContact=new(); Idle("Trader active"); dish.InterrogatingContact=null;
        dish.DishScannedContacts.ScannedContactData.Add(new(){CurrentTimeTillResolve=2});
        Idle("Resolving trader at idle-equivalent wattage");
        dish.DishScannedContacts.ScannedContactData.Clear();
        Check(Tick(dish,native:7500)==7500 && state.Link.KWh==0,"Non-idle demand");
        Tick(dish,7500);
        Check(state.Link.KWh==0 && state.Link.Watts==0,"Insufficient power for beam plus idle");
        float ui=50;
        Demand(dish,dish.PowerCableNetwork,ref ui);
        Check(ui==50 && state.Link.KWh==0,"Inspection cannot charge ship");
        var grid=dish.PowerCableNetwork;
        grid.PotentialLoad=9000;
        grid.CurrentLoad=grid.RequiredLoad=7550;
        Begin(grid);
        Demand(dish,grid,ref ui);
        End(grid);
        Check(state.Link.KWh==0,"A demand estimate without application must not charge the ship");

        // Default tick is half a second. Include one manual pause and one
        // save/reload at 2.5 h. Only 36,000 fully supplied ticks should count.
        for(int i=0;i<18000;i++)Check(Tick(dish)==7550,"Full medium load plus idle");
        Check(state.Link.KWh==18.75 && state.Link.Watts==7500,"Halfway after 2.5 hours");
        state=Reload(state);
        Check(state.Link.Armed && state.Link.KWh==18.75 && state.Link.DishId==3,"Restored physical dish");
        Wayfarer.Act(state,WayfarerState.Disconnect,default);
        Check(!state.Link.Armed && Tick(dish)==50 && state.Link.KWh==18.75,"Pause preserves energy");
        devices.Remove(second);
        Link();
        for(int i=0;i<17999;i++)Tick(dish);
        Wayfarer.Poll(state);
        Check(!state.Link.Complete && MissionLedger.Credits==0 && state.Link.ValidSnapshot(),"No early award");
        using var packet=new MemoryStream();
        state.Link.Write(new RocketBinaryWriter(packet));
        packet.Position=0;
        var client=new WayfarerState();
        client.Read(new RocketBinaryReader(packet));
        Check(client.ValidSnapshot() && client.KWh==state.Link.KWh && client.Watts==7500 &&
            client.DishId==dish.ReferenceId && client.Status==state.Link.Status,"Network snapshot");
        Tick(dish);
        Check(state.Link.Complete && state.Link.KWh==37.5 && !state.Link.Armed && Tick(dish)==50,
            "Exactly five hours, automatic cutoff");
        MissionLedger.Crew=0;
        state=Reload(state);
        Check(!state.Link.Paid && MissionLedger.Credits==0,"Pending payout until crew online");
        MissionLedger.Crew=2;
        Wayfarer.Poll(state);
        state=Reload(state);
        Link();
        Check(state.Link.Paid && !state.Link.Armed && MissionLedger.Payments==1 && MissionLedger.Credits==20000,
            "Single crew award across save/reload");
        state=new MissionState{StoryJob=12};
        Link();
        dish.Setting=2000;
        Check(Tick(dish)==2050 && state.Link.KWh==1000d/3600000,"Partial output follows power setting");
        state.Link.Delivered(50000,2699.97);
        Check(Tick(dish)==1050 && state.Link.Complete,"Limit final demand to remaining joules");
        Console.WriteLine("PASS Wayfarer hardware, host authority, alignment, native loads, 36,000 powered ticks, pause, save, sync and one 20,000-credit payout.");
    }
}

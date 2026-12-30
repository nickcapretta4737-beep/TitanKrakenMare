using Assets.Scripts;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Pipes;

namespace KrakenMare;

// Receiving a bulletin needs only an idle receiver. It never binds a
// transmitter, changes its settings, or draws power for the reactor.
internal static class WeatherRelay
{
    internal const string Target="120° horizontal, 40° vertical (±2°)";
    internal static bool Live => GameManager.RunSimulation ? connected : Remote;
    internal static bool Remote;
    private static bool connected;
    private static SatelliteDish receiver;
    private static double next;

    internal static void Reset()
    {
        receiver=null;
        connected=Remote=false;
        next=0;
    }

    private static bool Powered(SatelliteDish d)=>Wayfarer.Installed(d) && !d.IsBroken &&
        d.OnOff && d.Powered && d.Error==0;
    private static bool Aimed(SatelliteDish d)=>d.RotatableBehaviour!=null && !d.RotatableBehaviour.IsMoving &&
        WayfarerState.Aligned(d.Horizontal*d.MaximumHorizontal,d.Vertical*d.MaximumVertical);

    private static bool Find(out SatelliteDish candidate)
    {
        candidate=null;
        if(Powered(receiver) && Aimed(receiver))return true;
        receiver=null;
        foreach(var device in Device.AllDevices.Active()){
            if(device is not SatelliteDish d || !Powered(d))continue;
            if(Aimed(d)){receiver=d;return true;}
            candidate??=d;
        }
        return false;
    }

    internal static bool Check(out string status)
    {
        bool ready=Find(out var dish);
        status=ready ? "Wayfarer signal received." :
            !dish ? "Station online. Power a satellite dish on Titan. A small one works." :
            dish.RotatableBehaviour?.IsMoving==true ? "Wait for the dish to stop moving." :
            $"Dish at {dish.Horizontal*dish.MaximumHorizontal:0.0}° H / {dish.Vertical*dish.MaximumVertical:0.0}° V. Aim for {Target}.";
        return ready;
    }

    internal static void Poll(bool unlocked,double now,bool immediate=false)
    {
        if(!unlocked){connected=false;receiver=null;next=0;return;}
        if(!immediate && now<next && next-now<=3)return;
        connected=Find(out _);
        next=now+(connected?1:3);
    }
}

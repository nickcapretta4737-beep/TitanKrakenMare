using Assets.Scripts;

namespace KrakenMare;

internal static class Research
{
    // Mission state is replaced on client snapshots. Read the current reference once,
    // including on the native simulation thread. Never touch Unity components here.
    internal static int Level(int first)
    {
        var crew=MissionControl.State?.Expedition;
        if(crew==null || !Titan.IsWorld(WorldManager.CurrentWorldId))return 0;
        int bits=System.Threading.Volatile.Read(ref crew.Research);
        return ((bits>>first)&3) switch {3=>2,1=>1,_=>0};
    }
}

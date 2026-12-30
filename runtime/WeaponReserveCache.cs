namespace KrakenMare;

// Display only. Keep IDs, never a player, weapon or world alive across saves.
internal struct WeaponReserveCache
{
    private (int World,long Owner,bool Left,long Gun,long Magazine,int Loaded,double ReloadUntil,bool Reloading) last;
    private double sampled;
    private bool valid;
    internal int Count;

    internal void Clear()=>valid=false;

    internal bool NeedsScan(double now,
        (int World,long Owner,bool Left,long Gun,long Magazine,int Loaded,double ReloadUntil,bool Reloading) current)
    {
        if(valid && now>=sampled && now<sampled+.1d && current==last)return false;
        last=current;
        sampled=now;
        valid=true;
        return true;
    }
}

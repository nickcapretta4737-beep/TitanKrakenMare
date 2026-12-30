using System;

namespace KrakenMare;

// Species indices are shared by the host, save record and visual snapshots.
internal static class AlienRules
{
    internal const int Stalker = 0, Mantis = 1, Burrower = 2, Flyer = 3, KindCount=4;
    // Reserve a full group even after casualties. New hunts never replenish
    // a fighting pack or use the vacant positions next to a lone burrower.
    // Slot five is exclusively for a single answer to a completed base call.
    internal const int PackWidth = 5, Capacity = PackWidth+1;
    // The live limit is shared. Extra records keep a survey separate from
    // the roaming pack, including its three-minute cosmetic bodies.
    internal const int FlyerSlot=Capacity+6, SnapshotSlots=FlyerSlot+1;
    internal const double HowlSeconds = 25d, FlyerHowlSeconds=60d;
    internal const float HowlRange = 154f;
    internal static bool FitsSlot(int kind,int slot) => kind==Flyer ? slot==FlyerSlot :
        slot>=Capacity ? slot<FlyerSlot && kind==Stalker :
        slot==PackWidth ? kind==Burrower : (uint)kind<Flyer && (uint)slot<PackSize(kind);
    internal static int Rank(int slot) => slot<Capacity ? slot : (slot-Capacity)%2;

    // A missed window expires. Never send two waves back-to-back when a
    // defender returns, the tide drops or the first landing day ends.
    internal static int ScanWave(int elapsed,int duration,int sent)
    {
        int half=duration/2;
        if(sent==0 && elapsed>=2 && elapsed<=half-5)return 1;
        if(sent is 0 or 1 && elapsed>=half && elapsed<=duration-5)return 2;
        return 0;
    }
    // Keep the original four-minute seed buckets for existing saves. They
    // are independent of the much longer, randomized encounter countdown.
    internal const double BodyLifetime = 180d, MinInterval = 480d, MaxInterval = 840d;
    internal const double Recovery=360d, ReplacementDelay=30d;
    internal const float HuntClearance = 25f, PatrolClearance = 48f;
    internal const string Organics = "ItemKrakenAlienOrganics";
    internal const int OrganicStackLimit = 50;
    internal const int ShotDamage = 25, SlugMultiplier = 3;
    internal enum Round { Handgun, Smg, Slug, Rifle }
    internal const float HandgunInterval = .32f, PumpInterval = 2f * HandgunInterval;
    internal static int DropQuantity(int kind) => kind switch { Stalker => 2, Mantis => 3, Flyer => 10, _ => 5 };
    internal const float ChargeRange = 42f, NoticeRange = 80f;
    internal static int Species(int roll) => roll < 70 ? Stalker : roll < 93 ? Mantis : Burrower;
    internal static int PackSize(int kind) => kind switch { Stalker => 5, Mantis => 3, _ => 1 };
    internal static int Strength(int kind) => kind switch { Stalker or Flyer => 1, Mantis => 2, _ => 3 };
    internal static int Health(int kind) => kind==Flyer ? 100 : (100 + 50 * kind) * Strength(kind);
    internal static float ClawDamage(int kind) => 10f * Strength(kind);
    internal static float SuitFraction(int kind) => .10f * Strength(kind);
    internal static float HelmetFraction(int kind) => SuitFraction(kind)*.5f;
    internal static float StructureFraction(int kind) => (kind == Burrower ? .09f : .055f) * Strength(kind);
    internal static int Lane(int rank) => (rank % 2 == 0 ? -1 : 1) * ((rank + 1) / 2);
    // Distance to the first solid contact in metres. The host identifies the
    // weapon before tracing, so all targets use the same range curve.
    internal static float ImpactMultiplier(Round round,float distance)
    {
        if(round==Round.Rifle)return SlugMultiplier;
        (float full,float end)=round switch { Round.Slug=>(10f,25f),Round.Smg=>(35f,100f),_=>(25f,70f) };
        float remaining=Math.Min(1f,Math.Max(0f,(end-distance)/(end-full)));
        return round==Round.Slug ? SlugMultiplier*remaining*remaining : remaining;
    }

    internal static int Wound(int health, bool head, float multiplier=1f)
    {
        // Hunter health is integral. Round once before applying the head bonus.
        int body=multiplier>0f ? Math.Max(1,(int)Math.Round(ShotDamage*multiplier)) : 0;
        return Math.Max(0, health - body * (head ? 2 : 1));
    }
    internal static bool CutsSuit(int hits) => hits >= 3;
    internal static float RunSpeed(int kind) => kind switch { Stalker => 11f, Mantis => 13f, _ => 8f };
    // Uniform scale about the feet, derived from the replicated species.
    // Reach and clearance can use this without changing health or damage.
    internal static float Size(int kind) => kind==Burrower ? 3f : 1f;
    internal static float Height(int kind) => kind switch { Stalker => 1.5f, Mantis => 2.2f, Flyer=>2.6f, _ => 1.1f*Size(kind) };
    internal static float PoseRadius(int kind) => kind==Flyer ? 6f : 3f*Size(kind);

    // A new server can spend days waiting for its first crew. Start at zero
    // on arrival, then follow the host's accumulated world seconds, including
    // "orbital simulate". The sky phase and wall clock never enter this timer.
    internal const double WaitingForCrew=-1d;
    internal static double AdvanceAge(double age,double elapsed,bool landed)
    {
        if(age<0 || !double.IsFinite(age))return landed ? 0d : WaitingForCrew;
        return double.IsFinite(elapsed) ? Math.Max(0d,age+elapsed) : age;
    }

    // Earlier versions didn't record the landing or even write a wildlife
    // record before the first encounter. The native accumulated counter can
    // include hours from a previous map in the same process. On migration
    // only, the saved orbit (minus its starting phase) can shorten that age.
    // It may never advance a young save into its first hunt.
    internal static double LegacyAge(double? accumulated,uint daysPast,int day,
        double? simulation=null,double scale=0d,double offset=0d)
    {
        double age=accumulated is double seconds && double.IsFinite(seconds) && seconds>=0d
            ? seconds : daysPast>0 && day>0 ? day : WaitingForCrew;
        if(age>0d && simulation.HasValue && scale>0d && double.IsFinite(scale)){
            double orbit=simulation.Value/scale-offset*(day/1200d);
            if(orbit>=-.001d && orbit<day-.001d)age=Math.Min(age,orbit);
        }
        return age>0d ? age : WaitingForCrew;
    }

    internal static int Window(double seconds,int day)
    {
        if (day <= 0 || !double.IsFinite(seconds) || seconds < day) return -1;
        return (int)Math.Min(int.MaxValue-1,Math.Floor((seconds-day)/240d));
    }

    // Start the cooldown from actual placement. Crossing a window boundary
    // or speeding up the sky cannot put two encounters back to back.
    internal static double Interval(int seed,int window) =>
        MinInterval+Roll(seed,window,0)%((int)(MaxInterval-MinInterval)+1);
    // A late kill can leave a body on the map beyond the cooldown. Let it
    // finish its three minutes before reusing the slots for another pack.
    internal static bool Due(int window,int lastWindow,double now,double nextHunt,bool occupied=false) =>
        !occupied && window>=0 && window>lastWindow && now>=nextHunt;

    // Migrate the four-to-six-minute countdown once. Version 4 saves
    // already used the longer interval.
    internal static double Remaining(double seconds,int version)
    {
        if(version is >=5 and <=11)seconds*=2d;
        return seconds is >=0d and <=MaxInterval ? seconds : 0d;
    }

    internal static int Roll(int seed,int window,int stream)
    {
        uint v = unchecked((uint)seed ^ (uint)(window+1)*0x9e3779b9u ^ (uint)(stream+1)*0x85ebca6bu);
        v ^= v >> 16;
        v = unchecked(v * 0x7feb352du);
        v ^= v >> 15;
        v = unchecked(v * 0x846ca68bu);
        return (int)((v ^ (v >> 16)) & 0x7fffffffu);
    }
}

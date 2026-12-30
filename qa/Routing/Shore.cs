using Assets.Scripts.Objects;
using Objects.Pipes;
using UnityEngine;

namespace KrakenMare;

// Local coordinates. The sea lies at y=0. The beach ends at z=0, one metre
// up. A flat deck begins at z=2, three metres up. Only the two-metre-wide
// stairs connect them. The direct bearing to the player goes over water.
internal enum Access { None, Ramp, Steps, Ledge, Bridge, Wall, Elbow, LongBridge }
internal static partial class AlienTerrain
{
    private static readonly Structure deck=new("StructureCompositeFloorGrating");
    private static readonly Structure frame=new("StructureFrame");
    private static readonly Structure stairs=new("StructureStairs");
    private static readonly Structure ramp=new("StructureRamp");
    private static readonly Structure secondStairs=new("StructureStairs");
    private static readonly AccessBridge panel=new();
    internal static Access Entrance;
    internal static float Offset;
    internal static bool Hint, Fold, MissingDeck;
    internal static int Probes, Hints;
    internal static float FrameDamage=>frame.DamageState.Total;

    internal static void Reset(Access access,float offset,bool hint=false)
    {
        Entrance=access;
        Offset=offset;
        Hint=hint;
        Fold=MissingDeck=false;
        Probes=Hints=0;
        searchedAt=double.NegativeInfinity;
        ramp.CenterPosition=stairs.CenterPosition=new(Offset,2,1);
        panel.CenterPosition=new(Offset,2.87f,1);
        secondStairs.CenterPosition=new(17,4,16);
        foreach(var part in new Structure[]{deck,frame,stairs,ramp,panel})part.DamageState.Total=0;
    }

    // Most scenarios force a search without collider hints. For the distant
    // approach and the elbow use the real ranking and bank tests.
    internal static int Nearby(Vector3 start,float range,Collider[] hits)
    {
        Hints++;
        if(!Hint)return 0;
        int count=0;
        void Add(Structure s)
        {
            if(Vector3.Distance(s.CenterPosition,start)<=range)hits[count++]=new(s);
        }
        if(Entrance==Access.Ramp)Add(ramp);
        if(Entrance is Access.Steps or Access.Elbow)Add(stairs);
        if(Entrance==Access.Elbow)Add(secondStairs);
        if(Entrance==Access.LongBridge)Add(panel);
        return count;
    }
    private static BridgeDeck Deck(AccessBridge part)=>default;
    private readonly struct BridgeDeck
    {
        internal bool Ends(out Vector3 a,out Vector3 b)
        {
            a=panel.CenterPosition;
            b=a+Vector3.forward*6f;
            return !Fold;
        }
    }
    private static Structure Part(Collider c)=>c.Part;
    internal static bool Sound(Structure part)=>part;

    private static float Surface(float x,float z,out Structure part)
    {
        part=null;
        if(Entrance==Access.LongBridge){
            if(z<0)return 3f;
            if(z>=8){part=deck;return 3f;}
            if(Math.Abs(x-Offset)>1f || Fold)return -3f;
            part=panel;
            return 3f;
        }
        if(z<0)return Entrance==Access.Bridge?3f:1f;
        if(Entrance==Access.Wall && z<.2f){part=frame;return 7f;}
        if(Entrance==Access.Elbow && z>=2f)
        {
            if(x is >=3 and <5 && z<15){part=deck;return 3f;}
            if(z is >=15 and <17 && x is >=3 and <21)
            {
                if(x<16){part=deck;return 3f;}
                if(x<18){part=secondStairs;return 3f+MathF.Ceiling((x-16f)*5f)*.2f;}
                part=frame;
                return 5f;
            }
            return -3f;
        }
        if(z>=2f)
        {
            if(z>12 || x<Math.Min(-3f,Offset-1f) || x>Math.Max(3f,Offset+1f) ||
               MissingDeck && z is >=4f and <6f)return -3f;
            part=deck;
            return 3f;
        }
        if(Entrance==Access.Ledge && Math.Abs(x)<3f){part=frame;return 3f;}
        if(Math.Abs(x-Offset)<=1f)
        {
            if(Entrance==Access.Ramp){part=ramp;return 1f+z;}
            if(Entrance is Access.Steps or Access.Elbow){part=stairs;return 1f+MathF.Ceiling(5f*z)*.2f;}
            if(Entrance==Access.Bridge && !Fold){part=panel;return 3f;}
        }
        return z==0f && Entrance!=Access.Bridge ? 1f : -3f;
    }

    // Emulate vertical terrain and solid-structure raycasts. The actual
    // Step, Connected and ClimbPath runtime checks run against this world.
    internal static bool Ground(Vector3 origin,float reach,float sea,out Vector3 feet,out Structure part,bool deckOnly=false)
    {
        Probes++;
        var h=Surface(origin.x,origin.z,out part);
        feet=new(origin.x,h,origin.z);
        return h<=origin.y && h>origin.y-reach && (!deckOnly || part) && Dry(feet,sea);
    }
    internal static bool Dry(Vector3 feet,float sea)=>float.IsFinite(feet.sqrMagnitude) && feet.y>sea+.04f;
    internal static bool Footing(Structure part,Collider hit=null)=>part && !(part==panel && Fold);
    internal static bool Folded(Structure part,Vector3 from,Vector3 to)=>Fold && part==panel;
    internal static bool RetractedBetween(Vector3 a,Vector3 b)=>Fold && Math.Max(a.z,b.z)>0f && Math.Min(a.z,b.z)<2f;
    internal static bool Vulnerable(Structure part)=>Footing(part);
    internal static bool CanBurrow(Vector3 feet,Structure support)=>!support;
    internal static bool SpawnSite(Vector3 site,int kind,Vector3 feet,float sea,bool roaming)=>true;
    internal static bool ClearBody(Vector3 feet,int kind,Structure support)
    {
        // Sample the lower capsule at 45 degrees to its axis. Apply the
        // current species scale, including the giant's wider reach.
        float size=AlienRules.Size(kind);
        // The fixed landing's open doors stand just inside its side edges.
        if(Entrance==Access.LongBridge && feet.z is >.9f and <2.9f &&
           Math.Abs(feet.x-Offset)>(size>2f ? .30f : .58f))return false;
        float radial=.32f*size*MathF.Sqrt(.5f);
        float clearance=.48f*size-radial;
        for(int i=0;i<8;i++)
        {
            var x=feet.x+radial*MathF.Sin(i*MathF.PI/4);
            var z=feet.z+radial*MathF.Cos(i*MathF.PI/4);
            float h=Surface(x,z,out var part);
            if(part && part!=support && h>feet.y+clearance)return false;
        }
        return true;
    }
    internal static bool Blocked(Vector3 a,Vector3 b,out Structure wall,out Vector3 point)
    {
        // Include risers and ramp faces in horizontal chest tests. Refine
        // the first contact to much less than ClimbPath's 6 cm tolerance.
        int n=Math.Max(1,(int)MathF.Ceiling(Vector3.Distance(a,b)/.05f));
        for(int i=1;i<=n;i++)
        {
            point=Vector3.Lerp(a,b,(float)i/n);
            if(point.y>Surface(point.x,point.z,out wall))continue;
            float lo=(float)(i-1)/n,hi=(float)i/n;
            for(int j=0;j<10;j++)
            {
                var m=(lo+hi)*.5f;
                var p=Vector3.Lerp(a,b,m);
                if(p.y>Surface(p.x,p.z,out _))lo=m;
                else hi=m;
            }
            point=Vector3.Lerp(a,b,hi);
            return true;
        }
        point=b;
        wall=null;
        return false;
    }
}

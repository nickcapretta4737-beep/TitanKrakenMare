using System;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using UnityEngine;

namespace KrakenMare;

// Row zero is the south edge. Each row holds four 64-bit words, with
// bit zero at its west end. Rendering only reads the main thread's copy.
internal static partial class ChartSurvey
{
    private const int Side=256, Words=Side*Side/64;
    private static readonly ulong[] explored=new ulong[Words];
    private static readonly int[] changedAt=new int[Words];
    private static int population,seed;
    private static string planet;
    private static OrbitalSimulation world;
    private static bool authority,warned;
    private static float next;
    internal static int Revision {get;private set;}
    internal static bool DeepUnlocked {get;private set;}

    internal static bool Revealed(int ix,int iz)=>(uint)ix<Side && (uint)iz<Side &&
        (explored[iz*4+(ix>>6)]&(1UL<<(ix&63)))!=0;

    private static bool Current=>world!=null && ReferenceEquals(world,OrbitalSimulation.System) &&
        planet==WorldManager.CurrentWorldId && seed==WorldManager.Seed;
    private static bool Host=>GameManager.RunSimulation && !NetworkManager.IsClient;
    internal static void UnlockDeep()
    {
        if(!authority || !Current || !Host || DeepUnlocked)return;
        DeepUnlocked=true;
        Revision++;
    }

    private static void Add(int index,ulong bits)
    {
        bits&=~explored[index];
        if(bits==0)return;
        explored[index]|=bits;
        changedAt[index]=Revision+1;
        while(bits!=0){population++;bits&=bits-1;}
    }

    internal static int Radius=>40+10*Research.Level(24);
    private static void Discover(float x,float z)
    {
        if(!(x>=-2048 && x<2048 && z>=-2048 && z<2048))return;
        int col=(int)Math.Floor(x/16)+128,row=(int)Math.Floor(z/16)+128;
        int radius=Radius, extent=(radius+8)/16;
        for(int j=Math.Max(0,row-extent);j<=Math.Min(255,row+extent);j++){
            float dz=j*16-2040-z;
            for(int i=Math.Max(0,col-extent);i<=Math.Min(255,col+extent);i++){
                float dx=i*16-2040-x;
                if(dx*dx+dz*dz<=radius*radius)Add(j*4+(i>>6),1UL<<(i&63));
            }
        }
    }

    private static void Explore()
    {
        if(population==Side*Side || GridController.World==null)return;
        int before=population;
        foreach(var h in Human.AllHumans){
            if(!h || h.IsDead || h.IsCursor || h.IsBeingDestroyed || h.ReferenceId<=0 ||
               h.State!=EntityState.Alive || h.IsSleeping || h.GridController!=GridController.World ||
               !h.IsLocalPlayer && (h.OwnerClientId==0 || h.OrganBrain?.IsOnline!=true) ||
               h.ParentSlot?.Parent is LanderCapsule {IsDescending:true} || Cell.IsInCrewModule(h.Cell,out _))continue;
            var p=h.Position;
            if(p.y>=0 && p.y<1500 && WorldManager.HasGravityAtHeight(p.y))Discover(p.x,p.z);
        }
        if(population!=before)Revision++;
    }

    internal static void Reset()
    {
        ResetNetwork();
        world=null;planet=null;authority=DeepUnlocked=warned=false;
        next=0;population=0;
        Array.Clear(explored,0,Words);
        Array.Clear(changedAt,0,Words);
        Revision++;
    }

    private static void Warn(Exception error)
    {
        if(!warned)Debug.LogWarning("Titan chart update skipped. "+error.Message);
        warned=true;
    }

    internal static void Tick(bool holding)
    {
        if(!Titan.IsWorld(WorldManager.CurrentWorldId) || OrbitalSimulation.System==null ||
           !Host && NetworkManager.NetworkRole!=NetworkRole.Client){
            if(world!=null)Reset();
            return;
        }
        try{
            if(!Current || authority!=Host){
                Reset();
                world=OrbitalSimulation.System;
                planet=WorldManager.CurrentWorldId;
                seed=WorldManager.Seed;
                authority=Host;
                Restore();
            }
            float now=Time.unscaledTime;
            if(now<next && next-now<=.26f)return;
            next=now+.25f;
            if(authority && !holding)Explore();
            if(registered)Sync(now);
        }catch(Exception error){Warn(error);}
    }
}

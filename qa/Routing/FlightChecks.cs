using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using UnityEngine;

namespace UnityEngine
{
    internal class GameObject { internal int layer; }
    internal readonly record struct Bounds(Vector3 Center)
    {
        // Point-sized pieces make wall and splash boundaries unambiguous.
        internal Vector3 ClosestPoint(Vector3 p)=>Center;
    }
    internal enum ForceMode { VelocityChange }
    internal sealed class Rigidbody
    {
        internal Vector3 velocity;
        internal void AddForce(Vector3 force,ForceMode mode)=>velocity+=force;
    }
    internal static class Time { internal const float fixedDeltaTime=.01f; }
}
namespace Assets.Scripts.Networking
{
    internal static class NetworkManager { internal static bool IsClient; }
}
namespace KrakenMare
{
    internal static class GameManager { internal static bool RunSimulation=true; }
    internal static class AlienVisuals
    {
        internal static Vector3 Mouth(int kind,Vector3 p,Vector3 f,float t)=>p+f*1.32f+Vector3.up*1.35f;
    }
    internal static partial class AlienDirector
    {
        internal static double previous;
        internal static readonly double[] received=new double[Count];
        internal static List<Human> NearbyCrew=>listeners;
    }

    internal static partial class Program
    {
        private static void SplashChecks()
        {
            AlienTerrain.Reset(Access.Wall,0);
            AlienDirector.Start(new(0,10,-18),AlienRules.FlyerSlot,AlienRules.Flyer);
            var player=AlienDirector.Player;
            var origin=player.CenterPosition=new(0,2.5f,-.5f);
            var crew=AlienDirector.NearbyCrew;
            player.Wounds=0;
            var nearby=new Human{ReferenceId=2, CenterPosition=origin+Vector3.left*2};
            var shielded=new Human{ReferenceId=3, CenterPosition=origin+Vector3.forward*1.5f};
            var distant=new Human{ReferenceId=4, CenterPosition=origin+Vector3.right*4};
            var corpse=new Human{ReferenceId=5,CenterPosition=origin,IsDead=true};
            crew.AddRange([nearby,shielded,distant,corpse]);
            var panel=new Structure("StructureFrame"){CenterPosition=origin+Vector3.right};
            var stair=new Structure("StructureStairs"){CenterPosition=origin+Vector3.left*2};
            var protectedPanel=new Structure("StructureFrame"){CenterPosition=shielded.CenterPosition};
            var farPanel=new Structure("StructureFrame"){CenterPosition=distant.CenterPosition};
            Physics.Spray=[new(panel),new(panel),new(stair),new(stair),new(farPanel),new(protectedPanel)];
            NetworkManager.IsClient=true;
            AlienDirector.SplashAcid(origin,panel);
            NetworkManager.IsClient=false;
            GameManager.RunSimulation=false;
            AlienDirector.SplashAcid(origin,panel);
            GameManager.RunSimulation=true;
            Check(AlienDirector.Claws==0 && panel.DamageState.Total==0,"No client or paused splash damage");
            AlienDirector.SplashAcid(origin,panel);
            Check(player.Wounds==1 && nearby.Wounds==1 && shielded.Wounds==0 && distant.Wounds==0 && corpse.Wounds==0,
                "Splash hurts nearby live crew only with line of sight");
            Check(panel.DamageState.Total==6 && stair.DamageState.Total==6,
                "Direct hits and additional colliders do not multiply damage");
            Check(farPanel.DamageState.Total==0 && protectedPanel.DamageState.Total==0,
                "Splash stops at solid cover and the radius");
            AlienDirector.SplashAcid(origin,panel);
            Check(stair.DamageState.Total==12 && panel.DamageState.Total==12,"A later splash can hit the same structure");
            crew.RemoveRange(1,crew.Count-1);
            Physics.Spray=[];
        }

        // Run the real host attack cycle. Aircraft spawn 21m behind the
        // caller and 12m above its footing. Physics integration below only
        // supplies player movement, without simulating the Unity engine.
        private static AlienHunter Capture(float dt)
        {
            AlienTerrain.Reset(Access.None,0);
            var h=AlienDirector.Start(new(0,13,-23),AlienRules.FlyerSlot,AlienRules.Flyer);
            var player=AlienDirector.Player;
            player.CenterPosition=new(0,1.9f,-2);
            player.Wounds=0;
            double end=clock+12;
            bool emitted=false,landed=false;
            while(clock<end && h.Held==0)
            {
                clock+=dt;
                var before=h.Feet;
                if(!h.Flight(clock,dt,0,player))throw new Exception("Flyer despawned in combat");
                if(!(Vector3.Distance(h.Feet,before)<=15f*dt+.001f && h.Speed>=0 && h.Speed<20f))
                    throw new Exception("Invalid aircraft velocity");
                emitted|=h.AcidId>0;
                landed|=h.AcidId<0;
            }
            Check(emitted && landed && player.Wounds==1,$"dt={dt} first pass launches and lands a single acid hit");
            Check(h.Held==player.ReferenceId,$"dt={dt} second pass catches player, feet={h.Feet}");
            return h;
        }

        private static void SpitTrajectory(float dt)
        {
            foreach(bool wall in new[]{false,true})
            {
                AlienTerrain.Reset(wall ? Access.Wall : Access.None,0);
                var h=AlienDirector.Start(new(0,9,-10),AlienRules.FlyerSlot,AlienRules.Flyer);
                var player=AlienDirector.Player;
                player.Wounds=0;
                var mark=player.CenterPosition=new(0,2,wall ? 1.5f : -2f);
                double end=clock+4;
                while(clock<end && h.AcidId==0)h.Flight(clock+=dt,dt,0,player);
                Check(h.AcidId>0 && h.AcidVelocity.magnitude<=19.01f,$"dt={dt} finite acid launch");
                if(!wall)player.CenterPosition+=Vector3.right*5f;
                while(clock<end && h.AcidId>0)h.Flight(clock+=dt,dt,0,player);
                Check(h.AcidId<0 && player.Wounds==0,$"dt={dt} shielded or dodging target escapes acid");
                if(wall)
                    Check(AlienTerrain.FrameDamage==6 && MathF.Abs(h.AcidPoint.z)<.001f,
                        "First blocking panel takes the acid hit");
                else
                    Check(Vector3.Distance(h.AcidPoint,mark)<.001f,"Acid travels toward the original mark");
            }
        }

        private static void FlightChecks(float dt)
        {
            SplashChecks();
            SpitTrajectory(dt);
            var guard=AlienDirector.Start(new(0,13,-23),AlienRules.FlyerSlot,AlienRules.Flyer);
            AlienDirector.AssaultActive=true;
            var original=guard.Feet;
            Check(guard.Flight(clock+61,dt,0,null) && (guard.Feet-original).sqrMagnitude>0 &&
                  guard.Held==0 && guard.Attack==0,"Assault hawk circles throughout the revival window");
            AlienDirector.AssaultActive=false;
            var h=Capture(dt);
            var player=AlienDirector.Player;
            var body=new Rigidbody();
            player.HasAuthority=false;
            AlienDirector.GripForce(player,body,0);
            player.HasAuthority=true;
            AlienDirector.GripForce(new Human{ReferenceId=42,CenterPosition=player.CenterPosition},body,0);
            NetworkManager.IsClient=true;
            AlienDirector.previous=clock;
            AlienDirector.received[AlienRules.FlyerSlot]=clock-1;
            AlienDirector.GripForce(player,body,0);
            NetworkManager.IsClient=false;
            Check(body.velocity.sqrMagnitude==0,"Grip ignores remote proxies, bystanders and stale packets");
            double start=clock;
            float height=player.CenterPosition.y;
            while(clock<start+4 && h.Held!=0)
            {
                h.Flight(clock+=dt,dt,0,player);
                for(int i=0;i<Mathf.RoundToInt(dt/Time.fixedDeltaTime);i++)
                {
                    AlienDirector.GripForce(player,body,0);
                    player.CenterPosition+=body.velocity*Time.fixedDeltaTime;
                    if(!(body.velocity.magnitude<=5.001f))throw new Exception("Unbounded player carry speed");
                }
            }
            Check(player.CenterPosition.y>height+2 && player.Wounds>1,"Player lifted and attacked during capture");
            Check(h.Held==0 && clock-start>=2.4 && clock-start<2.7,"Timed grip ends after 2.5 s");
            h=Capture(dt);
            AlienTerrain.Entrance=Access.Wall;
            h.Feet=new(0,2.1f,-.4f);
            player.CenterPosition=new(0,1.9f,.4f);
            h.Flight(clock+=dt,dt,0,player);
            Check(h.Held==0,"A wall between the claws and the player breaks the grip");
            h=Capture(dt);
            player.CenterPosition+=Vector3.right*4f;
            h.Flight(clock+=dt,dt,0,player);
            Check(h.Held==0,"An escaping player cannot be yanked back from a distance");
            h=Capture(dt);
            h.Health=0;
            h.Died=clock;
            h.Feet=new(0,13,-5);
            h.Flight(clock+=dt,dt,0,player);
            Check(h.Held==0 && h.Death<1f,"Death releases the player before body can be harvested");
            while(clock<h.Died+4 && h.Death<1)
            {
                var before=h.Feet;
                h.Flight(clock+=dt,dt,0,player);
                if(Vector3.Distance(before,h.Feet)>18f*dt+.05f)throw new Exception("Unbounded falling speed");
            }
            Check(h.Death==1f && MathF.Abs(h.Feet.y-1f)<.01f,"Falling remains settle on the beach");
            Check(!h.Flight(h.Died+AlienRules.BodyLifetime,dt,0,null),"Unharvested flyer expires at original deadline");
        }
    }
}

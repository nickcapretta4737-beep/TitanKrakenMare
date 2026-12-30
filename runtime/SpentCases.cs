using Assets.Scripts;
using Assets.Scripts.Objects.Weapons;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace KrakenMare;

internal static partial class AlienArms
{
    // Cosmetic only. Queue the replicated fire edge, then sample the port
    // after the arm solver has positioned the receiver on the opening frame.
    private static class SpentCases
    {
        private struct Case
        {
            internal ProjectileLauncher Gun;
            internal Firearm Type;
            internal double Start;
            internal float Side,Spin;
            internal Vector3 P,V,Previous;
            internal Quaternion R;
            internal bool Flying;
        }

        private static readonly Case[] shots=new Case[24];
        private static readonly Mesh[] shapes=new Mesh[4];
        private static Material brass,hull;
        private static int cursor;
        private static bool active;

        internal static void Schedule(ProjectileLauncher gun)
        {
            var owner=gun.RootParentHuman;
            if(!owner)return;
            var kind=KindOf(gun.PrefabName);
            if(owner.IsLocalPlayer)ViewKick.Fire(gun,kind);
            if(Electric(gun.PrefabName))return;
            double time=kind switch { Firearm.Pump=>.251, Firearm.Rifle=>.34,Firearm.SMG=>.037,_=>.040 };
            shots[cursor]=new Case{Gun=gun,Type=kind,Start=Time.timeAsDouble+time,
                Side=owner.LeftHandSlot==gun.ParentSlot?-1:1,Spin=635f+(cursor*89%270)};
            cursor=(cursor+1)%shots.Length;
            active=true;
        }

        private static Mesh Shape(Firearm kind)
        {
            int n=(int)kind;
            if(shapes[n])return shapes[n];
            if(!brass){
                var shader=RodVisuals.FindShader("Standard") ?? RodVisuals.FindShader("Legacy Shaders/Diffuse");
                if(!shader)return null;
                brass=RodVisuals.Material(shader,"spent brass",new Color32(205,155,78,255),.69f,.57f);
                hull=RodVisuals.Material(shader,"spent hull",new Color32(145,36,29,255),.08f,.34f);
            }
            bool pump=kind==Firearm.Pump;
            float half=kind switch { Firearm.Pump=>33,Firearm.Rifle=>25,Firearm.SMG=>10,_=>12 };
            float r=pump?10:kind==Firearm.SMG?5:6;
            var model=new WeaponMetal();
            model.Axle(Coating.Copper,half,half-2,0,r+.8f,r+.8f,0,12);
            model.Axle(Coating.Copper,half-2,half-(pump?13:4),0,r-.3f,r,0,12);
            float end=kind==Firearm.Rifle?-half+9:-half;
            model.Axle(pump?Coating.Rubber:Coating.Copper,half-(pump?13:4),end,0,r,r,r-1,12);
            if(kind==Firearm.Rifle)model.Axle(Coating.Copper,end,-half,0,r,4,3,12);
            var mesh=new Mesh{name="Blackwater ejection "+kind};
            mesh.SetVertices(model.P);mesh.SetNormals(model.N);
            mesh.subMeshCount=pump?2:1;
            mesh.SetTriangles(model.I[(int)Coating.Copper],0);
            if(pump)mesh.SetTriangles(model.I[(int)Coating.Rubber],1);
            return shapes[n]=mesh;
        }

        internal static void Draw()
        {
            ViewKick.Tick();
            if(!active)return;
            var camera=CameraController.CurrentCamera;
            if(!camera || !camera.isActiveAndEnabled)return;
            var layer=(camera.cullingMask&1)!=0?0:LayerMask.NameToLayer("Terrain");
            if(layer<0)return;
            var now=Time.timeAsDouble;
            active=false;
            for(int i=0;i<shots.Length;i++){
                ref var c=ref shots[i];
                if(!c.Flying && !c.Gun){c=default;continue;}
                var t=(float)(now-c.Start);
                if(t<0){active=true;continue;}
                if(t>1.05f){c=default;continue;}
                if(!c.Flying){
                    if(!c.Gun.RootParentHuman || c.Gun.IsBeingDestroyed ||
                        c.Gun.RootParentHuman.IsLocalPlayer && Scoped){c=default;continue;}
                    var tr=c.Gun.transform.Find(ShellName);
                    if(!tr || (camera.transform.position-tr.position).sqrMagnitude>225f){c=default;continue;}
                    var x=c.Type switch{Firearm.Pump=>-.075f,Firearm.Rifle=>-.063f,_=>-.018f};
                    c.P=tr.TransformPoint(new Vector3(x,.018f,c.Side*.038f));
                    c.Previous=c.P;
                    c.R=tr.rotation;
                    c.V=tr.TransformDirection(new Vector3(.41f,.45f+.08f*(i%4),c.Side*(1.68f+.12f*(i%5))));
                    c.Flying=true;c.Gun=null;
                }
                // A brief arc under Titan's gravity. Retire at the first surface
                // instead of creating colliders, saved objects or network events.
                var p=c.P+c.V*t-Vector3.up*(.67715f*t*t);
                if((p-c.Previous).sqrMagnitude>.0064f){
                    if(AlienTerrain.Blocked(c.Previous,p,out _,out _)){c=default;continue;}
                    c.Previous=p;
                }
                var r=c.R*Quaternion.Euler(t*c.Spin*.43f,t*c.Spin*c.Side,t*c.Spin*.68f);
                var mesh=Shape(c.Type);
                if(!mesh){c=default;continue;}
                var matrix=Matrix4x4.TRS(p,r,Vector3.one);
                Graphics.DrawMesh(mesh,matrix,brass,layer,camera,0,null,ShadowCastingMode.Off,false);
                if(c.Type==Firearm.Pump)
                    Graphics.DrawMesh(mesh,matrix,hull,layer,camera,1,null,ShadowCastingMode.Off,false);
                active=true;
            }
        }

        internal static void Clear()
        {
            ViewKick.Stop();
            active=false;cursor=0;
            System.Array.Clear(shots,0,shots.Length);
            for(int i=0;i<shapes.Length;i++){
                if(shapes[i])Object.Destroy(shapes[i]);shapes[i]=null;
            }
            if(brass)Object.Destroy(brass);
            if(hull)Object.Destroy(hull);
            brass=hull=null;
        }
    }
}

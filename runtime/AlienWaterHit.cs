using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using UnityEngine;

namespace KrakenMare;

internal static class AlienWaterHit
{
    // Only down-going surface entries produce spray. Check the connected
    // sea first, then any rendered liquid in cells between here and the hit.
    internal static bool Trace(Vector3 eye,Vector3 ray,float sea,float range,out Vector3 hit)
    {
        hit=default;
        if(ray.y>=-.00001f)return false;
        bool ocean=false;
        if(eye.y>sea){
            float crossing=(sea-eye.y)/ray.y;
            if(crossing<range){
                var surface=eye+ray*crossing;
                surface.y=sea;
                if(Sea.SurfaceConnected(surface.x,surface.z,sea) && Sea.Open(surface-Vector3.up*.03f)){
                    ocean=true;
                    hit=surface;
                    range=crossing;
                }
            }
        }
        // Traverse each crossed two-metre cell once, including thin pools.
        // No colliders, atmosphere creation or per-frame searches are needed.
        var world=AtmosphericsController.World;
        if(world==null)return ocean;
        var cell=new WorldGrid(eye);
        var centre=cell.Value.ToVector3();
        float tx=Exit(eye.x,centre.x,ray.x), ty=Exit(eye.y,centre.y,ray.y), tz=Exit(eye.z,centre.z,ray.z);
        float dx=2f/Mathf.Abs(ray.x),dy=2f/Mathf.Abs(ray.y),dz=2f/Mathf.Abs(ray.z);
        float entry=0;
        for(int i=0;i<136 && entry<range;i++){
            float exit=Mathf.Min(tx,Mathf.Min(ty,tz));
            var fluid=world.GetAtmosphereLocal(cell,allowCrewModules:false);
            if(fluid!=null && !fluid.BeingDestroyed && fluid.TotalVolumeLiquids>LiquidSolver.RenderThreshold(fluid)){
                float level=centre.y-1f+2f*fluid.LiquidVolumeRatio;
                float t=(level-eye.y)/ray.y;
                if(t>=entry && t>.003f && t<=exit && t<range){
                    var p=eye+ray*t;
                    // A full cell below another full cell is not a surface.
                    if(!AtmosphereHelper.IsSubmerged(p+Vector3.up*.015f)){
                        hit=p;
                        return true;
                    }
                }
            }
            if(exit>=range)break;
            if(exit==tx){centre.x+=ray.x>0?2f:-2f;tx+=dx;}
            if(exit==ty){centre.y-=2f;ty+=dy;}
            if(exit==tz){centre.z+=ray.z>0?2f:-2f;tz+=dz;}
            cell=new WorldGrid(centre);
            entry=exit;
        }
        return ocean;
    }

    private static float Exit(float origin,float centre,float direction) =>
        Mathf.Abs(direction)<.000001f ? float.PositiveInfinity :
        Mathf.Max(0f,(centre+(direction>0 ? 1f : -1f)-origin)/direction);
}

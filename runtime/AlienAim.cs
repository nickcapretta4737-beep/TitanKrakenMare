using UnityEngine;

namespace KrakenMare;

internal sealed partial class AlienVisuals
{
    // Only the numeric pose is needed on a dedicated host. Reuse the same
    // shapes and bone transforms as the renderer without any GPU assets.
    private static readonly AlienVisuals[] sight=new AlienVisuals[AlienRules.KindCount];
    internal static float Trace(int kind,Vector3 feet,Vector3 facing,float speed,float burrow,float attack,
        float gait,double time,Vector3 eye,Vector3 aim,AlienVisuals local,out bool head,
        bool howling=false,float leapPhase=0,int serial=0)
    {
        head=false;
        Vector3 from=eye-feet;
        float along=Mathf.Max(0f,-Vector3.Dot(from,aim));
        float radius=AlienRules.PoseRadius(kind);
        if((from+along*aim).sqrMagnitude>radius*radius)return float.PositiveInfinity;
        var rig=local;
        if(rig==null || rig.vertices==null){
            rig=sight[kind]??=new AlienVisuals(kind);
            rig.stride=Mathf.Repeat(gait,1f);
            rig.Animate(speed,burrow,attack,0f,(float)(time%4096d),howling,leapPhase,serial);
        }
        Quaternion inverse=Quaternion.Inverse(Quaternion.LookRotation(facing));
        // Use the same full surface regardless of the host's distance, camera or LOD.
        return ModelFor(kind,0).Hit(rig.transforms,rig.normalBasis,inverse*from,inverse*aim,out head);
    }
}

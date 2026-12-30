using UnityEngine;

namespace KrakenMare;

internal static partial class AlienArms
{
    private sealed partial class GunPose
    {
        private Quaternion recoil, cant;
        private Vector3 kick;
        private float finger, boltHand, take, reach, change, tilt;
        private static readonly Vector3 Breech=new(0,.012f,0);

        // All motion is evaluated from the same pair of timestamps. A late
        // render frame can skip the peak but never adds another impulse.
        private void Cycle(float age,float t,float side)
        {
            bool longReload=pump || sniper;
            float response=sniper?.438f:pump?.385f:automatic?.153f:carbine?.294f:electric?.23f:.301f;
            float force=sniper?8.8f:pump?11.6f:automatic?3.7f:carbine?4.7f:electric?3.1f:10.5f;
            float travel=sniper?.036f:pump?.032f:automatic?.015f:carbine?.017f:electric?.011f:.024f;
            float phase=age/response+.038f;
            float rise=Pulse(phase,0,.202f,.77f)-.088f*Pulse(phase,.616f,.784f,1f);
            float push=Pulse(phase,0,.13f,.62f);
            float relax=Pulse(phase,.085f,.289f,.81f);
            float pitch=force*rise+(automatic?Climb(age):0f);
            recoil=Quaternion.Euler(side*(stocked?.72f:1.85f)*relax,
                side*(.39f*rise+.52f*twist*relax),-pitch);
            kick=new Vector3(travel*push,(stocked?.004f:.009f)*relax,.002f*side*relax);
            finger=Pulse(age+.026f,0,.041f,automatic?.121f:.164f);

            tilt=longReload ? Hold(t,.075f,.28f,.675f,.89f) : Hold(t,.044f,.226f,.692f,.956f);
            float seat=Pulse(t,.595f,.652f,.72f);
            float latch=longReload ? Pulse(t,.912f,.96f,1f) : Pulse(t,.742f,.81f,.916f);
            float rack=CycleAction(age,t,side);
            float loadPitch=(stocked?-3.4f:6f)*tilt+1.46f*seat-.78f*latch;
            float loadRoll=(stocked?19f:14f)*tilt-1.18f*seat;
            if(pump){
                loadPitch+=1.55f*rack-.6f*Pulse(age,.436f,.49f,.56f);
                loadRoll+=2.8f*rack;
            }
            cant=Quaternion.Euler(side*loadRoll,-side*6.8f*tilt,-loadPitch);
            if(sniper)cant=Quaternion.Euler(side*4.2f*boltHand,0,1.4f*boltHand)*cant;
            kick+=Vector3.up*(.0045f*seat);
            ChangeInsert(t,side,seat,longReload);
        }

        private float CycleAction(float age,float t,float side)
        {
            bool empty=magazine==0;
            if(sniper){
                // Lift the handle, withdraw, dwell, chamber, then lock. An
                // empty bolt stays open through the box change. The stock
                // and the support hand stay still throughout extraction.
                float close=empty?0f:emptyStart && t<1f?Ease(t,.837f,.907f):Ease(age,.442f,.58f);
                float lockDown=empty?0f:emptyStart && t<1f?Ease(t,.907f,.96f):Ease(age,.58f,.68f);
                float slide=Ease(age,.232f,.396f)*(1f-close);
                float lift=Ease(age,.143f,.232f)*(1f-lockDown);
                boltHand=empty || (emptyStart && t<1f)
                    ? Mathf.Max(Hold(age,.08f,.143f,.396f,.485f),Hold(t,.764f,.837f,.96f,1f))
                    : Hold(age,.08f,.143f,.68f,.766f);
                var turn=Quaternion.AngleAxis(-side*52f*lift,Vector3.right);
                Action.SetLocalPositionAndRotation(Breech-turn*Breech+Vector3.right*(slide*.100f),turn);
                Action.localScale=new Vector3(1,1,side);
                return slide;
            }

            float stroke;
            if(pump){
                // The two mechanical transients land at .30 and .48 seconds.
                stroke=Hold(age,.154f,.30f,.34f,.48f);
                if(emptyStart)stroke=Mathf.Max(stroke,Hold(t,.78f,.87f,.90f,.96f));
            }else if(electric){
                stroke=Pulse(age+.004f,0,.038f,carbine?.188f:.138f);
            }else{
                float unlock=Ease(age,0,automatic?.024f:.028f);
                // Do not rack a loaded chamber during a tactical reload.
                float close=empty?0f:emptyStart && t<1f?Ease(t,.756f,.81f):
                    automatic?Ease(age,.044f,.078f):Ease(age,.043f,.098f);
                stroke=unlock*(1f-close);
            }
            Action.localPosition=Vector3.right*((pump?.095f:electric?.012f:automatic?.045f:.044f)*stroke);
            return stroke;
        }

        private void ChangeInsert(float t,float side,float seat,bool longReload)
        {
            // Keep the glove on the pump until it has closed. Shorter arms
            // exchange their battery or magazine on a faster timeline.
            float start=longReload?.26f:.08f;
            float grasp=longReload?.367f:.224f;
            float outAt=longReload?.455f:.36f;
            float inAt=longReload?.505f:.448f;
            take=Hold(t,start,grasp,.665f,.79f);
            reach=Pulse(t,start,(start+grasp)*.5f,grasp)+Pulse(t,.665f,.73f,.79f);
            change=Pulse(t,outAt-.024f,(outAt+inAt)*.5f,inAt+.024f);
            float clear=Hold(t,grasp,outAt,inAt,.65f);
            float away=Hold(t,grasp+.035f,outAt,inAt,.563f);
            float depth=electric?.128f:automatic?.151f:longReload?.159f:.175f;
            Vector3 offset=withdrawal*(clear*depth-.003f*seat);
            offset.z-=side*.049f*away;
            Insert.SetLocalPositionAndRotation(offset,Quaternion.Euler(7f*side*away,0,6f*away));
            bool hidden=(!drawOld || t>=outAt) && t<=inAt || magazine==0 && t>=1f;
            Insert.localScale=hidden?Vector3.zero:Vector3.one;
        }
    }
}

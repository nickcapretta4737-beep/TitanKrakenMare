using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Weapons;
using Assets.Scripts.Objects.Entities;
using UnityEngine;

namespace KrakenMare;

internal static partial class AlienArms
{
    // Character's hand slots are centred just below the index knuckle.
    // Calibrate the backstrap to that slot, not the flare launcher's longer
    // rear grip. Item.SetHandPosition mirrors X/Y rotation and Z position.
    private static void FitFiringGrip(ProjectileLauncher gun)
    {
        gun.LocalRotationInHand=new Vector3(-92f,0f,13f);
        gun.LocalOffSetInHand=new Vector3(.005f,.004f,.002f)-Quaternion.Euler(gun.LocalRotationInHand)*Palm;
    }

    private sealed partial class GunPose
    {
        // Each hand slot on the Stationeers rig is a child of the wrist.
        // Keep the original grip transform (including its left/right mirror).
        // Rotate real joints only, so the sleeve, glove and held gun travel
        // together in the local camera and in another player's view.
        private sealed class Arm
        {
            internal readonly Transform Slot, Wrist, Elbow, Shoulder, Collar;
            private readonly Transform index, middle;

            internal Arm(Transform slot,bool left)
            {
                Slot=slot;
                Wrist=slot.parent;
                Elbow=Wrist.parent;
                Shoulder=Elbow.parent;
                var joint=Shoulder.parent;
                Collar=joint && joint.name.StartsWith("clavicle_",System.StringComparison.Ordinal) ? joint : null;
                index=Wrist.Find(left?"index_01_l":"index_01_r");
                middle=Wrist.Find(left?"middle_01_l":"middle_01_r");
            }

            internal void FireGrip(float side,float squeeze,float safe,float handle)
            {
                // Only twist the two finger chains present on the suit.
                // A resting pad sits just outside the guard while reloading.
                float indexProx=Mathf.Lerp(4.2f+2f*squeeze,-5f,safe);
                float indexDist=Mathf.Lerp(34f+7f*squeeze,6f,safe);
                Bend(index,side*(safe*6f),Mathf.Lerp(indexProx,31f,handle),Mathf.Lerp(indexDist,69f,handle));
                Bend(middle,-side*22f,7f+6f*handle,75f);
            }

            internal void SupportGrip(float grip,float weight)
            {
                Bend(index,0f,Mathf.Lerp(6f,19f,grip),Mathf.Lerp(21f,71f,grip),weight);
                Bend(middle,0f,Mathf.Lerp(9f,26f,grip),Mathf.Lerp(23f,73f,grip),weight);
            }

            private static void Bend(Transform finger,float spread,float prox,float dist,float weight=1f)
            {
                if(!finger || finger.childCount==0)return;
                var tip=finger.GetChild(0);
                finger.localRotation=Quaternion.Lerp(finger.localRotation,Quaternion.Euler(0f,spread,-prox),weight);
                tip.localRotation=Quaternion.Lerp(tip.localRotation,Quaternion.Euler(0f,0f,-dist),weight);
            }

            // Find the nearest reachable wrist with a little bend in the
            // elbow. Allow the clavicle to swing, but never scale a limb.
            // Apply this correction to the gun BEFORE posing either arm.
            internal Vector3 Fit(Vector3 wrist,Vector3 sight,float aim)
            {
                Vector3 shoulder=Shoulder.position;
                float length=Vector3.Distance(shoulder,Elbow.position)+
                    Vector3.Distance(Elbow.position,Wrist.position)-.012f;
                Vector3 toWrist=wrist-shoulder;
                if(length<=.02f || toWrist.sqrMagnitude<=length*length)return Vector3.zero;
                if(Collar){
                    Vector3 bone=shoulder-Collar.position;
                    Vector3 reach=wrist-Collar.position;
                    shoulder=Collar.position+Vector3.RotateTowards(bone,reach,60f*Mathf.Deg2Rad,0f);
                    toWrist=wrist-shoulder;
                }
                Vector3 nearest=Vector3.ClampMagnitude(toWrist,length)-toWrist;
                if(aim<=0)return nearest;
                // Pull the gun straight back towards the eye as the arms
                // reach their limit so the iron sights stay on target.
                float depth=Vector3.Dot(toWrist,sight);
                float available=length*length-(toWrist-sight*depth).sqrMagnitude;
                float tuck=Mathf.Max(0f,depth-Mathf.Sqrt(Mathf.Max(0,available)));
                return Vector3.Lerp(nearest,-sight*tuck,aim);
            }

            internal bool Reach(Vector3 target,Quaternion turn,Vector3 pole)
            {
                float a=Vector3.Distance(Shoulder.position,Elbow.position);
                float b=Vector3.Distance(Elbow.position,Wrist.position);
                if(a<.02f || b<.02f)return false;
                // Reach forward from the collar when the fore-end is far
                // out. Don't stretch the bones or pull the torso with it.
                float reach=a+b-.006f;
                if(Collar && (target-Shoulder.position).sqrMagnitude>reach*reach){
                    Vector3 bone=Shoulder.position-Collar.position;
                    Vector3 aim=target-Collar.position;
                    float c=bone.magnitude, d=aim.magnitude;
                    if(c>.01f && d>.01f){
                        float angle=Mathf.Acos(Mathf.Clamp((c*c+d*d-reach*reach)/(2f*c*d),-1f,1f));
                        float adjust=Vector3.Angle(bone,aim)-angle*Mathf.Rad2Deg;
                        var swing=Quaternion.FromToRotation(bone,aim);
                        Collar.rotation=Quaternion.RotateTowards(Quaternion.identity,swing,
                            Mathf.Clamp(adjust,0f,60f))*Collar.rotation;
                    }
                }
                Vector3 delta=target-Shoulder.position;
                float length=delta.magnitude;
                if(length<.001f)return false;
                Vector3 axis=delta/length;
                float dist=Mathf.Clamp(length,Mathf.Abs(a-b)+.002f,a+b-.002f);
                float along=(a*a+dist*dist-b*b)/(2f*dist);
                var bend=Vector3.ProjectOnPlane(pole,axis);
                if(bend.sqrMagnitude<.0001f)bend=Vector3.ProjectOnPlane(Elbow.position-Shoulder.position,axis);
                Vector3 hinge=axis*along+bend.normalized*Mathf.Sqrt(Mathf.Max(0f,a*a-along*along));
                Shoulder.rotation=Quaternion.FromToRotation(Elbow.position-Shoulder.position,hinge)*Shoulder.rotation;
                Elbow.rotation=Quaternion.FromToRotation(Wrist.position-Elbow.position,axis*dist-hinge)*Elbow.rotation;
                Wrist.rotation=turn;
                return true;
            }
        }

        private Arm trigger, support;
        private Vector3 lastAim, lastCentre;
        private double sampled=-1;
        private float horizontal, vertical, stride, speed, draw, lowReady;
        private float supportBlend;

        private static bool CanPose(Human owner) =>
            owner && !owner.IsUnresponsive && !owner.IsRagdoll && !owner.IsSleeping && !owner.IsOccluded &&
            owner.Animator && owner.Animator.enabled && owner.HeadBone && owner.AimIk &&
            owner.Animator.GetInteger(MovementController.ControlModeHash) is not (2 or 4 or 5);

        private void Pose(Human owner,bool left,double now,float age,float t,float side)
        {
            if(CanPose(owner) && HasSupport(Gun) && GripPose(owner,left,now,age,t,side))return;
            // Alternate camera modes, seats and rigs without arm joints keep
            // working actions without moving the avatar or its inventory root.
            var turn=recoil*cant;
            Shell.SetLocalPositionAndRotation(Palm-turn*Palm+kick,turn);
            sampled=-1;
        }

        // Camera turns lag by a few degrees. Stride phase follows distance
        // walked, so stopping, flying or looking around never starts a step.
        private Quaternion Carry(Human owner,double now,float age,float side,Vector3 sight,
            Vector3 right,Vector3 up,bool available,out Vector3 shift)
        {
            bool selected=!owner.IsLocalPlayer || InventoryManager.ActiveHandSlot==Gun.ParentSlot;
            float dt=(float)(now-sampled);
            var centre=owner.CenterPosition;
            if(sampled<0 || dt>.25f || dt<0f || (centre-lastCentre).sqrMagnitude>4f){
                horizontal=vertical=speed=stride=0;
                draw=sampled<0?1f:0f;
                lowReady=selected?0:1;
                supportBlend=available?1:0;
            }else if(dt>0){
                float lag=Mathf.Exp(-dt*(stocked?10f:14f));
                float weight=stocked?.35f:.22f;
                // Filter angular speed rather than raw frame displacement.
                // This gives the same lean at e.g. 30 Hz and 120 Hz.
                float mass=weight*(1f-lag)*Mathf.Rad2Deg/((stocked?10f:14f)*dt);
                horizontal=Mathf.Clamp(horizontal*lag+mass*Vector3.Dot(lastAim,right),-3.2f,3.2f);
                vertical=Mathf.Clamp(vertical*lag+mass*Vector3.Dot(lastAim,up),-2.4f,2.4f);
                float distance=owner.Grounded ? Vector3.ProjectOnPlane(centre-lastCentre,owner.EntityRotation*Vector3.up).magnitude:0f;
                speed=Mathf.Lerp(speed,Mathf.Min(6f,distance/dt),1f-Mathf.Exp(-dt*9f));
                stride=(stride+speed*dt*4.18f)%(Mathf.PI*2f);
                draw=Mathf.Max(0,draw-dt/(stocked?.31f:.23f));
                lowReady=Mathf.MoveTowards(lowReady,selected?0f:1f,dt*6f);
                supportBlend=available?Mathf.MoveTowards(supportBlend,1f,dt*6f):0;
            }
            sampled=now;
            lastAim=sight;
            lastCentre=centre;
            float lift=age<.28f?0f:Ease(age,.28f,.51f);
            float lower=Mathf.Max(lowReady,Ease(draw,0,1))*lift*(1-tilt);
            float walk=Mathf.Min(1f,speed*.39f)*(1f-.68f*tilt);
            float run=Ease(speed,3f,5.5f)*lift*(1-tilt);
            float step=Mathf.Sin(stride)*walk;
            float bob=Mathf.Cos(stride*2f)*walk;
            float breath=Mathf.Sin((float)(now%1000d)*Mathf.PI*.5f)*(1-walk)*(1-tilt);
            bool heavy=sniper && owner.IsLocalPlayer && selected;
            float sway=heavy ? Mathf.Sin((float)(now%1000d)*Mathf.PI*.4f)*(1-walk)*(1-tilt):0f;
            shift=right*(horizontal*.0018f+step*.005f+side*.032f*lower)+
                up*(vertical*.0022f+.0035f*bob+.0016f*breath-.035f*lower-.012f*run)-
                sight*(.022f*lower+.008f*run);
            // In gun space positive X points to the stock and +Z to the right.
            return Quaternion.Euler(.45f*horizontal+.64f*step+side*(8f*lower+2f*run),
                horizontal+.39f*step+.17f*sway,14f*lower+4f*run-vertical-.38f*bob-(heavy?.16f:.105f)*breath);
        }

        // Local sight plane measured from the model origin. Each front post
        // ends half a millimetre under the ray to leave the target visible.
        private float SightHeight=>pump?.0625f:automatic?.078f:carbine?.092f:electric?.0675f:.0485f;

        private bool GripPose(Human owner,bool left,double now,float age,float t,float side)
        {
            var hand=Gun.ParentSlot;
            var other=OppositeHand(hand);
            var root=Gun.transform;
            if(!hand.Location || root.parent!=hand.Location || !hand.Location.parent?.parent?.parent)return false;
            if(trigger?.Slot!=hand.Location){
                trigger=new Arm(hand.Location,left);
                support=null;
                sampled=-1;
            }
            // A compact carbine braces against a free hand but never takes a
            // tool from it. The pistol only reaches with that arm for a reload.
            bool available=(stocked || take>0) && other!=null && other.IsEmpty() &&
                other.Location && other.Location.parent?.parent?.parent;
            if(available && support?.Slot!=other.Location)support=new Arm(other.Location,!left);
            bool pov=owner.IkShouldUseCameraLook() && CameraController.CurrentCamera;
            var body=pov ? CameraController.CurrentCamera.transform.rotation : owner.EntityRotation;
            Vector3 sight=pov ? body*Vector3.forward : (owner.AimIk.position-owner.HeadBone.position).normalized;
            if(!(sight.sqrMagnitude>.5f))return false;
            Vector3 right=Vector3.Cross(body*Vector3.up,sight);
            if(right.sqrMagnitude<.0025f)right=Vector3.ProjectOnPlane(body*Vector3.right,sight);
            if(right.sqrMagnitude<.0001f)return false;
            right.Normalize();
            Vector3 up=Vector3.Cross(sight,right);
            Quaternion movement=Carry(owner,now,age,side,sight,right,up,available,out var shift);
            // Mirror the ready position, never the projectile or aim ray.
            // Angle the bore gently into the screen, away from the glove.
            Vector3 bore=pov ? (sight-right*(side*(stocked?.048f:.039f))+up*(stocked?.048f:.024f)).normalized:sight;
            Vector3 lateral=Vector3.Cross(up,bore).normalized;
            Quaternion ready=Quaternion.LookRotation(lateral,Vector3.Cross(bore,lateral))*movement;
            Vector3 scale=root.lossyScale;
            Vector3 centre=trigger.Collar ? trigger.Collar.position-right*(.026f*side) :
                trigger.Shoulder.position-right*(.144f*side);
            // The helmet camera is above and in front of the shoulder. Use
            // its actual height as the local reference while bounding the
            // correction when looking vertically or orbiting the character.
            float eye=pov?Vector3.Dot(CameraController.CurrentCamera.transform.position-centre,up):0f;
            Vector3 grip;
            if(stocked){
                // Pivot the recoil at the pad. Cant the reload at the grip.
                float height=pov ? Mathf.Clamp(eye-(sniper?.213f:.183f),-.031f,.098f) : -.042f;
                var stock=centre+right*(side*((pov?.134f:.112f)-.024f*tilt))
                    +up*(height-.015f*tilt)+sight*(.032f+.022f*tilt);
                Vector3 heel=new(automatic || carbine?.238f:.246f,-.033f,0);
                grip=stock+ready*Vector3.Scale(recoil*(Palm-heel)+kick,scale);
            }else{
                float height=pov ? Mathf.Clamp(eye-.247f,-.058f,.082f):-.049f;
                var presented=centre+right*(side*(.131f-.042f*tilt))+up*(height+.019f*tilt)
                    +sight*((pov?.394f:.369f)-.066f*tilt);
                grip=presented+ready*Vector3.Scale(kick,scale);
            }
            grip+=shift;
            float aim=pov && !sniper ? Scope.IronSight(Gun)*(1f-tilt):0;
            // Lower the shotgun into the support hand for the pump stroke.
            // Seat it back on the sights before the next shell can fire.
            if(aim>0 && pump)aim*=1f-Hold(age,.10f,.24f,.39f,.61f);
            if(aim>0){
                // Along -X the front and rear sights overlap exactly. Keep
                // the real slide, muzzle kick and pump on this same axis.
                var line=Quaternion.LookRotation(right,up);
                float depth=pump?.095f:stocked?.107f:.307f;
                var target=CameraController.CurrentCamera.transform.position+sight*depth
                    -up*((SightHeight-Palm.y)*scale.y)+line*Vector3.Scale(kick,scale);
                grip=Vector3.Lerp(grip,target,aim);
                ready=Quaternion.Lerp(ready,line,aim);
            }
            Quaternion facing=ready*recoil*cant;
            Quaternion rotate=facing*Quaternion.Inverse(root.rotation);
            Quaternion firingHand=rotate*trigger.Wrist.rotation;
            Vector3 triggerOffset=rotate*(trigger.Wrist.position-root.TransformPoint(Palm));
            if(boltHand>0){
                // The firing glove leaves the grip for a bolt cycle. The
                // visual receiver stays braced independently in the other arm.
                var knob=Action.localPosition+Action.localRotation*new Vector3(.040f,.012f,.071f*side);
                var reachKnob=(knob-Palm)*boltHand;
                reachKnob.z+=side*.046f*4f*boltHand*(1f-boltHand);
                triggerOffset+=facing*Vector3.Scale(reachKnob,scale);
            }
            Vector3 supportOffset=Vector3.zero;
            Quaternion palm=Quaternion.identity;
            float blend=available ? (stocked?supportBlend:take):0;
            if(blend>0){
                SupportPoint(side,facing,scale,aim,out supportOffset,out palm);
                // Move both contact points as one when the shorter arm runs
                // out of reach. Do not scale or disconnect the glove.
                Vector3 fit=support.Fit(grip+supportOffset,sight,aim)*blend;
                // On steep upward shots, brace closer to the receiver
                // instead of pulling the rear sight through the lens.
                float slide=aim*Mathf.Max(0,-Vector3.Dot(fit,sight)-.010f);
                grip+=fit+sight*slide;
                supportOffset-=sight*slide;
            }
            grip+=trigger.Fit(grip+triggerOffset,sight,aim);
            if(!trigger.Reach(grip+triggerOffset,firingHand,right*side*.68f-up-sight*.28f))return false;
            trigger.FireGrip(side,finger,Mathf.Max(lowReady,tilt),boltHand);
            if(blend>0){
                var wrist=support.Wrist;
                support.Reach(Vector3.Lerp(wrist.position,grip+supportOffset,blend),
                    Quaternion.Lerp(wrist.rotation,palm,blend),-right*side*.42f-up);
                support.SupportGrip(1f-Mathf.Max(reach,change),blend);
            }
            if(boltHand>0 || aim>0)Shell.SetPositionAndRotation(grip-facing*Vector3.Scale(Palm,scale),facing);
            else Shell.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
            return true;
        }

        private void SupportPoint(float side,Quaternion facing,Vector3 scale,float aim,
            out Vector3 supportOffset,out Quaternion palm)
        {
            Vector3 rest=pump ? Action.localPosition+new Vector3(-.293f,-.065f,0) :
                sniper ? new(-.293f,-.032f,0) : carbine ? new(-.238f,-.039f,0) : new(-.220f,-.034f,0);
            rest.x+=aim*(pump?.042f:.022f);
            Vector3 box=electric ? new(-.091f,-.098f,0) : automatic ? new(-.106f,-.136f,0) :
                stocked ? new(-.111f,-.142f,0) : new(.113f,-.192f,0);
            // The insert hides between boxes. Follow its path at full scale
            // to keep the glove from snapping to the receiver origin.
            Vector3 mag=Insert.localPosition+Insert.localRotation*box;
            Vector3 contact=(stocked?Vector3.Lerp(rest,mag,take):mag)
                -Vector3.up*(.049f*reach+.014f*change)-Vector3.forward*(side*.035f*reach);
            palm=facing*Quaternion.AngleAxis(side*Mathf.Lerp(29f,76f,take),Vector3.right)
                *Quaternion.AngleAxis(side*Mathf.Lerp(19f,8f,take),Vector3.up);
            Vector3 offset=support.Wrist.InverseTransformPoint(support.Slot.position)+new Vector3(-.008f,.004f,0);
            supportOffset=facing*Vector3.Scale(contact-Palm,scale)
                -palm*Vector3.Scale(offset,support.Wrist.lossyScale);
        }
    }
}

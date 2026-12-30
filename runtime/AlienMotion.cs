using Assets.Scripts.Objects;
using UnityEngine;

namespace KrakenMare;

internal sealed partial class AlienVisuals
{
    // A cycle is measured in metres. A sprint covers more ground per cycle
    // instead of spinning the same short walking stride ever faster.
    private static float Sprint(int species,float speed) =>
        species==2 ? Ease(3.5f,7.4f,speed) : Ease(3.8f,species==1?10f:9f,speed);

    internal static float StrideLength(int kind,float speed) => ModelStride(kind,speed)*AlienRules.Size(kind);

    private static float ModelStride(int kind,float speed)
    {
        float fast=Sprint(kind,speed);
        return kind switch {
            1=>Mathf.Lerp(1.55f,4.18f,fast),
            2=>Mathf.Lerp(1.10f,2.12f,fast),
            _=>Mathf.Lerp(1.53f,3.74f,fast)
        };
    }

    private struct Contact
    {
        internal bool Valid,Down;
        internal Objects.Pipes.AccessBridge Bridge;
        internal Collider BridgePanel;
        internal double Next;
        internal Vector3 Point, Normal;
    }
    private readonly Contact[] contacts=new Contact[6];
    private readonly RaycastHit[] touches=new RaycastHit[12];
    private bool localContact;
    private Vector3 frameOrigin;
    private Quaternion frameFacing,frameInverse;

    // The gait and all hit geometry are computed without scene queries.
    // On a nearby viewer only, fit the ends of the legs to the actual surface.
    // The foot sticks to its plant point through the support part of a stride.
    private void Plant(int index,ref Vector3 paw,ref Quaternion tilt,bool down,float pin)
    {
        if(!localContact)return;
        ref Contact c=ref contacts[index];
        if(c.Valid && !ReferenceEquals(c.BridgePanel,null) &&
            (!c.BridgePanel || !AlienTerrain.Footing(c.Bridge,c.BridgePanel)))
        {
            c.Valid=false;
            c.Next=lastPose;
        }
        Vector3 p=frameOrigin+frameFacing*new Vector3(paw.x*size,0,paw.z*size);
        bool landing=down&&!c.Down;
        float dx=p.x-c.Point.x,dz=p.z-c.Point.z;
        bool moved=dx*dx+dz*dz>.34f*.34f*size*size;
        if(landing || lastPose>=c.Next || moved && down && c.Valid)
        {
            Vector3 origin=p+Vector3.up*(.42f*size);
            int count=Physics.RaycastNonAlloc(origin,Vector3.down,touches,.86f*size,Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            float closest=float.PositiveInfinity;
            c.Valid=false;
            c.Bridge=null;
            c.BridgePanel=null;
            for(int j=0;j<count;j++)
            {
                RaycastHit hit=touches[j];
                var collider=hit.collider;
                if(!collider || hit.distance>=closest || hit.normal.y<.48f)continue;
                Structure panel=null;
                if(collider.gameObject.layer!=(int)Layers.Terrain)
                {
                    panel=(Thing.Find(collider)??collider.GetComponentInParent<Thing>()) as Structure;
                    if(!AlienTerrain.Footing(panel,collider))continue;
                }
                c.Bridge=panel as Objects.Pipes.AccessBridge;
                c.BridgePanel=c.Bridge ? collider : null;
                closest=hit.distance;
                c.Point=hit.point; c.Normal=hit.normal; c.Valid=true;
            }
            System.Array.Clear(touches,0,count);
            c.Next=lastPose+(down ? .18 : .09);
        }
        c.Down=down;
        if(!c.Valid)return;
        Vector3 delta=(frameInverse*(c.Point-p))/size;
        Vector3 up=frameInverse*c.Normal;
        float blend=Mathf.Clamp01(pin);
        if(down)
        {
            paw.x+=Mathf.Clamp(delta.x,-.104f,.104f)*blend;
            paw.z+=Mathf.Clamp(delta.z,-.125f,.125f)*blend;
        }
        // Lift the toe on uphill ground and follow the deck plane down on
        // the other side. Never stretch after a missing floor or a sheer drop.
        float slope=(delta.x*up.x+delta.z*up.z)/Mathf.Max(.48f,up.y);
        paw.y+=Mathf.Clamp(delta.y+slope*(down?0f:1f),-.31f,.31f)*blend;
        tilt=Quaternion.Slerp(Quaternion.identity,Quaternion.FromToRotation(Vector3.up,up),blend)*tilt;
    }

    private int FootCount => kind==1 ? 2 : kind==2 ? 6 : 4;
    private Vector3 RestPaw(int i)
    {
        float side=(i&1)==0 ? -1 : 1;
        if(kind==1)return new Vector3(side*.29f,0,side*.137f);
        if(kind==2)return new Vector3(side*(i<2?.58f:.69f),0,i<2?.736f:i<4?-.07f:-.61f);
        return new Vector3(side*(i<2?.41f:.31f),0,i<2?.58f:-.57f);
    }

    // The same sequence reads in reverse on emergence. Weight goes onto
    // the haunches, the claws scull soil outwards, and the spine follows.
    private static float Digging(float b) => Ease(0,.15f,b)*(1f-Ease(.57f,.94f,b));
    private static float Scoop(float b) => Tau*(2.66f*b+.17f*Ease(.12f,.47f,b));

    private struct Motion
    {
        internal float Fast, Travel, Length, Wind, Hit, Dead, Dig, Stroke, Soil, Phase;
        internal float Sit, Cry, Jump, Air, Glide, Tuck;
    }

    private void Animate(float speed,float burrow,float attack,float death,float time,
        bool howling,float leapPhase,int serial)
    {
        if(kind==AlienRules.Flyer){
            Fly(speed,attack,death,time,serial);
            return;
        }
        float collapse=Ease(0f,.86f,death);
        float motion=(1f-collapse)*(1f-Ease(0f,.16f,burrow))*(1f-Ease(0f,.14f,attack));
        // Only the visible rig eases into a sit. The shared host hit rig must
        // never inherit a previous hunter's pose when it is reused for a shot.
        float sit=vertices==null ? (howling ? 1f : 0f) : Ease(0f,1f,settle);
        float jump=Mathf.Clamp01(leapPhase);
        sit*=jump>0f ? 0f : motion;
        float cryTime=AlienCalls.CryTime(time,kind,serial);
        float cry=sit*Ease(.055f,.51f,cryTime)*(1f-Ease(2.36f,3.27f,cryTime));
        float air=Ease(0f,.16f,jump)*(1f-Ease(.83f,1f,jump))*motion;
        float glide=air*(1f-2f*Ease(.25f,.83f,jump));
        float tuck=air*Ease(.10f,.42f,jump)*(1f-Ease(.56f,.86f,jump));
        float compress=motion*(Ease(0f,.05f,jump)*(1f-Ease(.05f,.15f,jump))+
            Ease(.86f,.96f,jump)*(1f-Ease(.96f,1f,jump)));
        var m=new Motion {
            Travel=Ease(.05f,2.65f,speed)*motion*(1f-sit)*(1f-air), Fast=Sprint(kind,speed),
            Length=ModelStride(kind,speed), Phase=Tau*Mathf.Repeat(stride,1f), Wind=Coil(attack), Hit=Strike(attack),
            Dead=collapse, Dig=Digging(burrow)*(1f-collapse), Stroke=Scoop(burrow), Soil=burrow,
            Sit=sit, Cry=cry, Jump=jump, Air=air, Glide=glide, Tuck=tuck
        };
        float inhale=Mathf.Sin(time*2.72f)*(1f-m.Travel)*motion;
        float load=Mathf.Cos(m.Phase*2f-.6f);
        float lean=Mathf.Sin(m.Phase+.54f);
        float strideRoll=lean*(kind==1?6.8f:kind==2?3f:5.9f);
        float stridePitch=kind==0 ? Mathf.Lerp(2.3f*load,-12f*Mathf.Sin(m.Phase-.34f),m.Fast) :
            kind==1 ? m.Fast*12f-2.5f*load : -2.4f*load;
        float travelLift=kind==0 ? Mathf.Lerp(.023f*load,.057f*Mathf.Cos(m.Phase*2f+1.01f),m.Fast) :
            kind==1 ? -Mathf.Lerp(.023f,.061f,m.Fast)*Mathf.Sin(m.Phase*2f) : -.021f*load;
        var body=BodyOffset(kind,Vector3.forward,burrow,attack);
        var head=HeadOffset(kind,Vector3.forward,burrow,attack);
        float churn=Mathf.Sin(m.Stroke);
        float pull=Mathf.Cos(2f*m.Stroke);
        float crouch=kind==1?.25f:kind==2?.091f:.136f;
        body.y+=inhale*.013f + travelLift*m.Travel - m.Dig*(crouch+.028f*pull);
        body.x+=lean*m.Travel*(kind==1?.064f:.031f)+m.Dig*churn*.066f;
        body.z+=m.Dig*(.036f*pull-.055f);
        head.y+=inhale*.009f+travelLift*m.Travel*.36f - m.Dig*(crouch+.077f+.057f*pull);
        head.x+=body.x*.44f;
        head.z+=m.Dig*(.106f+.047f*pull)+m.Fast*m.Travel*(kind==1?.136f:.028f);
        // Set the hips down first. The throat stretches and the shoulders
        // expand with each call while the forefeet remain braced on the deck.
        float call=cry*(.89f+.11f*Mathf.Sin(cryTime*8.5f));
        body.y+=call*.046f-sit*(kind==1?.344f:kind==2?.094f:.162f)-.107f*compress+.043f*air;
        body.z-=sit*(kind==1?.092f:.126f)+.045f*compress;
        head.y+=sit*(kind==1?-.26f:.088f)+call*.18f+.157f*glide-.108f*compress;
        head.z-=sit*.105f+call*.113f-.085f*air;
        body=Vector3.Lerp(body,new Vector3(.045f,kind==1?.269f:.256f,-.098f),collapse);
        head=Vector3.Lerp(head,new Vector3(.265f,.195f,kind==1?1.021f:.573f),Ease(.12f,1f,death));
        float roll=strideRoll*m.Travel+m.Dig*churn*9f+collapse*(kind==1 ? 66f : 39f);
        float pitch=(kind==1 ? 13f*m.Hit-7f*m.Wind+65f*collapse : 9f*m.Wind-6f*m.Hit)+
            stridePitch*m.Travel+m.Dig*((kind==1?31f:17f)+pull*4.2f);
        pitch-=sit*(kind==1?6f:kind==2?16f:24f)+call*5f+glide*21f;
        Quaternion arch=Quaternion.Euler(pitch,3f*lean*m.Travel+6f*churn*m.Dig,roll);
        Mount(Chest,body,arch);
        var look=Quaternion.Euler(6f*m.Wind-11f*m.Hit+10f*collapse+pitch*.18f+m.Dig*(17f+pull*8f),
            4f*Mathf.Sin(1.71f*time)*(1f-m.Travel)*motion+10f*collapse,roll*.36f+collapse*17f);
        look*=Quaternion.Euler(-9f*sit-33f*call-8f*glide,cry*5f*Mathf.Sin(cryTime*3.7f),0);
        Mount(Skull,head,look);
        float gape=cry*(32f+2.2f*Mathf.Sin(cryTime*31f)-9f*Ease(1.21f,1.32f,cryTime)*(1f-Ease(1.37f,1.57f,cryTime)));
        Mount(Jaw,head,look*Quaternion.Euler(m.Hit*26f+m.Wind*9f+collapse*13f+gape,0,0));
        Vector3 neck=kind==1 ? new Vector3(0,.313f,.075f) : new Vector3(0,.066f,.243f);
        Span(Neck,body+arch*neck,head+look*new Vector3(0,0,-.096f));
        if(kind is AlienRules.Stalker or AlienRules.Mantis){
            // The luminous sac folds inside the neck between calls. Match
            // the visible and ray-test rig, including the quiet intervals.
            float swell=sit*(.78f+.23f*call+.09f*Mathf.Sin(time*6f));
            float radius=Mathf.Max(.018f,swell)*size;
            var throat=Vector3.Lerp(body+arch*neck,head,.73f)+
                look*new Vector3(0,-.20f*swell,.052f*swell);
            transforms[Throat]=Matrix4x4.TRS(throat*size,look,Vector3.one*radius);
            normalBasis[Throat]=Matrix4x4.TRS(Vector3.zero,look,Vector3.one*(1f/radius));
        }
        for(int i=0;i<FootCount;i++)Step(i,body,arch,m);
        if(kind==1)
        {
            Scythe(0,body,arch,m,inhale);
            Scythe(1,body,arch,m,inhale);
        }
        else CurveTail(body,arch,time,m);
    }

    // A four-beat walk becomes a staggered double push and an airborne gallop.
    // The mantis alternates legs. Each tripod on the burrower consists of the
    // fore and aft limbs on one side and the middle limb on the opposite side.
    private float Offset(int i,float fast)
    {
        if(kind==1)return i*.5f;
        if(kind==2)return (((i/2+i)&1)*.5f)+(1-i/2)*.064f*(1f-fast);
        return i switch {
            0=>Mathf.Lerp(.75f,.54f,fast), 1=>Mathf.Lerp(.25f,.412f,fast),
            2=>0, _=>Mathf.Lerp(.5f,.88f,fast)
        };
    }

    private void Step(int i,Vector3 body,Quaternion arch,Motion m)
    {
        bool fore=i<2 && kind!=1;
        float side=(i&1)==0 ? -1f : 1f;
        float phase=Mathf.Repeat(stride+Offset(i,m.Fast),1f);
        float span=kind==2 ? .634f : kind==1 ? 1.016f : .918f;
        float contact=span/m.Length;
        bool down=phase<contact || m.Travel<.02f;
        float swing=Mathf.Max(0f,(phase-contact)/(1f-contact));
        // Hermite return starts and ends with the same backward velocity
        // as a planted foot, avoiding the obvious skating at touchdown.
        float arc=swing*(1f-swing);
        float reach=phase<contact ? span*.5f-m.Length*phase :
            span*(Ease(0,1,swing)-.5f)-(m.Length-span)*arc*(1f-2f*swing);
        float lift=16f*arc*arc*(1.20f-.40f*swing)*m.Travel;
        float clearance=kind==2 ? .114f : kind==1 ? .184f : .134f;
        Vector3 paw=RestPaw(i);
        paw.z+=reach*m.Travel;
        paw.x+=side*(lift*.093f-.074f*m.Fast*m.Travel);
        if(kind==1)paw.z-=side*.137f*m.Travel;
        paw.y=.074f+lift*clearance*(1f+.76f*m.Fast);
        float curl=(1f-2.31f*swing)*lift*54f;
        float splay=side*(17f-m.Fast*m.Travel*10f);
        float press=0;
        if(m.Dig>0)
        {
            // Reach over the lip, bury the claw, pull it back under load,
            // then fold it sideways clear of the trench on the return.
            float angle=m.Stroke+(i%2)*Mathf.PI;
            float shovel=Mathf.Sin(angle);
            float drag=Mathf.Cos(angle);
            if(fore)
            {
                float high=Mathf.Max(0,shovel);
                paw.z+=m.Dig*(-.32f*drag+.024f);
                paw.y+=m.Dig*(.245f*high+.064f*shovel);
                paw.x+=side*m.Dig*(.161f*(1f-high)-.036f);
                curl+=m.Dig*(-42f*high+31f*Mathf.Max(0,-shovel));
                splay+=side*m.Dig*(13f+15f*shovel);
            }
            else
            {
                paw.x+=side*m.Dig*.157f;
                paw.z-=m.Dig*(.136f+.068f*drag);
                paw.y+=.065f*m.Dig*Mathf.Max(0,-shovel);
                splay+=side*m.Dig*19f;
            }
            press=m.Dig;
        }
        // The foreclaws stay at the rim while the back legs brace, then
        // fold into the ground on the final half of the descent.
        float sink=Dig(kind,m.Soil);
        float brace=fore ? .48f : kind==1 ? .38f : .31f;
        paw.y-=Mathf.Max(0f,sink-brace*press);
        if(fore)
        {
            float rake=(i==0 ? 1f : .72f)*m.Hit;
            paw.x+=side*(.106f*m.Wind-.179f*rake);
            paw.z+=.834f*rake-.119f*m.Wind;
            paw.y+=(kind==2 ? .56f : .88f)*rake+.31f*m.Wind;
            curl+=m.Hit*16f;
        }
        if(m.Sit>0)
        {
            paw.x+=side*m.Sit*(fore?.052f:.108f);
            paw.z+=m.Sit*(fore?-.115f:kind==1?-.064f:.128f);
            splay+=side*m.Sit*11f;
        }
        if(m.Air>0)
        {
            // The rear pair pushes back, the middle pair gathers first,
            // then the foreclaws reach forward to catch the landing edge.
            float middle=i is 2 or 3 ? 1f : 0f;
            float catchStep=Ease(.55f,.81f,m.Jump);
            paw.x-=side*(m.Air*.089f+m.Tuck*.153f);
            paw.z+=fore ? .185f*m.Air-.34f*m.Tuck+.125f*m.Air*catchStep :
                m.Air*(-.24f+.12f*middle+.38f*catchStep)+m.Tuck*.16f;
            paw.y+=m.Tuck*(.173f+.06f*middle)+m.Air*(fore?.155f:.114f)+
                m.Glide*(fore?.15f:-.066f);
            curl+=m.Air*(fore?-17f:29f)+m.Tuck*28f-m.Air*catchStep*23f;
            splay+=side*m.Tuck*15f;
        }
        var tilt=Quaternion.Euler(curl,splay,side*m.Dead*33f);
        float pin=(1f-lift*.77f)*(1f-m.Dead)*(1f-Ease(.27f,.58f,m.Soil));
        if(fore)pin*=1f-Mathf.Max(m.Wind,m.Hit);
        Plant(i,ref paw,ref tilt,down && m.Dig<.04f && pin>.7f,pin);
        paw=Vector3.Lerp(paw,new Vector3(side*(kind==1?.41f:.609f),.072f,
            kind==1?-.788f:fore?.32f:-.403f),m.Dead);
        Vector3 root,pole;
        if(kind==1)
        {
            root=new Vector3(side*.12f,-.255f,-.105f);
            pole=new Vector3(side*.42f,0,1);
        }
        else if(kind==2)
        {
            root=new Vector3(side*.29f,-.07f,fore?.24f:i<4?-.06f:-.371f);
            pole=new Vector3(side*1.1f,1.7f,fore?.41f:-.215f);
        }
        else
        {
            root=new Vector3(side*.203f,fore?.035f:.064f,fore?.265f:-.364f);
            pole=new Vector3(side*.68f,0,fore?-1:1);
        }
        Vector3 hip=body+arch*root;
        Vector3 offset=kind==2 ? new Vector3(0,.096f,-.083f) :
            fore ? new Vector3(side*.023f,.149f,-.135f) :
            new Vector3(side*.026f,.298f+lift*.046f,-.25f);
        // The hock flexes before the thigh and shin are solved, so the
        // digitigrade heel can push off and fold back up behind the toe.
        float release=Ease(contact*.68f,contact,phase)*(1f-Ease(0f,.38f,swing))*m.Travel;
        offset=Quaternion.Euler(release*23f-lift*17f,0,0)*offset;
        Vector3 ankle=paw+offset;
        float thigh=kind==2 ? .406f : kind==1 ? .498f : .443f;
        float shin=kind==2 ? .388f : kind==1 ? .495f : .451f;
        float budget=thigh+shin-.02f;
        if((ankle-hip).sqrMagnitude>budget*budget)
        {
            Vector3 folded=paw+(hip-paw).normalized*offset.magnitude;
            ankle=Vector3.Lerp(ankle,folded,Mathf.Clamp01(((ankle-hip).magnitude-budget)*5f));
        }
        ankle.y=Mathf.Lerp(ankle.y,.182f,m.Dead);
        Vector3 axis=ankle-hip;
        float distance=Mathf.Max(.035f,axis.magnitude);
        float along=(distance*distance+thigh*thigh-shin*shin)/(2f*distance);
        float bend=Mathf.Sqrt(Mathf.Max(.0064f,thigh*thigh-along*along));
        var knee=hip+axis*(along/distance)+Vector3.ProjectOnPlane(pole,axis).normalized*bend;
        float kneeFloor=Mathf.Min(hip.y-.064f,paw.y+.086f-lift*clearance*(1f+.76f*m.Fast));
        knee.y=Mathf.Lerp(Mathf.Max(kneeFloor,knee.y),.145f,m.Dead);
        int start=Legs+4*i;
        Span(start,hip,knee);
        Span(start+1,knee,ankle);
        Span(start+2,ankle,paw);
        Mount(start+3,paw,tilt);
    }

    private void Scythe(int sideIndex,Vector3 body,Quaternion arch,Motion m,float breath)
    {
        float side=sideIndex==0 ? -1 : 1;
        float counter=side*Mathf.Sin(m.Phase-.66f)*m.Travel;
        float offset=counter*(.104f+.176f*m.Fast);
        float fold=m.Fast*m.Travel;
        Vector3 socket=body+arch*new Vector3(side*.17f,.206f,.063f);
        Vector3 elbow=body+new Vector3(side*(.428f+.16f*m.Wind-.09f*fold),
            -.036f+.219f*m.Hit+.073f*counter,.16f+offset+.40f*m.Hit);
        Vector3 wrist=body+new Vector3(side*(.654f+.11f*m.Wind-.222f*m.Hit-.182f*fold),
            .488f+breath*.041f+.23f*m.Wind-.143f*fold,
            .439f+offset-.3f*m.Wind+.607f*m.Hit);
        Vector3 edge=wrist+new Vector3(-side*(.094f+.146f*m.Hit),
            -.774f+.319f*m.Wind+.328f*m.Hit,.234f+.47f*m.Hit+.248f*fold);
        if(m.Sit>0)
        {
            // Fold the hooks beside the thorax, then spread with the cry.
            elbow+=new Vector3(side*.085f,.025f,-.173f)*m.Sit;
            wrist+=new Vector3(-side*.25f,.098f,-.231f)*m.Sit+
                new Vector3(side*.195f,.107f,.066f)*m.Cry;
            edge+=new Vector3(-side*.17f,.12f,-.11f)*m.Sit+
                new Vector3(side*.205f,.095f,.16f)*m.Cry;
        }
        if(m.Dig>0)
        {
            float shovel=side*Mathf.Sin(m.Stroke), drag=side*Mathf.Cos(m.Stroke);
            var hook=new Vector3(side*(.372f+.139f*(1f-shovel)),.15f+.24f*shovel,.522f-.315f*drag);
            hook.y-=Mathf.Max(0,Dig(kind,m.Soil)-1.35f);
            var grip=hook+new Vector3(side*.078f,.638f,-.372f+.115f*drag);
            elbow=Vector3.Lerp(elbow,body+new Vector3(side*.51f,.13f,.23f-.205f*drag),m.Dig);
            wrist=Vector3.Lerp(wrist,grip,m.Dig);
            edge=Vector3.Lerp(edge,hook,m.Dig);
        }
        elbow=Vector3.Lerp(elbow,new Vector3(side*.45f,.142f,.184f),m.Dead);
        wrist=Vector3.Lerp(wrist,new Vector3(side*.691f,.157f,.56f),m.Dead);
        edge=Vector3.Lerp(edge,new Vector3(side*.526f,.079f,1.26f),m.Dead);
        int b=Legs+8+sideIndex*4;
        Span(b,socket,elbow); Span(b+1,elbow,wrist); Span(b+2,wrist,edge);
    }

    private void CurveTail(Vector3 body,Quaternion arch,float time,Motion m)
    {
        bool ice=kind==2;
        Vector3 last=body+arch*new Vector3(0,.036f,ice?-.58f:-.52f);
        float lift=(1f-m.Dead)*(1f-Ease(.24f,.92f,m.Soil));
        for(int i=0;i<7;i++)
        {
            float t=i/6f;
            float whip=m.Phase-i*.43f;
            float angle=(-.26f+2.87f*t)*lift*(1f-m.Travel*(.27f+.46f*m.Fast))-.11f-.39f*m.Hit;
            angle+=lift*(.15f*m.Travel*Mathf.Sin(whip)+m.Dig*(.74f-.33f*t));
            float search=Mathf.Sin(time*2.3f-i*.57f);
            float side=.36f*Mathf.Lerp(search,-Mathf.Sin(whip),m.Travel)*lift+.56f*m.Dead;
            side+=m.Dig*.38f*Mathf.Sin(m.Stroke-i*.31f);
            angle=Mathf.Lerp(angle,.12f+.05f*t,m.Sit);
            side+=m.Sit*(.46f*t+.085f*m.Cry);
            angle=Mathf.Lerp(angle,-.18f+.45f*t,m.Air)-.49f*m.Glide*(1f-.48f*t);
            side*=1f-.74f*m.Air;
            var next=last+new Vector3(side,Mathf.Sin(angle),-Mathf.Cos(angle)).normalized*(ice?.122f:.184f);
            next.y=Mathf.Max(next.y,.081f-Dig(kind,m.Soil));
            Span(Tail+i,last,next);
            last=next;
        }
    }
}

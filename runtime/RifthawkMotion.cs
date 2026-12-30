using UnityEngine;

namespace KrakenMare;

internal sealed partial class AlienVisuals
{
    // Drive the beat from the same clock as shot rewind. Integer numbers
    // of beats over the 4096 s wrap keep the wings moving through rollover.
    private void Fly(float speed,float attack,float death,float time,int serial)
    {
        float settle=Ease(.03f,.99f,death),live=1f-settle;
        float fast=Ease(2f,10f,speed),hit=Strike(attack),wind=Coil(attack);
        float catchPrey=hit*Ease(1.8f,6.5f,speed);
        float spit=hit-catchPrey;
        float t=time+(serial&15)*.137f;
        float beat=Tau*Mathf.Repeat(t*1.625f,1f);
        float glide=fast*Ease(.06f,.62f,Mathf.Sin(t*(Tau*.25f)))*(1f-hit);
        float drive=1f-.90f*glide;
        float bank=4.8f*Mathf.Sin(t*(Tau*.5f))*fast;
        float rise=drive*Mathf.Sin(beat+1.24f);
        var flight=BodyOffset(kind,Vector3.forward,0f,attack);
        flight.y+=.103f*rise;
        var chest=Vector3.Lerp(flight,new Vector3(.045f,.315f,-.04f),settle);
        var arch=Quaternion.Euler(Mathf.Lerp(3f*rise-6f*fast+11f*catchPrey,6f,settle),
            0f,Mathf.Lerp(bank,26f,settle));
        Mount(Chest,chest,arch);
        var head=HeadOffset(kind,Vector3.forward,0f,attack);
        // Stabilise the beak during the launch while the back keeps moving.
        head.y+=.041f*rise*(1f-hit);
        head=Vector3.Lerp(head,new Vector3(.184f,.252f,.743f),settle);
        var look=Quaternion.Euler(Mathf.Lerp(3f-11f*wind+7f*spit,8f,settle),
            Mathf.Lerp(Mathf.Sin(t*2f)*3f*(1f-hit),21f,settle),Mathf.Lerp(bank*.46f,47f,settle));
        Mount(Skull,head,look);
        Mount(Jaw,head,look*Quaternion.Euler(Mathf.Lerp(8f*wind+32f*spit+12f*catchPrey,7f,settle),0,0));
        Span(Neck,chest+arch*new Vector3(0,.051f,.24f),head+look*new Vector3(0,0,-.17f));
        // Expand the acid reservoir on the draw, then deflate it as the
        // projectile leaves the mouth. It is a body target, like the neck.
        float pulse=1f+.29f*wind-.23f*spit+.046f*Mathf.Sin(t*4f);
        float inflate=Mathf.Lerp(pulse,.62f,settle);
        var throat=Vector3.Lerp(head+new Vector3(0,-.376f,-.416f),new Vector3(-.12f,.164f,.42f),settle);
        transforms[Throat]=Matrix4x4.TRS(throat,arch,Vector3.one*inflate);
        normalBasis[Throat]=Matrix4x4.TRS(Vector3.zero,arch,Vector3.one/inflate);
        for(int i=0;i<2;i++)
        {
            float side=i==0 ? -1f : 1f;
            int b=Wings+i*WingBones;
            var wing=new Wing(flight,side,beat+side*.034f,drive,fast,settle);
            Spar(b,wing.Shoulder,wing.Elbow);
            Spar(b+1,wing.Elbow,wing.Wrist);
            Spar(b+2,wing.Wrist,wing.Tip);
            Spar(b+3,wing.Wrist,wing.Outer);
            Spar(b+4,wing.Wrist,wing.Inner);
            Spar(b+5,wing.Elbow,wing.Spur);
            wing.Membranes(b,transforms,normalBasis);

            // Tuck the shanks in cruise. On a stoop both feet open, reach
            // either side of the target and close in as the weight transfers.
            int leg=Legs+i*4;
            float open=wind+catchPrey*(1f-Ease(.34f,.51f,attack));
            float clutch=catchPrey*Ease(.34f,.51f,attack);
            float tuck=fast*(1f-catchPrey)*(1f-wind);
            var hip=chest+arch*new Vector3(side*.247f,-.113f,-.28f);
            var knee=Vector3.Lerp(flight+new Vector3(side*(.519f+.117f*open),-.53f,.097f+.075f*side),
                new Vector3(side*.57f,.179f,.34f),settle);
            var heel=Vector3.Lerp(new Vector3(side*(.46f+.17f*open),.65f+.087f*tuck+.04f*rise,
                -.14f-.43f*tuck+.53f*catchPrey),new Vector3(side*.715f,.127f,.062f),settle);
            var foot=Vector3.Lerp(new Vector3(side*(.396f+.269f*open-.164f*clutch),
                .404f+.24f*tuck+.046f*rise-.092f*catchPrey,.21f-.62f*tuck+.481f*catchPrey),
                new Vector3(side*.87f,.138f,.355f),settle);
            Span(leg,hip,knee);
            Span(leg+1,knee,heel);
            Span(leg+2,heel,foot);
            Mount(leg+3,foot,Quaternion.Euler(Mathf.Lerp(4f-19f*open+5f*clutch,-18f,settle),
                side*Mathf.Lerp(8f*open-29f*clutch,34f,settle),side*Mathf.Lerp(15f*clutch,56f,settle)));
        }
        Vector3 last=chest+arch*new Vector3(0,0,-.858f);
        for(int i=0;i<7;i++)
        {
            float f=i/6f;
            float sweep=live*(.29f*Mathf.Sin(t*3.2f-i*.50f)+bank*.023f);
            float angle=Mathf.Lerp(-.35f+.56f*f+.16f*drive*Mathf.Sin(beat-.61f*i),0f,settle);
            Vector3 next=last+new Vector3(sweep+settle*(.73f*f-.25f),Mathf.Sin(angle),-Mathf.Cos(angle)).normalized*.244f;
            next.y=Mathf.Lerp(next.y,.158f-.114f*f,settle);
            Span(Tail+i,last,next);
            last=next;
        }
    }

    private void Spar(int bone,Vector3 a,Vector3 b)
    {
        var span=b-a;
        Mount(bone,a,Quaternion.LookRotation(span,Vector3.up),span.magnitude);
    }
}

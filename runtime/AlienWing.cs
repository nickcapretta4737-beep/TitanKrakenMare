using UnityEngine;

namespace KrakenMare;

internal sealed partial class AlienVisuals
{
    // The wrist leads the fingers through the downstroke. On recovery
    // the trailing edge bows and the outer fan sweeps back. All segments
    // share endpoints so even the thin membrane remains closed in motion.
    private readonly struct Wing
    {
        internal readonly Vector3 Shoulder,Elbow,Wrist,Tip,Outer,Inner,Spur,Root;

        internal Wing(Vector3 chest,float side,float beat,float drive,float tuck,float death)
        {
            float lift=Mathf.Sin(beat),fold=(1f-Mathf.Cos(beat))*.5f;
            float humerus=.18f+.42f*drive*lift;
            float arm=.24f+.53f*drive*Mathf.Sin(beat-.39f);
            float hand=.12f+.55f*drive*Mathf.Sin(beat-.91f);
            float lag=drive*Mathf.Cos(beat-.62f);
            float sweep=fold*drive+.47f*tuck;
            Vector3 Span(float angle,float length,float z)=>new(side*Mathf.Cos(angle)*length,
                Mathf.Sin(angle)*length,z);
            // A fallen flyer settles on one side, one wing still half open.
            Vector3 Rest(Vector3 air,float x,float y,float z)=>Vector3.Lerp(air,
                new Vector3(side*x*(side<0 ? .85f : 1.10f),y,z),death);
            // Blend each joint once. Cascading the blend down the chain
            // otherwise forces a downstroke through the floor on landing.
            var shoulder=chest+new Vector3(side*.29f,.087f,.16f);
            var elbow=shoulder+Span(humerus,1.06f,-.38f-.15f*sweep);
            var wrist=elbow+Span(arm,.99f,.70f-.16f*sweep);
            Shoulder=Rest(shoulder,.26f,.405f,.12f);
            Elbow=Rest(elbow,1.23f,.205f,-.41f);
            Wrist=Rest(wrist,1.74f,.31f,.29f);
            Tip=Rest(wrist+Span(hand,2.16f-.18f*sweep,-.54f-.61f*sweep),2.52f,.10f,-1.72f);
            Outer=Rest(wrist+Span(hand-.083f*lag,1.12f,-1.40f-.18f*sweep),2.03f,.075f,-1.68f);
            Inner=Rest(wrist+new Vector3(-side*.21f,-.23f-.28f*lag,-1.96f),1.51f,.074f,-1.58f);
            Spur=Rest(elbow+new Vector3(-side*.35f,-.27f-.19f*lag,-1.22f),.81f,.068f,-1.32f);
            Root=Rest(chest+new Vector3(side*.11f,-.025f,-.91f),.16f,.18f,-.94f);
        }

        // Each cambered panel occupies its own oblique frame. The inverse
        // transpose maps both normals and the world-space shot into it.
        internal void Membranes(int start,Matrix4x4[] bones,Matrix4x4[] bases)
        {
            bool left=Shoulder.x<0;
            void Skin(int index,Vector3 a,Vector3 b,Vector3 c)
            {
                if(left)(b,c)=(c,b);
                Vector3 u=b-a,v=c-a,n=Vector3.Cross(u,v);
                float area=Mathf.Max(.00001f,n.magnitude);
                n/=area;
                bones[start+index]=Frame(u,v,n,a);
                bases[start+index]=Frame(Vector3.Cross(v,n)/area,Vector3.Cross(n,u)/area,n,Vector3.zero);
            }
            Skin(6,Wrist,Tip,Outer);
            Skin(7,Wrist,Outer,Inner);
            Skin(8,Wrist,Inner,Elbow);
            Skin(9,Elbow,Inner,Spur);
            Skin(10,Elbow,Spur,Root);
            Skin(11,Elbow,Root,Shoulder);
        }

        private static Matrix4x4 Frame(Vector3 x,Vector3 y,Vector3 z,Vector3 p) => new(
            new Vector4(x.x,x.y,x.z,0),new Vector4(y.x,y.y,y.z,0),
            new Vector4(z.x,z.y,z.z,0),new Vector4(p.x,p.y,p.z,1));
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace KrakenMare;

internal sealed partial class AlienVisuals
{
    private sealed partial class Shape
    {
        private readonly List<(int bone,int start,int end,Vector3 min,Vector3 max)> sections=new();

        private void AddSection(int first,int start)
        {
            Vector3 min=points[first],max=min;
            for(int i=first+1;i<points.Count;i++)
            {
                min=Vector3.Min(min,points[i]);
                max=Vector3.Max(max,points[i]);
            }
            Vector3 pad=Vector3.one*.0001f;
            sections.Add((Bone,start,indices.Count,min-pad,max+pad));
        }

        private static bool Clip(float p,float d,float low,float high,ref float enter,ref float leave)
        {
            if(Mathf.Abs(d)<1e-10f)return p>=low && p<=high;
            float a=(low-p)/d,b=(high-p)/d;
            if(d<0f)(a,b)=(b,a);
            if(a>enter)enter=a;
            if(b<leave)leave=b;
            return enter<=leave;
        }

        // The stored normal matrix is the inverse transpose of the bone basis.
        // Keep the transformed direction unnormalised so t is still world metres.
        private static Vector3 Local(ref Matrix4x4 m,Vector3 v)=>new(
            m.m00*v.x+m.m10*v.y+m.m20*v.z,
            m.m01*v.x+m.m11*v.y+m.m21*v.z,
            m.m02*v.x+m.m12*v.y+m.m22*v.z);

        internal float Hit(Matrix4x4[] transforms,Matrix4x4[] bases,Vector3 origin,Vector3 ray,out bool head)
        {
            head=false;
            float nearest=float.PositiveInfinity;
            int bone=-1;
            Vector3 from=default,dir=default;
            // Reject whole horns, limbs and plates before testing triangles.
            // This also avoids skinning the entire animal for each shotgun pellet.
            foreach(var section in sections)
            {
                if(bone!=section.bone)
                {
                    bone=section.bone;
                    ref var m=ref transforms[bone];
                    from=Local(ref bases[bone],origin-new Vector3(m.m03,m.m13,m.m23));
                    dir=Local(ref bases[bone],ray);
                }
                float enter=0,leave=nearest;
                if(!Clip(from.x,dir.x,section.min.x,section.max.x,ref enter,ref leave) ||
                   !Clip(from.y,dir.y,section.min.y,section.max.y,ref enter,ref leave) ||
                   !Clip(from.z,dir.z,section.min.z,section.max.z,ref enter,ref leave))continue;
                for(int i=section.start;i<section.end;i+=3)
                {
                    var a=Points[Indices[i]];
                    var side=Points[Indices[i+1]]-a;
                    var edge=Points[Indices[i+2]]-a;
                    var normal=Vector3.Cross(dir,edge);
                    float determinant=Vector3.Dot(side,normal);
                    if(Mathf.Abs(determinant)<1e-10f)continue;
                    Vector3 delta=from-a;
                    float u=Vector3.Dot(delta,normal)/determinant;
                    if(u<0f || u>1f)continue;
                    Vector3 across=Vector3.Cross(delta,side);
                    float v=Vector3.Dot(dir,across)/determinant;
                    if(v<0f || u+v>1f)continue;
                    float distance=Vector3.Dot(edge,across)/determinant;
                    if(distance<=0f || distance>=nearest)continue;
                    nearest=distance;
                    head=bone is Skull or Jaw;
                }
            }
            return nearest;
        }
    }
}

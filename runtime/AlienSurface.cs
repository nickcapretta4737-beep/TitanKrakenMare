using System.Collections.Generic;
using UnityEngine;

namespace KrakenMare;

internal sealed partial class AlienVisuals
{
    private const int Chest = 0, Skull = 1, Jaw = 2, Neck = 3, Throat=4;
    private const int Tail = 5, Legs = 12, Wings=20, WingBones=12, MaxBones=Wings+2*WingBones;
    private enum Finish
    {
        Black, Coal, Flint, Shale, Oxide, Copper, Rust, Sandstone,
        Ochre, Ivory, Tusk, Basalt, Blue, Glacier, Frost, Eye, Cyan
    }

    // Use apparent distance through the rifle. A little overlap prevents repeated
    // mesh uploads when the viewer is hovering around either transition.
    private static int Detail(float distance2, bool scoped, int previous)
    {
        float d = scoped ? distance2 / 25f : distance2;
        if (d <= (previous == 0 ? 16*16 : 13*13)) return 0;
        return d <= (previous == 1 ? 52*52 : 45*45) ? 1 : 2;
    }

    private static readonly Shape[,] library = new Shape[AlienRules.KindCount,3];
    private static Shape ModelFor(int species,int detail)
    {
        // Called only from the main-thread draw. Store posed data on the viewer,
        // never on a template shared by the rest of the pack.
        return library[species,detail] ??= new Shape(species,detail);
    }

    private sealed partial class Shape
    {
        private readonly int species;
        internal readonly int Detail;
        internal readonly Vector3[] Points,Normals;
        internal readonly Vector2[] UV;
        internal readonly int[] Indices;
        internal int Bone;
        private readonly (int bone,int end)[] spans;

        private List<Vector3> points,normals;
        private List<Vector2> coords;
        private List<int> indices;
        private List<(int bone,int end)> groups;
        private List<(Vector2 point,Vector2 tangent)> rings;

        internal Shape(int species,int detail)
        {
            this.species=species;
            Detail=detail;
            int budget=detail==0?35000:detail==1?11000:4500;
            points=new(budget); normals=new(budget); coords=new(budget);
            indices=new(budget*4); groups=new(48); rings=new(17);
            if (species == AlienRules.Flyer) FormFlyer(this);
            else if (species == 1) FormMantis(this);
            else if (species == 2) FormBurrower(this);
            else FormStalker(this);
            Points=points.ToArray(); Normals=normals.ToArray(); UV=coords.ToArray();
            Indices=indices.ToArray(); spans=groups.ToArray();
            points=normals=null; coords=null; indices=null; groups=null; rings=null;
        }

        // Vertices are shared across each patch. A bone's inverse transpose
        // handles its changing length, including the shortened limbs of a corpse.
        internal void Pose(Matrix4x4[] transforms, Matrix4x4[] bases, Vector3[] output, Vector3[] directions)
        {
            int i=0;
            foreach (var span in spans)
            {
                ref var m=ref transforms[span.bone];
                ref var normal=ref bases[span.bone];
                for(; i<span.end; ++i)
                {
                    ref var p=ref Points[i];
                    ref var dst=ref output[i];
                    dst.x=m.m00*p.x+m.m01*p.y+m.m02*p.z+m.m03;
                    dst.y=m.m10*p.x+m.m11*p.y+m.m12*p.z+m.m13;
                    dst.z=m.m20*p.x+m.m21*p.y+m.m22*p.z+m.m23;
                    ref var n=ref Normals[i];
                    ref var dir=ref directions[i];
                    float x=normal.m00*n.x+normal.m01*n.y+normal.m02*n.z;
                    float y=normal.m10*n.x+normal.m11*n.y+normal.m12*n.z;
                    float z=normal.m20*n.x+normal.m21*n.y+normal.m22*n.z;
                    float inv=1f/Mathf.Sqrt(x*x+y*y+z*z);
                    dir.x=x*inv;dir.y=y*inv;dir.z=z*inv;
                }
            }
        }

        private void Segment(int steps,Vector2 a,Vector2 b,Vector2 c,Vector2 e)
        {
            for(int i=rings.Count==0 ? 0 : 1; i<=steps; i++)
            {
                float t=i/(float)steps, s=1f-t;
                rings.Add((a*(s*s*s)+b*(3*s*s*t)+c*(3*s*t*t)+e*(t*t*t),
                    (b-a)*(s*s)+(c-b)*(2*s*t)+(e-c)*(t*t)));
            }
        }

        private void Profile(int steps,bool broad,bool underShell,bool eye,bool flesh,
            bool abdomen,bool claw,bool toe,float m,float e)
        {
            rings.Clear();
            Vector2 zero=new(0,0), tip=new(1,0), peak=new(m,1);
            if(e>0 && !eye)
            {
                Vector2 second=new(.76f,e);
                float span=.76f-m;
                float slope=(e-1)/span;
                float am=slope>0 ? .61f*slope : 0, bm=slope<0 ? .67f*slope : 0;
                float ease=underShell ? .13f : (Bone<Legs || toe ? .36f : .31f);
                float s=m*ease,t=.24f*ease;
                float root=underShell ? .26f : .125f;
                float cap=underShell ? .38f : .46f;
                Segment(steps,zero,new(m*root,cap),peak-new Vector2(s,s*am),peak);
                Segment(Detail==0 ? (broad ? 4 : 2) : 1,peak,peak+new Vector2(.34f*span,.34f*span*am),
                    second-new Vector2(.34f*span,.34f*span*bm),second);
                Segment(steps,second,second+new Vector2(t,t*bm),new(1-.24f*root,cap*e),tip);
            }
            else
            {
                float round=flesh ? .31f : abdomen ? .18f : claw ? .19f : .14f;
                Segment(steps,zero,new(flesh ? .07f*m : m*.27f,flesh ? .46f : claw ? .63f : .39f),
                    new(m*(1-round),1),peak);
                Segment(steps,peak,new(m+(1-m)*round,1),
                    new(flesh ? 1-.09f*(1-m) : m+(1-m)*.64f,flesh ? .46f : claw ? .5f : .39f),tip);
            }
        }

        // Keep the old bone anchors. Recess the rounded tissue under overlapping
        // plates so the skull, eyes, belly ridges and serrations stay exposed.
        private void FitShell(ref Vector3 a,ref Vector3 b,ref Vector3 u,ref Vector3 v,
            Finish finish,float width,float end,bool skin,bool toe,bool claw)
        {
            if(Bone==Skull && finish==Finish.Black)
            {
                u*=species==2 ? .92f : species==0 ? .91f : .97f;
                v*=species==1 ? .94f : .81f;
                a.y-=.012f;
            }
            if(species==0)
            {
                if(Bone==Skull && finish==Finish.Flint && width>.22f){v*=1.12f;u*=1.06f;}
                if(Bone==Skull && finish==Finish.Tusk)a.y-=.021f;
                if(finish==Finish.Eye){a.z-=.014f;a.x*=.94f;b.x*=.93f;v*=.95f;}
                if(Bone==Jaw){u*=.88f;v*=.82f;}
            }
            else if(species==1)
            {
                if(Bone==Chest){u*=skin ? .90f : 1.04f;v*=skin ? .79f : 1.11f;}
                if(finish==Finish.Eye){a.z+=.011f;u*=1.10f;v*=1.22f;}
                if(Bone==Skull && finish==Finish.Ochre)b=Vector3.Lerp(a,b,.825f);
            }
            else if(Bone==Chest && finish==Finish.Frost && width<.16f){u*=.90f;v*=.91f;}
            if(Bone>=Legs && !toe && !claw && !skin && (species!=1 || Bone<Legs+8))
            {
                if(species==2 && finish==Finish.Glacier && end>0){u*=.96f;v*=.98f;}
                else if(finish is Finish.Copper or Finish.Sandstone || finish==Finish.Frost && width>.15f)
                {u*=1.12f;v*=1.11f;}
            }
        }

        // A cambered sail between three articulated spars. Its two skins
        // meet on all edges. Only the unsupported trailing edge can scallop.
        // Pose and bullet traces use the same barycentric frame.
        internal void Sail(Finish finish,float scallop)
        {
            int first=points.Count,start=indices.Count;
            int n=Detail==0 ? 10 : Detail==1 ? 6 : 3;
            Vector2 uv=new(.25f*((int)finish%4)+.019f,.25f*((int)finish/4)+.019f);
            for(int face=0;face<2;face++)
            {
                float sign=face==0 ? 1f : -1f;
                float bend=face==0 ? 1.7f : .96f;
                for(int row=0;row<=n;row++)
                for(int col=0;col<=n-row;col++)
                {
                    float u=col/(float)n,v=row/(float)n,w=(n-row-col)/(float)n;
                    float pull=scallop*u*v;
                    var p=new Vector3(u-pull,v-pull,bend*u*v*w);
                    var du=new Vector3(1-scallop*v,-scallop*v,bend*v*(w-u));
                    var dv=new Vector3(-scallop*u,1-scallop*u,bend*u*(w-v));
                    int i=points.Count;
                    points.Add(p);
                    normals.Add(Vector3.Cross(du,dv).normalized*sign);
                    coords.Add(uv+new Vector2(.205f*u,.205f*v));
                    if(row==0)continue;
                    int previous=i-(n-row+2);
                    Triangle(previous,previous+1,i);
                    if(col>0)Triangle(previous,i,i-1);
                }
                void Triangle(int a,int b,int c)
                {
                    indices.Add(a);
                    indices.Add(face==0 ? b : c);
                    indices.Add(face==0 ? c : b);
                }
            }
            if(Detail==0)AddSection(first,start);
            groups.Add((Bone,points.Count));
        }

        internal void Cut(Vector3 a,Vector3 b,float width,float height,Finish finish,
            float crest=.38f,float end=0f)
        {
            int start=indices.Count;
            int first=points.Count;
            Vector3 axis=(b-a).normalized;
            Vector3 u=Vector3.Cross(Mathf.Abs(axis.y)>.94f ? Vector3.forward : Vector3.up,axis).normalized*width;
            Vector3 v=Vector3.Cross(axis,u).normalized*height;
            bool eye=finish is Finish.Eye or Finish.Cyan;
            bool toe=Bone>=Legs && (Bone-Legs)%4==3;
            bool claw=finish==Finish.Ivory && Bone!=Skull || finish==Finish.Tusk;
            bool abdomen=species==1 && Bone==Chest && finish is Finish.Sandstone or Finish.Rust;
            bool skin=end>0 && !claw && !(species==2 && finish==Finish.Glacier && Bone>=Legs);
            bool flesh=skin || eye || (toe && !claw);
            bool underShell=skin && (Bone<=Jaw || Bone>=Legs && species==2 && !toe);
            bool large=Bone<=Neck || width>.166f;
            bool tiny=toe || Mathf.Max(width,height)<.059f;
            FitShell(ref a,ref b,ref u,ref v,finish,width,end,skin,toe,claw);
            int arcs=Detail==0 ? (large ? 7 : tiny ? 3 : 5) : Detail==1 ? (large ? 4 : tiny ? 1 : 2) : large ? 2 : 1;
            int steps=Detail==0 ? (large ? 6 : tiny ? 3 : 4) : Detail==1 ? (large ? 3 : tiny ? 1 : 2) : 1;
            Profile(steps,large,underShell,eye,flesh,abdomen,claw,toe,crest,end);

            // Adjacent quadrants have identical tangents on skin. Deliberately
            // split their normals on the keel and rim of every plate and blade.
            float side=flesh ? 1 : abdomen ? .79f : claw ? .88f : .61f;
            float keel=flesh ? 1 : abdomen ? .87f : claw ? .57f : .46f;
            float bend=claw ? (toe ? .54f : Bone==Skull ? .05f : .23f) : 0;
            Vector3 ax=b-a;
            Vector2 uv=eye ? new(finish==Finish.Cyan ? .892f : .768f,.769f) :
                new(.25f*((int)finish%4)+.019f,.25f*((int)finish/4)+.019f);
            Vector2 a0=new(1,0),a1=new(1-(1-side)*.52f,.552285f),
                a2=new(.552285f,1-(1-keel)*.52f),a3=new(0,1);
            for(int j=0;j<4;j++)
            {
                bool flip=(j&1)==1;
                Vector3 x=(j==0||j==3)?u:-u,y=j<2?v:-v;
                for(int k=0;k<=arcs;k++)
                {
                    float t=flip ? 1-k/(float)arcs : k/(float)arcs,s=1-t;
                    Vector2 radial=a0*(s*s*s)+a1*(3*s*s*t)+a2*(3*s*t*t)+a3*(t*t*t);
                    Vector2 tangent=((a1-a0)*(s*s)+(a2-a1)*(2*s*t)+(a3-a2)*(t*t))*(flip?-1:1);
                    Vector3 dir=x*radial.x+y*radial.y, across=x*tangent.x+y*tangent.y;
                    float wrap=j+k/(float)arcs;
                    float texU=(eye ? .044f : .104f)*(wrap<=2 ? wrap : 4-wrap);
                    for(int r=0;r<rings.Count;r++)
                    {
                        var g=rings[r];
                        float h=g.point.x;
                        Vector3 p=a+ax*h+dir*g.point.y + v*(4*bend*h*(1-h));
                        Vector3 along=(ax+v*(4*bend*(1-2*h)))*g.tangent.x+dir*g.tangent.y;
                        int i=points.Count;
                        points.Add(p);
                        normals.Add(Vector3.Cross(across,along).normalized);
                        coords.Add(uv+new Vector2(texU,.205f*h));
                        if(k==0 || r==0)continue;
                        int prev=i-rings.Count;
                        if(r>1){indices.Add(prev-1); indices.Add(i-1); indices.Add(prev);}
                        if(r<rings.Count-1){indices.Add(prev); indices.Add(i-1); indices.Add(i);}
                    }
                }
            }
            if(Detail==0)AddSection(first,start);
            if(groups.Count>0 && groups[groups.Count-1].bone==Bone)groups[groups.Count-1]=(Bone,points.Count);
            else groups.Add((Bone,points.Count));
        }
    }
}

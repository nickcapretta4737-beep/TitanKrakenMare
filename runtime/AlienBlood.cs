using Assets.Scripts.Objects;
using UnityEngine;
using UnityEngine.Rendering;

namespace KrakenMare;

internal sealed partial class AlienVisuals
{
    // A bounded, client-only spray. The streaks and the fading drops on the
    // ground share one mesh. No physical items, liquid cells or scene lights.
    private const int Capacity = 64;
    private struct Bead
    {
        internal Vector3 Origin, Velocity, Surface, Up;
        internal double Born;
        internal float Radius, Contact, Life;
    }

    private readonly Bead[] beads = new Bead[Capacity];
    private int nextBead;
    private bool wet;
    private Mesh spray;
    private Material sap;
    private Vector3[] corners;
    private Color[] colours;
    private int acidFrame=-1;
    private Vector3 acidPoint,acidVelocity;
    private double acidStart,acidTime=double.NegativeInfinity;

    private void MakeSpray()
    {
        var shader = RodVisuals.FindShader("Sprites/Default");
        if (!shader) return;
        const int size = 64;
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float a = (x + .5f) * 2f/size - 1f, b = (y + .5f) * 2f/size - 1f;
            float r = Mathf.Sqrt(a*a + b*b);
            float halo = Mathf.Clamp01(1f-r);
            Color acid = Color.Lerp(new Color(.37f, 1f, .013f), new Color(.99f, 1f, .4f),
                1f - Mathf.SmoothStep(0f, 1f, r * 3.5f));
            acid.a = Mathf.Max(halo * halo * .63f, 1f - Mathf.InverseLerp(.19f,.29f,r));
            pixels[y * size + x] = acid;
        }
        var falloff = Own(new Texture2D(size, size, TextureFormat.RGBA32, true), "luminous blood");
        falloff.SetPixels32(pixels);
        falloff.wrapMode = TextureWrapMode.Clamp;
        falloff.filterMode = FilterMode.Trilinear;
        falloff.Apply(true, true);
        sap = Own(new Material(shader), "acid droplets");
        sap.mainTexture = falloff;
        if (sap.HasProperty("_Color")) sap.SetColor("_Color", Color.white);
        if (sap.HasProperty("_RendererColor")) sap.SetColor("_RendererColor", Color.white);
        if (sap.HasProperty("_Flip")) sap.SetVector("_Flip", Vector4.one);
        corners = new Vector3[Capacity*4];
        colours = new Color[Capacity*4];
        var indices = new int[Capacity*6];
        var uv = new Vector2[Capacity*4];
        for (int i = 0; i < Capacity; ++i)
        {
            int j = i*4, k = i*6;
            uv[j] = Vector2.zero; uv[j+1] = Vector2.right;
            uv[j+2] = Vector2.one; uv[j+3] = Vector2.up;
            indices[k] = j; indices[k+1] = j+1; indices[k+2] = j+2;
            indices[k+3] = j+2; indices[k+4] = j+3; indices[k+5] = j;
        }
        spray = Own(new Mesh(), "blood spray");
        spray.MarkDynamic();
        spray.vertices = corners;
        spray.uv = uv;
        spray.triangles = indices;
    }

    // Called from the hit event. Defer Unity rendering and terrain queries
    // to the next main-thread draw, even when the victim died on this shot.
    internal void Bleed(Vector3 impact, Vector3 normal, bool lethal)
    {
        if (disposed || !float.IsFinite(impact.sqrMagnitude)) return;
        if (!(normal.sqrMagnitude > .001f)) normal = Vector3.up;
        normal.Normalize();
        uint random = unchecked((uint)(impact.GetHashCode() + nextBead * 773)) | 1u;
        float Noise()
        {
            random ^= random << 13; random ^= random >> 17; random ^= random << 5;
            return (random & 65535u)/65536f;
        }
        int count = lethal ? 28 : 17;
        for (int i = 0; i < count; i++)
        {
            bool splash = i % 3 == 0;
            float angle = Noise()*Mathf.PI*2f;
            var toss = new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
            Vector3 v = normal*(.45f + Noise()*1.3f) + toss*(.3f + Noise()*2.2f);
            v.y = splash ? -.48f-Noise()*1.45f : Noise()*2.6f - 1.25f;
            bool pool = i==0 && lethal;
            beads[nextBead] = new Bead {
                Origin = impact + normal*.08f, Velocity = pool ? Vector3.down*1.65f : splash ? v*.78f : v,
                Born = double.NaN, Radius = pool ? .338f*size : (.066f + Noise()*.115f)*(lethal ? 1.2f : 1f),
                Contact = float.PositiveInfinity, Life = splash ? 6f+Noise()*3f : .55f + Noise()*.7f
            };
            nextBead = (nextBead + 1) % Capacity;
        }
        wet = true;
    }

    private static readonly RaycastHit[] bloodSurfaces=new RaycastHit[16];

    // Queue the projectile for this draw. Its sprited core, trail and splash
    // share the existing 64 quads with hit effects, including offscreen shots.
    internal void DrawAcid(Vector3 point,Vector3 velocity,bool impact,double now)
    {
        if(disposed || kind!=AlienRules.Flyer || !float.IsFinite(point.sqrMagnitude+velocity.sqrMagnitude))return;
        wet=true;
        if(!impact){
            if(now<acidTime || now-acidTime>.3d)acidStart=now;
            acidTime=now;
            acidPoint=point;
            acidVelocity=velocity;
            acidFrame=Time.frameCount;
            return;
        }
        acidFrame=-1;
        var normal=now-acidTime<.25 && acidVelocity.sqrMagnitude>.01f ? -acidVelocity.normalized : Vector3.up;
        acidTime=double.NegativeInfinity;
        for(int i=0;i<24;i++)
        {
            float angle=2.399963f*i;
            float r=Mathf.Repeat(.7548777f*i,.999f);
            var motion=new Vector3(Mathf.Cos(angle),.05f+.57f*r,Mathf.Sin(angle))*(.74f+2.75f*r);
            var bead=new Bead {
                Origin=point+normal*.072f, Born=now, Contact=float.PositiveInfinity,
                Velocity=i==0 ? Vector3.down : normal*(.58f+1.7f*(1f-r))+motion,
                Radius=i==0 ? .57f : .083f+.154f*(1f-r),
                Life=i==0 ? 3.5f : .31f+.57f*r
            };
            // Probe only at the impact, never down from the flying creature.
            if(i==0)Touchdown(ref bead,point.y);
            beads[nextBead]=bead;
            nextBead=(nextBead+1)%Capacity;
        }
    }

    private int Glob(Transform view,Vector3 feet)
    {
        if(acidFrame!=Time.frameCount)return 0;
        Vector3 centre=acidPoint-feet,right=view.right,up=view.up;
        float time=(float)System.Math.Min(.125d,acidTime-acidStart);
        float pulse=Mathf.Sin((float)(acidTime%128d)*29f);
        int n=0;
        for(int i=10;i>=0;i--)
        {
            float f=i*.1f,fade=1f-f;
            float t=time*f;
            float wobble=.057f*f;
            float angle=2.4f*i+pulse;
            Vector3 p=centre-acidVelocity*t-Vector3.up*(.6771465f*t*t)+
                (right*Mathf.Cos(angle)+up*Mathf.Sin(angle))*wobble;
            float radius=i==0 ? .56f+.037f*pulse : .067f+.301f*fade;
            Vector3 x=right*radius,y=up*(radius*(.96f+.046f*Mathf.Sin(angle)));
            corners[n]=p-x-y; corners[n+1]=p+x-y;
            corners[n+2]=p+x+y; corners[n+3]=p-x+y;
            colours[n]=colours[n+1]=colours[n+2]=colours[n+3]=i==0
                ? new Color(1.32f,2.8f,.63f,1f) : new Color(.76f,2.04f,.16f,.1f+.73f*fade);
            n+=4;
        }
        return n;
    }

    private static void Touchdown(ref Bead bead, float floor)
    {
        // Estimate flight time under Titan gravity, then refine once on the
        // actual slope or deck. Drops never create a liquid cell or item.
        const float g = 1.354293f;
        float vy = bead.Velocity.y;
        float t = (vy + Mathf.Sqrt(vy*vy + 2f*g*Mathf.Max(0f,bead.Origin.y-floor)))/g;
        Vector3 start = bead.Origin + bead.Velocity*t;
        start.y = floor + 2.2f;
        var hit=default(RaycastHit);
        int count=Physics.RaycastNonAlloc(start,Vector3.down,bloodSurfaces,4.4f,
            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        for(int i=0;i<count;i++){
            var drop=bloodSurfaces[i];
            if(!drop.collider || drop.normal.y<.25f || drop.point.y>=bead.Origin.y ||
                (hit.collider && drop.distance>=hit.distance))continue;
            if(drop.collider.gameObject.layer!=(int)Layers.Terrain &&
                !AlienTerrain.Sound((Thing.Find(drop.collider) ?? drop.collider.GetComponentInParent<Thing>()) as Structure))continue;
            hit=drop;
        }
        System.Array.Clear(bloodSurfaces,0,count);
        if (!hit.collider)
        {
            bead.Life = .78f;
            return;
        }
        bead.Up = hit.normal;
        bead.Surface = hit.point + .024f * bead.Up;
        bead.Contact = (vy + Mathf.Sqrt(vy*vy + 2f*g*Mathf.Max(.01f,bead.Origin.y-bead.Surface.y)))/g;
        // End the arc at the measured contact point, including hillside shots.
        bead.Velocity.x = (bead.Surface.x-bead.Origin.x)/bead.Contact;
        bead.Velocity.z = (bead.Surface.z-bead.Origin.z)/bead.Contact;
    }

    private void DrawBlood(Camera camera, int layer, Vector3 feet, double now)
    {
        if (!wet) return;
        if (!spray) MakeSpray();
        if (!spray) { wet = false; return; }
        Transform view = camera.transform;
        Vector3 sight = view.forward;
        int n = Glob(view,feet);
        for (int i = 0; i < beads.Length && n<corners.Length; i++)
        {
            ref Bead bead = ref beads[i];
            if (bead.Life <= 0f) continue;
            if (double.IsNaN(bead.Born))
            {
                bead.Born = now;
                if (bead.Life > 2f) Touchdown(ref bead,feet.y);
            }
            float t = (float)(now-bead.Born);
            if (t >= bead.Life || t < -.2f) { bead.Life = 0f; continue; }
            t = Mathf.Max(0f,t);
            Vector3 p, x, y;
            if (t >= bead.Contact)
            {
                p = bead.Surface;
                float spread = .95f + Mathf.Clamp01((t-bead.Contact)*5f);
                x = Vector3.Cross(bead.Up,Vector3.forward).normalized * (bead.Radius*spread);
                y = Vector3.Cross(x,bead.Up) * .83f;
            }
            else
            {
                p = bead.Origin + bead.Velocity*t - Vector3.up*(.6771465f*t*t);
                Vector3 velocity = bead.Velocity - Vector3.up*(1.354293f*t);
                Vector3 edge = Vector3.Cross(sight,velocity);
                x = edge.sqrMagnitude > .0001f ? edge.normalized : view.right;
                y = Vector3.Cross(x,sight) * (bead.Radius + .055f*edge.magnitude);
                x *= bead.Radius;
            }
            p -= feet;
            float opacity = 1f - Mathf.InverseLerp(.56f*bead.Life,bead.Life,t);
            corners[n] = p-x-y; corners[n+1] = p+x-y;
            corners[n+2] = p+x+y; corners[n+3] = p-x+y;
            colours[n] = colours[n+1] = colours[n+2] = colours[n+3] = new Color(1.28f,1.85f,.85f,opacity);
            n += 4;
        }
        if (n == 0) { wet = false; return; }
        // Collapse unused quads. Keep fixed indices so rendering never
        // allocates an index array on a combat frame.
        System.Array.Clear(corners,n,corners.Length-n);
        spray.SetVertices(corners);
        spray.SetColors(colours);
        Graphics.DrawMesh(spray,Matrix4x4.Translate(feet),sap,layer,camera,0,null,
            ShadowCastingMode.Off,false);
    }
}

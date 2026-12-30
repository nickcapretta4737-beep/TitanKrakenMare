using TerrainSystem;
using UnityEngine;
using UnityEngine.Rendering;

namespace KrakenMare;

internal sealed partial class Visuals
{
    // Two continuous, independently rotating layers. The denser inner cloud
    // stays visible through gaps in the ragged outer condensation.
    private const int FunnelSides=40, FunnelRows=36, FootSamples=8;
    private const float Revolve=2f*Mathf.PI;
    private Mesh funnel;
    private Material funnelPaint;
    private Vector3[] funnelVertex, funnelRadial;
    private Vector4[] funnelHarmonics;
    private Vector2[] funnelUv;
    private Color[] funnelTint;
    // X is height above the sea datum, Y blends dust into spray.
    private Vector2[] previousFoot=new Vector2[FootSamples], nextFoot=new Vector2[FootSamples];
    private readonly Vector2[] contact=new Vector2[FootSamples];
    private int footSeed,footTick=int.MinValue;
    private CycloneFrame cycloneFrame;

    private static Vector3 Radial(float angle)=>new(Mathf.Cos(angle),0,Mathf.Sin(angle));

    private void BuildFunnel()
    {
        // Periodic, stretched noise in cylindrical coordinates. Integer
        // windings let the strands wrap around the back without a seam.
        const int size=192;
        var pixels=new Color32[size*size];
        for(int y=0;y<size;y++)
        for(int x=0;x<size;x++){
            float u=(x+.5f)/size,v=(y+.5f)/size;
            float curl=Noise(u,v,4)-.5f, detail=Noise(u+.3f,v,16)-.5f;
            float a=u+.11f*curl+.032f*detail;
            float b=v+.18f*curl+.032f*detail+.01f*(Noise(u,v,32)-.5f);
            float vapour=.50f*Noise(a,b,8)+.32f*Noise(a,b,16)+.18f*Noise(a,b,32);
            float strand=.51f*Noise(a,4f*b,8)+.32f*Noise(a+b,4f*b,16)+.17f*Noise(a,3f*b,32);
            float value=.52f*vapour+.48f*strand;
            float light=.56f+.44f*Smooth(.22f,.78f,value);
            pixels[y*size+x]=new Color(light,light,light,Smooth(.12f,.62f,value));
        }
        funnelPaint=Paint("rotating methane condensation",2946,Tile("tornadic filaments",size,pixels));
        const int stride=FunnelSides+1, count=2*stride*(FunnelRows+1);
        funnelVertex=new Vector3[count];
        funnelUv=new Vector2[count];
        funnelTint=new Color[count];
        funnelRadial=new Vector3[stride];
        funnelHarmonics=new Vector4[stride];
        for(int i=0;i<FunnelSides;i++){
            float a=Revolve*i/FunnelSides;
            funnelRadial[i]=Radial(a);
            funnelHarmonics[i]=new Vector4(Mathf.Sin(3f*a),Mathf.Cos(3f*a),Mathf.Sin(7f*a),Mathf.Cos(7f*a));
        }
        funnelRadial[FunnelSides]=funnelRadial[0];
        funnelHarmonics[FunnelSides]=funnelHarmonics[0];
        var indices=new int[2*FunnelSides*FunnelRows*6];
        int k=0;
        for(int skin=0;skin<2;skin++)
        for(int j=0;j<FunnelRows;j++)
        for(int i=0;i<FunnelSides;i++){
            int p=(skin*(FunnelRows+1)+j)*stride+i;
            indices[k++]=p;indices[k++]=p+stride;indices[k++]=p+1;
            indices[k++]=p+1;indices[k++]=p+stride;indices[k++]=p+stride+1;
        }
        funnel=MeshFor("cyclone funnel",funnelVertex,funnelUv,indices);
    }

    // Sample a narrow ring under the debris cloud, even outside the loaded
    // terrain colliders. Stay on the sea surface over connected methane and
    // follow the terrain on the other side of a shore. No per-particle rays.
    private void SampleFoot(float age)
    {
        // Interpolate two samples on the shared clock, so the skirt sweeps
        // smoothly up a bank and every camera sees the same moving shore.
        int tick=Mathf.FloorToInt(age*4f);
        if(footTick!=tick || footSeed!=weather.Sky.Seed){
            if(tick==footTick+1 && footSeed==weather.Sky.Seed)
                (previousFoot,nextFoot)=(nextFoot,previousFoot);
            else ProbeFoot(previousFoot,.25f*tick);
            ProbeFoot(nextFoot,.25f*(tick+1));
            footSeed=weather.Sky.Seed;
            footTick=tick;
        }
        for(int i=0;i<FootSamples;i++)
            contact[i]=Vector2.Lerp(previousFoot[i],nextFoot[i],4f*age-tick);
    }

    private void ProbeFoot(Vector2[] samples,float age)
    {
        var track=weather.Sky.CycloneAt(age);
        Vector3 centre=new(track.X,weather.SeaLevel,track.Z);
        var terrain=VoxelTerrain.Instance;
        for(int i=0;i<FootSamples;i++){
            Vector3 p=centre+funnelRadial[i*FunnelSides/FootSamples]*Front.FunnelRadius;
            samples[i]=Vector2.up;
            if(!terrain || VoxelTerrain.Octree?.Root==null ||
               Mathf.Max(Mathf.Abs(p.x),Mathf.Abs(p.z))>=VoxelConstants.Offset-1f)continue;
            p.y=Mathf.Min(VoxelConstants.Size-1f,centre.y+510f);
            if(!terrain.OctreeRaycast(p,Vector3.down,out Vector3? hit) || !hit.HasValue)continue;
            float ground=hit.Value.y+VoxelConstants.TerrainMeshOffset.y-centre.y;
            if(ground<=0f && Sea.SurfaceConnected(p.x,p.z,centre.y))continue;
            samples[i]=new Vector2(ground,0f);
        }
    }

    // At the ground the vortex stays centred on the authoritative wind
    // field. The cloud base trails the moving foot as the funnel widens.
    private Vector3 Spine(Vector3 centre,float h,float age)
    {
        var offset=weather.Sky.Bend(h,age);
        return centre+new Vector3(offset.X,Front.FunnelHeight*h,offset.Z);
    }

    // The funnel is projected inside the far clip plane, so only the four
    // side planes can exclude it. Include the tilt, folds and outer fringe.
    private bool SeesFunnel()
    {
        Vector3 middle=cycloneCentre+Vector3.up*(Front.FunnelHeight*.45f);
        for(int i=0;i<4;i++){
            Plane plane=skyPlanes[i];
            Vector3 n=plane.normal;
            float reach=585f*Mathf.Sqrt(n.x*n.x+n.z*n.z)+310f*Mathf.Abs(n.y);
            if(plane.GetDistanceToPoint(middle)<-reach)return false;
        }
        return true;
    }

    private void DrawCyclone(float age,bool drawCore)
    {
        if(!funnel)BuildFunnel();
        Vector3 centre=cycloneCentre;
        SampleFoot(age);
        Color umbra=Color.Lerp(new Color(.050f,.058f,.097f),new Color(.152f,.118f,.115f),day);
        Color silver=Color.Lerp(new Color(.42f,.51f,.66f),new Color(.945f,.785f,.582f),day);
        if(drawCore)UpdateFunnel(centre,age,umbra,silver);
        CycloneCanopy(centre,age,umbra,silver);
        CycloneSpray(centre,age,umbra,silver);
    }

    private void UpdateFunnel(Vector3 centre,float age,Color umbra,Color silver)
    {
        Vector3 light=Vector3.Lerp(Saturn,sun,day);
        float limit=clip*.85f;
        int k=0;
        for(int skin=0;skin<2;skin++){
            bool fringe=skin==1;
            float rotation=age*(fringe?.048f:.066f)+Detail(skin,36);
            for(int j=0;j<=FunnelRows;j++){
                // The lower end extends into the ground to meet both sides
                // of a ridge without leaving a suspended horizontal edge.
                float h=Mathf.Lerp(-.10f,1f,(float)j/FunnelRows);
                float t=Mathf.Max(h,0f);
                Vector3 axis=Spine(centre,h,age);
                float radius=Front.FunnelWidth(t)*(fringe?1.25f:1f);
                float inside=1f-Smooth(.80f,1.04f,new Vector2(eye.x-axis.x,eye.z-axis.z).magnitude/radius);
                float opacity=bankAlpha*(fringe?.56f:.99f)*(1f-Smooth(.80f,1f,t));
                float bend=rotation-.18f*t+.029f*Mathf.Sin(11f*t+age*.39f);
                float slope=(29f+142f*t+1005f*t*t*t*t)*(fringe?1.25f:1f)/Front.FunnelHeight;
                // Evaluate the two travelling folds once per ring. The
                // angular sine/cosine pairs stay fixed for the whole storm.
                float a=-3f*Revolve*bend-7f*h, b=-7f*Revolve*bend+13f*h+.24f*age;
                Vector4 wave=new(.068f*Mathf.Cos(a),.068f*Mathf.Sin(a),.042f*Mathf.Cos(b),.042f*Mathf.Sin(b));
                for(int i=0;i<=FunnelSides;i++,k++){
                    Vector3 radial=funnelRadial[i];
                    float spin=(float)i/FunnelSides-bend;
                    float fold=Vector4.Dot(funnelHarmonics[i],wave);
                    Vector3 p=axis+radial*(radius*(1f+fold));
                    Vector3 view=eye-p;
                    float distance2=view.sqrMagnitude;
                    float inverseDistance=1f/Mathf.Sqrt(Mathf.Max(1e-10f,distance2));
                    float facing=(Vector3.Dot(view,radial)-slope*view.y)*inverseDistance;
                    // Thin out the limbs and the rear surface. Keep the
                    // inside wall visible to someone looking up the funnel.
                    float weight=Mathf.Lerp(.035f+.965f*Smooth(-.04f,.56f,facing),.88f,inside);
                    float lit=.5f+.5f*Vector3.Dot(radial,light);
                    float rim=1f-Smooth(0f,.75f,Mathf.Abs(facing));
                    float scatter=(fringe?.15f:.035f)+lit*lit*.52f+rim*.24f+.62f*fold;
                    Color colour=Color.Lerp(umbra,silver,scatter*(1f-.42f*t));
                    funnelVertex[k]=distance2>limit*limit ? view*(-limit*inverseDistance) : -view;
                    funnelUv[k]=new Vector2(2f*spin+.41f*h,3f*h-spin-age*(fringe?.077f:.096f));
                    funnelTint[k]=Tint(colour,weight*opacity);
                }
            }
        }
        const MeshUpdateFlags flags=MeshUpdateFlags.DontRecalculateBounds;
        funnel.SetVertices(funnelVertex,0,k,flags);
        funnel.SetColors(funnelTint,0,k,flags);
        funnel.SetUVs(0,funnelUv,0,k,flags);
        funnel.bounds=new Bounds(Vector3.zero,Vector3.one*clip*2f);
    }

    private void CycloneCanopy(Vector3 centre,float age,Color dark,Color light)
    {
        // A low, continuous storm ceiling with a ragged underside. The
        // three feeder bands turn with RainAt, leaving a clear silhouette
        // below the lowering, even from across the sea.
        Vector3 crown=Spine(centre,.93f,age);
        Color shade=Color.Lerp(dark,light,.15f);
        Patch(Vapour,crown,source*610f,across*610f,dark,shade,.95f);
        // Keep every rain shaft and its parent cloud. The intervening
        // 500–1000 m wide pairs mostly covered those same pixels again.
        for(int i=39;i>=0;i-=3)
        for(int arm=0;arm<3;arm++){
            int index=i+40*arm;
            float r=100f+i*26f;
            float q=Detail(index,24), gain=1f-Smooth(575f,1120f,r);
            Vector3 radial=Radial((age*.14f-r*.014f+Revolve*arm)/3f);
            Vector3 side=new(-radial.z,0,radial.x);
            Vector3 arc=(radial-side*(r*.004667f)).normalized;
            Vector3 p=crown+radial*r+Vector3.up*(40f+.20f*r+q*62f);
            float width=244f+.24f*r;
            Patch(Vapour,p,arc*width,Vector3.Cross(arc,Vector3.up)*(.85f*width),
                dark,shade,.90f*gain,index);
            Patch(Vapour,p,side*width,Vector3.up*(139f+q*68f),dark,light,.77f*gain,index);
            if(r>410f)
                Patch(Curtain,p-Vector3.up*302f,arc*(width*.55f),(Vector3.up-side*.38f)*468f,
                    shade,dark,.24f*gain,index);
        }
    }

    private void CycloneSpray(Vector3 centre,float age,Color dark,Color light)
    {
        Color ochre=Color.Lerp(new Color(.282f,.203f,.169f),new Color(.79f,.404f,.176f),day);
        Color spray=Color.Lerp(new Color(.28f,.388f,.548f),new Color(.732f,.766f,.74f),day);
        // Wisps peel off the faster core. Fade those behind the funnel so
        // they never show through it as disconnected horizontal hoops.
        // A fixed subset of the seeded wisps keeps their trajectories
        // continuous as the camera approaches and passes through the eye.
        for(int i=0;i<104;i+=3){
            float q=Detail(i,30), rise=Mathf.Repeat(Detail(i,31)+age*(.042f+.018f*q),1f);
            float h=.05f+.85f*rise;
            Vector3 axis=Spine(centre,h,age);
            Vector3 radial=Radial(age*(.23f+.11f*q)+Revolve*Detail(i,32));
            Vector3 side=new(-radial.z,0,radial.x);
            Vector3 p=axis+radial*(Front.FunnelWidth(h)*(1.04f+.25f*q));
            float gain=Mathf.Sin(Mathf.PI*rise)*Smooth(-.46f,.12f,Vector3.Dot(radial,(eye-axis).normalized));
            float width=36f+h*94f;
            Patch(Streamer,p,(side+Vector3.up*(.32f+.36f*q))*width,Vector3.up*(width*.39f),
                dark,light,.77f*gain,i);
            Patch(Vapour,p,side*width*.56f,Vector3.up*(width*.47f),dark,light,.36f*gain,i);
        }

        Vector3 towardEye=(eye-centre).normalized;
        for(int i=0;i<68;i+=3){
            float q=Detail(i,34), life=Mathf.Repeat(Detail(i,35)+age*(.16f+.08f*q),1f);
            float turn=Mathf.Repeat(Detail(i,33)+age*(.051f+.024f*q),1f);
            Vector3 radial=Radial(Revolve*turn);
            Vector3 side=new(-radial.z,0,radial.x);
            float sector=FootSamples*turn;
            int a=Mathf.Min(FootSamples-1,Mathf.FloorToInt(sector)), b=(a+1)%FootSamples;
            Vector2 ground=Vector2.Lerp(contact[a],contact[b],sector-a);
            Color plume=Color.Lerp(ochre,spray,ground.y);
            float radius=Front.FunnelRadius*(1.42f-.51f*life+.22f*q);
            Vector3 p=centre+radial*radius+Vector3.up*(ground.x+life*life*(32f+31f*q));
            float gain=Mathf.Sin(life*Mathf.PI)*Smooth(-.65f,.10f,Vector3.Dot(radial,towardEye));
            float width=25f+q*28f;
            Patch(Vapour,p,side*width,(Vector3.up-radial*.45f)*(17f+q*11f),
                dark,plume,.88f*gain,i);
            Patch(Streamer,p,(side+Vector3.up*.31f)*width*1.46f,Vector3.up*15f,
                plume,light,.64f*gain,i);
        }
    }
}

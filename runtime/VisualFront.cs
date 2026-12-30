using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace KrakenMare;

internal sealed partial class Visuals
{
    // A world-space front projected inside the camera's far plane. Positions,
    // rotation, textures and distant discharges all use the forecast clock.
    private const int BankCapacity=740;
    private const int Vapour=0, Curtain=1, Streamer=2, MistPatch=3;
    private Mesh incoming;
    private Material bankPaint;
    private Vector3[] bankVertices;
    private Vector2[] bankUv;
    private Color[] bankColors;
    private int[] bankIndices;
    private int patches, uploadedPatches;
    private bool frontUnavailable;
    private float bankAlpha;
    private Vector3 source, across;

    private void BuildFront()
    {
        // Four soft optical profiles. Mipmaps and a transparent gutter keep
        // the silhouette continuous at the long sight lines over Kraken Mare.
        const int tile=192, size=tile*2;
        Color32[] data=new Color32[size*size];
        for(int y=0;y<tile;y++)
        for(int x=0;x<tile;x++){
            float u=(x+.5f)/tile, v=(y+.5f)/tile;
            float a=2*u-1, b=2*v-1;
            float q=Noise(u,v,8)*.54f+Noise(u,v,16)*.28f+Noise(u,v,32)*.12f+Noise(u,v,64)*.06f;
            float warp=(q-.5f)*.31f;
            float edge=(1f-Smooth(.73f,.94f,Mathf.Abs(a)))*(1f-Smooth(.73f,.94f,Mathf.Abs(b)));
            float mass=1f-Smooth(.28f,.92f,a*a+b*b+warp*1.68f);
            float light=.68f+.18f*b+.27f*q+.23f*(1f-mass)*v;
            int k=y*size+x;
            data[k]=new Color(light,light,light,edge*mass*(.57f+.43f*q));
            float strands=.51f*Noise(u+v*.052f,v*.062f,64)+.49f*Noise(u,v*.18f,16);
            float rainEdge=1f-Smooth(.20f,.95f,Mathf.Abs(a)+warp);
            float trail=Smooth(-.94f,-.19f,b+warp*2.4f)*(1f-Smooth(.45f,.89f,b));
            data[k+tile]=new Color(1f,1f,1f,edge*rainEdge*trail*(.34f+.65f*strands));
            float ribbon=1f-Smooth(.04f,.78f,Mathf.Abs(b+.22f*a+.9f*warp));
            float line=Noise(.045f*u,v+.071f*u,32);
            data[k+size*tile]=new Color(1,1,1,edge*ribbon*(.27f+.73f*line)*(1f-a*a));
            data[k+size*tile+tile]=new Color(1,1,1,edge*Mathf.Pow(Mathf.Max(0f,1f-a*a-b*b),2f));
        }
        var tex=Tile("gusts, rain shafts and cloud towers",size,data);
        tex.wrapMode=TextureWrapMode.Clamp;
        bankPaint=Paint("approaching weather",2947,tex);
        bankVertices=new Vector3[4*BankCapacity];
        bankColors=new Color[bankVertices.Length];
        bankUv=new Vector2[bankVertices.Length];
        bankIndices=new int[6*BankCapacity];
        for(int i=0,j=0;i<bankVertices.Length;i+=4){
            bankIndices[j++]=i;bankIndices[j++]=i+2;bankIndices[j++]=i+1;
            bankIndices[j++]=i+1;bankIndices[j++]=i+2;bankIndices[j++]=i+3;
        }
        incoming=MeshFor("storm horizon",bankVertices,bankUv,bankIndices);
        uploadedPatches=BankCapacity;
    }

    private void UploadFront(bool cyclone)
    {
        // Keep buffers stable across the small changes in opacity cutoff.
        // A cyclone needs at most 231 patches. Leave room for future edits.
        int vertices=4*(cyclone && patches<=256 ? 256 : BankCapacity);
        if(incoming.vertexCount!=vertices){
            incoming.Clear();
            uploadedPatches=0;
        }
        const MeshUpdateFlags flags=MeshUpdateFlags.DontRecalculateBounds;
        incoming.SetVertices(bankVertices,0,vertices,flags);
        incoming.SetColors(bankColors,0,vertices,flags);
        incoming.SetUVs(0,bankUv,0,vertices,flags);
        if(patches!=uploadedPatches){
            incoming.SetTriangles(bankIndices,0,6*patches,0,false);
            uploadedPatches=patches;
        }
        incoming.bounds=new Bounds(Vector3.zero,Vector3.one*clip*2f);
    }

    private void Patch(int tile,Vector3 p,Vector3 right,Vector3 up,Color low,Color high,float opacity,int flip=0)
    {
        opacity*=bankAlpha;
        if(opacity<.002f || patches>=BankCapacity)return;
        int k=4*patches++;
        // Scale the entire patch about the eye. Clamping four different
        // distances shears the texture along the quad's triangle diagonal.
        Vector3 centre=p-eye;
        float bound=centre.magnitude+right.magnitude+up.magnitude;
        if(bound>clip*.85f){
            float f=clip*.85f/bound;
            centre*=f;
            right*=f;
            up*=f;
        }
        bankVertices[k]=centre-right-up;
        bankVertices[k+1]=centre+right-up;
        bankVertices[k+2]=centre-right+up;
        bankVertices[k+3]=centre+right+up;
        float x=(tile&1)*.5f, y=(tile>>1)*.5f;
        float left=x+((flip&1)==0?.008f:.492f), end=x+((flip&1)==0?.492f:.008f);
        bankUv[k]=new(left,y+.008f);bankUv[k+1]=new(end,y+.008f);
        bankUv[k+2]=new(left,y+.492f);bankUv[k+3]=new(end,y+.492f);
        bankColors[k]=bankColors[k+1]=Tint(low,opacity);
        bankColors[k+2]=bankColors[k+3]=Tint(high,opacity);
    }

    private float Detail(int index,int lane) => RandomAt(unchecked(index+weather.Sky.Seed),unchecked(lane+(weather.Sky.Seed>>13)),65535);
    private float Phase => (float)(weather.Sky.Age+visualTime-weather.Seconds);

    partial void DrawClouds()
    {
        float age=Phase;
        if(frontUnavailable || passageAlpha<.002f)return;
        int kind=weather.Sky.Kind;
        try {
            if(!incoming)BuildFront();
            bankAlpha=air*passageAlpha;
            if(bankAlpha<.002f)return;
            bool cyclone=kind==11, core=cyclone && SeesFunnel();
            if(!cyclone)cycloneFrame=default; // Shelf writes the same mesh.
            if(!cyclone || cycloneFrame.Refresh(weather.Sky.Seed,age,eye,cycloneCentre,clip,bankAlpha,day,core)){
                patches=0;
                if(cyclone)DrawCyclone(age,core);
                else Shelf(kind,age);
                if(patches>0)UploadFront(cyclone);
            }
            var pose=Matrix4x4.Translate(cyclone ? cycloneFrame.Origin : eye);
            if(core)Submit(funnel,funnelPaint,pose);
            if(patches>0)Submit(incoming,bankPaint,pose);
            if(kind is 4 or 7 && age<0f)DistantBolt(age,kind==7);
        }catch(Exception error){
            frontUnavailable=true;
            Debug.LogWarning("Kraken Mare distant weather disabled. "+error.Message);
        }
    }

    private void Shelf(int kind,float age)
    {
        float width=breadth;
        Vector3 origin=source*shelfDistance+Vector3.up*weather.SeaLevel;
        bool electric=kind is 4 or 7, snowing=kind is 5 or 7, grit=kind is 6 or 10;
        bool squall=kind==3, flood=kind==9, shower=kind==8, inversion=kind==2;
        float scale=kind switch {2=>.47f,6=>.72f,10=>.81f,8=>.87f,9=>1.36f,7=>1.29f,_=>1f};
        Color shadow=Color.Lerp(new Color(.068f,.066f,.104f),new Color(.254f,.211f,.233f),day);
        Color crown=Color.Lerp(new Color(.26f,.28f,.36f),new Color(.93f,.746f,.56f),day);
        Color veil=Color.Lerp(new Color(.102f,.135f,.205f),new Color(.41f,.433f,.49f),day);
        Color clay=Color.Lerp(new Color(.23f,.099f,.065f),new Color(.84f,.387f,.127f),day);
        Color frost=Color.Lerp(new Color(.40f,.49f,.68f),new Color(.96f,.949f,.90f),day);
        if(grit){shadow=clay*.48f;crown=clay*1.17f;}
        if(snowing){veil=frost;shadow=Color.Lerp(shadow,frost,.45f);crown=frost;}
        if(electric)shadow=Color.Lerp(shadow,new Color(.53f,.056f,.046f),.82f);
        if(shower){shadow=Color.Lerp(shadow,crown,.42f);veil=Color.Lerp(veil,crown,.30f);}
        if(flood)shadow*=.61f;
        if(inversion){
            shadow=Color.Lerp(shadow,veil,.60f);
            crown=Color.Lerp(crown,frost,.51f);
        }

        int ranks=squall?2:1;
        // The taller second bank advances behind the first. Its shafts
        // reach the surface as the second gust takes hold after the lull.
        float second=squall ? Smooth(168f,188f,age) : 0f;
        for(int rank=ranks-1;rank>=0;rank--){
            Vector3 centre=origin+source*(rank*secondRidge);
            float strength=rank==0 ? firstStrength : .91f;
            if(strength<.002f)continue;
            float rain=rank==0 ? (squall?1f-Smooth(103f,118f,age):1f) : second;
            int count=shower?14:40;
            for(int i=0;i<count;i++){
                float u=2f*(i+.5f+.65f*(Detail(i,1)-.5f))/count-1f;
                float gain=(1f-Smooth(.70f,1f,Mathf.Abs(u)))*strength;
                float q=Detail(i,rank+6);
                float wave=Mathf.Sin(age*.028f+6.2f*u+q);
                float h=(890f+210f*q+54f*wave)*scale+rank*(1170f-730f*second);
                float spread=width*(.094f+.081f*Detail(i,13))*(shower?1.52f:1f);
                Vector3 p=centre+across*(width*u)+source*(260f*q);
                if(!inversion && !grit && rain>.002f){
                    float slant=shower ? .035f : squall ? .5f : .175f;
                    float shaft=(h+240f)*.76f;
                    Patch(Curtain,p+Vector3.up*(.46f*h),across*(spread*(flood?1.46f:.87f)),
                        (Vector3.up+across*slant+source*.26f)*shaft,veil,shadow,
                        gain*rain*(shower?.52f:snowing?.69f:flood?.94f:.65f),i);
                }
                if(kind==10 && i%4==1){
                    // Tapered descending tails and broad, wind-sheared filaments.
                    Patch(Curtain,p+Vector3.up*385f,across*220f,
                        (Vector3.up-across*.77f)*660f,clay,crown,.54f*gain,i);
                }
                float peak=(480f+880f*Detail(i,7))*scale*(1f-.56f*u*u);
                if(inversion){
                    // Cold, silvery columns of trapped mist beneath a low
                    // amber lid. Leave the rain curtains to the wet fronts.
                    Patch(Vapour,p+Vector3.up*(h*.58f),across*(spread*.77f),
                        Vector3.up*(h*.57f),shadow,veil,gain*.83f,i);
                    Patch(Vapour,p+Vector3.up*(h+.35f*peak),across*(spread*.67f),
                        Vector3.up*(peak*.81f),veil,crown,gain*.77f,i+1);
                }else if(grit){
                    // Dust boils up in dark ochre plumes at gust fronts.
                    float loft=h*(.55f+.42f*Detail(i,19));
                    Patch(Vapour,p+Vector3.up*(.78f*loft),across*(spread*.63f),
                        (Vector3.up-across*.29f)*loft,shadow,clay,gain*.82f,i);
                }else{
                    Patch(Vapour,p+Vector3.up*(h+peak*.42f),across*spread,
                        Vector3.up*peak,shadow,crown,gain*.92f,i);
                    Patch(Vapour,p+Vector3.up*(h+peak*.87f)+across*140f,
                        across*(spread*.52f),Vector3.up*(peak*.56f),shadow,crown,gain*.82f,i+1);
                }
                Patch(inversion || kind==10 ? Streamer : Vapour,p+Vector3.up*h,across*(spread*1.65f),
                    Vector3.up*(inversion?520f:540f*scale),shadow,crown,gain*.97f,i);
                if(electric)Patch(MistPatch,p+Vector3.up*(h*.81f),across*spread,
                    Vector3.up*475f,Scarlet,shadow,gain*(.26f+.21f*q));
                if(snowing)Patch(Streamer,p+Vector3.up*(h*.49f),across*(spread*1.4f),
                    Vector3.up*320f,veil,frost,gain*.62f,i);
            }
        }
        if(kind is 1 or 6 or 9 or 10){
            float outflow=grit?1f:1f-Smooth(37f,62f,age);
            float ahead=shelfDistance-Vector3.Dot(eye,source);
            // The detached tholin wall outruns the rain shafts.
            for(int i=0;i<65;i++){
                float u=(i-32)/32f, q=Detail(i,18);
                float h=(kind==6 ? 625f : kind==10 ? 155f : 253f)*(1f+.48f*q);
                float w=width*(.048f+.077f*Detail(i,11));
                float lead=450f+q*210f;
                float a=(1f-Smooth(.73f,1f,Mathf.Abs(u)))*outflow*Smooth(70f,430f,ahead-lead);
                if(a<.002f)continue;
                Vector3 p=origin-source*lead+across*(width*u);
                Patch(Vapour,p+Vector3.up*(h*.53f),across*w,Vector3.up*h,clay*.39f,clay,a*.96f,i);
                float roll=.5f+.5f*Mathf.Sin(age*.080f+q*5f+u*19f);
                Patch(Streamer,p+Vector3.up*(h*(.56f+.77f*roll)),across*(w*2.4f),
                    Vector3.up*(h*.55f),clay,clay*1.19f,a*.85f,i);
            }
        }
        Drift(kind,shadow,crown);
    }

    // Sky-only ribbons. Never schedule thunder, a light pulse, damage or a rod
    // contact. Keep the reduced-flash option entirely steady during the approach.
    private void DistantBolt(float age,bool super)
    {
        if(Titan.ReduceFlashes)return;
        float interval=super?6.8f:13.6f;
        int slot=Mathf.FloorToInt((age+320f)/interval);
        float elapsed=age+320f-slot*interval;
        float gain=Smooth(0,.17f,elapsed)*(1f-Smooth(.26f,1.35f,elapsed))*Smooth(0f,3f,-age);
        if(gain<=.001f)return;
        if(!plasma)CreateChannels();
        ionCount=0;
        channelKey=unchecked(weather.Sky.Seed^slot*334061);
        arcState=unchecked((uint)channelKey);
        Vector3 p=source*shelfDistance+across*ArcRandom(-3150f,3150f)+Vector3.up*weather.SeaLevel-eye;
        if(p.sqrMagnitude<810000f)return;
        float h=p.magnitude;
        bearing=p/h;
        tangent=across;
        float height=(super?1480f:1120f)/h;
        Path(mainPath,new Vector2(0f,height),new Vector2(.18f*height,.039f),.147f);
        Ribbon(mainPath,.046f*height,1f);
        for(int i=0;i<(super?7:3);i++){
            Vector2 a=mainPath[19+i*12];
            Vector2 b=a+new Vector2((i%2==0?-1:1)*ArcRandom(.12f,.49f),-ArcRandom(.04f,.31f))*height;
            b.y=Mathf.Max(.033f,b.y);
            Path(limbPath,a,b,.153f);
            Ribbon(limbPath,.020f*height,.78f);
        }
        plasma.vertices=ionPosition;
        plasma.colors=ionColor;
        plasma.SetTriangles(ionIndices,0,ionCount*6,0,true);
        plasmaMat.color=new Color(1,1,1,gain*bankAlpha);
        Submit(plasma,plasmaMat,Matrix4x4.TRS(eye,Quaternion.identity,Vector3.one*(clip*.84f)));
        ionCount=0; // Always reconstruct the real first strike, even on a key collision.
    }

}

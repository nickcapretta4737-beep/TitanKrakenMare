using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace KrakenMare;

internal sealed partial class Visuals
{
    // A separate optical depth field for each visible layer, shared between
    // the sky textures and a directional light cookie as on Miller's.
    private const int CloudMapSize=512, MaskSide=112;
    private const float Span=896f;
    private readonly byte[] poolOpacity=new byte[CloudMapSize*CloudMapSize];
    private readonly byte[] iceOpacity=new byte[CloudMapSize*CloudMapSize];
    private readonly Color32[] transmission=new Color32[MaskSide*MaskSide];
    private readonly float[] maskWeight=new float[MaskSide*MaskSide];
    private Texture2D cookie;
    private Light cloudSun;
    private float nativeSize, savedAmbient, temporaryAmbient;
    private Color skyBefore, equatorBefore, groundBefore;
    private Color temporarySky, temporaryEquator, temporaryGround;
    private bool lit, tintSky, loggedCookie, cloudFail;
    private Vector3 lastDirection,lastRight,lastLocation;
    private double sampledAt=double.NegativeInfinity;

    private float DeckOpacity(bool high) => high ? .43f+.22f*mist : .73f+.245f*mist;
    // Bounded, continuous hemisphere projection. This keeps cells near
    // the horizon from converging into streaks along the dome triangles.
    private static float SkyReach(float y) => .5f/(.54f+Mathf.Max(0f,y));
    private static float DeckFade(float y) => Smooth(.007f,.20f,y);
    private static float LayerAltitude(bool high) => high ? 1390 : 475;
    private static Vector2 DeckUv(bool high,float x,float z) => high ?
        new Vector2(.81f*x+.32f*z,1.14f*z-.29f*x) : new Vector2(.89f*x-.18f*z,.18f*x+.89f*z);
    private Vector2 DeckOffset(bool high)
    {
        // Integral repeat on both axes after 10,000 seconds.
        float t=(float)(visualTime%10000d);
        float k=.5f/LayerAltitude(high);
        return DeckUv(high,eye.x*k,eye.z*k) + t*(high ?
            new Vector2(-.0038f,.0006f) : new Vector2(-.0027f,-.0004f));
    }

    private static float Coverage(byte[] opacity,Vector2 uv)
    {
        float u=uv.x*CloudMapSize-.5f,v=uv.y*CloudMapSize-.5f;
        int ix=Mathf.FloorToInt(u), iy=Mathf.FloorToInt(v);
        float x=u-ix,z=v-iy;
        const int mask=CloudMapSize-1;
        int left=ix&mask,right=(ix+1)&mask,a=(iy&mask)*CloudMapSize,b=((iy+1)&mask)*CloudMapSize;
        float p=opacity[a+left], q=opacity[b+left];
        p+=x*(opacity[a+right]-p);
        q+=x*(opacity[b+right]-q);
        return (p+z*(q-p))/255f;
    }

    private Vector2 ProjectToDeck(bool high,Vector3 delta)
    {
        // The centre texel looks straight up the solar ray. Use the same
        // rounded horizon projection as the visible shell. Light-space
        // projection shifts the shadow correctly over walls and roofs.
        float flat=.5f/LayerAltitude(high);
        float s=SkyReach(sun.y) - delta.y*flat/sun.y;
        return DeckUv(high,delta.x*flat+sun.x*s,delta.z*flat+sun.z*s);
    }

    private Vector2 DeckStep(bool high,Vector3 right)
    {
        // ProjectToDeck is affine. The horizontal increment is constant
        // across all rows and excludes the solar offset at the centre.
        float flat=.5f/LayerAltitude(high);
        float slope=right.y/sun.y;
        return DeckUv(high,(right.x-sun.x*slope)*flat,(right.z-sun.z*slope)*flat);
    }

    private void PrepareMask()
    {
        for(int y=0,i=0;y<MaskSide;y++)
        for(int x=0;x<MaskSide;x++,i++){
            float u=(x+.5f)/MaskSide-.5f, v=(y+.5f)/MaskSide-.5f;
            maskWeight[i]=1f-Smooth(.14f,.245f,u*u+v*v);
            transmission[i]=new Color32(255,255,255,255);
        }
    }

    private void UpdateMask(Transform basis)
    {
        var centre=basis.position-eye;
        Vector3 right=basis.right, up=basis.up;
        Vector2 lower=DeckOffset(false),upper=DeckOffset(true);
        Vector2 lowStep=DeckStep(false,right),highStep=DeckStep(true,right);
        float low=DeckOpacity(false),high=DeckOpacity(true);
        float opacity=.93f*air*Smooth(.04f,.19f,sun.y)*DeckFade(sun.y);
        bool storm=!frontUnavailable && passageAlpha>.001f;
        Vector3 sunSlope=sun/Mathf.Max(.04f,sun.y);
        for(int y=0,i=0;y<MaskSide;y++){
            float v=(y+.5f)/MaskSide-.5f;
            Vector3 row=centre+up*(v*Span);
            Vector2 lowRow=ProjectToDeck(false,row),highRow=ProjectToDeck(true,row);
            for(int x=0;x<MaskSide;x++,i++){
                float weight=maskWeight[i];
                if(weight<=0f)continue;
                float offset=((x+.5f)/MaskSide-.5f)*Span;
                float drops=low*Coverage(poolOpacity,lower+(lowRow+lowStep*offset));
                float crystals=high*Coverage(iceOpacity,upper+(highRow+highStep*offset));
                float shade=drops+(1f-drops)*crystals;
                if(storm){
                    Vector3 world=eye+(row+right*offset);
                    shade+=(1f-shade)*StormShade(world+sunSlope*(canopyBase-world.y));
                }
                shade*=opacity*weight;
                transmission[i]=new Color32(255,255,255,(byte)(255.5f-255f*shade));
            }
        }
        cookie.SetPixels32(transmission);
        cookie.Apply(false,false);
        sampledAt=visualTime; lastLocation=basis.position; lastDirection=sun; lastRight=right;
    }

    partial void StartClouds()
    {
        // World-space motion is independent of whether this camera has a
        // sun for projecting shadows, including polar night and indoor views.
        if(!frontUnavailable && submerged<.98f)PreparePassage();
        if(cloudFail || submerged>.98f || day<.01f)return;
        try
        {
            // Keep a muted ochre bounce in the shadow of the cloud. Do not
            // alter physical irradiance, or the lights when leaving Titan.
            float fill=air*day*(1f-submerged)*(1f-.68f*mist);
            savedAmbient=RenderSettings.ambientIntensity;
            lit=true;
            RenderSettings.ambientIntensity=temporaryAmbient=savedAmbient+.245f*fill;
            if(RenderSettings.ambientMode==AmbientMode.Trilight || RenderSettings.ambientMode==AmbientMode.Flat){
                skyBefore=RenderSettings.ambientSkyColor;
                equatorBefore=RenderSettings.ambientEquatorColor;
                groundBefore=RenderSettings.ambientGroundColor;
                tintSky=true;
                var gold=Color.Lerp(new Color(.52f,.391f,.285f),new Color(.48f,.504f,.561f),snow);
                RenderSettings.ambientSkyColor=temporarySky=Color.Lerp(skyBefore,gold,fill*.64f);
                RenderSettings.ambientEquatorColor=temporaryEquator=Color.Lerp(equatorBefore,gold*.74f,fill*.51f);
                RenderSettings.ambientGroundColor=temporaryGround=Color.Lerp(groundBefore,gold*.41f,fill*.45f);
            }
            var light=OrbitalSimulation.WorldSun;
            if(!light || !light.isActiveAndEnabled || light.type!=LightType.Directional ||
                light.cookie || light.intensity<=0 || sun.y<=.04f)return;
            if(!cookie)
            {
                cookie=Own(new Texture2D(MaskSide,MaskSide,TextureFormat.RGBA32,false,true),
                    "methane and polar ice cloud transmission");
                cookie.wrapMode=TextureWrapMode.Clamp;
                cookie.filterMode=FilterMode.Bilinear;
                PrepareMask();
                sampledAt=double.NegativeInfinity;
            }
            var basis=light.transform;
            if(Math.Abs(visualTime-sampledAt)>=.10 || (basis.position-lastLocation).sqrMagnitude>9 ||
                (sun-lastDirection).sqrMagnitude>.000013f || (basis.right-lastRight).sqrMagnitude>.0001f)
                UpdateMask(basis);
            nativeSize=light.cookieSize;
            cloudSun=light;
            light.cookie=cookie;
            light.cookieSize=Span;
            if(!loggedCookie)
            {
                loggedCookie=true;
                Debug.Log("Kraken Mare projecting two cloud layers onto the directional sun.");
            }
        }
        catch(Exception error)
        {
            EndClouds(); cloudFail=true;
            Debug.LogWarning("Kraken Mare cloud lighting unavailable. "+error.Message);
        }
    }
    partial void EndClouds()
    {
        if(cloudSun && cloudSun.cookie==cookie){
            cloudSun.cookie=null;
            cloudSun.cookieSize=nativeSize;
        }
        cloudSun=null;
        // An interrupted render may finish cleanup after a menu or a new
        // scene has taken over. Preserve any replacements made meanwhile.
        if(lit && Mathf.Approximately(RenderSettings.ambientIntensity,temporaryAmbient))
            RenderSettings.ambientIntensity=savedAmbient;
        if(tintSky){
            if(RenderSettings.ambientSkyColor==temporarySky)RenderSettings.ambientSkyColor=skyBefore;
            if(RenderSettings.ambientEquatorColor==temporaryEquator)RenderSettings.ambientEquatorColor=equatorBefore;
            if(RenderSettings.ambientGroundColor==temporaryGround)RenderSettings.ambientGroundColor=groundBefore;
        }
        lit=tintSky=false;
    }
    partial void ClearClouds()=>EndClouds();
}

using UnityEngine;

namespace KrakenMare;

internal sealed partial class Visuals
{
    private float breadth, canopyBase, passageAlpha, shelfDistance;
    private float scudCentre, scudOpacity, firstStrength, secondRidge;
    private Vector3 cycloneCentre;

    private void PreparePassage()
    {
        var sky=weather.Sky;
        float age=Phase;
        // Keep the full silhouette through the last hazardous second. Sky
        // retains the outgoing seed after the forecast switches to calm.
        passageAlpha=Smooth(-(float)Front.HorizonLead,-(float)Front.Warning,age)*
            (1f-Smooth(0f,sky.Kind==11?26f:38f,age-(float)sky.Length));
        if(passageAlpha<=0f)return;
        source=new Vector3(sky.FromX,0,sky.FromZ);
        across=new Vector3(source.z,0,-source.x);
        if(sky.Kind==11){
            var track=sky.CycloneAt(age);
            cycloneCentre=new Vector3(track.X,weather.SeaLevel,track.Z);
            canopyBase=weather.SeaLevel+Front.FunnelHeight;
            return;
        }

        // The original bank advances from the horizon and stops outside
        // the playable coast. Its tall faces never pass through the camera.
        shelfDistance=3140f+21f*Mathf.Max(0f,-age);
        breadth=sky.Kind switch {8=>2450f,9=>9100f,2=>8000f,_=>6500f};
        canopyBase=weather.SeaLevel+(sky.Kind switch {2=>410f,6=>515f,10=>540f,8=>625f,_=>725f});
        firstStrength=sky.Kind==3 ? 1f-Smooth(93f,138f,age) : 1f;
        secondRidge=sky.Kind==3 ? 2250f*(1f-Smooth(35f,188f,age)) : 0f;

        // A short flight of soft, detached clouds marks each leading gust.
        // The second squall builds out of the lull at 168–188 seconds.
        bool second=sky.Kind==3 && age>=118f;
        float elapsed=second?age-188f:age;
        scudCentre=915f-20f*elapsed;
        scudOpacity=(second?Smooth(118f,168f,age):Smooth(-155f,-55f,age))*
            (1f-Smooth(65f,103f,elapsed));
    }

    // CloudDeck supplies the intersection of the sunlight ray with the
    // cloud layer. Use the same footprint and timing for roofs and soil.
    private float StormShade(Vector3 intercept)
    {
        if(weather.Sky.Kind==11){
            float x=intercept.x-cycloneCentre.x,z=intercept.z-cycloneCentre.z;
            return .87f*(1f-Smooth(122500f,921600f,x*x+z*z))*passageAlpha;
        }
        float u=Mathf.Abs(Vector3.Dot(intercept,across))/breadth;
        if(u>=1f)return 0f;
        float d=Vector3.Dot(intercept,source);
        float towers=firstStrength*(1f-Smooth(260f,970f,Mathf.Abs(d-shelfDistance-130f)));
        if(weather.Sky.Kind==3)
            towers=Mathf.Max(towers,.91f*(1f-Smooth(260f,970f,Mathf.Abs(d-shelfDistance-secondRidge-130f))));
        float scud=scudOpacity*(1f-Smooth(375f,1080f,Mathf.Abs(d-scudCentre)));
        return .61f*passageAlpha*(1f-Smooth(.62f,1f,u))*Mathf.Max(scud,towers);
    }

    private void Drift(int kind,Color shadow,Color crown)
    {
        if(scudOpacity<=.002f)return;
        Color ash=Color.Lerp(shadow,crown,.39f);
        int count=kind==8?14:36;
        for(int i=0;i<count;i++){
            float u=2f*(i+.5f)/count-1f,q=Detail(i,5);
            float h=canopyBase+119f*(q-.5f);
            Vector3 p=source*(scudCentre+190f*(q-.5f))+across*(breadth*u)+Vector3.up*h;
            // Fade distant, edge-on wisps into the haze.
            float gain=.73f*scudOpacity*(1f-Smooth(.62f,1f,Mathf.Abs(u)))*
                (1f-Smooth(3200000f,16000000f,(p-eye).sqrMagnitude))*Smooth(80f,330f,h-eye.y);
            if(gain<.002f)continue;
            Color flash=burst>.001f ? Scarlet*(.88f*CloudGlow((p-eye).normalized)) : Color.clear;
            Patch(kind==10?Streamer:Vapour,p,across*(breadth*.14f),source*(950f+195f*q),
                shadow+flash,ash+flash,gain,i);
        }
    }
}

using System;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects.Entities;
using UnityEngine;

namespace KrakenMare;

// Match Miller's Tide's grounded lightning impulse, independent of the
// thunder delay. A strike caught by a rod still has a real contact point.
internal sealed class LightningShake : IDisposable
{
    private const float Radius=55f, Duration=.70f, Peak=.95f;
    private Vector3 contact, original, shifted;
    private double started;
    private int frame=-1;
    private Camera moving;
    private bool listening;

    internal bool Contact(Vector3 point)
    {
        var player=Human.LocalHuman;
        if(!player || player.IsDead || player.IsBeingDestroyed)return false;
        // One discharge can strike several nearby targets. Show the closest
        // bolt to this player instead of replacing a direct hit with a far one.
        Vector3 center=player.CenterPosition;
        float distanceSquared=(point-center).sqrMagnitude;
        if(frame==Time.frameCount && distanceSquared>=(contact-center).sqrMagnitude)return false;
        contact=point;
        frame=Time.frameCount;
        started=Time.timeAsDouble;
        if(distanceSquared<Radius*Radius && !listening){
            Camera.onPreCull+=Begin;
            Camera.onPostRender+=End;
            listening=true;
        }
        return true;
    }

    internal void Tick()
    {
        if(!listening)return;
        // Recover if a render was cancelled before onPostRender.
        Restore();
        double age=Time.timeAsDouble-started;
        if(age<0 || age>=Duration)Dispose();
    }

    private void Begin(Camera camera)
    {
        if(!camera || camera.orthographic || GameManager.GameState!=GameState.Running ||
           WorldManager.IsGamePaused || !Titan.Read(out Front weather))return;
        Camera active=CameraController.CurrentCamera;
        if(!active || !active.isActiveAndEnabled)active=Camera.main;
        if(camera!=active)return;
        Restore();
        var player=Human.LocalHuman;
        if(!player || player.IsDead || player.IsBeingDestroyed)return;
        float age=(float)(Time.timeAsDouble-started);
        if(age<0f || age>=Duration)return;

        // Use the farther of the eyes and the body so a detached camera
        // cannot trigger shake at a distant player's location.
        var view=camera.transform;
        original=view.position;
        float distance=Mathf.Max(Vector3.Distance(original,contact),
                                 Vector3.Distance(player.CenterPosition,contact));
        if(!(distance<Radius) || !WorldManager.HasGravityAtHeight(original.y))return;
        float decay=1f-age/Duration;
        float intensity=Peak*(1f-distance/Radius)*decay*decay;
        if(intensity<=.001f)return;

        float t=Time.unscaledTime*24f;
        var noise=new Vector3(Mathf.PerlinNoise(t,4.6f)-.5f,Mathf.PerlinNoise(9.3f,t)-.5f,
                              Mathf.PerlinNoise(t,16.8f)-.5f);
        Vector3 delta=view.rotation*(Vector3.ClampMagnitude(noise*2f,1f)*(.20f*intensity));
        float clearance=Mathf.Abs(original.y-weather.SeaLevel)*.9f;
        delta.y=Mathf.Clamp(delta.y,-clearance,clearance);
        // Never change the controller's aim, movement or replicated pose.
        moving=camera;
        view.position=original+delta;
        shifted=view.position;
    }

    private void End(Camera camera)
    {
        if(camera==moving)Restore();
    }

    private void Restore()
    {
        if(moving && moving.transform.position==shifted)moving.transform.position=original;
        moving=null;
    }

    public void Dispose()
    {
        Restore();
        if(!listening)return;
        Camera.onPreCull-=Begin;
        Camera.onPostRender-=End;
        listening=false;
    }
}

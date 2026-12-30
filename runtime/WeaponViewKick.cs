using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects.Weapons;
using UnityEngine;

namespace KrakenMare;

internal static partial class AlienArms
{
    // Visual response only. Give the firing player a short shoulder impulse
    // even when the 5x glass hides the rifle. Do not steer the authoritative
    // ray, write a controller preference or accumulate error between shots.
    private static class ViewKick
    {
        private static Camera lens;
        private static ProjectileLauncher source;
        private static Quaternion original,adjusted;
        private static bool listening;
        private static double start;
        private static float strength,sign;
        private const float Duration=.212f;

        internal static void Fire(ProjectileLauncher gun,Firearm type)
        {
            if(!AimInput(out var held) || held!=gun || CameraController.IsThirdPerson ||
               CameraController.CinematicMode)return;
            strength=type switch{
                Firearm.Pump=>.88f,Firearm.Rifle=>.96f,Firearm.SMG=>.24f,
                Firearm.Arc=>.19f,Firearm.Storm=>.36f,_=>.52f
            };
            source=gun;
            sign=sign>0?-1f:1f;
            start=Time.timeAsDouble;
            if(listening)return;
            Camera.onPreCull+=Begin;
            Camera.onPostRender+=End;
            listening=true;
        }

        private static void Begin(Camera camera)
        {
            if(!camera || camera!=CameraController.CurrentCamera || camera.orthographic ||
               !source || !OnTitan || CameraController.IsThirdPerson || CameraController.CinematicMode ||
               WorldManager.IsGamePaused || GameManager.GameState!=GameState.Running)return;
            Restore();
            float t=(float)(Time.timeAsDouble-start)/Duration;
            if(t<0 || t>=1)return;
            float impulse=Mathf.SmoothStep(0,1,(t+.044f)/.235f)*
                (1-Mathf.SmoothStep(0,1,(t-.19f)/.81f));
            float pitch=strength*impulse*(Scoped?.26f:1);
            lens=camera;
            original=lens.transform.localRotation;
            lens.transform.localRotation=original*Quaternion.Euler(-pitch,sign*pitch*.135f,0);
            adjusted=lens.transform.localRotation;
        }

        private static void End(Camera camera){if(lens==camera)Restore();}

        private static void Restore()
        {
            if(lens && lens.transform.localRotation==adjusted)lens.transform.localRotation=original;
            lens=null;
        }

        internal static void Tick()
        {
            if(!listening)return;
            Restore();
            double age=Time.timeAsDouble-start;
            if(age<0 || age>=Duration || !AimInput(out var gun) || gun!=source)Stop();
        }

        internal static void Stop()
        {
            if(!listening)return;
            Restore();
            Camera.onPreCull-=Begin;
            Camera.onPostRender-=End;
            source=null;
            listening=false;
        }
    }
}

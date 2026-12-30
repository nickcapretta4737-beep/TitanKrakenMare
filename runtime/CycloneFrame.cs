using System;
using UnityEngine;

namespace KrakenMare;

// Both meshes are relative to the eye at upload. Reuse that translation so
// cached geometry stays anchored in the world while the pilot moves or turns.
internal struct CycloneFrame
{
    internal Vector3 Origin { get; private set; }
    private Vector3 centre;
    private int seed;
    private float phase, clip, opacity, daylight;
    private bool valid, hasCore;

    internal bool Refresh(int storm, float age, Vector3 eye, Vector3 track, float far,
        float alpha, float day, bool core)
    {
        float dx=eye.x-track.x, dz=eye.z-track.z;
        float distance2=dx*dx+dz*dz;
        int rate=distance2<300f*300f ? 40 : distance2<900f*900f ? 30 : 20;
        float tolerance=rate==40 ? 1f : 3f;
        // Clock buckets prevent phase drift at common frame rates. Refresh
        // immediately on a teleport, time skip, new storm or change of camera.
        if(valid && (!core || hasCore) && storm==seed && far==clip && age>=phase &&
           Math.Floor(age*(double)rate+.0001)==Math.Floor(phase*(double)rate+.0001) &&
           (eye-Origin).sqrMagnitude<=tolerance*tolerance && (track-centre).sqrMagnitude<=1f &&
           Math.Abs(alpha-opacity)<.01f && Math.Abs(day-daylight)<.01f)return false;
        valid=true;
        hasCore=core;
        seed=storm;
        phase=age;
        Origin=eye;
        centre=track;
        clip=far;
        opacity=alpha;
        daylight=day;
        return true;
    }
}

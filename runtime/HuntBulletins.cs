using System;
using UnityEngine;

namespace KrakenMare;

internal enum HuntNotice { None, Retreat, AssaultWarning, AssaultStarted, AssaultWon, AssaultLost }

// The host refreshes the pre-attack warning so a late arrival can still
// hear it. All refreshes share the same deadline. Play a single briefing
// and two distant calls, never one per packet or one per attacker.
internal sealed class HuntBulletins
{
    private long lastSequence;
    private double sent, expires;
    private Vector3 location;
    private HuntNotice eventType;
    private bool announced;
    private int calls;

    internal void Reset()
    {
        lastSequence=0;
        eventType=HuntNotice.None;
    }

    internal void Receive(long sequence,HuntNotice notice,Vector3 point,double seconds,double lead)
    {
        if(sequence<=lastSequence || notice is <HuntNotice.Retreat or >HuntNotice.AssaultLost ||
           !(point.sqrMagnitude<5e7f) || !double.IsFinite(seconds) || seconds<0 ||
           !(lead>=0 && lead<=46))return;
        lastSequence=sequence;
        if(notice==HuntNotice.Retreat && eventType!=HuntNotice.Retreat && eventType!=HuntNotice.None &&
           seconds<expires)return;
        double end=seconds+lead;
        if(notice==HuntNotice.AssaultWarning && eventType==notice && Math.Abs(end-expires)<2d)
        {
            expires=end;
            return;
        }
        eventType=notice;
        sent=seconds;
        expires=notice switch
        {
            HuntNotice.AssaultWarning=>end,
            HuntNotice.AssaultStarted or HuntNotice.Retreat=>sent+16,
            _=>sent+35
        };
        location=point;
        announced=false;
        calls=0;
    }

    internal HuntNotice Take(double now,Vector3 listener,out double deadline,out Vector3 point)
    {
        point=location;
        deadline=expires;
        if(announced || eventType==HuntNotice.None || now<sent-2 || now>=expires)return HuntNotice.None;
        // A nearby pack disengaging is local news. The assault is a crew
        // event, so defenders out gathering ore can hear it and head home.
        if(eventType==HuntNotice.Retreat && (listener-location).sqrMagnitude>145f*145f)return HuntNotice.None;
        announced=true;
        return eventType;
    }

    internal int DistantCall(double now,out Vector3 origin)
    {
        origin=location;
        if(eventType!=HuntNotice.AssaultWarning || now<sent-2 || now>=expires-4d)return 0;
        int next=now>=expires-17d ? 2 : 1;
        return calls<next ? next : 0;
    }

    internal void Heard(int call) => calls=Math.Max(calls,call);
}

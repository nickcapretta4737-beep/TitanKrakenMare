using System;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using UnityEngine;

namespace KrakenMare;

// The host records one instrument and one physical recording for the crew.
// The item's custom name is a label only. A replacement voids the old ID.
internal sealed class FieldSurvey
{
    internal readonly string Take;
    internal readonly int Duration;
    private readonly int x,z,radius;
    internal string Address => $"X {x}   Z {z}   •   within {radius} m";

    // Navigation and beacon placement share the same horizontal boundary.
    // Being overhead is in range, but the beacon still needs dry terrain.
    internal Vector2 Offset(Vector3 point) => new(x-point.x,z-point.z);
    internal bool InRange(Vector2 offset) => offset.sqrMagnitude <= radius*radius;

    internal FieldSurvey(string take,int x,int z,int radius,int seconds)
    {
        Take=take; this.x=x; this.z=z; this.radius=radius; Duration=seconds;
    }

    internal string Description(MissionState s)
    {
        var job=MissionControl.Jobs[s.Job];
        string target=$"{Address}   •   {job.Pay} cr total";
        if (s.Stage==4) return target;
        if (s.Chip!=0) return target+$"\nReturn the {job.Name} chip by rocket. Keep the beacon for future surveys.";
        return target+"\nPlace the survey beacon on dry ground at the site. Press Start Scan."+
            $"\nDefend the beacon for {Duration} s. The signal attracts hunters. Collect the chip.";
    }

    private static Item RecordingChip(MissionState s) =>
        s.Chip>0 && Thing.TryFind<Item>(s.Chip,out var item) && item && !item.IsBeingDestroyed &&
        item.PrefabName==MissionBoard.ChipId ? item : null;

    internal static bool LooseChip(MissionState s,out Vector3 position)
    {
        position=default;
        var chip=RecordingChip(s);
        if(!chip || chip.ParentSlot!=null)return false;
        position=chip.Position;
        return float.IsFinite(position.sqrMagnitude);
    }

    internal string Instruction(MissionState s)
    {
        if(s.Stage==3) return s.ManifestReady ? "Chip verified. Confirm shipment at the mission computer." :
            $"Place the {MissionControl.Jobs[s.Job].Name} chip in the orange crate.";
        if(s.Chip!=0)
        {
            // Use the issued item, even if it rolled downhill or another crew
            // member has already picked it up. A client may still be joining.
            var chip=RecordingChip(s);
            if(chip)
            {
                if(chip.ParentSlot!=null)return "Chip stowed. Call the rocket at the mission computer.";
                var p=chip.Position;
                if(float.IsFinite(p.sqrMagnitude))
                    return $"Collect the chip at X {p.x:F0}   Z {p.z:F0}. Call the rocket at the mission computer.";
            }
            return "Return the chip by rocket. If lost, request a replacement at the mission computer.";
        }
        var player=InventoryManager.ParentHuman;
        if (!player) return Address;
        var offset=Offset(player.Position);
        int bearing=(Mathf.RoundToInt(Mathf.Atan2(offset.x,offset.y)*Mathf.Rad2Deg)+360)%360;
        string where=InRange(offset)?"Site reached":$"{Mathf.CeilToInt(offset.magnitude)} m {Front.Compass(bearing)}";
        string progress=s.Scanned>0 || s.Recording ? s.Note : "Place the dish on dry ground and press Start Scan.";
        return $"{where}   •   {Address}\n{progress}";
    }

    internal static void Clear(MissionState s)
    {
        s.Chip=s.Scanner=0;
        s.Recording=false;
        s.Scanned=0;
        s.WaveNoticeUntil=0;
        s.Anchor=default;
    }

    internal static bool Grounded(Beacon beacon,float sea)
    {
        if (beacon.IsCursor || beacon.ReferenceId<=0 || beacon.IsBeingDestroyed || beacon.IsBeingDragged ||
            beacon.ParentSlot!=null || beacon.GridController!=GridController.World ||
            !(beacon.Velocity.sqrMagnitude<.04f) || beacon.ThingTransform.up.y<.8f) return false;
        var p=beacon.Position;
        return float.IsFinite(p.sqrMagnitude) &&
            DryGround(p+Vector3.up*.12f,SurveyDishView.FootClearance+.34f,sea,false,out _);
    }

    private bool Placed(Beacon beacon,float sea) =>
        beacon && beacon.PrefabName==MissionBoard.SurveyId && beacon.OnOff && beacon.Powered &&
        !beacon.IsBroken && InRange(Offset(beacon.Position)) && Grounded(beacon,sea);

    private static bool DryGround(Vector3 origin,float reach,float sea,bool eject,out Vector3 point)
    {
        int mask=eject ? Physics.AllLayers : 1<<(int)Layers.Terrain;
        if (Physics.Raycast(origin,Vector3.down,out var hit,reach,mask,QueryTriggerInteraction.Ignore))
        {
            point=hit.point;
            return hit.collider.gameObject.layer==(int)Layers.Terrain &&
                (!eject || hit.normal.y>=.85f) && AlienTerrain.Dry(point,sea);
        }

        // A host can have voxel data before its terrain collider is loaded.
        // Only fall back on a miss, never through a blocked or flooded hit.
        bool Bare(Vector3 p,out Vector3 ground) =>
            AlienTerrain.Ground(p,reach,sea,out ground,out var support) && !support;
        if (!Bare(origin,out point)) return false;
        if (!eject) return true;

        // Voxel hits have no triangle normal. Sample the surrounding metre
        // for the same ejection slope limit and reject wet or unsupported edges.
        var dx=Vector3.right*.5f;
        var dz=Vector3.forward*.5f;
        if (!Bare(origin-dx,out var west) || !Bare(origin+dx,out var east) ||
            !Bare(origin-dz,out var south) || !Bare(origin+dz,out var north)) return false;
        return new Vector3(west.y-east.y,1f,south.y-north.y).normalized.y>=.85f;
    }

    // Once per mission poll. Keep an interrupted scan if the same instrument
    // remains on station. A different beacon or location starts a fresh run.
    internal void Tick(MissionState s,float sea)
    {
        bool wasRecording=s.Recording;
        s.Recording=false;
        if (s.Chip!=0) return;
        Beacon active=null;
        foreach(var tracked in ITrackable.Trackables)
        {
            if (tracked is not Beacon b || !Placed(b,sea)) continue;
            if (b.ReferenceId==s.Scanner) { active=b; break; }
            if (!active || b.ReferenceId<active.ReferenceId) active=b;
        }
        if (!active)
        {
            if (wasRecording)s.Serial++;
            if (s.Scanned>0) s.Note=$"Paused {s.Scanned}/{Duration} s. Check battery, placement and Start Scan.";
            return;
        }
        bool changed=s.Scanner!=active.ReferenceId || (s.Anchor-active.Position).sqrMagnitude>.16f;
        if (changed)
        {
            s.Scanner=active.ReferenceId;
            s.Anchor=active.Position;
            s.Scanned=0;
        }
        else if (s.Scanned<Duration) s.Scanned++;
        s.Recording=s.Scanned<Duration;
        if(changed || wasRecording!=s.Recording)s.Serial++;
        if (s.Recording)
        {
            int before=s.Waves;
            AlienDirector.ScanPulse(s,Duration,sea);
            if(s.Waves!=before)
            {
                s.WaveNoticeUntil=Titan.SurfaceTime+5;
                s.Serial++;
            }
            s.Note=$"Recording {s.Scanned}/{Duration} s. "+(Titan.SurfaceTime<s.WaveNoticeUntil ?
                $"Wave {s.Waves} of 2. Stalkers incoming!" : "Keep the beacon powered and still.");
            return;
        }
        const string retry="Scan complete. Chip ejection failed. Leave the beacon in place to retry.";
        bool retrying=s.Note==retry;
        s.Note="Scan complete. Clear space beside the beacon for the chip.";
        // Drop it on the terrain beside the instrument, outside its collider.
        for (int i=0;i<8;i++)
        {
            float angle=i*Mathf.PI/4;
            const float radius=SurveyDishView.ChipOffset;
            var p=active.Position+new Vector3(radius*Mathf.Sin(angle),.75f,radius*Mathf.Cos(angle));
            if (!DryGround(p,2.2f,sea,true,out var ground)) continue;
            var drop=ground+Vector3.up*.24f;
            if (Physics.CheckSphere(drop,.17f,Physics.AllLayers,QueryTriggerInteraction.Ignore)) continue;
            try
            {
                var chip=OnServer.Create<Item>(MissionBoard.ChipId,drop,Quaternion.identity);
                if (!chip || chip.ReferenceId<=0) { s.Note=retry; return; }
                s.Chip=chip.ReferenceId;
                s.Serial++;
                string name=MissionControl.Jobs[s.Job].Name;
                s.Note=$"{name} chip ejected at X {drop.x:F0}, Z {drop.z:F0}. Collect it before calling the rocket.";
                if(active.InteractOnOff!=null)OnServer.Interact(active.InteractOnOff,0);
                chip.RenameThing($"BW / {name} data chip");
                var paint=GameManager.GetColorSwatch("Orange");
                if (paint!=null) chip.SetCustomColor(paint);
            }
            catch (Exception e)
            {
                // A failed spawn should retry on the next poll without
                // repeating the scan. Once issued, the ID survives any
                // switch, naming or paint failure and prevents duplicates.
                if (s.Chip==0)s.Note=retry;
                if (!retrying || s.Chip!=0)Debug.LogWarning("Titan survey recording. "+e.Message);
            }
            return;
        }
    }

    internal static bool Inspect(MissionState s,DynamicThing box)
    {
        s.Note="Load only the chip issued for this survey. Recall the empty rocket to replace a lost chip.";
        foreach (var slot in box.Slots)
        {
            var cargo=slot.Get();
            if (!cargo) continue;
            if (s.Chip==0 || s.CountA!=0 || cargo is not Item item || item.ReferenceId!=s.Chip ||
                item.PrefabName!=MissionBoard.ChipId || item.ParentSlot!=slot || slot.Parent!=box ||
                item.IsBeingDragged || item.IsBeingDestroyed || item.IsCursor ||
                (item.Slots!=null && item.HasOccupiedSlot)) return false;
            s.CountA=1;
        }
        if (s.CountA!=1) return false;
        s.Note="Survey recording verified. Confirm shipment to send it to orbit.";
        return true;
    }
}

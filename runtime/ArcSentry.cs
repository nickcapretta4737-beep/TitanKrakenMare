using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace KrakenMare;

// Keep the portable 0.5.6 prefab registered so that existing packs and
// batteries survive an upgrade. All new sales use the wired sentry kit.
[HarmonyPatch]
internal static class ArcSentry
{
    internal const string Id="ItemKrakenArcSentry";
    internal const float Height=.70f;
    private const float Joules=600f;
    private const double Scan=.2d;
    private static double next,refresh,lastContact=double.NegativeInfinity;
    private sealed class Mount
    {
        internal Thing Owner;
        internal AlienHunter Target;
        internal bool Head;
        internal int Rounds;
        internal AlienDirector.StripContact[] Contacts;
        internal double Probe=double.NegativeInfinity;
        internal double Ready=double.NegativeInfinity;
    }
    private static Dictionary<long,Mount> mounts=new(),spare=new();

    internal static void Install()
    {
        Prefab.OnPrefabsLoaded-=Load;
        Prefab.OnPrefabsLoaded+=Load;
        if(Prefab.Character && Prefab.PrefabsGameObject && Prefab.Character==Prefab.Find<Thing>("Character"))
            Register(true);
    }

    internal static void Dispose()
    {
        Prefab.OnPrefabsLoaded-=Load;
        Reset();
        SentryView.Release();
    }

    internal static void Reset()
    {
        mounts.Clear();
        spare.Clear();
        lastContact=double.NegativeInfinity;
        next=refresh=0;
    }

    internal static AlienHunter Locked(long id,out bool head)
    {
        head=false;
        if(!mounts.TryGetValue(id,out var mount) ||
           mount.Target is not {Health:>0,Burrow:<=.25f} current)return null;
        head=mount.Head;
        return current;
    }

    private static void Load() => Register(false);
    private static void Register(bool late)
    {
        if(Prefab.Find<Thing>(Id))return;
        Beacon item=null;
        try
        {
            item=Object.Instantiate(Rod.FindSource<Beacon>("ItemBeacon"),Prefab.PrefabsGameObject.transform);
            Rod.SetIdentity(item,Id);
            item.UsedPowerPassive=2f;
            item.UsedPowerActive=0;
            item.OnPrefabLoad();
            Rod.Publish(item);
            if(late)item.OnAllPrefabsLoaded();
        }
        catch(Exception error)
        {
            if(item && !Prefab.AllPrefabs.Contains(item))Object.Destroy(item.gameObject);
            Debug.LogError("Titan could not register the arc sentry. "+error);
        }
    }

    [HarmonyPrefix,HarmonyPatch(typeof(Thing),nameof(Thing.Awake))]
    private static void Clear(Thing __instance)
    {
        if(__instance.PrefabName==Id)Rod.ClearRenderers(__instance);
    }

    internal static bool Active(Beacon b) =>
        b && b.PrefabName==Id && b.ReferenceId>0 && !b.IsCursor && !b.IsBeingDestroyed && !b.IsBroken &&
        b.OnOff && b.Powered && b.ParentSlot==null && !b.IsBeingDragged && b.GridController==GridController.World &&
        b.Velocity.sqrMagnitude<.01f && float.IsFinite(b.CenterPosition.sqrMagnitude) &&
        (b.ActiveRigidbody is not {} body || !body || body.isKinematic || body.angularVelocity.sqrMagnitude<.04f);

    internal static bool Support(Beacon b,float sea,out Vector3 foot)
    {
        foot=default;
        var p=b.CenterPosition;
        float reach=Mathf.Clamp(b.Bounds.extents.magnitude,.12f,.4f)+.10f;
        return WorldManager.HasGravityAtHeight(p.y) &&
            AlienTerrain.Ground(p+Vector3.up*.05f,reach,sea,out foot,out _) && foot.y<=p.y+.01f &&
            !AlienTerrain.Blocked(foot+Vector3.up*.06f,foot+Vector3.up*Height,out _,out _,includePeople:true);
    }

    private static void Refresh()
    {
        // Keep the expensive station-wide inventory walk at most once per
        // second. Recheck power, placement and line of fire on each probe.
        void Remember(Thing owner)
        {
            long id=owner.ReferenceId;
            if(id<=0)return;
            if(!mounts.TryGetValue(id,out var mount) || !ReferenceEquals(mount.Owner,owner))
                mount=new Mount{Owner=owner};
            spare[id]=mount;
        }
        spare.Clear();
        foreach(Device turret in Device.AllDevices.Active()){
            if(!turret)continue;
            AlienNoise.Machine(turret);
            if(SentryKit.Defense(turret.PrefabName))Remember(turret);
        }
        foreach(var tracker in ITrackable.Trackables)
            if(tracker is Beacon b && b && b.PrefabName==Id)Remember(b);
        (mounts,spare)=(spare,mounts);
        spare.Clear();
    }

    internal static void Tick(double now,float sea)
    {
        if(!GameManager.RunSimulation || NetworkManager.IsClient || WorldManager.IsGamePaused ||
            GameManager.GameState!=GameState.Running || !Titan.IsWorld(WorldManager.CurrentWorldId) ||
            !double.IsFinite(now))return;
        if(now<next-Scan-.0001d)Reset();
        if(now<next)return;
        next=now+Scan;
        if(!AlienDirector.SentryContacts())
        {
            // Brief concealment cannot reset a shot's cooldown.
            if(now-lastContact>=4d){mounts.Clear();refresh=now;}
            else foreach(var mount in mounts.Values)mount.Target=null;
            return;
        }
        lastContact=now;
        if(now>=refresh){Refresh();refresh=now+1d;}
        foreach(var pair in mounts)
        {
            var mount=pair.Value;
            if(now<mount.Probe){next=Math.Min(next,mount.Probe);continue;}
            mount.Probe=now+Scan;
            if(mount.Ready>now)mount.Probe=Math.Min(mount.Probe,mount.Ready);
            next=Math.Min(next,mount.Probe);
            var prior=mount.Target;
            mount.Target=null;
            if(!mount.Owner || mount.Owner.ReferenceId!=pair.Key)continue;
            if(mount.Owner is Beacon b)
            {
                if(!Active(b) || b.BatterySlot==null || b.Battery is not {} cell || !cell ||
                    cell.ParentSlot!=b.BatterySlot || cell.IsBeingDestroyed || cell.IsBroken ||
                    !float.IsFinite(cell.PowerStored) || cell.PowerStored<Joules || !Support(b,sea,out var foot))continue;
                var eye=foot+Vector3.up*Height;
                if(!Acquire(mount,prior,eye,sea,now,null,out var hit))continue;
                cell.PowerStored-=Joules;
                cell.UpdateBatteryState();
                AlienDirector.SentryStrike(mount.Target,eye,hit);
            }
            else if(mount.Owner is Device turret)
            {
                if(turret.GridController!=GridController.World || turret.IsCursor || turret.IsBeingDestroyed ||
                    turret.IsBroken || !turret.IsStructureCompleted || !turret.OnOff || !turret.Powered)
                {
                    mount.Contacts=null;
                    continue;
                }
                if(turret.PrefabName==SentryKit.StripName)
                {
                    mount.Contacts??=new AlienDirector.StripContact[AlienRules.SnapshotSlots];
                    AlienDirector.ShockCrossings(turret,mount.Contacts,sea,now);
                    continue;
                }
                var pivot=turret.ThingTransform.TransformPoint(SentryKit.Pivot);
                if(pivot.y<=sea || !WorldManager.HasGravityAtHeight(pivot.y))continue;
                if(!Acquire(mount,prior,pivot,sea,now,turret,out var hit))continue;
                var muzzle=SentryKit.Aim(turret,hit);
                if(turret.PrefabName==SentryKit.GuardName)
                    AlienDirector.GuardStrike(mount.Target,muzzle,hit,pair.Key);
                else AlienDirector.SentryStrike(mount.Target,muzzle,hit,pair.Key);
            }
        }
    }

    private static bool Acquire(Mount mount,AlienHunter prior,Vector3 eye,float sea,double now,Device turret,out Vector3 hit)
    {
        var target=AlienDirector.SentryTarget(eye,sea,out hit,turret,prior,mount.Owner);
        if(target==null)return false;
        mount.Target=target;
        mount.Head=(hit-AlienDirector.SentryAim(target,true)).sqrMagnitude<.000001f;
        if(now<mount.Ready)
        {
            if(turret && target!=prior)SentryKit.Follow(turret);
            return false;
        }
        if(turret && turret.PrefabName==SentryKit.GuardName)
        {
            // Each shot acquires a fresh safe line of fire before consuming
            // ammunition. Neither a new victim nor a power cycle buys a burst.
            if(!GuardAmmo.Spend(turret))return false;
            if(now>=mount.Ready+4d)mount.Rounds=0;
            mount.Rounds=(mount.Rounds+1)%4;
            mount.Ready=now+(mount.Rounds==0?4d:Scan);
        }
        else mount.Ready=now+1d;
        return true;
    }

    [HarmonyPostfix,HarmonyPatch(typeof(DynamicThing),nameof(DynamicThing.OnStartRender))]
    private static void Show(DynamicThing __instance)
    {
        if(__instance is not Beacon b || !b || b.PrefabName!=Id || b.IsCursor ||
            GameManager.IsBatchMode || Application.isBatchMode)return;
        if(!b.TryGetComponent<SentryView>(out var view))view=b.gameObject.AddComponent<SentryView>();
        view.Owner=b;
        view.enabled=true;
    }

    [HarmonyPrefix,HarmonyPatch(typeof(DynamicThing),nameof(DynamicThing.OnStopRender))]
    private static void Hide(DynamicThing __instance)
    {
        if(__instance is Beacon b && b && b.PrefabName==Id && b.TryGetComponent<SentryView>(out var view))
            view.enabled=false;
    }
}

internal static partial class AlienDirector
{
    internal static bool SentryContacts()
    {
        if(!ReferenceEquals(world,OrbitalSimulation.System))return false;
        foreach(var h in animals)
            if(h!=null && h.Health>0 && h.Burrow<=.25f)return true;
        return false;
    }

    internal static void SentryStrike(AlienHunter target,Vector3 eye,Vector3 hit,long sentry=0)
    {
        AlienNoise.Report(eye,AlienNoise.Gun);
        var ray=(hit-eye).normalized;
        WoundHunter(target,hit,ray,false,1f+.2f*Research.Level(20));
        AlienLink.Arc(sentry==0 && (hit-eye).sqrMagnitude>.16f ? eye+ray*.34f : eye,hit,false,sentry);
    }
}

internal sealed class SentryView : MonoBehaviour
{
    internal Beacon Owner;
    private enum Finish { Carbon, Shell, Coil, Sensor }
    private static RodVisuals.Model baseModel, headModel;
    private static Material[] paint;
    private Transform stand, head;
    private AlienHunter contact;
    private bool high;
    private float probe;
    private Vector3 anchor;

    private void OnDisable()
    {
        if(stand && stand.gameObject.activeSelf)stand.gameObject.SetActive(false);
        contact=null;
        probe=0;
    }

    private void LateUpdate()
    {
        try { UpdateHead(); }
        catch(Exception error)
        {
            enabled=false;
            AlienDirector.Warn(error);
        }
    }

    private void UpdateHead()
    {
        if(!ArcSentry.Active(Owner) || !Titan.Read(out var weather))
        {
            if(stand && stand.gameObject.activeSelf)OnDisable();
            return;
        }
        if(Time.time>=probe || (anchor-Owner.CenterPosition).sqrMagnitude>.01f)
        {
            probe=Time.time+.25f;
            anchor=Owner.CenterPosition;
            if(!ArcSentry.Support(Owner,weather.SeaLevel,out var feet))
            {
                if(stand)stand.gameObject.SetActive(false);
                contact=null;
                return;
            }
            if(!stand)
            {
                if(baseModel==null && !Build()){enabled=false;return;}
                stand=RodVisuals.AddRenderer(transform,"Sentry tripod",baseModel,true).transform;
                head=RodVisuals.AddRenderer(stand,"Arc projector",headModel,true).transform;
                head.localPosition=Vector3.up*ArcSentry.Height;
            }
            stand.SetPositionAndRotation(feet,Quaternion.identity);
            if(!stand.gameObject.activeSelf)stand.gameObject.SetActive(true);
            if(NetworkManager.IsClient)
            {
                var hit=default(Vector3);
                contact=AlienDirector.SentryContacts() ?
                    AlienDirector.SentryTarget(head.position,weather.SeaLevel,out hit,null,contact,Owner) : null;
                high=contact!=null && (hit-AlienDirector.SentryAim(contact,true)).sqrMagnitude<.000001f;
            }
            else contact=ArcSentry.Locked(Owner.ReferenceId,out high);
        }
        if(!stand || !stand.gameObject.activeSelf || WorldManager.IsGamePaused)return;
        if(contact!=null && contact.Health>0 && contact.Burrow<=.25f)
        {
            var delta=AlienDirector.SentryAim(contact,high)-head.position;
            if(delta.sqrMagnitude>.0001f)
                head.rotation=Quaternion.RotateTowards(head.rotation,Quaternion.LookRotation(delta),650f*Time.deltaTime);
        }
        else head.rotation=Quaternion.RotateTowards(head.rotation,Quaternion.Euler(0,Time.time*34f,0),96f*Time.deltaTime);
    }

    private static bool Build()
    {
        var shader=RodVisuals.FindShader("Standard") ?? RodVisuals.FindShader("Legacy Shaders/Diffuse");
        if(!shader)return false;
        paint=new[]{
            RodVisuals.Material(shader,"Sentry carbon",new Color32(36,44,49,255),.56f,.32f),
            RodVisuals.Material(shader,"Sentry armour",new Color32(224,222,199,255),.3f,.4f),
            RodVisuals.Material(shader,"Sentry coil",new Color32(201,101,46,255),.72f,.52f),
            RodVisuals.Material(shader,"Sentry sensor",new Color32(48,239,255,255),.26f,.65f)
        };
        if(paint[3].HasProperty("_EmissionColor"))
        {
            paint[3].EnableKeyword("_EMISSION");
            paint[3].SetColor("_EmissionColor",new Color(.05f,1.2f,1.6f));
        }
        var mast=new RodVisuals.ModelBuilder<Finish>(paint);
        mast.Tube(Vector3.up*.21f,Vector3.up*.61f,.092f,.064f,12,Finish.Carbon);
        mast.Tube(Vector3.up*.32f,Vector3.up*.50f,.11f,.09f,12,Finish.Shell);
        mast.Tube(Vector3.up*.54f,Vector3.up*.57f,.11f,.11f,12,Finish.Coil);
        for(int i=0;i<3;i++)
        {
            var leg=Quaternion.Euler(0,i*120f,0)*Vector3.forward*.30f;
            var toe=leg+Vector3.up*.025f;
            mast.Tube(leg,toe,.067f,.055f,8,Finish.Carbon);
            mast.Beam(toe,Vector3.up*.36f,.027f,Finish.Carbon);
            mast.Beam(Vector3.Lerp(toe,Vector3.up*.36f,.15f),Vector3.up*.36f,.035f,Finish.Shell);
        }
        baseModel=mast.Build("Arc sentry tripod");
        var turret=new RodVisuals.ModelBuilder<Finish>(paint);
        turret.Box(new Vector3(0,0,-.02f),new Vector3(.23f,.17f,.27f),Finish.Carbon);
        turret.Box(new Vector3(0,.08f,-.03f),new Vector3(.25f,.045f,.25f),Finish.Shell);
        turret.Box(new Vector3(0,.035f,.117f),new Vector3(.13f,.028f,.008f),Finish.Sensor);
        for(int side=-1;side<=1;side+=2)
        {
            turret.Box(new Vector3(side*.132f,0,-.03f),new Vector3(.042f,.14f,.19f),Finish.Shell);
            Vector3 Axle(float z) => new(side*.065f,-.026f,z);
            turret.Tube(Axle(.10f),Axle(.36f),.042f,.029f,10,Finish.Carbon);
            for(int i=0;i<4;i++)
                turret.Tube(Axle(.14f+.041f*i),Axle(.16f+.041f*i),.046f,.046f,10,Finish.Coil);
            turret.Ring(Axle(.335f),Axle(.363f),.036f,.021f,10,Finish.Sensor);
        }
        headModel=turret.Build("Arc sentry twin projector");
        return true;
    }

    internal static void Release()
    {
        if(baseModel?.Mesh)Object.Destroy(baseModel.Mesh);
        if(headModel?.Mesh)Object.Destroy(headModel.Mesh);
        if(paint!=null)foreach(var finish in paint)if(finish)Object.Destroy(finish);
        baseModel=headModel=null;
        paint=null;
    }
}

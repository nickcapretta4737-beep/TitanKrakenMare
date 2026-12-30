using System;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.UI;
using Assets.Scripts.Util;
using HarmonyLib;
using Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using static KrakenMare.Rod;
using Stage = KrakenMare.SentryKitMesh.Stage;

namespace KrakenMare;

internal static partial class SentryKit
{
    internal const string StructureName = "StructureKrakenArcSentry";
    internal const string KitName = "ItemKrakenArcSentryKit";
    internal const string GuardName = "StructureKrakenGuard", GuardKit = "ItemKrakenGuardKit";
    internal const string StripName = "StructureKrakenShockStrip", StripKit = "ItemKrakenShockStripKit";
    internal static bool Defense(string id) => id is StructureName or GuardName or StripName;
    internal const float Watts = 500f;
    internal static readonly Vector3 Switch = new(0, -.775f, .703f);
    internal static readonly Vector3 CableCell = new(0, -1f, 1f);
    internal static Vector3 CableContact(float spacing) =>
        CableCell + Vector3.back * (.5f * spacing) + Vector3.up * .035f;

    private static Harmony patches;
    private static readonly Bounds Hull = new(new Vector3(0, -.39f, 0), new Vector3(1.96f, 1.22f, 1.96f));
    private static readonly Grid3[] PortCells = { new(CableCell + Vector3.back * SmallGrid.SmallGridSize) };

    internal static void Install()
    {
        if (patches != null) return;
        patches = new Harmony(Titan.Id + ".sentry-kit");
        try
        {
            patches.Patch(AccessTools.DeclaredMethod(typeof(Thing), nameof(Thing.Awake)),
                prefix: new HarmonyMethod(typeof(SentryKit), nameof(PrepareClone)));
            patches.Patch(AccessTools.DeclaredMethod(typeof(Structure), nameof(Structure.GetLocalSmallGridBounds)),
                postfix: new HarmonyMethod(typeof(SentryKit), nameof(SocketCell)));
            patches.Patch(AccessTools.DeclaredMethod(typeof(Structure), nameof(Structure.UpdateStateVisualizer)),
                postfix: new HarmonyMethod(typeof(SentryKit), nameof(ShowWreck)));
            patches.Patch(AccessTools.DeclaredMethod(typeof(Device), nameof(Device.CanConstruct)),
                prefix: new HarmonyMethod(typeof(SentryKit), nameof(Preview)));
            patches.Patch(AccessTools.DeclaredMethod(typeof(MultiConstructor), nameof(MultiConstructor.Construct),
                new[] { typeof(Grid3), typeof(Quaternion), typeof(int), typeof(Item), typeof(bool), typeof(ulong), typeof(int) }),
                prefix: new HarmonyMethod(typeof(SentryKit), nameof(UseKit)));
            patches.Patch(AccessTools.DeclaredMethod(typeof(Constructor), nameof(Constructor.SpawnConstruct)),
                prefix: new HarmonyMethod(typeof(SentryKit), nameof(Spawn)));
            patches.Patch(AccessTools.DeclaredMethod(typeof(ConstructionCreationMessage), nameof(ConstructionCreationMessage.Process)),
                prefix: new HarmonyMethod(typeof(SentryKit), nameof(Receive)));
            Prefab.OnPrefabsLoaded += OnPrefabsLoaded;
            if (Prefab.Character && Prefab.PrefabsGameObject && Prefab.Character == Prefab.Find<Thing>("Character"))
                Register(true);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    internal static void Dispose()
    {
        Prefab.OnPrefabsLoaded -= OnPrefabsLoaded;
        patches?.UnpatchSelf();
        patches = null;
    }

    // Both Titan terrains share prefabs so saved kits survive switching worlds.
    // Gate the build paths before a kit is spent, including direct MP requests.
    private static bool CanPlace(Vector3 position, Quaternion rotation) =>
        Titan.IsWorld(WorldManager.CurrentWorldId) && float.IsFinite(position.sqrMagnitude) &&
        WorldManager.HasGravityAtHeight(position.y) && (rotation * Vector3.up).y >= .99f;

    private static bool Preview(Device __instance, ref CanConstructInfo __result)
    {
        if (!Defense(__instance.PrefabName) ||
            CanPlace(__instance.ThingTransform.position, __instance.ThingTransform.rotation)) return true;
        __result = CanConstructInfo.InvalidPlacement("Place this defense upright on Titan.");
        return false;
    }

    private static bool UseKit(MultiConstructor __instance, Grid3 __0, Quaternion __1) =>
        __instance.PrefabName is not (KitName or GuardKit or StripKit) || CanPlace(__0.ToVector3(), __1);

    private static bool Spawn(CreateStructureInstance __0) =>
        !Defense(__0.Prefab?.PrefabName) || (__0.GridController != null &&
            __0.GridController == GridController.World && CanPlace(__0.WorldPosition, __0.WorldRotation));

    private static bool Receive(ConstructionCreationMessage __instance)
    {
        if (__instance.PrefabHash != Animator.StringToHash(StructureName) &&
            __instance.PrefabHash != Animator.StringToHash(GuardName) &&
            __instance.PrefabHash != Animator.StringToHash(StripName)) return true;
        var grid = __instance.LocalGrid.ToVector3();
        return CanPlace(grid, __instance.LocalRotation) &&
               CanPlace(__instance.WorldPosition, __instance.WorldRotation) &&
               (__instance.WorldPosition - grid).sqrMagnitude < .0001f;
    }

    private static void PrepareClone(Thing __instance)
    {
        if (Defense(__instance.PrefabName) || __instance.PrefabName is KitName or GuardKit or StripKit)
            ClearRenderers(__instance);
    }

    private static void SocketCell(Structure __instance, ref object __result)
    {
        if (Defense(__instance.PrefabName)) __result = PortCells;
    }

    private static void ShowWreck(Structure __instance)
    {
        if (!Defense(__instance.PrefabName) || __instance.IsCursor ||
            __instance.BrokenBuildStates == null || __instance.BrokenBuildStates.Count == 0) return;
        var wreck = __instance.BrokenBuildStates[0].BuildState.Visualizer;
        if (!wreck) return;
        bool visible = __instance.CurrentBuildStateIndex == -1;
        if (wreck.gameObject.activeSelf != visible) wreck.gameObject.SetActive(visible);
        if (visible) wreck.enabled = true;
    }

    private static void OnPrefabsLoaded() => Register(false);

    private static void Register(bool late)
    {
        Register(late, StructureName, KitName);
        Register(late, GuardName, GuardKit);
        Register(late, StripName, StripKit);
    }

    private static void Register(bool late, string structureId, string kitId)
    {
        if (Prefab.Find<Thing>(structureId) || Prefab.Find<Thing>(kitId)) return;
        PassiveSpeaker turret = null;
        MultiConstructor kit = null;
        try
        {
            // This native single-input Device consumes UsedPower via AssessPower.
            // The clone exposes no speaker data/audio connection.
            var parent = Prefab.PrefabsGameObject.transform;
            turret = Object.Instantiate(FindSource<PassiveSpeaker>("PassiveSpeaker"), parent);
            kit = Object.Instantiate(FindSource<MultiConstructor>("ItemSteelFrames"), parent);
            SetIdentity(turret, structureId);
            SetIdentity(kit, kitId);
            bool arc = structureId == StructureName, strip = structureId == StripName;
            if (!arc)
            {
                kit.RecipeTier = MachineTier.TierOne;
                kit.CreatedReagentMixture = new Reagents.ReagentMixture(strip
                    ? new Reagents.Recipe(iron:4,copper:2,silicon:1)
                    : new Reagents.Recipe(iron:8,copper:3,silicon:2));
            }
            kit.Constructables = new List<Structure> { turret };
            kit.LastSelectedIndex = 0;
            Configure(turret, kit, FindSource<Structure>("StructureFrame"));
            foreach (var renderer in kit.GetComponentsInChildren<Renderer>(true))
                renderer.forceRenderingOff = true;
            if (arc) SentryKitVisuals.Kit(kit.transform);
            else SentryKitVisuals.FieldKit(kit.transform, strip);
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
            {
                turret.Thumbnail = arc ? SentryKitVisuals.Icon(false) : SentryKitVisuals.FieldIcon(strip, false);
                kit.Thumbnail = arc ? SentryKitVisuals.Icon(true) : SentryKitVisuals.FieldIcon(strip, true);
                turret.Thumbnails = kit.Thumbnails = Array.Empty<Sprite>();
                foreach (var state in turret.BuildStates) state.Thumbnail = turret.Thumbnail;
                turret.BrokenBuildStates[0].BuildState.Thumbnail = turret.Thumbnail;
            }
            turret.OnPrefabLoad();
            kit.OnPrefabLoad();
            Publish(turret);
            Publish(kit);
            turret.Bounds = strip ? StripHull : Hull;
            turret.GridBounds = new GridBounds(turret);
            if (late)
            {
                turret.OnAllPrefabsLoaded();
                kit.OnAllPrefabsLoaded();
            }
            if (Prefab.Find<PassiveSpeaker>(structureId) != turret || Prefab.Find<MultiConstructor>(kitId) != kit)
                throw new InvalidOperationException("Defense failed native prefab lookup.");
            Debug.Log($"Titan registered {structureId} and {kitId}.");
        }
        catch (Exception error)
        {
            if (turret && !Prefab.AllPrefabs.Contains(turret)) Object.Destroy(turret.gameObject);
            if (kit && !Prefab.AllPrefabs.Contains(kit)) Object.Destroy(kit.gameObject);
            Debug.LogError($"Titan {structureId} registration failed: {error}");
        }
    }

    private static void Configure(PassiveSpeaker turret, MultiConstructor kit, Structure frame)
    {
        bool guard = turret.PrefabName == GuardName, strip = turret.PrefabName == StripName;
        turret.UsedPower = strip ? 100f : Watts;
        turret.Indestructable = false;
        turret.structureRenderMode = StructureRenderMode.Standard;
        turret.RenderUsingTerrainLod = false;
        turret.BuildingTip = strip ? "Lay across the approach. Connect 100 W at the arrow and switch on to shock and slow ground hunters."
            : guard ? "Face the barrel toward the approach. Connect 500 W at the arrow, load Guard rounds into the four side slots and switch on."
            : "Connect a floor cable between the cyan clips on the arrow side. Supply 500 W and press the cyan switch above the socket.";
        ConfigureGridSnapping(turret, frame);
        turret.RotationAxis = RotationAxis.Y;
        turret.AllowedRotations = AllowedRotations.Wall;
        turret.SetConnectionType(SmartRotate.ConnectionType.FlatExhaustive);
        turret.SetOpenEndsPermutation(new[] { 0, 1, 2, 3 });
        turret.ForceGridBounds = new List<Grid3> { Grid3.zero };
        turret.HasDataConnection = false;

        // Clear the cloned speaker before building the three stages. No native
        // prefab, material, interaction or socket is modified.
        turret.BaseAnimator = null;
        foreach (var collider in turret.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
        var renderers = turret.GetComponentsInChildren<Renderer>(true);
        SentryKitVisuals.Fallback = renderers.SelectMany(r => r.sharedMaterials)
            .FirstOrDefault(m => m && m.shader)?.shader;
        foreach (var renderer in renderers)
        {
            var filter = renderer.GetComponent<MeshFilter>();
            Object.DestroyImmediate(renderer);
            if (filter) Object.DestroyImmediate(filter);
        }
        var port = FindSource<RadioscopicThermalGenerator>("StructureRTG").OpenEnds
            .First(p => p.Transform && p.Collider && (p.ConnectionType & NetworkType.Power) != 0);
        var input = CreatePort(turret, port, "Sentry input", CableCell, Vector3.back,
            NetworkType.Power, ConnectionRole.Input);
        // Position the hint and hitbox in the port's inward-facing space.
        // Moving the Connection itself to the visible gland would break turns.
        var contact = CableContact(SmallGrid.SmallGridSize);
        var socket = new Vector3(0, contact.y - CableCell.y, CableCell.z - contact.z);
        if (input.HelperRenderer) input.HelperRenderer.transform.localPosition = socket;
        var socketHit = (BoxCollider)input.Collider;
        socketHit.center = socket + Vector3.up * .03f + Vector3.back * .045f;
        socketHit.size = new Vector3(.19f, .12f, .17f);
        turret.OpenEnds = new List<Connection> { input };
        var torch = FindSource<Item>("ItemWeldingTorch");
        var sheet = FindSource<Item>(guard || strip ? "ItemIronSheets" : "ItemSteelSheets");
        var grinder = FindSource<Item>("ItemAngleGrinder");
        var cutters = FindSource<Item>("ItemWireCutters");
        var data = guard || strip ? null : SentryKitVisuals.LoadTurret();
        turret.BuildStates = new List<BuildState>
        {
            Build(turret, data, Stage.Frame, new ToolUse
            {
                ToolUseType = ToolUseType.Construction, ToolEntry = kit, EntryQuantity = 1, EntryTime = 1f,
                ToolExit = FindSource<Item>("ItemWrench"), ExitTime = 2f
            }),
            Build(turret, data, Stage.Housing, new ToolUse
            {
                ToolUseType = ToolUseType.Construction, ToolEntry = torch, ToolEntry2 = sheet, EntryQuantity2 = guard || strip ? 1 : 4,
                EntryTime = 4f, ToolExit = grinder, ExitTime = 3f
            }),
            Build(turret, data, Stage.Ready, new ToolUse
            {
                ToolUseType = ToolUseType.Construction, ToolEntry = cutters, ToolEntry2 = FindSource<Item>("ItemCableCoil"),
                EntryQuantity2 = guard || strip ? 1 : 4, EntryTime = 3f, ToolExit = cutters, ExitTime = 2f
            })
        };
        turret.BrokenBuildStates = new List<BrokenBuildState>
        {
            new() { BuildState = Build(turret, data, Stage.Wreck, new ToolUse
                { ToolUseType = ToolUseType.Construction, ToolExit = grinder, ExitTime = 3f }) }
        };
        turret.RepairTools = new ToolBasic { ToolEntry = torch, ToolEntry2 = sheet, EntryQuantity2 = 1, EntryTime = 2f };
        var ready = turret.BuildStates[2];
        ready.LinkedGameObjects.Add(input.Transform.gameObject);
        ready.Colliders.Add(input.Collider);
        var button = new GameObject("Sentry enable") { layer = turret.gameObject.layer };
        button.transform.SetParent(ready.Visualizer.transform, false);
        button.transform.localPosition = strip ? StripSwitch : Switch;
        var hit = button.AddComponent<BoxCollider>();
        hit.size = strip ? new Vector3(.22f,.068f,.16f) : new Vector3(.24f, .14f, .09f);
        ready.Colliders.Add(hit);
        turret.Interactables = new List<Interactable>
        {
            Interaction(turret, InteractableType.OnOff, hit),
            Interaction(turret, InteractableType.Powered, null)
        };
        // Replace the donor's serialized Has*State flags as well as its pointers.
        // Device.GetUsedPower checks OnOff before reserving a network load.
        if (guard) GuardAmmo.Attach(turret);
        turret.CacheStates(cacheInteractables: true);
        if (!turret.HasPowerState || !turret.HasOnOffState)
            throw new InvalidOperationException("Sentry switch and power states did not register.");
        var preview = guard ? SentryKitVisuals.GuardPreview() :
            data == null ? ready.Visualizer.GetComponent<MeshFilter>().sharedMesh : SentryKitVisuals.Preview(data);
        turret.Blueprint = Blueprint(frame.Blueprint, preview, turret.PrefabName);
        turret.Wireframe = null;
    }

    private static Interactable Interaction(Structure parent, InteractableType type, Collider hit)
    {
        var template = FindSource<Structure>("StructureWallLight").Interactables.First(i => i.Action == type);
        if (hit && template.Collider)
        {
            hit.gameObject.layer = template.Collider.gameObject.layer;
            hit.gameObject.tag = template.Collider.gameObject.tag;
            hit.isTrigger = template.Collider.isTrigger;
        }
        return new Interactable
        {
            Parent = parent, Action = type, Collider = hit, Layer = template.Layer,
            StringKey = template.StringKey, StringHash = template.StringHash, ActionName = template.ActionName,
            JoinInProgressSync = true, CanKeyInteract = template.CanKeyInteract, KeyMap = template.KeyMap
        };
    }

    private static BuildState Build(Structure turret, SentryKitMesh data, Stage stage, ToolUse tool)
    {
        bool strip = turret.PrefabName == StripName, guard = turret.PrefabName == GuardName;
        var model = strip || guard ? SentryKitVisuals.FieldModel(turret.transform,stage,strip)
            : SentryKitVisuals.Create(turret.transform, stage, data);
        model.SetActive(stage == Stage.Ready);
        var colliders = new List<Collider>();
        void Box(Vector3 center, Vector3 size)
        {
            var box = model.AddComponent<BoxCollider>();
            box.size = size;
            box.center = center;
            colliders.Add(box);
        }
        if (strip)
        {
            // Walkable 9 cm plate. Keep both the switch and the floor cable exposed.
            Box(new(0,-.955f,0), new(1.99f,.09f,.94f));
            if (stage is Stage.Housing or Stage.Ready) Box(new(0,-.95f,.55f),new(.86f,.1f,.16f));
        }
        else
        {
            // Keep the base collider behind the controls, feed slots and cable.
            Box(new(0, -.90f, 0), new(1.33f, .20f, 1.04f));
            if (stage != Stage.Wreck) Box(new(0, -.715f, 0), new(.69f, .215f, .69f));
            if (stage is Stage.Housing or Stage.Ready)
            {
                Box(new(0, -.84f, .59f), new(.34f, .32f, .18f));
                if (guard)
                    Box(new(0,-.30f,0), new(.73f,.61f,.64f));
                else if (stage == Stage.Ready)
                    Box(new(0, -.28f, 0), new(.93f, .67f, .93f));
                else
                {
                    Box(new(0, -.32f, 0), new(.80f, .56f, .59f));
                    Box(new(-.41f, -.17f, 0), new(.48f, .54f, 1.43f));
                }
            }
        }
        // Only the bearing and housing are solid. The animated barrels must
        // not leave an invisible wall in their original position after slewing.
        var state = new BuildState
        {
            Tool = tool, DamagedBuildState = stage == Stage.Wreck, RenderMode = BuildStateRenderMode.OnMyState,
            Visualizer = model.GetComponent<MeshRenderer>(), LinkedGameObjects = new List<GameObject> { model },
            ColliderMode = BuildStateColliders.This, Colliders = colliders, TemperatureRadiationFactor = .5f
        };
        AccessTools.Field(typeof(BuildState), "initialDrawData").SetValue(state, new DrawData { materials = Array.Empty<Material>() });
        return state;
    }

    internal static readonly Vector3 StripSwitch = new(.28f,-.875f,.55f);
    private static readonly Bounds StripHull = new(new Vector3(0,-.915f,.175f),new Vector3(2f,.17f,1.35f));

    private static GameObject Blueprint(GameObject donor, Mesh mesh, string id)
    {
        var preview = Object.Instantiate(donor, Prefab.PrefabsGameObject.transform);
        preview.name = id + "Blueprint";
        var wire = preview.GetComponent<Wireframe>();
        var filter = wire.BlueprintMeshFilter;
        filter.transform.SetParent(preview.transform, false);
        filter.transform.localPosition = Vector3.zero;
        filter.transform.localRotation = Quaternion.identity;
        filter.transform.localScale = Vector3.one;
        filter.sharedMesh = mesh;
        wire.BlueprintTransform = filter.transform;
        wire.BlueprintBounds = id == StripName ? StripHull : Hull;
        wire.WireframeEdges = new List<Edge>();
        void Outline(Vector3 center, Vector3 half)
        {
            Vector3 Corner(int i) => center + new Vector3((i & 1) == 0 ? -half.x : half.x,
                (i & 2) == 0 ? -half.y : half.y, (i & 4) == 0 ? -half.z : half.z);
            for (int i = 0; i < 8; i++)
                for (int axis = 1; axis <= 4; axis <<= 1)
                    if ((i & axis) == 0)
                        wire.WireframeEdges.Add(new Edge { Point1 = Corner(i), Point2 = Corner(i | axis) });
        }
        if (id == StripName) Outline(new(0,-.95f,0),new(.995f,.05f,.47f));
        else
        {
            Outline(new(0, -.90f, 0), new(.78f, .10f, .78f));
            Outline(new(-.13f, -.26f, 0), new(.53f, .37f, id == GuardName ? .32f : .71f));
            Outline(new(.68f, -.315f, 0), new(.285f, .13f, .15f));
            Outline(new(0, -.84f, .63f), new(.17f, .16f, .12f));
        }
        MarkCableDirection(wire.WireframeEdges);
        return preview;
    }
}

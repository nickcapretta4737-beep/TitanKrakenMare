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

namespace KrakenMare;

internal static partial class LabBench
{
    internal const string BenchId = "StructureKrakenLab", KitId = "ItemKrakenLabKit";
    private const string Analyzer = "AppliancePlantGeneticAnalyzer";
    internal const float Watts = 250f;
    private static readonly Vector3 Switch = new(-.59f,-.145f,.568f);
    private static readonly Vector3 CableCell = new(0,-1,1);
    private static readonly Vector3 Plug = CableCell + Vector3.back * (.5f * SmallGrid.SmallGridSize) + Vector3.up * .035f;
    private static readonly Bounds Hull = new(new Vector3(0,-.145f,.12f), new Vector3(1.84f,1.71f,1.46f));
    private static readonly Grid3[] PortCells = { new(CableCell + Vector3.back * SmallGrid.SmallGridSize) };
    private static Harmony patches;

    // This check is made on the host at research time, not against a cached
    // animation or a local client's view of the cable network.
    internal static bool IsReady(Vector3 origin, float radius)
    {
        if (!Titan.IsWorld(WorldManager.CurrentWorldId) || !float.IsFinite(origin.sqrMagnitude) ||
            !float.IsFinite(radius) || radius < 0) return false;
        foreach (Device lab in Device.AllDevices.Active())
        {
            if (lab && lab.PrefabName == BenchId && lab.ReferenceId > 0 && lab.GridController == GridController.World &&
                !lab.IsCursor && !lab.IsBeingDestroyed && lab.IsStructureCompleted && !lab.IsBroken &&
                lab.OnOff && lab.Powered && lab.Error==0 && lab.PowerCableNetwork != null &&
                (lab.Position - origin).sqrMagnitude <= radius * radius) return true;
        }
        return false;
    }

    internal static void Install()
    {
        if (patches != null) return;
        patches = new Harmony(Titan.Id + ".research-lab");
        try
        {
            patches.Patch(AccessTools.DeclaredMethod(typeof(Thing), nameof(Thing.Awake)),
                prefix: new HarmonyMethod(typeof(LabBench), nameof(PrepareClone)));
            patches.Patch(AccessTools.DeclaredMethod(typeof(Structure), nameof(Structure.GetLocalSmallGridBounds)),
                postfix: new HarmonyMethod(typeof(LabBench), nameof(SocketCell)));
            patches.Patch(AccessTools.DeclaredMethod(typeof(Structure), nameof(Structure.UpdateStateVisualizer)),
                postfix: new HarmonyMethod(typeof(LabBench), nameof(ShowWreck)));
            patches.Patch(AccessTools.DeclaredMethod(typeof(Device), nameof(Device.CanConstruct)),
                prefix: new HarmonyMethod(typeof(LabBench), nameof(Preview)));
            patches.Patch(AccessTools.DeclaredMethod(typeof(MultiConstructor), nameof(MultiConstructor.Construct),
                new[] { typeof(Grid3), typeof(Quaternion), typeof(int), typeof(Item), typeof(bool), typeof(ulong), typeof(int) }),
                prefix: new HarmonyMethod(typeof(LabBench), nameof(UseKit)));
            patches.Patch(AccessTools.DeclaredMethod(typeof(Constructor), nameof(Constructor.SpawnConstruct)),
                prefix: new HarmonyMethod(typeof(LabBench), nameof(Spawn)));
            patches.Patch(AccessTools.DeclaredMethod(typeof(ConstructionCreationMessage), nameof(ConstructionCreationMessage.Process)),
                prefix: new HarmonyMethod(typeof(LabBench), nameof(Receive)));
            patches.Patch(AccessTools.DeclaredMethod(typeof(Structure), "HandleToolUse"),
                prefix: new HarmonyMethod(typeof(LabBench), nameof(CheckAnalyzer)));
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
        if (__instance.PrefabName != BenchId ||
            CanPlace(__instance.ThingTransform.position, __instance.ThingTransform.rotation)) return true;
        __result = CanConstructInfo.InvalidPlacement("Place this research lab upright on Titan.");
        return false;
    }

    private static bool UseKit(MultiConstructor __instance, Grid3 __0, Quaternion __1) =>
        __instance.PrefabName != KitId || CanPlace(__0.ToVector3(), __1);

    private static bool Spawn(CreateStructureInstance __0) =>
        __0.Prefab?.PrefabName != BenchId || (__0.GridController != null &&
            __0.GridController == GridController.World && CanPlace(__0.WorldPosition, __0.WorldRotation));

    private static bool Receive(ConstructionCreationMessage __instance)
    {
        if (__instance.PrefabHash != Animator.StringToHash(BenchId)) return true;
        var grid = __instance.LocalGrid.ToVector3();
        return CanPlace(grid, __instance.LocalRotation) &&
               CanPlace(__instance.WorldPosition, __instance.WorldRotation) &&
               (__instance.WorldPosition - grid).sqrMagnitude < .0001f;
    }

    private static void PrepareClone(Thing __instance)
    {
        if (__instance.PrefabName is BenchId or KitId)
            ClearRenderers(__instance);
    }

    private static void SocketCell(Structure __instance, ref object __result)
    {
        if (__instance.PrefabName == BenchId) __result = PortCells;
    }

    private static void ShowWreck(Structure __instance)
    {
        if (__instance.PrefabName != BenchId || __instance.IsCursor ||
            __instance.BrokenBuildStates == null || __instance.BrokenBuildStates.Count == 0) return;
        var wreck = __instance.BrokenBuildStates[0].BuildState.Visualizer;
        if (!wreck) return;
        bool visible = __instance.CurrentBuildStateIndex == -1;
        if (wreck.gameObject.activeSelf != visible) wreck.gameObject.SetActive(visible);
        if (visible) wreck.enabled = true;
    }

    private static void OnPrefabsLoaded() => Register(false);

    // Native HandleToolUse consumes non-stackable ToolEntry2 items too.
    // Don't let the player sacrifice a sampler still inside an analyzer.
    private static bool CheckAnalyzer(Structure __instance, Thing.DelayedActionInstance __0,
        Attack __2, Item __3, ref Thing.DelayedActionInstance __result)
    {
        if (__instance.PrefabName != BenchId || __3?.PrefabName != Analyzer ||
            __2.OtherHandOccupant() is not Item unit || unit.PrefabName != Analyzer || unit.Slots == null)
            return true;
        foreach (var slot in unit.Slots)
            if (slot != null && slot.Get())
            {
                __result = __0.Fail("Remove the sample from the Plant Genetic Analyzer before fitting it.");
                return false;
            }
        return true;
    }

    private static void Register(bool late)
    {
        if (Prefab.Find<Thing>(BenchId) || Prefab.Find<Thing>(KitId)) return;
        PassiveSpeaker bench = null;
        MultiConstructor kit = null;
        try
        {
            // Same native single-input device as the sentry. Only retain its
            // power handling, not the speaker's audio/data connection or mesh.
            var parent = Prefab.PrefabsGameObject.transform;
            bench = Object.Instantiate(FindSource<PassiveSpeaker>("PassiveSpeaker"), parent);
            kit = Object.Instantiate(FindSource<MultiConstructor>("ItemSteelFrames"), parent);
            SetIdentity(bench, BenchId);
            SetIdentity(kit, KitId);
            kit.RecipeTier = MachineTier.TierOne;
            kit.CreatedReagentMixture = new Reagents.ReagentMixture(new Reagents.Recipe(steel:8,copper:4,silicon:4,gold:2));
            kit.Constructables = new List<Structure> { bench };
            kit.LastSelectedIndex = 0;
            Configure(bench, kit, FindSource<Structure>("StructureFrame"));
            foreach (var renderer in kit.GetComponentsInChildren<Renderer>(true))
                renderer.forceRenderingOff = true;
            Case(kit.transform);
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
            {
                bench.Thumbnail = Icon(false);
                kit.Thumbnail = Icon(true);
                bench.Thumbnails = kit.Thumbnails = Array.Empty<Sprite>();
                foreach (var state in bench.BuildStates) state.Thumbnail = bench.Thumbnail;
                bench.BrokenBuildStates[0].BuildState.Thumbnail = bench.Thumbnail;
            }
            bench.OnPrefabLoad();
            kit.OnPrefabLoad();
            Publish(bench);
            Publish(kit);
            bench.Bounds = Hull;
            bench.GridBounds = new GridBounds(bench);
            if (late)
            {
                bench.OnAllPrefabsLoaded();
                kit.OnAllPrefabsLoaded();
            }
            if (Prefab.Find<PassiveSpeaker>(BenchId) != bench || Prefab.Find<MultiConstructor>(KitId) != kit)
                throw new InvalidOperationException("Lab failed native prefab lookup.");
            Debug.Log("Titan registered Blackwater Research Lab and Electronics Printer kit.");
        }
        catch (Exception error)
        {
            if (bench && !Prefab.AllPrefabs.Contains(bench)) Object.Destroy(bench.gameObject);
            if (kit && !Prefab.AllPrefabs.Contains(kit)) Object.Destroy(kit.gameObject);
            Debug.LogError($"Titan research lab registration failed: {error}");
        }
    }

    private static void Configure(PassiveSpeaker bench, MultiConstructor kit, Structure frame)
    {
        bench.UsedPower = Watts;
        bench.Indestructable = false;
        bench.structureRenderMode = StructureRenderMode.Standard;
        bench.RenderUsingTerrainLod = false;
        bench.BuildingTip = "Fit an empty Plant Genetic Analyzer with a screwdriver, then two cable coils with wire cutters. Connect 250 W at the arrow and press the green switch.";
        ConfigureGridSnapping(bench, frame);
        bench.RotationAxis = RotationAxis.Y;
        bench.AllowedRotations = AllowedRotations.Wall;
        bench.SetConnectionType(SmartRotate.ConnectionType.FlatExhaustive);
        bench.SetOpenEndsPermutation(new[] { 0, 1, 2, 3 });
        bench.ForceGridBounds = new List<Grid3> { Grid3.zero };
        bench.HasDataConnection = false;

        // Clear the cloned speaker before building the three stages. No native
        // prefab, material, interaction or socket is modified.
        bench.BaseAnimator = null;
        foreach (var collider in bench.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
        var renderers = bench.GetComponentsInChildren<Renderer>(true);
        fallback = renderers.SelectMany(r => r.sharedMaterials)
            .FirstOrDefault(m => m && m.shader)?.shader;
        foreach (var renderer in renderers)
        {
            var filter = renderer.GetComponent<MeshFilter>();
            Object.DestroyImmediate(renderer);
            if (filter) Object.DestroyImmediate(filter);
        }
        var port = FindSource<RadioscopicThermalGenerator>("StructureRTG").OpenEnds
            .First(p => p.Transform && p.Collider && (p.ConnectionType & NetworkType.Power) != 0);
        var input = CreatePort(bench, port, "Lab input", CableCell, Vector3.back,
            NetworkType.Power, ConnectionRole.Input);
        // Position the hint and hitbox in the port's inward-facing space.
        // Moving the Connection itself to the visible gland would break turns.
        var contact = Plug;
        var socket = new Vector3(0, contact.y - CableCell.y, CableCell.z - contact.z);
        if (input.HelperRenderer) input.HelperRenderer.transform.localPosition = socket;
        var socketHit = (BoxCollider)input.Collider;
        socketHit.center = socket + Vector3.up * .03f + Vector3.back * .045f;
        socketHit.size = new Vector3(.19f, .12f, .17f);
        bench.OpenEnds = new List<Connection> { input };
        var screwdriver = FindSource<Item>("ItemScrewdriver");
        var cutters = FindSource<Item>("ItemWireCutters");
        var grinder = FindSource<Item>("ItemAngleGrinder");
        bench.BuildStates = new List<BuildState>
        {
            Build(bench, Stage.Frame, new ToolUse
            {
                ToolUseType = ToolUseType.Construction, ToolEntry = kit, EntryQuantity = 1, EntryTime = 1f,
                ToolExit = FindSource<Item>("ItemWrench"), ExitTime = 2f
            }),
            Build(bench, Stage.Analyzer, new ToolUse
            {
                ToolUseType = ToolUseType.Construction, ToolEntry = screwdriver, ToolEntry2 = FindSource<Item>(Analyzer),
                EntryQuantity2 = 1, EntryTime = 4f, ToolExit = screwdriver, ExitTime = 3f
            }),
            Build(bench, Stage.Ready, new ToolUse
            {
                ToolUseType = ToolUseType.Construction, ToolEntry = cutters, ToolEntry2 = FindSource<Item>("ItemCableCoil"),
                EntryQuantity2 = 2, EntryTime = 3f, ToolExit = cutters, ExitTime = 2f
            })
        };
        bench.BrokenBuildStates = new List<BrokenBuildState>
        {
            new() { BuildState = Build(bench, Stage.Wreck, new ToolUse
                { ToolUseType = ToolUseType.Construction, ToolExit = grinder, ExitTime = 3f }) }
        };
        bench.RepairTools = new ToolBasic { ToolEntry = FindSource<Item>("ItemWeldingTorch"),
            ToolEntry2 = FindSource<Item>("ItemSteelSheets"), EntryQuantity2 = 1, EntryTime = 2f };
        var ready = bench.BuildStates[2];
        ready.LinkedGameObjects.Add(input.Transform.gameObject);
        ready.Colliders.Add(input.Collider);
        var button = new GameObject("Lab enable") { layer = bench.gameObject.layer };
        button.transform.SetParent(ready.Visualizer.transform, false);
        button.transform.localPosition = Switch;
        var hit = button.AddComponent<BoxCollider>();
        hit.size = new Vector3(.195f, .112f, .08f);
        ready.Colliders.Add(hit);
        bench.Interactables = new List<Interactable>
        {
            Interaction(bench, InteractableType.OnOff, hit),
            Interaction(bench, InteractableType.Powered, null)
        };
        // Replace the donor's serialized Has*State flags as well as its pointers.
        // Device.GetUsedPower checks OnOff before reserving a network load.
        bench.CacheStates(cacheInteractables: true);
        if (!bench.HasPowerState || !bench.HasOnOffState)
            throw new InvalidOperationException("Lab switch and power states did not register.");
        bench.Blueprint = Blueprint(frame.Blueprint, ready.Visualizer.GetComponent<MeshFilter>().sharedMesh);
        bench.Wireframe = null;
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

    private enum Stage { Frame, Analyzer, Ready, Wreck }

    private static BuildState Build(PassiveSpeaker bench, Stage stage, ToolUse tool)
    {
        var model = Workstation(bench, stage);
        model.SetActive(stage == Stage.Ready);
        var colliders = new List<Collider>();
        void Box(Vector3 center, Vector3 size)
        {
            var box = model.AddComponent<BoxCollider>();
            box.size = size;
            box.center = center;
            colliders.Add(box);
        }
        Box(new(0,-.87f,0), new(1.72f,.26f,1.0f));
        if (stage != Stage.Wreck) Box(new(0,-.37f,0),new(1.77f,.74f,1.07f));
        if (stage is Stage.Analyzer or Stage.Ready)
        {
            Box(new(.46f,.30f,0),new(.72f,.60f,.79f));
            Box(new(-.38f,.37f,-.27f),new(.86f,.59f,.15f));
            Box(new(-.43f,.05f,.24f),new(.74f,.1f,.39f));
        }
        var state = new BuildState
        {
            Tool = tool, DamagedBuildState = stage == Stage.Wreck, RenderMode = BuildStateRenderMode.OnMyState,
            Visualizer = model.GetComponent<MeshRenderer>(), LinkedGameObjects = new List<GameObject> { model },
            ColliderMode = BuildStateColliders.This, Colliders = colliders, TemperatureRadiationFactor = .5f
        };
        AccessTools.Field(typeof(BuildState), "initialDrawData").SetValue(state, new DrawData { materials = Array.Empty<Material>() });
        return state;
    }

    private static GameObject Blueprint(GameObject donor, Mesh mesh)
    {
        var preview = Object.Instantiate(donor, Prefab.PrefabsGameObject.transform);
        preview.name = BenchId + "Blueprint";
        var wire = preview.GetComponent<Wireframe>();
        var filter = wire.BlueprintMeshFilter;
        filter.transform.SetParent(preview.transform, false);
        filter.transform.localPosition = Vector3.zero;
        filter.transform.localRotation = Quaternion.identity;
        filter.transform.localScale = Vector3.one;
        filter.sharedMesh = mesh;
        wire.BlueprintTransform = filter.transform;
        wire.BlueprintBounds = Hull;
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
        Outline(new(0,-.5f,0),new(.91f,.5f,.55f));
        Outline(new(.46f,.30f,0),new(.36f,.30f,.39f));
        Outline(new(-.38f,.37f,-.27f),new(.43f,.295f,.075f));
        MarkCableDirection(wire.WireframeEdges);
        return preview;
    }
}

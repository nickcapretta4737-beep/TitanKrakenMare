using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using HarmonyLib;
using TerrainSystem;
using TerrainSystem.Lods;
using UnityEngine;
using UnityEngine.Rendering;

namespace KrakenMare;

internal sealed class AsteroidView : IDisposable
{
    private const int FirstOrbitalLod = 1024;
    private const float SurfaceDiameter = 0.18f;
    private const float AscentStart = 250f;

    private static readonly int SphereAmount = Shader.PropertyToID("_GlobalSphereAmount");
    private static readonly int SphereFold = Shader.PropertyToID("_GlobalSphereFold");
    private static readonly int SphereLift = Shader.PropertyToID("_GlobalSphereLift");
    private static readonly int SphereRecenterX = Shader.PropertyToID("_GlobalSphereRecenterX");
    private static readonly int SphereRecenterZ = Shader.PropertyToID("_GlobalSphereRecenterZ");
    private static readonly Predicate<Vector3Int> IsOrbitalLod = index => index.y >= FirstOrbitalLod;
    private static readonly Dictionary<MeshRenderer, MaterialPropertyBlock> OriginalProperties = new();
    private static readonly Dictionary<MeshRenderer, DistantMesh> DistantMeshes = new();
    private static float diameter = 1f;
    private static MaterialPropertyBlock rendererProperties;
    private static MaterialPropertyBlock oreProperties;

    [ThreadStatic] private static List<LodGroup> uncenteredLods;
    [ThreadStatic] private static UncenteredRequester uncenteredRequester;
    [ThreadStatic] private static bool renderingOrbitalOre;

    internal static bool IsReady { get; private set; }
    private readonly Harmony patches = new(Titan.Id + ".asteroidView");

    internal AsteroidView()
    {
        try
        {
            var calculate = AccessTools.DeclaredMethod(typeof(LodManager), nameof(LodManager.CalculateLods),
                new[] { typeof(ILodRequester), typeof(List<LodGroup>) }) ??
                throw new MissingMethodException("Stationeers' terrain LOD calculation could not be found.");
            // The server still needs terrain requests for collision and mining.
            patches.Patch(calculate, postfix: new HarmonyMethod(typeof(AsteroidView), nameof(MergeOrbitalLods)));
            if (!Application.isBatchMode && !GameManager.IsBatchMode)
            {
                var setMesh = AccessTools.DeclaredMethod(typeof(LodMeshRenderer), nameof(LodMeshRenderer.SetMesh),
                    new[] { typeof(Mesh), typeof(bool), typeof(Material) }) ??
                    throw new MissingMethodException("Stationeers' terrain mesh setter could not be found.");
                patches.Patch(setMesh, postfix: new HarmonyMethod(typeof(AsteroidView), nameof(AlignOrbitalMesh)));
                patches.Patch(AccessTools.DeclaredMethod(typeof(OrbitalViewController), nameof(OrbitalViewController.Update)),
                    postfix: new HarmonyMethod(typeof(AsteroidView), nameof(UpdateDiameter)));
                patches.Patch(AccessTools.DeclaredMethod(typeof(LodMeshRenderer), nameof(LodMeshRenderer.SetShouldRender)),
                    postfix: new HarmonyMethod(typeof(AsteroidView), nameof(ReactivateMesh)));
                patches.Patch(AccessTools.DeclaredMethod(typeof(LodMeshRenderer), nameof(LodMeshRenderer.Clear)),
                    postfix: new HarmonyMethod(typeof(AsteroidView), nameof(ClearMesh)));
                PatchOreRenderers();
            }
            IsReady = true;
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private void PatchOreRenderers()
    {
        var draw = AccessTools.DeclaredMethod(typeof(InstancedIndirectDrawCall), nameof(InstancedIndirectDrawCall.Draw),
            new[] { typeof(Bounds), typeof(ShadowCastingMode), typeof(bool) });
        var minables = AccessTools.DeclaredMethod(typeof(MinableDrawCallBlock), nameof(MinableDrawCallBlock.Render));
        var scanner = AccessTools.DeclaredMethod(typeof(MinableVisualizerDrawCallBlock),
            nameof(MinableVisualizerDrawCallBlock.Render));
        if (draw == null || minables == null || scanner == null)
            throw new MissingMethodException("Stationeers' ore renderer could not be found.");

        var begin = new HarmonyMethod(typeof(AsteroidView), nameof(BeginOreRender));
        var end = new HarmonyMethod(typeof(AsteroidView), nameof(EndOreRender));
        patches.Patch(draw, transpiler: new HarmonyMethod(typeof(AsteroidView), nameof(OverrideOreProperties)) { priority = Priority.Last });
        patches.Patch(minables, prefix: begin, finalizer: end);
        patches.Patch(scanner, prefix: begin, finalizer: end);
    }

    private delegate void OreDraw(Mesh mesh, int submesh, Material material, Bounds bounds, ComputeBuffer buffer,
        int argsOffset, MaterialPropertyBlock properties, ShadowCastingMode shadows, bool receiveShadows,
        int layer, Camera camera, LightProbeUsage lightProbes);
    private static OreDraw priorDraw;

    private static IEnumerable<CodeInstruction> OverrideOreProperties(IEnumerable<CodeInstruction> instructions)
    {
        var replacement = AccessTools.DeclaredMethod(typeof(AsteroidView), nameof(DrawOre));
        Type[] parameters = Array.ConvertAll(replacement.GetParameters(), parameter => parameter.ParameterType);
        var draw = AccessTools.DeclaredMethod(typeof(Graphics), nameof(Graphics.DrawMeshInstancedIndirect), parameters) ??
            throw new MissingMethodException("Unity's indirect mesh draw could not be found.");
        priorDraw = null;
        foreach (var op in instructions)
        {
            if (op.Calls(draw)) op.operand = replacement;
            else if (op.operand is System.Reflection.MethodInfo previous && previous.Name == nameof(DrawOre) &&
                previous.IsStatic && previous.GetParameters().Length == parameters.Length &&
                Delegate.CreateDelegate(typeof(OreDraw), previous, false) is OreDraw compatible)
            {
                priorDraw = compatible;
                op.operand = replacement;
            }
            yield return op;
        }
    }

    private static void BeginOreRender(out bool __state)
    {
        __state = renderingOrbitalOre;
        // Stationeers builds these ore batches near the player. Rockets use the same
        // indirect draw method but neither of these ore-only caller scopes.
        renderingOrbitalOre = InventoryManager.WorldPosition.y >= FirstOrbitalLod && IsTitan();
    }

    private static void EndOreRender(bool __state) => renderingOrbitalOre = __state;

    private static void DrawOre(Mesh mesh, int submesh, Material material, Bounds bounds, ComputeBuffer buffer,
        int argsOffset, MaterialPropertyBlock properties, ShadowCastingMode shadows, bool receiveShadows,
        int layer, Camera camera, LightProbeUsage lightProbes)
    {
        if (renderingOrbitalOre && properties == null)
        {
            if (oreProperties == null)
            {
                oreProperties = new MaterialPropertyBlock();
                DisableOrbitalWarp(oreProperties);
            }
            properties = oreProperties;
        }
        if (priorDraw != null) priorDraw(mesh, submesh, material, bounds, buffer, argsOffset, properties,
            shadows, receiveShadows, layer, camera, lightProbes);
        else Graphics.DrawMeshInstancedIndirect(mesh, submesh, material, bounds, buffer, argsOffset, properties,
            shadows, receiveShadows, layer, camera, lightProbes);
    }

    private static void MergeOrbitalLods(ILodRequester __0, List<LodGroup> __1)
    {
        if (!__0.ShouldRender || __0.CenterPosition.y < FirstOrbitalLod || !IsTitan() ||
            (OrbitalViewController.RecenterX == 0f && OrbitalViewController.RecenterZ == 0f))
            return;

        // Keep the stock distant surface requests. Asteroid requests use the same native
        // LOD rings around the true player position, matching collision and mining.
        uncenteredLods ??= new List<LodGroup>();
        for (int i = uncenteredLods.Count; i < __1.Count; i++)
            uncenteredLods.Add(new LodGroup(__1[i].Level, new HashSet<Vector3Int>()));

        uncenteredRequester ??= new UncenteredRequester();
        uncenteredRequester.Source = __0;
        try
        {
            LodManager.CalculateLods(uncenteredRequester, uncenteredLods);
        }
        finally
        {
            uncenteredRequester.Source = null;
        }

        for (int i = 0; i < __1.Count; i++)
        {
            HashSet<Vector3Int> indices = __1[i].Indices;
            indices.RemoveWhere(IsOrbitalLod);
            foreach (Vector3Int index in uncenteredLods[i].Indices)
            {
                if (IsOrbitalLod(index))
                    indices.Add(index);
            }
        }
    }

    private static void AlignOrbitalMesh(LodMeshRenderer __instance, Mesh __0, MeshRenderer ____meshRenderer)
    {
        if (____meshRenderer == null)
            return;

        var renderer = ____meshRenderer;
        Vector3Int chunk = __instance.CacheObject.Key;
        if (DistantMeshes.Remove(renderer, out DistantMesh previous))
        {
            // The pool assigns a new position when reusing a renderer for another chunk.
            // A same-chunk rebuild, e.g. after mining, keeps the old transform.
            if (previous.Chunk == chunk)
                previous.Restore(renderer.transform);
            else
                renderer.transform.localScale = previous.Scale;
        }
        if (__0 == null || chunk.y < FirstOrbitalLod || !IsTitan())
        {
            if (OriginalProperties.Remove(renderer, out MaterialPropertyBlock original))
                renderer.SetPropertyBlock(original.isEmpty ? null : original);
            return;
        }

        if (!OriginalProperties.ContainsKey(renderer))
        {
            var original = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(original);
            OriginalProperties.Add(renderer, original);
        }

        rendererProperties ??= new MaterialPropertyBlock();
        renderer.GetPropertyBlock(rendererProperties);
        DisableOrbitalWarp(rendererProperties);
        renderer.SetPropertyBlock(rendererProperties);

        // Level zero owns the collider. Keep it at native scale. Every display-only
        // chunk of a rock must share one pivot or seams would open between chunks.
        if (GameManager.IsBatchMode || Application.isBatchMode ||
            !AsteroidTerrain.TryGetField(chunk, out Bounds field))
            return;

        if (__instance is LodMeshRendererWithCollision) return;
        var transform = renderer.transform;
        var mesh = new DistantMesh(chunk, transform.position, transform.localScale, field.center);
        DistantMeshes.Add(renderer, mesh);
        if (diameter != 1f)
            mesh.Apply(transform, diameter);
    }

    private readonly record struct DistantMesh(Vector3Int Chunk, Vector3 Origin, Vector3 Scale, Vector3 Center)
    {
        internal void Restore(Transform transform)
        {
            transform.position = Origin;
            transform.localScale = Scale;
        }

        internal void Apply(Transform transform, float factor)
        {
            transform.position = factor == 1f ? Origin : Center + (Origin - Center) * factor;
            transform.localScale = Scale * factor;
        }
    }

    private static void UpdateDiameter()
    {
        if (!IsTitan() || GameManager.GameState is not (GameState.Running or GameState.Paused)) return;
        Camera camera = CameraController.CurrentCamera;
        if (!camera) return;

        float ascent = Mathf.InverseLerp(AscentStart, PlanetaryAtmosphereSimulation.SpaceHeight, camera.transform.position.y);
        float next = Mathf.SmoothStep(SurfaceDiameter, 1f, ascent);
        if (next == diameter) return;
        diameter = next;
        foreach (var pair in DistantMeshes)
        {
            if (pair.Key)
                pair.Value.Apply(pair.Key.transform, diameter);
        }
    }

    // Cached terrain can regain its native position without a new SetMesh call.
    private static void ReactivateMesh(MeshRenderer ____meshRenderer)
    {
        if (diameter != 1f && ____meshRenderer && DistantMeshes.TryGetValue(____meshRenderer, out DistantMesh mesh))
            mesh.Apply(____meshRenderer.transform, diameter);
    }

    private static void ClearMesh(MeshRenderer ____meshRenderer)
    {
        if (!____meshRenderer) return;
        if (DistantMeshes.Remove(____meshRenderer, out DistantMesh mesh))
            mesh.Restore(____meshRenderer.transform);
        if (OriginalProperties.Remove(____meshRenderer, out MaterialPropertyBlock original))
            ____meshRenderer.SetPropertyBlock(original.isEmpty ? null : original);
    }

    private static void DisableOrbitalWarp(MaterialPropertyBlock properties)
    {
        properties.SetFloat(SphereAmount, 0f);
        properties.SetFloat(SphereFold, 0f);
        properties.SetFloat(SphereLift, 0f);
        properties.SetFloat(SphereRecenterX, 0f);
        properties.SetFloat(SphereRecenterZ, 0f);
    }

    private static bool IsTitan() => Titan.IsWorld(WorldSetting.Current?.Id);

    public void Dispose()
    {
        IsReady = false;
        patches.UnpatchSelf();
        ClearWorld();
    }

    internal static void ClearWorld()
    {
        foreach (var pair in DistantMeshes)
        {
            if (pair.Key)
                pair.Value.Restore(pair.Key.transform);
        }
        DistantMeshes.Clear();
        diameter = 1f;
        foreach (var entry in OriginalProperties)
        {
            if (entry.Key != null)
                entry.Key.SetPropertyBlock(entry.Value.isEmpty ? null : entry.Value);
        }
        OriginalProperties.Clear();
        oreProperties = null;
        rendererProperties = null;
    }

    private sealed class UncenteredRequester : ILodRequester
    {
        internal ILodRequester Source;

        public bool ShouldRender => false;
        public HashSet<Vector3Int>[] RequestedLods
        {
            get => Source.RequestedLods;
            set => Source.RequestedLods = value;
        }
        public LodInfo LodInfo => Source.LodInfo;
        public Vector3 CenterPosition => Source.CenterPosition;

        public string DisplayName => Source.DisplayName;
        public ushort NetworkUpdateFlags
        {
            get => Source.NetworkUpdateFlags;
            set => Source.NetworkUpdateFlags = value;
        }
        public long ReferenceId
        {
            get => Source.ReferenceId;
            set => Source.ReferenceId = value;
        }
        public bool BeingDestroyed
        {
            get => Source.BeingDestroyed;
            set => Source.BeingDestroyed = value;
        }
        public void PrintDebugInfo(bool includeChildren) => Source.PrintDebugInfo(includeChildren);
        public void OnAssignedReference() => Source.OnAssignedReference();

        public int ThreadCost => Source.ThreadCost;
        public bool CanThread() => Source.CanThread();
        public string DebugName() => Source.DebugName();
    }
}

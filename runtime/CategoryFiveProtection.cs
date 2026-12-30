using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Structures;
using Objects.Electrical;
using Objects.Rockets;
using Objects.Structures;
using TerrainSystem;
using Trading.Waypoints;
using UnityEngine;

namespace KrakenMare;

// Supplemental Miller's Tide exemptions for the host's Category 5 check.
// CycloneDamage owns the shell, brace, room, cover and exposure checks.
internal static class CategoryFiveProtection
{
    internal static bool Protected(Structure part) => part switch
    {
        // The trading pad centre also implements IWaypoint and remains vulnerable.
        LandingPadTaxiTile or LandingPadTaxiThreshold or Waypoint => true,
        LaunchMount => GroundAtFoot(new WorldGrid(part.Position)),
        Cable cable => ProtectedCable(cable),
        _ => false
    };

    private static bool ProtectedCable(Cable cable)
    {
        if (cable.CableType != Cable.Type.normal || cable.CableNetwork == null || !cable.RupturedPrefab)
            return true;
        if (!cable.IsStraight || cable.StraightUnitLength <= 1)
            return TouchesSeal(cable.CenterPosition) || BehindRoller(cable.ThingTransformPosition);

        var cells = cable.GridBounds?._gridsSmall;
        if (cells == null || cells.Length < cable.StraightUnitLength) return false;
        Vector3 origin = cable.ThingTransformPosition;
        Quaternion rotation = cable.ThingTransformRotation;
        // Same transform as GridBounds.GetLocalSmallGrid, without allocating
        // an array for every run in every survey. One exposed end is enough.
        foreach (var offset in cells)
        {
            var cell = GridController.World.WorldToLocalGrid(origin + rotation * offset.ToVector3(),
                SmallGrid.SmallGridSize, SmallGrid.SmallGridOffset);
            var p = cell.ToVector3();
            if (!TouchesSeal(p) && !BehindRoller(p)) return false;
        }
        return true;
    }

    private static bool Sealed(Structure part)
    {
        if (!part || part.IsCursor || part.IsBeingDestroyed || part.CanAirPass) return false;
        if (part.Indestructable || part.DamageState is { Indestructable: true }) return true;
        return !part.IsBroken && !(part.DamageState is { MaxDamage: > 0 } d && d.Total >= d.MaxDamage);
    }

    private static bool TouchesSeal(Vector3 p)
    {
        // At a shared face, edge or corner inspect all touched two-metre cells.
        var radius = Vector3.one * (SmallGrid.SmallGridSize * .5f + .001f);
        Grid3 lower = new WorldGrid(p - radius).Value;
        Grid3 upper = new WorldGrid(p + radius).Value;
        for (int x = lower.x; x <= upper.x; x += Grid3.East.x)
        for (int y = lower.y; y <= upper.y; y += Grid3.Up.y)
        for (int z = lower.z; z <= upper.z; z += Grid3.North.z)
            if (Sealed(GridController.World.Get<Frame>(new WorldGrid(x,y,z)))) return true;
        return false;
    }

    // A wire can lie exactly on the backing plane of a closed roll cover.
    private static bool BehindRoller(Vector3 p)
    {
        var cell = new WorldGrid(p).Value;
        Vector3 delta = p - cell.ToVector3();
        return Mathf.Abs(delta.x) >= .759f && Fits(new Grid3(cell.x + (delta.x > 0 ? 10 : -10),cell.y,cell.z),p)
            || Mathf.Abs(delta.y) >= .759f && Fits(new Grid3(cell.x,cell.y + (delta.y > 0 ? 10 : -10),cell.z),p)
            || Mathf.Abs(delta.z) >= .759f && Fits(new Grid3(cell.x,cell.y,cell.z + (delta.z > 0 ? 10 : -10)),p);
    }

    private static bool Fits(Grid3 face, Vector3 p)
    {
        foreach (var part in GridController.World.GetFaceStructures(face))
        {
            if (part is not Door { PrefabName: "CompositeRollCover", IsOpen: false } ||
                !Sealed(part) || part.IsBroken || part.CurrentBuildStateIndex < 0) continue;
            var panel = part.ThingTransform;
            Vector3 offset = p - part.Position;
            if (Mathf.Abs(Vector3.Dot(offset,panel.forward)) <= .005f &&
                Mathf.Abs(Vector3.Dot(offset,panel.right)) <= .865f &&
                Mathf.Abs(Vector3.Dot(offset,panel.up)) <= .870f) return true;
        }
        return false;
    }

    private static bool GroundAtFoot(WorldGrid grid)
    {
        // Miller's Tide tests the central two-metre foot of the mount only.
        // Check both density samples straddling its underside after terrain edits.
        int x = grid.Value.x / 10, y = grid.Value.y / 10, z = grid.Value.z / 10;
        int limit = VoxelConstants.Offset;
        if (y < 1 || y >= VoxelConstants.Size || x < 1-limit || x >= limit ||
            z < 1-limit || z >= limit || VoxelTerrain.Octree?.Root == null ||
            VoxelTerrain.ReadOnlyOctree == null || !WorldManager.HasGravityAtHeight(y) ||
            Cell.IsInCrewModule(grid,out _) || PlanetaryAtmosphereSimulation.IsInSpaceAtmosphere(grid)) return false;
        for (int i = x-1; i <= x; ++i)
        for (int j = z-1; j <= z; ++j)
            if (Solid(i,y-1,j) || y > 1 && Solid(i,y-2,j)) return true;
        return false;
    }

    private static bool Solid(int x,int y,int z) =>
        VoxelTerrain.GetDensityWorldSpace(new Vector3Int(x,y,z)) >= 127f/255f;
}

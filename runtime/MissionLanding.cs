using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Networks;
using Objects.Electrical;
using Objects.Structures;
using TerrainSystem;
using UnityEngine;

namespace KrakenMare;

// Main-thread survey at dispatch and again before unloading. Never reserve a
// trading contact, change a building, place a foundation or flatten the ground.
internal static class MissionLanding
{
    private const string Pad = "Landing pad", Roof = "Roof", Ground = "Ground";
    // Include the nose and antenna when the landing feet are at 150 m.
    private const float Range = 100f, Approach = 158f, HalfWidth = 3.25f;
    // The rear skids reach 2.845 m from centre and the hatch crate reaches
    // about 2.95 m. Leave the connectors just outside a 6 m deck clear.
    private const float PadHalfWidth = 2.98f;
    private static readonly Vector2Int[] Offsets = SearchPattern();
    private static readonly float[] Feet = { -2.88f, -1.5f, -.5f, .5f, 1.5f, 2.88f };
    private static readonly float[] PadTiles = { -2f, .09f, 2f };
    // Relative to the +Z hatch. These straddle the crate's base, including
    // the front edge which is beyond the last row of voxel centres.
    private static readonly Vector2[] BaseSamples =
        { new(0,0), new(-.72f,-.68f), new(.72f,-.68f), new(-.72f,.68f), new(.72f,.68f) };

    private static Vector2Int[] SearchPattern()
    {
        // Scan densely around the caller and on the two-metre building grid.
        // Thin out the distant rings so the cost is bounded even at sea.
        var offsets = new List<Vector2Int>();
        void Ring(int inner, int outer, int spacing)
        {
            int edge = outer / spacing * spacing;
            for (int x = -edge; x <= edge; x += spacing)
            for (int z = -edge; z <= edge; z += spacing)
            {
                int d = x*x + z*z;
                if ((inner == 0 || d > inner*inner) && d <= outer*outer) offsets.Add(new Vector2Int(x,z));
            }
        }
        Ring(0,6,1);
        Ring(6,16,2);
        Ring(16,40,4);
        Ring(40,100,6);
        offsets.Sort((a,b) => a.sqrMagnitude.CompareTo(b.sqrMagnitude));
        return offsets.ToArray();
    }

    private static bool Ready(Vector3 p) =>
        GameManager.RunSimulation && !NetworkManager.IsClient && Titan.IsWorld(WorldManager.CurrentWorldId) &&
        GridController.World?.RoomController != null && VoxelTerrain.Octree?.Root != null &&
        float.IsFinite(p.sqrMagnitude) && p.y >= 0 && p.y < 512f;

    internal static bool TryFind(Vector3 origin, out Vector3 touchdown, out string kind)
    {
        touchdown = default;
        kind = null;
        if (!Ready(origin) || !Titan.Read(out Front weather)) return false;
        var survey = new Survey(origin, weather);
        float best = Range*Range;
        // RefreshPadPower sets OnOff on the centre from the network's data
        // and power connector. An idle unpowered deck remains a fallback.
        for (int pass=0; pass<2; pass++)
        {
            foreach (var network in LandingPadNetwork.AllLandingPadNetworks)
            {
                var pad = network?.LandingPadCenter;
                if (!pad || pad.OnOff != (pass==0) || pad.GridController != GridController.World) continue;
                Vector3 p = pad.ThingTransformPosition, delta = p-origin;
                if (delta.x*delta.x + delta.z*delta.z > best) continue;
                if (!survey.Probe(p, Pad, out var site, out var type, pad)) continue;
                float distance = (site-origin).sqrMagnitude;
                if (distance > best) continue;
                best = distance;
                touchdown = site;
                kind = type;
            }
            if (kind == Pad) return true;
        }

        var grid = new Vector3(Mathf.Round(origin.x), 0f, Mathf.Round(origin.z));
        foreach (var d in Offsets)
        {
            // Account for rounding to the search grid and then snapping a
            // roof hit to its structural panel centre before pruning a ring.
            float reach = Mathf.Sqrt(best)+3f;
            if (d.sqrMagnitude > reach*reach) break;
            if (!survey.Probe(grid + new Vector3(d.x,0,d.y), null, out var site, out var type)) continue;
            float distance = (site-origin).sqrMagnitude;
            if (distance > best) continue;
            best = distance;
            touchdown = site;
            kind = type;
        }
        // A lone three-by-three building can fit entirely between distant
        // terrain probes. Inspect the actual panel centres in the loaded base
        // too. Stacked floors share just one sky ray per column.
        var checkedColumns = new HashSet<Vector2>();
        foreach (var part in GridController.AllStructuresPool.Active())
        {
            if (!part || part.IsCursor || part.IsBeingDestroyed || !part.IsStructureCompleted ||
                part.IsBroken || part.GridController!=GridController.World || !Survey.RoofPart(part)) continue;
            Vector3 p=part.CenterPosition, delta=p-origin;
            if (delta.x*delta.x+delta.z*delta.z > best || !checkedColumns.Add(new Vector2(p.x,p.z))) continue;
            if (!survey.Probe(p, Roof, out var site, out var type)) continue;
            float distance=(site-origin).sqrMagnitude;
            if (distance>best || (distance==best && kind!=null)) continue;
            best=distance;
            touchdown=site;
            kind=type;
        }
        // Refine a coarse distant hit without paying for a one-metre search
        // across the entire 100 m disc. Only check sites closer to the caller.
        if (kind != null && best > 12*12)
        {
            Vector3 anchor = touchdown;
            foreach (var d in Offsets)
            {
                if (d.sqrMagnitude > 36) break;
                Vector3 p = anchor + new Vector3(d.x,0,d.y);
                Vector3 delta = p-origin;
                if (delta.x*delta.x+delta.z*delta.z > best) continue;
                if (!survey.Probe(p, null, out var site, out var type)) continue;
                float distance = (site-origin).sqrMagnitude;
                if (distance >= best) continue;
                best = distance;
                touchdown = site;
                kind = type;
            }
        }
        return kind != null;
    }

    internal static bool StillClear(Vector3 touchdown, string kind) => StillClear(touchdown,kind,out _);

    internal static bool StillClear(Vector3 touchdown, string kind, out Vector3 measured,
        LanderCapsule departing = null, Human seated = null)
    {
        measured=touchdown;
        if (!Ready(touchdown) || !Titan.Read(out Front weather) || kind is not (Pad or Roof or Ground)) return false;
        var survey = new Survey(touchdown, weather, departing, seated);
        return survey.Probe(touchdown, kind, out measured, out _) && (measured-touchdown).sqrMagnitude <= .05f*.05f;
    }

    internal static Vector3 Foot(int x,int z) => new(2.21f*x,0f,-.55f+1.91f*z);

    internal static bool OnTradingPad(MissionState s) => s?.Surface==Pad;

    // The orange crate is now on the deck, so a new approach search would
    // reject this pad or find another one. Probe the original centre tile.
    internal static LandingPadCenter CargoPad(MissionState s)
    {
        if (!OnTradingPad(s) || !Ready(s.Point) || !Titan.Read(out var weather) ||
            s.Point.y<=weather.SeaLevel) return null;
        var probe=s.Point+new Vector3(.09f,.25f,.09f);
        if (!Physics.Raycast(probe,Vector3.down,out var hit,.4f,Physics.AllLayers,QueryTriggerInteraction.Ignore) ||
            hit.normal.y<.99f || Mathf.Abs(hit.point.y-s.Point.y)>.11f ||
            Survey.Support(hit.collider) is not LandingPadCenter pad ||
            (s.CargoPadId!=0 && pad.ReferenceId!=s.CargoPadId) || !Survey.Available(pad)) return null;
        Vector3 offset=pad.ThingTransformPosition-s.Point;
        return offset.x*offset.x+offset.z*offset.z<.05f*.05f ? pad : null;
    }

    // Recheck the surface at confirmation. The crate can move and a crew
    // member may have removed a roof tile since the rocket touched down.
    private static readonly float[] DropOffsets = { 0, -.5f, .5f, -1, 1, -1.5f, 1.5f };
    internal static bool TrySurplusSites(MissionState s, int count, List<Vector3> sites)
    {
        sites.Clear();
        if (!Ready(s.Point) || !Titan.Read(out Front weather) || s.Surface is not (Pad or Roof or Ground))
            return false;
        foreach (float z in DropOffsets)
        foreach (float x in DropOffsets)
        {
            var start = s.Point + new Vector3(x,.65f,z-.55f);
            if (!Physics.Raycast(start,Vector3.down,out var hit,1.05f,Physics.AllLayers,QueryTriggerInteraction.Ignore) ||
                hit.normal.y < .97f || hit.point.y > s.Point.y+.05f || hit.point.y <= weather.SeaLevel ||
                !Survey.SupportedBy(hit.collider,s.Surface)) continue;
            var drop = hit.point + Vector3.up*.30f;
            if (Physics.CheckBox(drop,new Vector3(.23f,.19f,.23f),Quaternion.identity,
                Physics.AllLayers,QueryTriggerInteraction.Ignore)) continue;
            var foot = hit.point + Vector3.up*.05f;
            var cell = new WorldGrid(foot);
            if (Inundation.Wet(cell.Value) || AtmosphereHelper.IsSubmerged(foot,
                AtmosphericsController.World?.GetAtmosphereLocal(cell,allowCrewModules:false),
                onlyWhenLiquidRendered:false)) continue;
            sites.Add(drop);
            if (sites.Count == count) return true;
        }
        return false;
    }

    private sealed class Survey
    {
        private readonly Vector3 origin;
        private readonly Front weather;
        private readonly LanderCapsule departing;
        private readonly Human seated;
        private List<Bounds> loose;

        internal Survey(Vector3 origin, Front weather, LanderCapsule departing = null, Human seated = null)
        {
            this.origin = origin;
            this.weather = weather;
            if (departing && seated && seated.ParentSlot?.Parent == departing)
            {
                this.departing = departing;
                this.seated = seated;
            }
        }

        // At liftoff the real capsule is already on the deck. Filter the
        // exact boarding assembly without changing live physics or ignoring
        // other crew, equipment, or a structure built over the capsule.
        private bool Aboard(Collider part) => part.transform.IsChildOf(departing.transform) ||
            part.transform.IsChildOf(seated.transform) ||
            Thing.Find(part) is DynamicThing item && (item.RootParent == departing || item.RootParent == seated);

        private bool GroundRay(Vector3 start, float distance, out RaycastHit hit)
        {
            // Most deck probes miss the boarding assembly entirely. Only
            // allocate all hits when the first hit actually needs filtering.
            if (!Physics.Raycast(start,Vector3.down,out hit,distance,
                Physics.AllLayers,QueryTriggerInteraction.Ignore)) return false;
            if ((!departing || !Aboard(hit.collider)) && !PickupSignal.IsMarker(hit.collider)) return true;
            hit = default;
            foreach (var candidate in Physics.RaycastAll(start,Vector3.down,distance,Physics.AllLayers,
                QueryTriggerInteraction.Ignore))
                if ((!hit.collider || candidate.distance < hit.distance) &&
                    (!departing || !Aboard(candidate.collider)) && !PickupSignal.IsMarker(candidate.collider))
                    hit = candidate;
            return hit.collider;
        }

        private bool Obstructed(Vector3 center, Vector3 half)
        {
            if (!Physics.CheckBox(center,half,Quaternion.identity,
                Physics.AllLayers,QueryTriggerInteraction.Ignore)) return false;
            if (!departing && !PickupSignal.Any) return true;
            foreach (var part in Physics.OverlapBox(center,half,Quaternion.identity,
                Physics.AllLayers,QueryTriggerInteraction.Ignore))
                if ((!departing || !Aboard(part)) && !PickupSignal.IsMarker(part)) return true;
            return false;
        }

        internal bool Probe(Vector3 point, string required, out Vector3 site, out string type,
            LandingPadCenter candidate = null)
        {
            site = default;
            type = null;
            // Leave the playable-area warning strip clear on both maps.
            if (Mathf.Abs(point.x) > 1835 || Mathf.Abs(point.z) > 1835) return false;
            float lowest = Mathf.Max(weather.SeaLevel + .45f, origin.y - Range);
            var sky = new Vector3(point.x+.09f, 512f, point.z+.09f);
            if (!GroundRay(sky,sky.y-lowest,out var hit) || hit.normal.y < .94f) return false;
            site = new Vector3(point.x,hit.point.y,point.z);
            if (hit.collider.gameObject.layer == (int)Layers.Terrain)
            {
                type = Ground;
                if (required != null && required != type) return false;
                if (weather.Flood > .001f || !Grade(ref site)) return false;
            }
            else
            {
                Structure top = Support(hit.collider);
                if (!top) return false;
                if (top is LandingPadCenter pad)
                {
                    // Only explicit pad candidates can land on a trader network.
                    // CheckPadSize changes the pad's virtual centre, so verify
                    // its three-by-three footprint without invoking that method.
                    if (required != Pad || (candidate && candidate != pad) || !Available(pad)) return false;
                    type = Pad;
                }
                else
                {
                    if ((required != null && required != Roof) || !RoofPart(top)) return false;
                    type = Roof;
                    site.x = top.CenterPosition.x;
                    site.z = top.CenterPosition.z;
                }
                if (!Deck(ref site, top as LandingPadCenter)) return false;
            }
            if (!FeetSupported(ref site,type) || site.y < lowest || (site-origin).sqrMagnitude > Range*Range) return false;

            // At deck level a standard power connector or adjacent wall is
            // outside the skids yet inside the old 6.5 m clearance box.
            float apron = type == Pad ? 2f : 0f;
            var deckSpace = new Bounds(site + Vector3.up*(apron*.5f + .045f),
                new Vector3(PadHalfWidth*2f,apron,PadHalfWidth*2f));
            if (type == Pad && Obstructed(deckSpace.center,deckSpace.extents)) return false;
            var centre = site + Vector3.up*((Approach+apron)*.5f + .045f);
            var half = new Vector3(HalfWidth, (Approach-apron)*.5f, HalfWidth);
            if (Obstructed(centre,half)) return false;
            if (!HatchSupported(site,type)) return false;

            // Check standing cells, pooled liquid and unloaded rock overhead.
            VoxelTerrain terrain = VoxelTerrain.Instance;
            for (int x = -2; x <= 2; x += 2)
            for (int z = -2; z <= 2; z += 2)
            {
                Vector3 foot = site + new Vector3(x,.10f,z);
                var cell = new WorldGrid(foot);
                if (RoomController.IsRoomValid(GridController.World.RoomController.GetRoom(cell)) ||
                    Cell.IsInCrewModule(cell,out _) || Inundation.Wet(cell.Value)) return false;
                var atmosphere = AtmosphericsController.World?.GetAtmosphereLocal(cell, allowCrewModules: false);
                if (AtmosphereHelper.IsSubmerged(foot, atmosphere, onlyWhenLiquidRendered: false)) return false;
                if (terrain && terrain.OctreeRaycast(foot+Vector3.up*.5f, Vector3.up, out Vector3? rock) &&
                    (!rock.HasValue || rock.Value.y <= site.y+Approach)) return false;
            }
            // Include sleeping equipment with disabled colliders. Snapshot
            // only once per survey, after a viable physical site is found.
            loose ??= Occupants();
            var flight = new Bounds(centre, half*2f);
            if (MissionControl.Host is { } mission && mission.Job == MissionControl.LastWatch)
            {
                if (!MissionFlight.ClearAbove(site)) return false;
                // Distant parked capsules can be asleep with their colliders
                // disabled. Include them when choosing a later crew launch.
                flight.Encapsulate(site+Vector3.up*(MissionFlight.Climb(site,MissionFlight.Duration)+10f));
            }
            foreach (var obstacle in loose)
                if (flight.Intersects(obstacle) || (type == Pad && deckSpace.Intersects(obstacle))) return false;
            return true;
        }

        private List<Bounds> Occupants()
        {
            var result = new List<Bounds>();
            foreach (var item in OcclusionManager.AllDynamicThings.Active())
            {
                if (!item || item == departing || item.IsCursor || item.IsBeingDestroyed || item.ParentSlot != null ||
                    item is Human || PickupSignal.Active(item,out _)) continue;
                Vector3 p = item.CenterPosition;
                float r = Mathf.Max(.15f, item.Bounds.extents.magnitude);
                if (Mathf.Abs(p.x-origin.x) <= Range+HalfWidth+r && Mathf.Abs(p.z-origin.z) <= Range+HalfWidth+r)
                    result.Add(new Bounds(p, Vector3.one*(2f*r)));
            }
            foreach (var person in Human.AllHumans)
                if (person && person != seated && !person.IsBeingDestroyed)
                    result.Add(new Bounds(person.CenterPosition, new Vector3(1.6f,2.1f,1.6f)));
            return result;
        }

        internal static bool Available(LandingPadCenter pad)
        {
            var network = pad.LandingPadNetwork;
            if (network == null || network.LandingPadCenter != pad || pad.Locked || pad.IsTraderReady ||
                pad.CurrentTradingContact != null || pad.Shuttle || !network.IsCompleted() ||
                !network.ValidApproachState(out _)) return false;
            // Match LandingPadCenter.CheckPadRectangle. GetSmallCell(Vector3)
            // instead snaps to the 0.5 m pipe grid with a 0.25 m offset.
            var grid = pad.GridController;
            Vector3 origin = pad.ThingTransformPosition;
            for (int dx = -2; dx <= 2; dx += 2)
            for (int dz = -2; dz <= 2; dz += 2)
            {
                var cell = grid.WorldToLocalGrid(origin + new Vector3(dx,0,dz));
                var piece = grid.GetSmallCell(cell)?.Other;
                if (dx == 0 && dz == 0)
                {
                    if (piece != pad) return false;
                }
                else if (piece is not LandingPadTile tile || !tile || tile.LandingPadNetwork != network ||
                    tile.IsBroken || tile.IsBeingDestroyed || !tile.IsStructureCompleted) return false;
            }
            return true;
        }

        internal static Structure Support(Collider collider)
        {
            var s = (Thing.Find(collider) ?? collider.GetComponentInParent<Thing>()) as Structure;
            return s && !s.IsCursor && !s.IsBeingDestroyed && !s.IsBroken && s.IsStructureCompleted &&
                s.GridController == GridController.World ? s : null;
        }

        internal static bool RoofPart(Structure s) => s is Frame ||
            s is Wall wall && wall.WallMaterialType != Wall.WallMaterial.Glass;

        internal static bool SupportedBy(Collider collider, string type)
        {
            if (type == Ground) return collider.gameObject.layer == (int)Layers.Terrain;
            var support = Support(collider);
            return support && (type == Pad ? support is LandingPadTile or LandingPadCenter : RoofPart(support));
        }

        // The hull is offset towards the rear of the loading bay. Probe the
        // actual four skids, not just the geometric centre or a density peak.
        private static bool FeetSupported(ref Vector3 site, string type)
        {
            float high=float.NegativeInfinity,low=float.PositiveInfinity;
            for(int x=-1;x<=1;x+=2)
            for(int z=-1;z<=1;z+=2)
            {
                Vector3 start=site+Foot(x,z)+Vector3.up*.4f;
                if(!Physics.Raycast(start,Vector3.down,out var hit,.8f,Physics.AllLayers,
                    QueryTriggerInteraction.Ignore) || hit.normal.y<.985f || !SupportedBy(hit.collider,type))return false;
                high=Mathf.Max(high,hit.point.y);
                low=Mathf.Min(low,hit.point.y);
            }
            if(high-low>.02f || Mathf.Abs(site.y-high)>.045f)return false;
            site.y=high;
            return true;
        }

        private static bool HatchSupported(Vector3 site, string type)
        {
            // MissionControl creates an upright DynamicCrate here. Check its
            // actual release path, especially gaps/seams between platform tiles.
            Vector3 hatch = site + new Vector3(0,.75f,1.95f);
            float high = float.NegativeInfinity, low = float.PositiveInfinity;
            foreach (var offset in BaseSamples)
            {
                Vector3 start = hatch + new Vector3(offset.x,0,offset.y);
                if (!Physics.Raycast(start,Vector3.down,out var hit,1.10f,Physics.AllLayers,
                    QueryTriggerInteraction.Ignore) || hit.normal.y < .986f || hit.point.y > site.y+.035f) return false;
                if (type == Ground)
                {
                    if (hit.collider.gameObject.layer != (int)Layers.Terrain) return false;
                }
                else
                {
                    var support = Support(hit.collider);
                    if (!support || (type == Pad ? support is not LandingPadTile : !RoofPart(support))) return false;
                }
                low = Mathf.Min(low, hit.point.y);
                high = Mathf.Max(high, hit.point.y);
            }
            return high-low <= .13f;
        }

        private bool Deck(ref Vector3 site, LandingPadCenter pad)
        {
            float high = site.y;
            // A pad already has nine verified tiles. Sample their surfaces
            // away from bevels. The skids and hatch get separate exact rays.
            var probes = pad ? PadTiles : Feet;
            foreach (float x in probes)
            foreach (float z in probes)
            {
                Vector3 probe = site + new Vector3(x,.35f,z);
                if (!GroundRay(probe,.5f,out var hit) || hit.normal.y < .99f ||
                    Mathf.Abs(hit.point.y-site.y) > .06f) return false;
                var support = Support(hit.collider);
                if (!support) return false;
                if (pad)
                {
                    if (support != pad && !(support is LandingPadTile t && t.LandingPadNetwork == pad.LandingPadNetwork))
                        return false;
                }
                else if (!RoofPart(support)) return false;
                if (weather.Flood > .001f && FlashFlood.Sample(Mathf.FloorToInt(probe.x),
                    Mathf.FloorToInt(probe.z),weather.FloodSeed).Bed > site.y-1.4f) return false;
                high = Mathf.Max(high, hit.point.y);
            }
            site.y = high;
            return true;
        }

        private bool Grade(ref Vector3 site)
        {
            // Recover the real surface from the live density crossing. A
            // coarse terrain collider alone can bridge a trench or a shaft.
            float low = site.y, high = site.y;
            int y = Mathf.FloorToInt(site.y - VoxelConstants.TerrainMeshOffset.y);
            for (int dx = -3; dx < 3; dx++)
            for (int dz = -3; dz < 3; dz++)
            {
                var p = new Vector3Int(Mathf.RoundToInt(site.x)+dx,y,Mathf.RoundToInt(site.z)+dz);
                float a = VoxelTerrain.GetDensityWorldSpace(p);
                if (a < .5f) { p.y--; a = VoxelTerrain.GetDensityWorldSpace(p); }
                float b = VoxelTerrain.GetDensityWorldSpace(p+Vector3Int.up);
                if (b >= .5f) { p.y++; a = b; b = VoxelTerrain.GetDensityWorldSpace(p+Vector3Int.up); }
                if (a < .5f || b >= .5f || VoxelTerrain.GetDensityWorldSpace(p-Vector3Int.up) < .5f ||
                    VoxelTerrain.GetDensityWorldSpace(p-Vector3Int.up*2) < .5f) return false;
                float h = p.y + VoxelConstants.TerrainMeshOffset.y + (a-.5f)/(a-b);
                low = Mathf.Min(low,h);
                high = Mathf.Max(high,h);
                if (high-low > .33f || low <= weather.SeaLevel+.45f) return false;
            }
            site.y = high;
            return true;
        }
    }
}

// dotnet run --project qa/Orbit
using System.Reflection;
using System.Text;
using System.Xml.Linq;
using System.Xml.Serialization;
using KrakenMare;
using Mono.Cecil;
using UnityEngine;
using CanConstructInfo = Assets.Scripts.Objects.CanConstructInfo;
using Profile = TerrainSystem.DeepMinablesGenerationData;

static void Check(bool valid, string message)
{
    if (!valid) throw new InvalidOperationException(message);
}

// Check the actual call sites used by the transpiler and the shaft hook.
using (var game = ModuleDefinition.ReadModule(typeof(Profile).Assembly.Location))
{
    var miner = game.GetType("Assets.Scripts.Objects.Pipes.DeepMiner");
    var tablet = game.GetType("Assets.Scripts.Objects.Items.DeepMinerCartridge");
    static int Count(TypeDefinition owner, string name, string member) => owner.Methods.Single(m => m.Name == name)
        .Body.Instructions.Count(i => i.Operand is MemberReference reference && reference.Name == member);
    foreach (var (owner, method) in new[] { (miner, "GetInfoPanelOperationText"), (tablet, "Redraw") })
        Check(Count(owner, method, "TryGetRegionAtWorldPosition") == 1 &&
            Count(owner, method, "DeepMinablesData") == 1 && Count(owner, method, "ToolTip") == 1,
            $"Changed survey at {method}.");
    Check(Count(miner, "GetInfoPanelOperationText", "y") == 1 &&
        Count(miner, "OnRegistered", "ResetSpawnTime") == 1 &&
        Count(miner, "SpawnOre", "SetValues") == 1 &&
        Count(miner, "OnServerExportTick", "get_IsExportChuteBlocked") == 1 &&
        Count(miner, "OnServerExportTick", "SpawnOre") == 1, "Changed native ore selection.");
    foreach (string method in new[] { "DeserializeSave", "DeserializeOnJoin", "ProcessUpdate", "DrillDownAnimation" })
        Check(Count(miner, method, "UpdateDrillShaftScale") == 1, $"Missing shaft update during {method}.");
    Console.WriteLine("PASS installed miner, scanner, output, save and network call sites");
}

string data = Path.Combine(AppContext.BaseDirectory, "../../../../../Mod/GameData");
var serializer = new XmlSerializer(typeof(Profile), new XmlRootAttribute("DeepMinables"));
foreach (string file in new[] { "KrakenAsteroidDeep.xml" })
foreach (var element in XDocument.Load(Path.Combine(data, file)).Root.Elements("DeepMinables"))
{
    using var reader = element.CreateReader();
    var profile = (Profile)serializer.Deserialize(reader);
    Check(profile.IsValid() && profile.Conditions.Count == 0 && profile.ConditionCollections.Count == 0 &&
        profile.GetTimeToMine() is >= 100 and <= 120, $"Invalid deep ore profile {profile.Id}");
    double total = 0;
    foreach (var weight in element.Element("ReagentMix").Attributes())
    {
        double value = (double)profile.ReagentAction.GetType().GetField(weight.Name.LocalName).GetValue(profile.ReagentAction);
        Check(value > 0 && value == (double)weight, $"Invalid weight in {profile.Id}.");
        total += value;
    }
    Check(Math.Abs(total - 1) < 1e-5, $"Unbalanced deep ore {profile.Id}.");
    DataCollection.Profiles.Add(profile.Id, profile);
}
var sites = AsteroidLayout.DeepSites;
Check(sites.Length == 48 && sites.Length == DataCollection.Profiles.Count &&
    sites.Select(s => s.ProfileId).Distinct().Count() == sites.Length, "Expected one unique profile per orbital body.");
Check(AsteroidLayout.DeepSites.Any(site => DataCollection.Profiles[site.ProfileId].ReagentAction.Cobalt > 0),
    "Lost orbital deep cobalt.");
VoxelTerrain.Load(Path.Combine(data, "Worlds/KrakenMare/Terrain"), Array.Empty<int>());
static T Hook<T>(string name) where T : Delegate => typeof(AsteroidDeepMining)
    .GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static).CreateDelegate<T>();
var select = Hook<SelectDeposit>("SelectDeposit");
var construct = Hook<CheckFoundation>("CheckFoundation");
var stop = Hook<StopAtCore>("StopAtCore");
var ore = Hook<Func<List<Profile>, Thing, List<Profile>>>("ReadProfiles");
var name = Hook<ReadRegion>("ReadRegion");
var distance = Hook<Func<float, DeepMiner, float>>("ReadDistance");
var export = Hook<Func<DeepMiner, Profile, bool>>("CanExport");
var spawn = Hook<Func<DeepMiner, Profile, bool>>("SpawnBatch");
var ice = Hook<Func<DeepMiner, System.Random, bool>>("TrySpawnIce");
var contents = Hook<Action<Trading.ActionData, StringBuilder, int, Assets.Scripts.Objects.Thing, Thing>>("ReadContents");
var reagents = new TestReagents();
string ReadText(Thing device)
{
    var text = new StringBuilder();
    contents(reagents, text, 0, null, device);
    return text.ToString();
}
string nativeText = "Native metal mix" + Environment.NewLine;
var surface = new List<Profile> { new() { Id = "Surface" } };
// Registered Titan miners now consult the world's actual list. Give the
// simulated world one valid unconditional deposit for the surface guard.
KrakenMare.WorldSetting.Current.DeepMinablesData.Add(DataCollection.Profiles.Values.First());
var tabletReader = new DeepMinerCartridge();
var cursor = new DeepMiner { IsCursor = true };
int positions = 0, iceBatches = 0, oreBatches = 0;
for (int i = 0; i < sites.Length; i++)
{
    var site = sites[i];

    var center = AsteroidLayout.Centers[i];
    var field = AsteroidLayout.Fields[i];
    var expected = DataCollection.Profiles[site.ProfileId];
    string[] ids = AsteroidIce.DeepIds(i);
    // Directly above the correct X/Z but well away from its rock must not
    // pick up either the asteroid or the basin on the planet below.
    tabletReader.ThingTransformPosition = new Vector3(center.x, field.max.y + 25f, center.z);
    Check(ore(surface, tabletReader).Count == 0 && ReadText(tabletReader) == nativeText,
        $"Phantom deposit above {site.Name}.");
    foreach (int dx in new[] { -6, 0, 6 })
    foreach (int dz in new[] { -6, 0, 6 })
    {
        int x = (center.x | 1) + dx, z = (center.z | 1) + dz;
        var origin = new Vector3Int(x, (int)field.max.y | 1, z);
        while (origin.y > center.y && !VoxelTerrain.SupportsMiner(origin))
            origin.y -= 2;
        Check(origin.y > center.y, $"No supported surface at {site.Name} {origin}.");
        var machine = new DeepMiner { Position = origin };
        cursor.ThingTransformPosition = origin;
        tabletReader.ThingTransformPosition = origin + 2f * Vector3.up;
        Profile assigned = surface[0];
        var placement = CanConstructInfo.ValidPlacement;
        construct(cursor, ref placement);
        Check(placement.CanConstruct && select(machine, ref assigned) && assigned == expected &&
            export(machine, assigned), $"Unavailable miner at {site.Name} {origin}.");
        var blocked = CanConstructInfo.InvalidPlacement("Occupied");
        construct(cursor, ref blocked);
        Check(!blocked.CanConstruct && blocked.ErrorMessage == "Occupied", "Replaced native placement rejection.");
        foreach (Thing device in new Thing[] { machine, tabletReader })
        {
            Check(name(null, origin, out var region, device) && (string)region.Name == site.Name &&
                ore(surface, device).Single() == assigned, $"Wrong {device.GetType().Name} reading at {site.Name} {origin}.");
            string text = ReadText(device);
            Check(text.StartsWith(nativeText) && text.Contains("Ice 25%") &&
                ids.All(id => text.Contains(AsteroidIce.Label(id))), "Incorrect deep ice readout.");
        }
        Check(AsteroidDeepMining.FindBore(origin, out int y) == i && y < origin.y &&
            distance(origin.y, machine) == origin.y - y - 0.5f, $"Incorrect drilling depth on {site.Name}.");
        var bit = new KrakenMare.Transform { position = origin };
        bool reached = false;
        stop(machine, bit, ref reached);
        Check(!reached && bit.position.y == origin.y, "Drill finished before drilling.");
        for (int level = origin.y; level >= y; level--)
        for (int a = 0; a <= 1; a++)
        for (int b = 0; b <= 1; b++)
            VoxelTerrain.Excavated.Add(new Vector3Int(x - a, level, z - b));
        bit.position = new Vector3(x, y + 0.4f, z);
        stop(machine, bit, ref reached);
        Check(reached && bit.position.y == y + 0.5f && distance(bit.position.y, machine) == 0f,
            $"Missed asteroid bedrock at {site.Name}.");
        for (int chance = 0; chance < 4; chance++)
        for (int type = 0; type < 3; type++)
        for (int count = 3; count <= 5; count++)
        {
            bool emitted = ice(machine, new BatchRoll(chance, type, count));
            var output = machine.ExportSlot.Occupant;
            if (chance == 0)
            {
                Check(emitted && output?.Id == ids[type] && output.Quantity == count, "Incorrect ice stack.");
                Check(!ice(machine, new BatchRoll(0, 0, 3)), "Occupied slot overwritten.");
                machine.ExportSlot.Occupant = null;
                iceBatches++;
            }
            else
            {
                Check(!emitted && output == null && assigned == expected, "Native ore cycle replaced.");
                oreBatches++;
            }
        }
        AsteroidIce.Missing = true;
        Check(!ice(machine, new BatchRoll(0, 0, 3)) && spawn(machine, assigned), "Missing ice prefab lost an ore cycle.");
        AsteroidIce.Missing = false;
        GameManager.RunSimulation = false;
        Check(!ice(machine, new BatchRoll(0, 1, 4)) && machine.ExportSlot.Occupant == null, "Client generated ice.");
        GameManager.RunSimulation = true;
        var loaded = new DeepMiner { Position = origin };
        Check(select(loaded, ref assigned) && assigned == expected && export(loaded, assigned) &&
            distance(bit.position.y, loaded) == 0f, "Excavation moved the bedrock after loading.");
        bit.position = new Vector3(x, 0f, z);
        reached = false;
        stop(loaded, bit, ref reached);
        Check(reached && bit.position.y == y + 0.5f, "Legacy shaft extended below the asteroid.");
        VoxelTerrain.Excavated.Add(new Vector3Int(x, y - 1, z));
        Check(!export(loaded, assigned) && ore(surface, loaded).Count == 0 &&
            !ice(loaded, new BatchRoll(0, 1, 4)), "Mined out foundation still producing.");
        VoxelTerrain.Excavated.Clear();
        positions++;
    }
}
Console.WriteLine($"PASS {positions} drill and scanner positions on {sites.Length} asteroids, including reloads");
Check(oreBatches == 3 * iceBatches, "Incorrect ice share.");
Console.WriteLine($"PASS {iceBatches} ice outcomes and {oreBatches} native ore outcomes, missing prefabs and client guards");

var rig = new DeepMiner { Position = new Vector3(0, 1900, 0) };
tabletReader.ThingTransformPosition = rig.Position;
cursor.ThingTransformPosition = rig.Position;
var emptyPlacement = CanConstructInfo.ValidPlacement;
construct(cursor, ref emptyPlacement);
Profile deposit = surface[0];
Check(ore(surface, tabletReader).Count == 0 && name(null, rig.Position, out var empty, tabletReader) &&
    (string)empty.Name == "Open orbit" && !select(rig, ref deposit) && deposit == null &&
    !emptyPlacement.CanConstruct && !export(rig, surface[0]) && !ice(rig, new BatchRoll(0, 1, 4)),
    "Surface bleed into empty orbit.");
foreach (var (world, altitude) in new[] { (Titan.World, 10), (Titan.Deep, 30), ("Mars", 1900) })
{
    KrakenMare.WorldManager.CurrentWorldId = world;
    rig.Position = tabletReader.ThingTransformPosition = Vector3.up * altitude;
    deposit = surface[0];
    var expectedSurface=Titan.IsWorld(world) ? KrakenMare.WorldSetting.Current.DeepMinablesData.Single() : surface[0];
    Check(ore(surface, tabletReader) == surface && name(null, rig.Position, out var region, tabletReader) &&
        region == RegionManager.Surface && select(rig, ref deposit) && deposit == expectedSurface &&
        distance(altitude, rig) == altitude && !ice(rig, new BatchRoll(0, 1, 4)) &&
        ReadText(tabletReader) == nativeText && ReadText(rig) == nativeText, $"Changed normal behavior on {world}.");
}
Console.WriteLine("PASS empty orbit, planetary surface and unrelated world");

delegate bool SelectDeposit(DeepMiner machine, ref Profile assigned);
delegate void CheckFoundation(DeepMiner machine, ref CanConstructInfo result);
delegate void StopAtCore(DeepMiner machine, KrakenMare.Transform bit, ref bool reached);
delegate bool ReadRegion(RegionSet set, Vector3 point, out Region region, Thing reader);

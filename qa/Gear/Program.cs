// dotnet run --project qa/Gear
using System.Runtime.CompilerServices;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Structures;
using KrakenMare;
using Mono.Cecil;

static void Check(bool valid, string description)
{
    if (!valid) throw new InvalidOperationException(description);
}

// Verify the native slot consumers used by the expansion.
using (var game = ModuleDefinition.ReadModule(typeof(Suit).Assembly.Location))
{
    static bool Uses(TypeDefinition owner, string method, string member) =>
        owner.Methods.Where(m => m.Name == method && m.HasBody)
            .Any(m => m.Body.Instructions.Any(op => op.Operand is MemberReference r && r.Name == member));
    var suit = game.GetType(typeof(Suit).FullName);
    var advanced = game.GetType(typeof(AdvancedSuit).FullName);
    var conditioner = game.GetType("Assets.Scripts.Atmospherics.InternalAtmosphereConditioner");
    var storage = game.GetType(typeof(SuitStorage).FullName);
    Check(advanced.BaseType.FullName == suit.FullName && Uses(suit, "get_BatterySlot", "Slots") &&
        Uses(suit, "get_Battery", "get_BatterySlot") && Uses(suit, "CheckPowerState", "get_BatterySlot") &&
        Uses(advanced, "Execute", "get_BatterySlot"), "Suit power path changed.");
    Check(Uses(conditioner, "get_Battery", "get_Battery") && Uses(conditioner, "AirConditioning", "set_PowerStored") &&
        Uses(conditioner, "SetGasToTank", "set_PowerStored") && Uses(advanced, "Execute", "set_PowerStored"),
        "Native heating, gas handling or IC drain changed.");
    Check(Uses(storage, "GetPowerDelta", "get_Battery") && Uses(storage, "Recharge", "AddPowerSafe"),
        "Native suit storage charger changed.");
    Check(Uses(suit, "Awake", "_filterSlots") && Uses(suit, "UpdateEmptyFilter", "Slots") &&
        Uses(conditioner, "HandleFilters", "GetFilterSlots") && Uses(conditioner, "HandleFilters", "FilterGas"),
        "Native filter consumption changed.");
    var item = game.GetType(typeof(DynamicThing).FullName);
    foreach (string method in new[] { "InitialiseSaveData", "SerializeOnJoin", "BuildUpdateTransform" })
        Check(Uses(item, method, "get_SlotIndex"), "Native slot index path changed in " + method);
    Check(Uses(game.GetType("Assets.Scripts.UI.InventoryWindow"), "SetSlots", "IsInteractable"),
        "Native inventory no longer enumerates interactable slots.");
    Console.WriteLine("PASS installed power, storage, filters, inventory, save, join and update hooks");
}

// Initialize only managed data. The normal inventory move triggers Unity
// animations and RPCs. Seed the real Slot occupant directly in this process.
static T Raw<T>() where T : class => (T)RuntimeHelpers.GetUninitializedObject(typeof(T));
[UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_dynamicThing")]
static extern ref DynamicThing Occupant(Slot slot);
static void Put(Slot slot, DynamicThing child) => Occupant(slot) = child;
static Cell Battery(float charge)
{
    var cell = Raw<Cell>();
    cell.PowerMaximum = 100;
    cell.PowerStored = charge;
    cell.Mode = charge == 0 ? 0 : charge >= 100 ? 6 : 3;
    return cell;
}
static T Make<T>(string id) where T : Item
{
    var owner = Raw<T>();
    owner.PrefabName = id;
    owner.Slots = new();
    owner.Interactables = new();
    bool isSuit = owner is AdvancedSuit;
    for (int i = 0; i < (isSuit ? 8 : 15); ++i)
    {
        var (type, key, hash) = isSuit ? i switch {
            0 => (Slot.Class.GasCanister, "AirTank", 1),
            1 => (Slot.Class.GasCanister, "WasteTank", 2),
            2 => (Slot.Class.Battery, "LifeSupport", -8368440),
            3 => (Slot.Class.ProgrammableChip, "ProgrammableChip", 4),
            _ => (Slot.Class.GasFilter, "Filter", 5)
        } : i == 0 ? (Slot.Class.GasCanister, "Propellent", -160837240) : (Slot.Class.None, "", -542986255);
        owner.Slots.Add(new Slot {
            Parent = owner, Action = (InteractableType)((int)InteractableType.Slot1 + i),
            StringKey = key, StringHash = hash, Type = type, HidesOccupant = true, UseInternalAtmosphere = isSuit,
            IsInteractable = true, IsSwappable = true
        });
    }
    return owner;
}

static void Expand(Item owner, params Slot.Class[] expected)
{
    var originals = owner.Slots.ToArray();
    ExpeditionSlots.Expand(owner);
    Check(owner.Slots.Count == originals.Length + expected.Length, "Wrong capacity for " + owner.PrefabName);
    for (int i = 0; i < originals.Length; i++)
        Check(ReferenceEquals(owner.Slots[i], originals[i]), "Changed existing slot " + i);
    Check(owner.Slots.Distinct().Count() == owner.Slots.Count, "Slots share state");
    for (int i = 0; i < expected.Length; ++i)
    {
        int index = originals.Length + i;
        var slot = owner.Slots[index];
        var donor = originals.Last(s => s.Type == expected[i]);
        Check(ReferenceEquals(slot.Parent, owner) && slot.Action == (InteractableType)((int)InteractableType.Slot1 + index)
            && slot.Type == expected[i] && slot.IsInteractable && slot.IsSwappable && slot.HidesOccupant &&
            slot.UseInternalAtmosphere == donor.UseInternalAtmosphere && slot.Get() is null &&
            slot.SpecificTypePrefabHashes.SequenceEqual(donor.SpecificTypePrefabHashes), "Invalid new slot " + index);
    }
}

NetworkManager.NetworkRole = NetworkRole.Server;
var body = Make<AdvancedSuit>(ExpeditionGear.Suit);
var pack = Make<Jetpack>(AuroraDrive.Id);
var hard = Make<AdvancedSuit>("ItemHardSuit");
var stockPack = Make<Jetpack>("ItemHardJetpack");
var full = Battery(100);
var gas = Raw<GasFilter>();
var fuel = Raw<GasCanister>();
Put(body.Slots[2], full);
Put(pack.Slots[0], fuel);
Put(pack.Slots[14], gas);
Expand(body, Slot.Class.GasFilter, Slot.Class.Battery);
Expand(pack, Enumerable.Repeat(Slot.Class.None, 5).ToArray());
Expand(hard);
Expand(stockPack);
Check(ReferenceEquals(body.Battery, full) && ReferenceEquals(pack.Slots[0].Get(), fuel) &&
    ReferenceEquals(pack.Slots[14].Get(), gas), "Existing battery, propellant or cargo changed");
Put(pack.Slots[19], full);
Check(ReferenceEquals(pack.Slots[19].Get(), full) && pack.Slots.Skip(15).Take(4).All(s => s.Get() is null),
    "Cargo slots share an occupant");
Check(body.ChipSlot == body.Slots[3] && body.FilterSlot4 == body.Slots[7] &&
    body.Slots.Count(s => s.Type == Slot.Class.GasFilter) == 5 &&
    body.Slots.Count(s => s.Type == Slot.Class.Battery) == 2, "Advanced suit layout changed");
Console.WriteLine("PASS old occupants, slot indices, five independent cargo slots and unmodified stock donors");

bool filters = false;
ExpeditionSlots.Filters(body, ref filters);
Check(!filters, "Empty extra slot counts as a filter");
Put(body.Slots[8], gas);
ExpeditionSlots.Filters(body, ref filters);
Check(filters, "Lone fifth filter ignored");
Put(body.Slots[8], null);
ExpeditionSlots.Filters(body, ref filters);
Check(filters, "Overrode a positive native filter check");
filters = false;
ExpeditionSlots.Filters(hard, ref filters);
Check(!filters, "Changed stock filter detection");
Console.WriteLine("PASS fifth filter detection and native filter result");

var primary = body.Slots[2];
var spare = body.Slots[9];
// Invoke the actual Harmony handlers without installing any patches.
const System.Reflection.BindingFlags privateStatic = System.Reflection.BindingFlags.Static |
    System.Reflection.BindingFlags.NonPublic;
var slotHook = typeof(ExpeditionSlots).GetMethod("ActiveSlot", privateStatic)!.CreateDelegate<SlotHook>();
var cellHook = typeof(ExpeditionSlots).GetMethod("ActiveCell", privateStatic)!.CreateDelegate<CellHook>();
void Expect(Cell a, Cell b, Slot expected, string scenario)
{
    Put(primary, a);
    Put(spare, b);
    var before = (a?.PowerStored, b?.PowerStored);
    Check(ExpeditionSlots.PowerSlot(body) == expected, "Wrong cell for " + scenario);
    Slot active = body.BatterySlot;
    slotHook(body, ref active);
    BatteryCell selected = null;
    Check(active == expected && !cellHook(body, ref selected) && ReferenceEquals(selected, expected.Get()),
        "Suit and conditioner disagree for " + scenario);
    Check(ReferenceEquals(primary.Get(), a) && ReferenceEquals(spare.Get(), b) &&
        (a?.PowerStored, b?.PowerStored) == before, "Selection moved or charged cells for " + scenario);
}
var spent = Battery(0);
var backup = Battery(45);
Expect(full, backup, primary, "two charged cells");
Expect(null, backup, spare, "removed primary");
Expect(spent, backup, spare, "depleted primary");
Expect(spent, Battery(0), primary, "both empty");
Expect(null, null, primary, "empty suit");
Expect(full, null, primary, "primary only");
var broken = Battery(30);
broken.Broken = true;
Expect(broken, backup, spare, "broken primary");
Expect(spent, broken, primary, "broken reserve");
var delayed = Battery(1);
delayed.PowerStored = 0;
Expect(delayed, backup, spare, "server charge hits zero before replicated Mode");
NetworkManager.NetworkRole = NetworkRole.Client;
Expect(delayed, backup, primary, "client receives Mode without precise joule count");
Expect(spent, delayed, spare, "client switches on replicated empty state");
NetworkManager.NetworkRole = NetworkRole.Server;
body.ParentSlot = new Slot { Parent = Raw<SuitStorage>() };
Expect(spent, backup, primary, "charger fills primary first");
Expect(full, backup, spare, "charger then fills reserve");
Expect(null, spent, spare, "charger with reserve only");
body.ParentSlot = null;
Expect(full, backup, primary, "back in use after charging");
Check(ExpeditionSlots.PowerSlot(hard) == hard.Slots[2], "Stock suit primary changed");
BatteryCell vanilla = null;
Check(cellHook(hard, ref vanilla), "Stock suit cell getter suppressed");
var charge = Battery(90);
Expect(spent, charge, spare, "reserve drain");
ExpeditionSlots.PowerSlot(body).Get<BatteryCell>().PowerStored -= 10f;
Check(charge.PowerStored == 80 && spent.PowerStored == 0, "Drain did not use only the selected physical cell");
body.ParentSlot = new Slot { Parent = Raw<SuitStorage>() };
Expect(full, charge, spare, "top up reserve in suit storage");
float overflow = ExpeditionSlots.PowerSlot(body).Get<BatteryCell>().AddPowerSafe(30f);
Check(overflow == 10 && charge.PowerStored == 100 && full.PowerStored == 100, "Charger budget violated");
Console.WriteLine("PASS automatic reserve, hot removal, empty cells, charging priority and client charge state");

delegate void SlotHook(Suit suit, ref Slot result);
delegate bool CellHook(Suit suit, ref BatteryCell result);
sealed class Cell : BatteryCell
{
    public bool Broken;
    public override bool IsBroken => Broken;
    public override int Mode { get; set; }
}

namespace KrakenMare
{
    internal static class ExpeditionGear { internal const string Suit = "ItemKrakenArmouredHardsuit"; }
    internal static class AuroraDrive { internal const string Id = "ItemKrakenAuroraJetpack"; }
}

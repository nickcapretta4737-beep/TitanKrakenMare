using System.Runtime.CompilerServices;
using System.Reflection.Emit;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using KrakenMare;
using Reagents;
using Console = System.Console;
using HarmonyLib;
using Mono.Cecil;

static T Raw<T>() where T : class => (T)RuntimeHelpers.GetUninitializedObject(typeof(T));
[UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_referenceId")]
static extern ref long Reference(Thing thing);
static void Check(bool valid, string message)
{
    if (!valid) throw new InvalidOperationException(message);
}

NetworkManager.NetworkRole = NetworkRole.Server;
using var game = ModuleDefinition.ReadModule(typeof(Plant).Assembly.Location);
var printer = game.GetType(typeof(SimpleFabricatorBase).FullName);
var machine = printer.NestedTypes.Single(t => t.Name.StartsWith("<WaitThenMake>"));
var make = machine.Methods.Single(m => m.Name=="MoveNext").Body.Instructions;
Check(printer.Methods.Single(m => m.Name=="GetRecipe" && !m.HasParameters).Body.Instructions.Any(
    op => op.Operand is MethodReference { Name:"GetRecipe" } getter && getter.Parameters.Count==1),
    "Native recipe delegation changed");
var calls = make.Select(op => op.Operand).OfType<MemberReference>().Select(member => member.Name).ToList();
Check(calls.IndexOf("GetRecipe") < calls.IndexOf("_currentRecipe") && calls.Contains("GetRecipe") &&
    calls.Contains("Energy") && calls.Contains("Time") && calls.Contains("Contains") &&
    calls.Count(n=>n=="Subtract")==1 && calls.IndexOf("Subtract") < calls.IndexOf("SpawnCreatedItems"),
    "Native craft transaction changed");
// The native Reagent constructor calls Animator.StringToHash in a live Unity
// process. Check its accounting paths in the installed assembly instead.
var ingredients = typeof(Recipe).GetFields().Where(f=>f.FieldType==typeof(double)).ToArray();
foreach (var action in new[] { "Contains", "Subtract" })
{
    var method = game.GetType(typeof(ReagentMixture).FullName).Methods.Single(m => m.Name==action &&
        m.Parameters[0].ParameterType.FullName==typeof(Recipe).FullName);
    var reads = method.Body.Instructions.Select(i=>i.Operand).OfType<FieldReference>()
        .Where(f=>f.DeclaringType.FullName==typeof(Recipe).FullName).Select(f=>f.Name).ToHashSet();
    Check(reads.SetEquals(ingredients.Select(f=>f.Name)), "Ingredient fields changed in "+action);
}

// Use the real OnLifeTick opcode sequence. Only the stage field is inspected by the patch.
var opcodes = typeof(OpCodes).GetFields().Select(f => (OpCode)f.GetValue(null)).ToDictionary(op => op.Value);
var life = game.GetType(typeof(Plant).FullName).Methods.Single(m => m.Name=="OnLifeTick").Body.Instructions;
var native = life.Select(i => new CodeInstruction(opcodes[i.OpCode.Value],
    i.Operand is FieldReference { Name:"_stageTime" } field ?
        typeof(Plant).Module.ResolveField(field.MetadataToken.ToInt32()) : i.Operand)).ToList();
var patched = IndustryPerks.StageProgress(native).ToList();
int call = patched.FindIndex(i => i.operand is System.Reflection.MethodInfo {Name:nameof(IndustryPerks.Growth)});
Check(patched.Count==native.Count+2 && call>=2 && patched[call-2].opcode == OpCodes.Mul &&
    patched[call-1].opcode == OpCodes.Ldarg_0 && patched[call+1].opcode==OpCodes.Add &&
    patched[call+2].opcode == OpCodes.Stfld, "Plant growth hook changed");
Console.WriteLine("PASS installed printer checkout and plant stage hooks");

var stock = new Recipe { Iron = 2, Copper = .5, Silicon = .125, Cobalt = 3, Time = 14, Energy = 100 };
var lathe = Raw<Autolathe>();
SimpleFabricatorBase[] machines = [lathe, Raw<HydraulicPipeBender>(), Raw<SecurityPrinter>(),
    Raw<OrganicsPrinter>(), Raw<ElectronicsPrinter>(), Raw<ToolManufactory>()];
foreach (var press in machines)
{
    Reference(press) = 20L;
    for (int speed=0;speed<=2;speed++)
    for (int cost=0;cost<=2;cost++)
    for (int energy=0;energy<=2;energy++)
    {
        MissionControl.State.Expedition.Research = ((1<<speed)-1)<<6 | ((1<<cost)-1)<<8 | ((1<<energy)-1)<<12;
        var recipe = stock;
        IndustryPerks.Printer(press, ref recipe);
        Check(Math.Abs(recipe.Time*(1d+.2*speed) - stock.Time) < .00001 &&
            Math.Abs(recipe.Energy - stock.Energy*(1d-.15*energy)) < .00001,
            "Printer speed or energy bonus differs from skill");
        double price = 1d-.05*cost;
        Check(recipe.Iron==stock.Iron*price && recipe.Copper==stock.Copper*price &&
            recipe.Silicon==stock.Silicon*price && recipe.Cobalt==stock.Cobalt*price,
            "Wrong recipe costs or ingredient rounding");
    }
}
object all = new Recipe();
foreach (var ingredient in ingredients) ingredient.SetValue(all, 1d/25);
var small = (Recipe)all;
IndustryPerks.Printer(lathe,ref small);
Check(ingredients.Length>=46 && ingredients.All(f=>(double)f.GetValue(small)==.9d/25),
    "Some fractional ingredients became free, were rounded or skipped");
void Unchanged(SimpleFabricatorBase press)
{
    var before = stock;
    IndustryPerks.Printer(press, ref before);
    Check(before.Iron==2 && before.Copper==.5 && before.Time==14 && before.Energy==100,
        "Unrelated recipe changed");
}
var oven = Raw<AutomatedOven>();
Reference(oven) = 41;
Unchanged(oven);
Unchanged(Raw<SecurityPrinter>());
var free = new Recipe { Time=14, Energy=100 };
IndustryPerks.Printer(lathe,ref free);
Check(free.CountTypes==0 && free.Time==14 && free.Energy==100,"Changed empty recipe");
var invalid = Recipe.INVALID;
IndustryPerks.Printer(lathe,ref invalid);
Check(invalid.IsNaN(), "Invalid recipe became printable");
Console.WriteLine("PASS six printers, 162 rank combinations, all fractional ingredients and excluded machines");

var plant = Raw<Plant>();
Check(IndustryPerks.Growth(1f,plant)==1, "Unplanted crop got bonus");
plant.ParentTray = Raw<HydroponicTray>();
plant.GrowthStates = new() { Raw<PlantStage>() };
for(int level=0; level<3; level++)
{
    MissionControl.State.Expedition.Research |= ((1<<level)-1)<<10;
    Check(IndustryPerks.Growth(1f,plant)==1f+.15f*level && IndustryPerks.Growth(0,plant)==0 &&
        IndustryPerks.Growth(-1,plant)==-1, "Growth bonus changed a stopped or negative tick");
}
plant.GrowthStates[0].Dead=true;
Check(IndustryPerks.Growth(1,plant)==1, "Dead crops grew");
plant.GrowthStates[0].Dead=false;
KrakenMare.WorldManager.CurrentWorldId="Mars";
Unchanged(lathe);
Check(IndustryPerks.Growth(1,plant)==1,"Growth bonus leaked beyond Titan");
KrakenMare.WorldManager.CurrentWorldId="Titan";
NetworkManager.NetworkRole=NetworkRole.Client;
Check(IndustryPerks.Growth(1,plant)==1,"Clients independently accelerated growth");
var preview=stock;
IndustryPerks.Printer(lathe, ref preview);
Check(preview.Iron==1.8 && preview.Time==10 && preview.Energy==70 && stock.Iron==2 &&
    stock.Time==14 && stock.Energy==100, "Incorrect client preview or stock recipe mutation");
Console.WriteLine("PASS growth, stalled crops, world gate, preview and host authority");

namespace KrakenMare
{
    internal static class WorldManager { internal static string CurrentWorldId="Titan"; }
    internal static class Titan { internal static bool IsWorld(string id) => id=="Titan"; }
    internal static class MissionControl { internal static Mission State = new(); }
    internal sealed class Mission { internal Crew Expedition = new(); }
    internal sealed class Crew { internal int Research; }
}

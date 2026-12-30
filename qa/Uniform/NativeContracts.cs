using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace KrakenMare;

// Validate the assumptions of the simulated fixtures against the actual
// game binary, without loading Unity objects or running the game.
internal static class NativeContracts
{
    public static void Verify()
    {
        var path=Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(x=>x.Key=="GameAssembly").Value;
        using var game=ModuleDefinition.ReadModule(path);
        var human=game.GetType("Assets.Scripts.Objects.Entities.Human");
        var entity=game.GetType("Assets.Scripts.Objects.Entity");
        var inventory=game.GetType("Assets.Scripts.UI.InventoryWindow");
        var thing=game.GetType("Assets.Scripts.Objects.Thing");
        var interaction=game.GetType("Assets.Scripts.Objects.Interactable");
        static MethodDefinition Method(TypeDefinition type,string name,int args=0)=>
            type.Methods.Single(m=>m.Name==name && m.Parameters.Count==args);
        static bool Uses(MethodDefinition method,string member)=>method.Body.Instructions.Any(
            op=>op.Operand is MemberReference r && r.Name==member);
        static void Verify(bool ok,string error){if(!ok)throw new InvalidOperationException(error);}

        Verify(Method(human,"OnUniformOccupantChanged").HasBody &&
            Method(human,"AssessHygiene").IsVirtual && Method(human,"CalculateHygieneChange").ReturnType.FullName=="System.Single" &&
            Method(human,"AppendHygieneTooltip",1).ReturnType.FullName=="System.Text.StringBuilder" &&
            Method(game.GetType("Assets.Scripts.UI.StatusUpdates"),"HygieneToolTip").ReturnType.FullName=="System.String",
            "Hygiene hook signatures changed");
        var set=Method(entity,"set_Hygiene",1);
        Verify(set.Body.Instructions.Any(i=>i.OpCode==OpCodes.Ldc_R4 && (float)i.Operand==1.5f) &&
            Uses(set,"set_NetworkUpdateFlags") && Uses(Method(entity,"OnLifeTick"),"AssessHygiene"),
            "Hygiene cap or replication changed");
        var thirst=Method(human,"LifeDehydrate");
        Verify(thirst.Body.Instructions.Count(i=>i.Operand is MethodReference r &&
            r.FullName=="System.Single UnityEngine.Mathf::Max(System.Single,System.Single)")==1 &&
            thirst.Body.Instructions.Any(i=>i.OpCode==OpCodes.Ldc_R4 && (float)i.Operand==.1f) &&
            Uses(thirst,"set_Hydration"),"Heat surcharge hook changed");
        var click=Method(interaction,"PlayerInteractWith");
        var buttons=Method(inventory,"SetInteractions");
        Verify(Uses(buttons,"CanKeyInteract") && buttons.Body.Instructions.Any(i=>i.Operand is MethodReference m &&
            m.FullName==click.FullName) && Method(thing,"InteractWith",3).Parameters[0].ParameterType.FullName==interaction.FullName,
            "Slot hover or click path changed");
    }
}

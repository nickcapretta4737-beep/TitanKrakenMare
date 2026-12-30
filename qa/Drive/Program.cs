// dotnet run --project qa/Drive
using System.Reflection.Emit;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using KrakenMare;
using Mono.Cecil;
using UnityEngine;

static void Check(bool valid, string message)
{
    if (!valid) throw new InvalidOperationException(message);
}

int[] speeds = { 14, 18, 22, 25 };
int[] burn = { 100, 112, 129, 150 };
const float defaultHardOutput = .50f;
for (int i = 0; i < speeds.Length; ++i)
{
    float output = AuroraDrive.Output(i);
    Check(AuroraDrive.Speed(i) == speeds[i], $"Wrong speed at {i}");
    Check(AuroraDrive.BurnPercent(i) == burn[i], $"Wrong fuel display at {i}");
    Check(AuroraDrive.ModeForOutput(output) == i, $"Non-stable save value {output}");
    foreach (double rate in new[] { 0.25, 1.0, 2.0 })
    {
        double cost = .008 * 6.0 * rate;
        Check(Math.Abs(cost * output / (cost * defaultHardOutput) * 100 - burn[i]) < .00001, $"Fuel at {i}");
    }
    // Use float operations exactly like Jetpack.InteractWith. In particular
    // (float).5 + .1f is just above .6 and must still select 18 m/s.
    foreach (int direction in new[] { -1, 1 })
    {
        float request = output + direction * .1f;
        int expected = Math.Clamp(i + direction, 0, 3);
        Check(AuroraDrive.ModeForOutput(request) == expected, $"Unexpected step from {output} via {request:R}");
        Check(AuroraDrive.ModeForOutput(float.BitDecrement(request)) == expected &&
            AuroraDrive.ModeForOutput(float.BitIncrement(request)) == expected, $"Fragile boundary at {request:R}");
    }
}
Check(AuroraDrive.ModeForOutput(float.NaN) == 0 && AuroraDrive.ModeForOutput(float.PositiveInfinity) == 0,
    "Corrupt settings should revert to cruise.");
Console.WriteLine("PASS four speed caps, fuel ratios, both directions and float precision");

// Validate the actual game hooks without initializing the Unity engine.
using var game = ModuleDefinition.ReadModule(typeof(Jetpack).Assembly.Location);
var jet = game.GetType(typeof(Jetpack).FullName);
static int Count(TypeDefinition owner, string method, string member) =>
    owner.Methods.Single(x => x.Name == method).Body.Instructions.Count(
        op => op.Operand is MemberReference m && m.Name == member);
Check(jet.Methods.Single(m => m.Name == ".ctor").Body.Instructions.Any(
    op => op.Operand is FieldReference { Name: "_outputSetting" } &&
        op.Previous?.Operand is float f && f == defaultHardOutput),
    "Default Hardsuit thrust changed. Recheck the fuel ratios.");
Check(Count(jet, "get_MolesToUse", "get_MolesPerEmission") == 1 &&
    jet.Methods.Single(m => m.Name == "get_MolesToUse").Body.Instructions.Any(
        op => op.Operand is double d && d == 6d), "Native emission factor changed.");
foreach (var method in new[] { "get_HasPropellent", "OnAtmosphericTick" })
    Check(Count(jet, method, "get_MolesToUse") == 1 && Count(jet, method, "get_OutputSetting") == 1,
        $"Fuel path changed in {method}");
foreach (var method in new[] { "DeserializeSave", "DeserializeOnJoin", "ProcessUpdate" })
    Check(Count(jet, method, "set_OutputSetting") == 1, $"Missing restored output in {method}");
foreach (var method in new[] { "InitialiseSaveData", "SerializeOnJoin", "BuildUpdate" })
    Check(Count(jet, method, "get_OutputSetting") == 1, $"Missing stored output in {method}");
Check(Count(jet, "InteractWith", "set_OutputSetting") == 2 &&
    jet.Methods.Single(m => m.Name == "InteractWith").Body.Instructions.Count(
        op => op.Operand is float f && f == .1f) == 2, "Native button increments changed.");
Check(Count(game.GetType("Assets.Scripts.Objects.Entities.Human"), "get_MaxMovementSpeed", "JetPackSpeed") == 1 &&
    Count(game.GetType("Assets.Scripts.Objects.DynamicThing"), "PhysicsUpdate", "get_MaxMovementSpeed") >= 1,
    "Native speed cap changed.");
Check(Count(jet, "ProcessUpdate", "ReadSingle") == 1, "Observer update pattern changed.");
Console.WriteLine("PASS installed fuel, controls, speed limiter, save, join and update hooks");

var read = new CodeInstruction(OpCodes.Callvirt, typeof(RocketBinaryReader).GetMethod("ReadSingle", Type.EmptyTypes));
var store = new CodeInstruction(OpCodes.Stloc_0);
var patched = AuroraDrive.SyncObservers(new[] { read, store }).ToList();
Check(patched.Count == 4 && patched[0] == read && patched[1].opcode == OpCodes.Ldarg_0 &&
    patched[2].opcode == OpCodes.Call && patched[2].operand is System.Reflection.MethodInfo helper &&
    helper.ReturnType == typeof(float) && helper.GetParameters().Select(x => x.ParameterType)
        .SequenceEqual(new[] { typeof(float), typeof(Jetpack) }) && patched[3] == store,
    "Observer hook must consume the existing value and leave it on the stack.");
Console.WriteLine("PASS observer update preserves the native packet and stack shape");

var shell=AuroraMesh.Body();
var flames=AuroraMesh.Flames();
foreach(var mesh in new[]{shell,flames}){
    int count=mesh.Vertices.Count;
    Check(count>0 && count<65536 && mesh.Normals.Count==count && mesh.Tones.Count==count,"Mesh streams");
    Check(mesh.Tones.All(t=>t>=0 && t<16) && mesh.Normals.All(n=>Math.Abs(n.sqrMagnitude-1)<.001),"Palette or normals");
    var t=mesh.Triangles;
    for(int i=0;i<t.Count;i+=3){
        var a=mesh.Vertices[t[i]];
        var n=Vector3.Cross(mesh.Vertices[t[i+1]]-a,mesh.Vertices[t[i+2]]-a);
        if(!(Vector3.Dot(n,mesh.Normals[t[i]])>0))
            throw new InvalidOperationException($"Degenerate or reversed triangle {i/3} at {a.x:R},{a.y:R},{a.z:R}");
    }
}
Check(shell.Vertices.All(v=>Math.Abs(v.x)<=.2431f && v.y>=-.2362f && v.y<=.2721f &&
    v.z>=-.3361f && v.z<=-.086f),"Pack must fit donor model envelope");
for(int i=0;i<4;i++){
    var palette=AuroraMesh.Palette(i);
    for(int j=0;j<4;j++){
        int index=AuroraMesh.Lamp+j;
        Check(shell.Tones.Contains(index) && (palette[index].b>200)==(j<=i),"Mode lighting");
    }
}
var icon=AuroraIcon.Draw(shell);
int size=AuroraIcon.Size;
Check(icon.Length==size*size && icon.Count(p=>p.a>0)>size*size*.35,"Empty pack icon");
for(int i=0;i<size;i++)Check(icon[i].a==0 && icon[icon.Length-1-i].a==0 &&
    icon[i*size].a==0 && icon[i*size+size-1].a==0,"Clipped pack icon");
Console.WriteLine($"PASS donor fit, winding, indicator lamps and icon bounds. Body {shell.Triangles.Count/3} triangles, plumes {flames.Triangles.Count/3}.");

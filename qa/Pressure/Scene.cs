using System.Reflection;
using System.Reflection.Emit;
using Assets.Scripts.Atmospherics;
using UnityEngine;
namespace KrakenMare;

internal static class Titan { internal static bool Active=true; internal static bool Read(out int f){ f=0; return Active; } }
internal static class Sea {
    internal static bool TryColumn(Vector3 point,out float d,out double p) {
        d=20f-point.y; p=Liquid.Head(d,146.7);
        return d>0f && SeaBasin.Source(point.x,point.z);
    }
}
internal class GridController { public static GridController World = new(); }
internal class Thing {
    public Vector3 CenterPosition = new(0,10,128);
    public bool IsCursor;
    public GridController GridController=GridController.World;
    public static implicit operator bool(Thing t)=>t!=null;
}
internal class Human:Thing { public static Human LocalHuman=new(); }
internal class AtmosAnalyser:Thing { public Human RootParentHuman = Human.LocalHuman; }
internal interface IThermal {}
internal class Thermal:IThermal {}
internal static class CursorManager { public static object CursorThing; }
internal class GasSensor:Thing {
    public Atmosphere WorldAtmosphere;
    public PressurekPa AirPressure=>WorldAtmosphere.PressureGassesAndLiquids;
    public void FindAtmosphere(){}
    public void GetPassiveTooltip(Collider c){}
}
internal static class OceanPressure { public static Vector3 AtHead(Human h)=>h.CenterPosition+Vector3.up*.72f; }
internal static class AccessTools {
    internal delegate ref F FieldRef<T,F>(T instance);
    internal static FieldRef<T,F> FieldRefAccess<T,F>(string name) {
        var field=typeof(T).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic);
        if(field?.FieldType!=typeof(F))throw new MissingFieldException(name);
        var dm=new DynamicMethod(name,typeof(F).MakeByRefType(),[typeof(T)],true);
        var il=dm.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Ldflda,field); il.Emit(OpCodes.Ret);
        return dm.CreateDelegate<FieldRef<T,F>>();
    }
}

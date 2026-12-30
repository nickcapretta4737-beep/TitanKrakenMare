using System;

namespace KrakenMare;

internal static class HelmetScannerRules
{
    internal enum Lens {Clear,Services,Power,Plumbing,Ore,Orbits}
    internal enum Layer {Hidden,Wire,Pipe,Chute,Damage,BrokenCable,BrokenPipe}
    internal const int Radius=10, CellsPerSlice=72, Capacity=192, Repairs=64;
    internal static Lens Next(Lens lens)=>lens==Lens.Orbits ? Lens.Clear : lens+1;
    internal static bool LocalScan(Lens lens,bool repairs)=>
        repairs || lens is Lens.Services or Lens.Power or Lens.Plumbing;
    internal static Layer Classify(Lens lens,bool repairs,Layer type,bool broken,bool damaged)
    {
        if(repairs && (broken || damaged)){
            if(broken && type==Layer.Wire)return Layer.BrokenCable;
            if(broken && type==Layer.Pipe)return Layer.BrokenPipe;
            return Layer.Damage;
        }
        return lens==Lens.Services || lens==Lens.Power && type==Layer.Wire ||
            lens==Lens.Plumbing && type==Layer.Pipe ? type : Layer.Hidden;
    }

    // Build the sweep once, nearest cells first. The extra shell covers
    // structures whose centre is close to a cell boundary.
    internal static (int x,int y,int z)[] Sweep()
    {
        const int side=Radius/2+1;
        var cells=new (int x,int y,int z)[(2*side+1)*(2*side+1)*(2*side+1)];
        int n=0;
        for(int x=-side;x<=side;x++)
        for(int y=-side;y<=side;y++)
        for(int z=-side;z<=side;z++)
            if(x*x+y*y+z*z<=side*side)cells[n++]=(2*x,2*y,2*z);
        Array.Resize(ref cells,n);
        static int D((int x,int y,int z) a)=>a.x*a.x+a.y*a.y+a.z*a.z;
        Array.Sort(cells,(a,b)=>D(a).CompareTo(D(b)));
        return cells;
    }
}

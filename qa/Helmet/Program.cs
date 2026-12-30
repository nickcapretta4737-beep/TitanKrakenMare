using static KrakenMare.HelmetScannerRules;

int assertions=0;
void Check(bool pass,string reason)
{
    if(!pass)throw new Exception(reason);
    ++assertions;
}
Lens current=Lens.Clear;
foreach(Lens mode in Enum.GetValues<Lens>()){
    Check(current==mode,"U cycle");
    current=Next(mode);
    Check(LocalScan(mode,true),"independent repair overlay");
    Check(LocalScan(mode,false)==(mode is Lens.Services or Lens.Power or Lens.Plumbing),"disabled scan cost");
    foreach(Layer type in new[]{Layer.Hidden,Layer.Wire,Layer.Pipe,Layer.Chute}){
        Layer healthy=mode switch {
            Lens.Services=>type,
            Lens.Power when type==Layer.Wire=>type,
            Lens.Plumbing when type==Layer.Pipe=>type,
            _=>Layer.Hidden
        };
        Check(Classify(mode,false,type,false,false)==healthy,"sensor selection");
        Check(Classify(mode,true,type,false,false)==healthy,"healthy part hidden in repair view");
        Check(Classify(mode,false,type,true,true)==healthy,"Y off");
        Check(Classify(mode,true,type,false,true)==Layer.Damage,"partial wear yellow");
        var fault=type==Layer.Wire ? Layer.BrokenCable : type==Layer.Pipe ? Layer.BrokenPipe : Layer.Damage;
        Check(Classify(mode,true,type,true,false)==fault,"ruptured replacement without HP record");
        Check(Classify(mode,true,type,true,true)==fault,"break takes priority");
    }
}
Check(current==Lens.Clear,"return to clear");
var cells=Sweep();
Check(cells.Length==cells.Distinct().Count(),"one visit per cell");
Check(cells.Length<=13*CellsPerSlice,"bounded refresh");
Check(cells[0]==(0,0,0),"nearest first");
int prior=0;
foreach(var (x,y,z) in cells){
    int distance=x*x+y*y+z*z;
    Check(distance>=prior,"nearby faults prioritized");
    Check(x%2==0 && y%2==0 && z%2==0,"2 m grid");
    prior=distance;
}
Check(Repairs>=64 && Capacity<=192,"reserved repair slots and hard limit");
// Compile the loop before sampling. Keep the test harness and its string
// literals outside the allocation measurement, including on tiered runtimes.
[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
static int ClassifyBatch()
{
    int total=0;
    for(int i=0;i<100000;i++)total+=(int)Classify(Lens.Clear,true,Layer.Pipe,i%2==0,true);
    return total;
}
int expected=50000*((int)Layer.BrokenPipe+(int)Layer.Damage);
Check(ClassifyBatch()==expected,"classification warmup");
long before=GC.GetAllocatedBytesForCurrentThread();
int total=ClassifyBatch();
long allocated=GC.GetAllocatedBytesForCurrentThread()-before;
Check(total==expected && allocated==0,$"allocation-free classification, got {allocated} B");
Console.WriteLine($"{assertions} helmet checks passed. {cells.Length} cells per sweep, {allocated} B for 100,000 classifications.");

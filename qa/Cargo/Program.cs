int tests=0;
void Check(bool ok,string why) { if(!ok)throw new Exception(why); tests++; }
var box=new DynamicThing();
var buyer=new Human();
var s=new MissionState{ Crate=box.ReferenceId };
var job=new MissionControl.Contract();
var deck=MissionLanding.Deck;
var net=new CableNetwork();
for(int n=0;n<2;n++)deck.StructureList.Add(new LandingPadDataPowerConnection{DataCableNetwork=net,LandingPadCenter=deck});
var machine=new VendingMachine{DataCableNetwork=net};
net.DataDeviceList.Add(machine);
net.DataDeviceList.Add(machine);
var plant=new Plant{PrefabName="potato",GetQuantity=10};
for(int i=0;i<10;i++)plant.StackedGeneCollections.Add(new());
var genes=plant.StackedGeneCollections;
var slot=box.Store(plant);
Ingot Iron(float n)=>new(){PrefabName="iron",GetQuantity=n};
var first=Iron(2.25f); box.Store(first);
var last=Iron(4); var vendorSlot=machine.Store(last);
bool Plan()=>MissionCargo.Inspect(s,job,box,buyer);
bool Ship()=>MissionCargo.ReturnSurplus(s,buyer);
void Intact(){
    Check(slot.Get()==plant && plant.GetQuantity==10 && plant.StackedGeneCollections==genes,"crate rollback");
    Check(vendorSlot.Get()==last && last.GetQuantity==4,"vending rollback");
}
machine.Dispensing=2;
Check(!Plan() && s.Note.Contains("3 iron") && !s.Note.Contains("0 potatoes"),"only missing items reported");
machine.Dispensing=-1;
machine.Authorized=false;
Check(!Plan(),"unauthorized vendor");
machine.Authorized=true;
MissionLanding.Clear=false;
Check(Plan() && !Ship(),"blocked drop"); Intact();
MissionLanding.Clear=true;
last.OnResize=()=>throw new Exception("callback after mutation");
Check(Plan() && !Ship(),"throwing vending setter"); Intact();
last.OnResize=()=>machine.IsLocked=true;
Check(Plan() && !Ship(),"locked during split"); Intact(); machine.IsLocked=false;
var unrelated=Iron(10);
last.OnResize=()=>box.Store(unrelated);
Check(Plan() && !Ship(),"unexpected additional item"); Intact();
Check(!unrelated.IsBeingDestroyed && unrelated.ParentSlot.Parent==box,"foreign item preserved");
OnServer.MoveToWorld(unrelated,default,default);
last.OnResize=()=>OnServer.MoveToWorld(first,default,default);
Check(Plan() && !Ship(),"removed whole stack"); Intact();
Check(first.ParentSlot==null && !first.IsBeingDestroyed,"removed item preserved"); box.Store(first);
OnServer.Released=i=>i.GetQuantity=9;
Check(Plan() && !Ship() && plant.GetQuantity==9,"do not mint goods when pre-split count changes");
OnServer.Released=null; plant.GetQuantity=10;
Check(Plan() && Ship(),"normal shipment");
MissionCargo.Consume();
Check(plant.GetQuantity==4 && plant.ParentSlot==null && plant.StackedGeneCollections.Count==4 && plant.StackedGeneCollections[3]==genes[3],"plant split keeps traits");
Check(first.IsBeingDestroyed && !last.IsBeingDestroyed && last.ParentSlot==vendorSlot && last.GetQuantity==1.25f,"exact fractional units");
box.Slots.Clear();machine.Slots.Clear();
var whole=new Stackable{PrefabName="potato",GetQuantity=6};
box.Store(whole);OnServer.Failure=whole;
var metal=Iron(5);machine.Store(metal);
Check(Plan() && Ship(),"whole stacks");
int before=0,after=0;
OnServer.BeforeRemoval=item=>{
    if(item==whole)after++;
    if(item==metal && ++before==1)throw new Exception("transient failure before removal");
};
MissionCargo.Consume();
OnServer.BeforeRemoval=null;
Check(before==2 && after==1,"retry only the unchanged item, never retry a flagged removal");
Check(whole.IsBeingDestroyed && metal.IsBeingDestroyed,"cleanup continues after callback throws");
box.Slots.Clear(); machine.Slots.Clear();
whole=new Stackable{PrefabName="potato",GetQuantity=6};
box.Store(whole);
metal=Iron(5);
var originalSlot=machine.Store(metal);
var replacement=Iron(5);
Check(Plan() && Ship(),"replacement case");
int calls=0;
OnServer.BeforeRemoval=item=>{
    if(item!=metal)return;
    calls++;
    metal.ParentSlot=null;
    OnServer.MoveToSlot(replacement,originalSlot);
    throw new Exception("slot changed during deletion");
};
MissionCargo.Consume();
OnServer.BeforeRemoval=null;
Check(calls==1 && !replacement.IsBeingDestroyed && originalSlot.Get()==replacement,"never delete a replacement stack");
var rng=new Random(105);
for(int i=0;i<500;i++){
    box.Slots.Clear();machine.Slots.Clear();
    var items=new List<Item>();
    for(int k=0;k<6;k++){
        Item stack=k%2==0?new Stackable{PrefabName="potato",GetQuantity=rng.Next(1,8)}:Iron(rng.Next(1,20)*.25f);
        items.Add(stack);
        if(rng.Next(2)==0)box.Store(stack);else machine.Store(stack);
    }
    float Total(string name)=>items.Where(p=>p.PrefabName==name && !p.IsBeingDestroyed).Sum(p=>p.GetQuantity);
    float a=Total("potato"),b=Total("iron");
    bool enough=a>=6 && b>=5;
    Check(Plan()==enough,"manifest availability");
    if(enough) { Check(Ship(),"mixed shipment"); MissionCargo.Consume(); }
    Check(Total("potato")==a-(enough?6:0) && Total("iron")==b-(enough?5:0),"conservation");
}
Console.WriteLine($"{tests} cargo assertions passed");

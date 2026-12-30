using Trading;
using Assets.Scripts.Atmospherics;
void Check(bool b,string note){if(!b)throw new Exception(note);}
var goods=TitanStore.Specials.Append(TradeCatalog.imported).ToArray();
var card=MissionLedger.equipped=new CreditCard{Currency=100000};
var human=new Human();
Check(TitanStore.Resolve(new MissionIntent{Offers=["guard","strip","guardammo"],Counts=[1,1,400],Quote=1130},
     out var defenses) && defenses.Count==6 && defenses.Count(x=>x.Lot.PrefabName==GuardAmmo.Id && x.Count==100)==4,
     "guard + strip with four full guard feeds");
Check(TitanStore.Resolve(new MissionIntent{Offers=["guardammo"],Counts=[25],Quote=30},out var starter) &&
     starter.Single().Count==25,"one guard batch");
var rng=new Random(1387);
for(int i=0;i<20000;i++){
 if(i%21==0)TitanStore.ClearCart();
 var o=goods[rng.Next(goods.Length)];int requested=rng.Next(0,150);
 int expected=Math.Min(TitanStore.Limit(o),requested);
 TitanStore.SetUnits(o,requested);
 Check(TitanStore.Units(o)==expected,"count");
 long total=goods.Sum(g=>(long)Math.Ceiling((decimal)g.Cost*TitanStore.Units(g)/(decimal)g.Quantity));
 int slots=goods.Sum(g=>(int)Math.Ceiling((decimal)TitanStore.Units(g)/TitanStore.StackSize(g)));
 Check(TitanStore.Total==total && TitanStore.Cart.Count==slots && slots<=10,"price/slot mismatch");
 if(total is >0 and <=100000){
  TitanStore.Request(10,card);var q=MissionLink.last;
  Check(TitanStore.Resolve(q,out var lots)&&lots.Count==slots,"resolve");
  foreach(var g in goods)Check(lots.Where(l=>l.Lot==g).Sum(l=>l.Count)==TitanStore.Units(g),"mixed split");
  q.Quote++; Check(!TitanStore.Resolve(q,out _),"tampered price");
  TitanStore.Receive(new StoreReceipt{Order=q.Order,Result=0});
 }
}
Console.WriteLine("PASS 20,000 mixed edits, split quantities, line rounding, rejected quote changes");
foreach(var scenario in new[]{"success","reset","blocked","unequipped","card swap during packing","balance changed","debit throws","buyer gone","dragged","disconnect"}){
 TitanStore.Reset();MissionLanding.Clear=true;TradeCatalog.callback=null;OnServer.created.Clear();human.IsDead=false;
 var client=new Client{ClientId=77};
 card=MissionLedger.equipped=new CreditCard{Currency=1000};
 TitanStore.SetUnits(goods.First(g=>g.Id=="45"),51);TitanStore.SetUnits(TradeCatalog.imported,17);
 Check(TitanStore.Total==428,"line round");
 TitanStore.Request(10,card);var q=MissionLink.last;
 var receipt=StoreFlight.Dispatch(human,client,q,default);
 Check(receipt.Result==1,"inbound");TitanStore.Receive(receipt);
 StoreFlight.Tick(21.99);Check(card.Currency==1000 && OnServer.created.Count==0 && TitanStore.Waiting,"premature cargo");
 switch(scenario){
  case "reset":TitanStore.Reset();break;
  case "blocked":MissionLanding.Clear=false;break;
  case "unequipped":MissionLedger.equipped=null;break;
  case "card swap during packing":TradeCatalog.callback=()=>MissionLedger.equipped=new CreditCard{Currency=500};break;
  case "balance changed":TradeCatalog.callback=()=>card.Currency=500;break;
  case "debit throws":card.Throws=true;break;
  case "buyer gone":human.IsDead=true;break;
  case "dragged":card.IsBeingDragged=true;break;
  case "disconnect":client.state=ClientState.Offline;break;
 }
 StoreFlight.Tick(22);StoreFlight.Tick(22);StoreFlight.Tick(27);StoreFlight.Tick(41);
 bool success=scenario=="success";
 Check(card.Currency==(success?572:scenario=="balance changed"?500:1000),scenario+" debit");
 Check(OnServer.created.Count(t=>!t.IsBeingDestroyed)==(success?5:0),scenario+" cargo");
 Check(TitanStore.Total==(success||scenario=="reset"?0:428) && !TitanStore.Waiting && StoreFlight.Current==null,scenario+" final");
 if(success)Check(StoreFlight.Dispatch(human,client,q,default).Result==0,"duplicate");
 Console.WriteLine("PASS "+scenario);
}
TitanStore.Reset();
foreach(var q in new[]{
 new MissionIntent{Offers=["45","45"],Counts=[1,1],Quote=12},
 new MissionIntent{Offers=["45"],Counts=[0],Quote=6},
 new MissionIntent{Offers=["45"],Counts=[-1],Quote=6},
 new MissionIntent{Offers=["45"],Counts=[501],Quote=3006},
 new MissionIntent{Offers=["45","Metal"],Counts=[500,1],Quote=3008},
 new MissionIntent{Offers=["45"],Counts=[int.MaxValue],Quote=6},
 new MissionIntent{Offers=["45"],Counts=[],Quote=6},
 new MissionIntent{Offers=["45"],Counts=null,Quote=6},
 new MissionIntent{Offers=["unknown"],Counts=[1],Quote=6},
 new MissionIntent{Offers=[null],Counts=[1],Quote=6},
 new MissionIntent{Offers=["storm"],Counts=[3],Quote=126000},
})Check(!TitanStore.Resolve(q,out _),"accepted malformed order");
Check(TitanStore.Resolve(new MissionIntent{Offers=["45"],Counts=[500],Quote=3000},out var full)&&full.Count==10,"full hold");
Console.WriteLine("PASS 11 invalid orders declined and 500 rounds filled all 10 slots");
var cells=goods.Single(g=>g.Id=="arccell");
Check(TitanStore.InitialUnits(cells)==1 && TitanStore.Limit(cells)==50,"cell units/hold");
TitanStore.SetUnits(goods.Single(g=>g.Id=="case"),9);
TitanStore.SetUnits(cells,6);
Check(TitanStore.Units(cells)==5 && TitanStore.Cart.Count==10 && TitanStore.Total==23625,"last slot");
Check(!TitanStore.Resolve(new MissionIntent{Offers=["case","arccell"],Counts=[9,6],Quote=28125},out _),"overfilled hold");
Check(!TitanStore.Resolve(new MissionIntent{Offers=["arccell"],Counts=[5],Quote=4500},out _),"underpriced cells");
Console.WriteLine("PASS five cells in final slot, overfilled and underpriced orders rejected");

foreach(var scenario in new[]{"success","failed child","damaged group","debit throws"}){
 for(int n=1;n<=22;n++){
  if(scenario!="success" && n!=6)continue;
  TitanStore.Reset();OnServer.created.Clear();
  card=MissionLedger.equipped=new CreditCard{Currency=100000};
  TitanStore.SetUnits(cells,n);
  TitanStore.Request(10,card);
  var order=MissionLink.last;
  Check(order.Quote==4500*n && order.Offers.SequenceEqual(["arccell"]) && order.Counts.SequenceEqual([n]),"cell quote");
  Check(TitanStore.Resolve(order,out var lots) && lots.Count==(n+4)/5,"group count");
  for(int i=0;i<lots.Count;i++)Check(lots[i].Count==Math.Min(n-i*5,5),"group size");
  var inbound=StoreFlight.Dispatch(human,new Client{ClientId=77},order,default);
  Check(inbound.Result==StoreReceipt.Inbound,"cell dispatch");
  TitanStore.Receive(inbound);
  AlienArms.FailChild=scenario=="failed child";
  card.Throws=scenario=="debit throws";
  TradeCatalog.callback=()=>{
   // A later item's native callback can invalidate an earlier group
   // while leaving every reference and parent link intact.
   if(scenario=="damaged group" && OnServer.created.Count>2)OnServer.created[2].PrefabName="wrong";
  };
  StoreFlight.Tick(22);StoreFlight.Tick(22);
  bool success=scenario=="success";
  Check(card.Currency==(success?100000-4500*n:100000),"cell debit "+scenario);
  Check(!TitanStore.Waiting && TitanStore.Units(cells)==(success?0:n),"cell receipt "+scenario);
  if(!success){
   Check(OnServer.created.Count==(AlienArms.FailChild?4:7) && OnServer.created.All(t=>t.IsBeingDestroyed),"rollback "+scenario);
   continue;
  }
  var crate=OnServer.created[0];
  Check(OnServer.created.Count==n+1 && OnServer.created.Distinct().Count()==n+1 &&
    OnServer.created.Skip(1).All(t=>!t.IsBeingDestroyed && t.RootParent==crate && t.PrefabName==AlienArms.ArcCell),"cell inventory");
  Check(crate.Slots.Count(s=>s.Get()!=null)==lots.Count,"cell crate slots");
  for(int i=0;i<lots.Count;i++)Check(AlienArms.VerifyArcCells(crate.Slots[i].Get(),lots[i].Count),"cell packing");
 }
 Console.WriteLine("PASS Arc Cell "+(scenario=="success"?"orders from 1 to 22 cells":scenario+" rollback"));
}

var aurora=goods.Single(g=>g.Id=="aurora");
foreach(var scenario in new[]{"success","missing slot","missing tank","loose tank","fill rejected","invalidated atmosphere","debit throws"}){
 TitanStore.Reset();OnServer.created.Clear();GasAction.queued.Clear();
 card=MissionLedger.equipped=new CreditCard{Currency=100000};
 TitanStore.SetUnits(aurora,2);
 TitanStore.Request(10,card);
 var order=MissionLink.last;
 Check(order.Quote==24000 && TitanStore.Resolve(order,out var lots) && lots.Count==2,"jetpack quote");
 var inbound=StoreFlight.Dispatch(human,new Client{ClientId=77},order,default);
 Check(inbound.Result==StoreReceipt.Inbound,"jetpack dispatch");
 TitanStore.Receive(inbound);
 OnServer.RejectTank=scenario=="missing tank";
 OnServer.LooseTank=scenario=="loose tank";
 GasAction.Reject=scenario=="fill rejected";
 card.Throws=scenario=="debit throws";
 TradeCatalog.callback=()=>{
  if(scenario=="missing slot")((Jetpack)OnServer.created.Last()).PropellentSlot=null;
  // Second pack creation breaks the first tank without detaching it.
  if(scenario=="invalidated atmosphere" && OnServer.created.Count==4)
   ((GasCanister)OnServer.created[2]).InternalAtmosphere=null;
 };
 StoreFlight.Tick(22);StoreFlight.Tick(22);
 bool success=scenario=="success";
 Check(card.Currency==(success?76000:100000),"jetpack payment "+scenario);
 Check(!TitanStore.Waiting && TitanStore.Units(aurora)==(success?0:2),"jetpack receipt "+scenario);
 int expected=scenario switch {"missing slot" or "missing tank"=>2,"loose tank" or "fill rejected"=>3,_=>5};
 Check(OnServer.created.Count==expected && OnServer.created.All(t=>t.IsBeingDestroyed!=success),"jetpack inventory "+scenario);
 if(success){
  var crate=OnServer.created[0];
  Check(crate.Slots.Count(s=>!s.IsEmpty())==2 && GasAction.queued.Count==2,"one crate slot and one fill per jetpack");
  foreach(var pack in OnServer.created.OfType<Jetpack>()){
   var tank=pack.PropellentSlot.Get<GasCanister>();
   Check(tank && tank.ParentSlot==pack.PropellentSlot && tank.RootParent==crate &&
     tank.PrefabName=="ItemGasCanisterEmpty" && tank.paint.Name=="ColorGreen","propellant inventory");
   var fill=GasAction.queued.Single(e=>e.Tank==tank).Fill;
   Check(fill.Type==Chemistry.GasType.Nitrogen && fill.Moles==150f && fill.Celsius==20f,"starter nitrogen");
  }
 }
 Console.WriteLine("PASS Aurora "+(success?"two fueled packs":scenario+" rollback"));
}

var scanner=goods.Single(g=>g.Id=="deepscan");
foreach(bool fail in new[]{true,false}){
 TitanStore.Reset();OnServer.created.Clear();TradeCatalog.callback=null;
 card=MissionLedger.equipped=new CreditCard{Currency=100000};
 TitanStore.SetUnits(scanner,2);TitanStore.Request(10,card);
 var order=MissionLink.last;
 Check(order.Quote==2500 && TitanStore.Units(scanner)==1,"one crew scanner per order");
 var inbound=StoreFlight.Dispatch(human,new Client{ClientId=77},order,default);
 Check(inbound.Result==StoreReceipt.Inbound,"scanner delivery");TitanStore.Receive(inbound);
 card.Throws=fail;StoreFlight.Tick(22);StoreFlight.Tick(22);
 Check(ChartSurvey.DeepUnlocked==!fail && card.Currency==(fail?100000:97500),"scanner upgrade with successful payment only");
 if(!fail)Check(!TitanStore.Resolve(order,out _) && TitanStore.Limit(scanner)==0,"scanner already installed");
}
Console.WriteLine("PASS crew scanner price, payment rollback and duplicate refusal");

var flow=goods.Single(g=>g.Id=="flow");
foreach(string scenario in new[]{"success","missing tank","loose tank","fill rejected","swapped","debit throws"}){
 TitanStore.Reset();OnServer.created.Clear();GasAction.queued.Clear();
 card=MissionLedger.equipped=new CreditCard{Currency=100000};
 TitanStore.SetUnits(flow,2);TitanStore.Request(10,card);
 var order=MissionLink.last;
 Check(order.Quote==17000 && TitanStore.Resolve(order,out var lots) && lots.Count==2,"uniform quote");
 var inbound=StoreFlight.Dispatch(human,new Client{ClientId=77},order,default);
 Check(inbound.Result==StoreReceipt.Inbound,"uniform shipment");TitanStore.Receive(inbound);
 OnServer.RejectTank=scenario=="missing tank";OnServer.LooseTank=scenario=="loose tank";
 GasAction.Reject=scenario=="fill rejected";card.Throws=scenario=="debit throws";
 TradeCatalog.callback=()=>{
  if(scenario!="swapped" || OnServer.created.Count!=5)return;
  var first=OnServer.created[1];
  var l=first.Slots[^2];var r=first.Slots[^1];
  (l.content,r.content)=(r.content,l.content);
  l.content.ParentSlot=l;r.content.ParentSlot=r;
 };
 StoreFlight.Tick(22);StoreFlight.Tick(22);
 bool success=scenario=="success";
 Check(card.Currency==(success?83000:100000) && !TitanStore.Waiting &&
   TitanStore.Units(flow)==(success?0:2),"uniform debit "+scenario);
 Check(OnServer.created.All(c=>c.IsBeingDestroyed!=success),"uniform rollback "+scenario);
 if(success){
  var crate=OnServer.created[0];
  Check(OnServer.created.Count==7 && crate.Slots.Count(t=>!t.IsEmpty())==2 &&
     GasAction.queued.Count==2,"two uniforms with private water supplies");
  foreach(var uniform in OnServer.created.OfType<Assets.Scripts.Objects.Clothing.Uniform>()){
   var clean=uniform.Slots[^2].Get<GasCanister>();var waste=uniform.Slots[^1].Get<GasCanister>();
   Check(clean!=waste && clean.RootParent==crate && waste.RootParent==crate &&
     clean.PrefabName=="ItemLiquidCanisterEmpty" && waste.PrefabName==clean.PrefabName &&
     clean.paint.Name=="ColorBlue" && waste.paint.Name=="ColorOrange","clean/waste assignment");
   var fill=GasAction.queued.Single(a=>a.Tank==clean).Fill;
   Check(fill.Type==Chemistry.GasType.Water && fill.Celsius==20f && fill.Litres==12f,"clean water only");
  }
 }
 Console.WriteLine("PASS Aurora Flow "+scenario);
}

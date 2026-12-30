namespace KrakenMare;

internal static partial class Rescue
{
    private static void TestBandages()
    {
        var (patient,user)=Begin();
        var ui=new InventoryManager();
        var roll=new Stackable{PrefabName=BandageId,ReferenceId=201,ParentSlot=user.LeftHandSlot};
        ConfigureBandage(roll);
        Check(roll.MaxQuantity==5 && roll.SlotType==Slot.Class.Tool && roll.DeleteOnDestroyed,"five per tool slot");
        var tape=new DuctTape{PrefabName="ItemDuctTape"};
        var tiers=new Dictionary<MachineTier,List<DynamicThing>>{{MachineTier.TierOne,[tape,roll]}};
        FilterBandages(tiers);
        Check(tiers[MachineTier.TierOne].Count==2,"Titan Tool Printer entry");
        int output=1;
        PrintBandages(roll,ref output);
        Check(output==2 && roll.CreatedReagentMixture.Cost.silicon*output==1,"one silicon per pair");
        output=1;
        PrintBandages(tape,ref output);
        Check(output==1,"stock tape yield unchanged");
        WorldManager.CurrentWorldId="Mars";
        FilterBandages(tiers);
        PrintBandages(roll,ref output);
        Check(tiers[MachineTier.TierOne].Single()==tape && output==1,"only Titan");
        WorldManager.CurrentWorldId=Titan.Deep;
        roll.ParentSlot.Item=roll;
        roll.Quantity=5;
        InventoryManager.ActiveHandSlot=user.LeftHandSlot;
        var d=user.DamageState;
        d.MaxDamage=200;
        Thing.DelayedActionInstance Preview()
        {
            Thing.DelayedActionInstance result=null;
            Check(!Wrap(roll,false,ref result),"intercept bandage");
            return result;
        }
        void FinishHold(float ratio=1)
        {
            ui.LastCompletedRatio=ratio;
            Check(!FinishWrap(ui),"handled just the bandage hold");
        }
        Thing.DelayedActionInstance original=null;
        Check(Wrap(tape,false,ref original) && FinishWrap(ui),"stock tape handling unchanged");
        Check(Preview()==null && roll.Quantity==5,"full health");
        d.Brute=32; d.Burn=41; d.Toxic=2; d.Stun=5;
        var action=Preview();
        Check(action.Duration==1.5f && action.ActionSoundHash==DuctTape.DuctTapeUsingHash &&
              action.ActionCompleteSoundHash==DuctTape.DuctTapeFinishedHash && d.Total==75,"native hold preview");
        FinishHold(.99f);
        Check(d.Total==75 && roll.Quantity==5,"cancelled");
        Preview();
        InventoryManager.ActiveHandSlot=user.RightHandSlot;
        FinishHold();
        InventoryManager.ActiveHandSlot=user.LeftHandSlot;
        Check(d.Total==75 && roll.Quantity==5,"hand swap");
        Preview();
        FinishHold();
        Check(d.Total==25 && d.Brute==0 && d.Burn==23 && d.Stun==5 && roll.Quantity==4,"one 25 HUD point budget");
        Check(FinishWrap(ui) && roll.Quantity==4 && d.Total==25,"duplicate callback");
        Preview();
        FinishHold();
        Check(d.Total==0 && roll.Quantity==3 && d.Stun==5,"cap at full without touching stun");
        d.Brute=50;
        Preview();
        d.Brute=0;
        FinishHold();
        Check(roll.Quantity==3,"healed by another effect mid-hold");
        d.Brute=50;
        Preview();
        user.State=EntityState.Unconscious;
        FinishHold();
        Check(roll.Quantity==3 && d.Total==50 && Preview()==null,"knockout cancels treatment");
        user.State=EntityState.Alive;
        d.MaxDamage=100;
        d.Brute=0;d.Oxygen=24;d.Toxic=1;d.Hydration=1;d.Starvation=2;d.Radiation=2;d.Decay=3;
        Preview();
        FinishHold();
        Check(roll.Quantity==2 && d.Total==8 && d.Oxygen==8,"other channels with different maximum");
        user.OrganBrain.DamageState.Defend=true;
        Preview();
        FinishHold();
        Check(roll.Quantity==2 && d.Total==8,"no health restored costs no bandage");
        user.OrganBrain.DamageState.Defend=false;
        d.Oxygen=0;d.Brute=87;
        user.LeftHandSlot.Item=null;
        roll.ParentSlot=InventoryManager.ActiveHandSlot=user.RightHandSlot;
        roll.ParentSlot.Item=roll;
        roll.Quantity=5;
        NetworkManager.IsClient=true;
        GameManager.RunSimulation=false;
        Preview();
        var packet=wrapping;
        FinishHold();
        Check(d.Total==87 && roll.Quantity==5,"client cannot spend locally");
        using var stream=new MemoryStream();
        packet.Serialize(new RocketBinaryWriter(stream));
        stream.Position=0;
        var replay=new BandageRequest();
        replay.Deserialize(new RocketBinaryReader(stream));
        Check(stream.Position==stream.Length && !replay.Left && replay.Deep && replay.Quantity==5,"wire format");
        replay.Process(20);
        NetworkManager.IsClient=false;
        GameManager.RunSimulation=true;
        user.IsLocalPlayer=false;
        Tick(false);
        Check(d.Total==62 && roll.Quantity==4 && patient.State==EntityState.Unconscious,"right-handed multiplayer 5 to 4 with replay");
        replay.Quantity=4;
        replay.Process(999);
        Tick(false);
        Check(roll.Quantity==4,"stranger cannot spend another player's supplies");
        replay.Process(20);
        roll.ReferenceId++;
        Tick(false);
        Check(roll.Quantity==4,"replacement stack protected");
        roll.ReferenceId--;
        replay.Process(20);
        Reset();
        Tick(false);
        Check(roll.Quantity==4,"queued use cleared on reset");
        Expeditions.Known=1<<3;
        roll.Quantity=2; replay.Quantity=2;
        replay.Process(20);
        Tick(false);
        Check(d.Total==22 && roll.Quantity==1,"regenerative study heals 40 percent");
        Expeditions.Known=0;
        d.Brute=62;
        roll.Quantity=1; replay.Quantity=1;
        replay.Process(20);
        Tick(false);
        Check(d.Total==37 && roll.Quantity==0 && roll.IsBeingDestroyed,"final use removes roll");
        WorldManager.CurrentWorldId="KrakenMare";
        Console.WriteLine("PASS bandages, printer cost, five-stack limit, self-use, cancellation, HUD healing, multiplayer, replay and depletion");
    }
}

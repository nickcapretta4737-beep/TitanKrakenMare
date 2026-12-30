using UnityEngine;
namespace KrakenMare;

internal static partial class AlienDirector
{
    private static void CheckHarvest(Human user,Func<XmlSaveLoad.WorldData> save,Action<XmlSaveLoad.WorldData> reload)
    {
        var other=new Human{ReferenceId=user.ReferenceId+1};
        reload(PreviousRoster(9));
        Expect(!Harvest(animals[0].Serial,user),"upgraded paid corpse cannot be harvested");
        reload(save());
        Expect(!Harvest(animals[0].Serial,user),"resaving an older body cannot enable a second payout");
        Expect(!Harvest(animals[1].Serial,user),"a live hunter cannot be harvested");

        // Exercise a survey visitor, a regular pack member and a summoned heavy.
        foreach(var (kind,slot,quantity) in new[]{
            (AlienRules.Stalker,AlienRules.Capacity,2),
            (AlienRules.Mantis,2,3),
            (AlienRules.Burrower,AlienRules.PackWidth,5),
            (AlienRules.Flyer,AlienRules.FlyerSlot,10)})
        {
            user.LeftHandSlot=new Slot{Item=kind==0 || kind==2 ? new Stackable() : null};
            user.RightHandSlot=new Slot{Item=kind==1 || kind==2 ? new Stackable() : null};
            Array.Clear(animals);
            ResetSiege();
            AlienLink.Removals.Clear();
            AlienCalls.LastCleared=-1;
            var h=animals[slot]=new AlienHunter(kind,NextSerial(),new(7,21,13),new(0,0,1),previous-10,slot)
                { Health=AlienRules.Health(kind) };
            int serial=h.Serial, initial=OnServer.Drops, attempts=OnServer.Attempts;
            var visual=models[slot]=new AlienVisuals();
            WoundHunter(h,h.Feet,Vector3.up,false,100f,user.ReferenceId);
            Expect(h is { Health:0, Death:>0 and <1, CorpseState:1 } && !Harvest(serial,user),
                "first death frame must finish collapsing before grinding");
            h.Death=1;
            double death=h.Died, cooldown=nextHunt;
            previous=death-.01;
            Expect(!Harvest(serial,user),"rewound clock cannot harvest a future kill");
            previous=death+AlienRules.BodyLifetime;
            Expect(!Harvest(serial,user),"exactly three minutes is too late even before the next cleanup tick");
            previous=death+AlienRules.BodyLifetime-.01;
            Expect(!Harvest(0,user) && !Harvest(serial+1,user) && !Harvest(serial,null) &&
                !Harvest(serial,new Human{IsDead=true}),"reject unassigned serials and absent or dead operators");
            NetworkManager.IsClient=true;
            Expect(!Harvest(serial,user),"clients cannot award their own loot");
            NetworkManager.IsClient=false;
            GameManager.RunSimulation=false;
            Expect(!Harvest(serial,user),"only an active simulation can process a claim");
            GameManager.RunSimulation=true;
            Prefab.Missing=true;
            Expect(!Harvest(serial,user),"missing material prefab leaves the remains available");
            Prefab.Missing=false;
            Expect(OnServer.Attempts==attempts && OnServer.Drops==initial && h.CorpseState==1,
                "invalid requests never reach item creation");

            OnServer.Fail=true;
            Expect(!Harvest(serial,user) && h.CorpseState==1,"failed stack placement releases the reservation");
            OnServer.Fail=false;
            OnServer.DuringCreate=()=>throw new InvalidOperationException("simulated spawn failure");
            bool threw=false;
            try{Harvest(serial,user);}
            catch(InvalidOperationException){threw=true;}
            Expect(threw && h.CorpseState==1 && OnServer.Drops==initial,"exception during placement releases the reservation");
            Expect(!visual.Disposed && AlienLink.Removals.Count==0 && AlienCalls.LastCleared==-1,
                "failed attempts keep the body visible to host and peers");

            bool duplicate=true;
            OnServer.DuringCreate=()=>duplicate=Harvest(serial,other);
            Expect(Harvest(serial,user) && !duplicate,"last instant before expiry allows one operator even during a callback");
            Expect(!Harvest(serial,other) && OnServer.Attempts==attempts+3 && OnServer.Drops==initial+quantity,
                "repeat grinder requests cannot duplicate species loot");
            Expect(kind switch {
                0=>user.RightHandSlot.Item?.Quantity==quantity,
                2=>user.LeftHandSlot.Item?.Quantity==0 && user.RightHandSlot.Item?.Quantity==0,
                _=>user.LeftHandSlot.Item?.Quantity==quantity
            },"free hand receives one complete stack, occupied hands are untouched");
            Expect((OnServer.LastPosition-h.Feet-Vector3.up*.4f).sqrMagnitude<.000001f,
                "material appears at the harvested body");
            Expect(visual.Disposed && models[slot]==null && AlienCalls.LastCleared==slot &&
                AlienLink.Removals.Count==1 && AlienLink.Removals[0]==(slot,null),
                "one explicit network removal and local view cleanup");
            Expect(animals[slot]==h && h.CorpseState==2 && h.Died==death && nextHunt==cooldown,
                "harvest retains slot and death time without changing spawn cooldown");
            reload(save());
            var restored=animals[slot];
            Expect(restored is {CorpseState:2,Health:0} && restored.Serial!=serial &&
                !Harvest(serial,user) && !Harvest(restored.Serial,other) && OnServer.Drops==initial+quantity &&
                AlienLink.Removals.Count==1,"reloading a successful harvest cannot repeat payout or removal");
        }
        CheckHeldOrganics(user,other);
    }

    private static void CheckHeldOrganics(Human user,Human other)
    {
        Expect(AlienRules.OrganicStackLimit==50,"alien material stacks to 50");
        static Stackable Tissue(int count)=>new(){PrefabName=AlienRules.Organics,Quantity=count};
        AlienHunter Body(int kind=AlienRules.Flyer)
        {
            Array.Clear(animals);
            AlienLink.Removals.Clear();
            OnServer.LastCreated=null;
            int slot=kind==AlienRules.Flyer ? AlienRules.FlyerSlot : kind==AlienRules.Burrower ? AlienRules.PackWidth : 0;
            return animals[slot]=new AlienHunter(kind,NextSerial(),new(7,21,13),new(0,0,1),previous-10,slot)
                {Health=0,Death=1,Died=previous-5,CorpseState=1};
        }

        // Both grips, every yield and every fill level, including exact fits.
        var grinder=new Stackable{PrefabName="ItemAngleGrinder",Quantity=1};
        foreach(var (kind,yieldCount) in new[]{(AlienRules.Stalker,2),(AlienRules.Mantis,3),
            (AlienRules.Burrower,5),(AlienRules.Flyer,10)})
        foreach(bool left in new[]{false,true})
        for(int start=1;start<=50;start++)
        {
            var h=Body(kind);
            var held=Tissue(start);
            var hand=new Slot{Item=held};
            var tool=new Slot{Item=grinder};
            user.LeftHandSlot=left ? hand : tool;
            user.RightHandSlot=left ? tool : hand;
            int initial=OnServer.Drops,attempts=OnServer.Attempts,overflow=Math.Max(0,start+yieldCount-50);
            string label=$"kind {kind}, left {left}, starting at {start}";
            Expect(Harvest(h.Serial,user) && hand.Item==held && held.Quantity==Math.Min(50,start+yieldCount) &&
                tool.Item==grinder && grinder.Quantity==1,"top up only the held material, "+label);
            Expect(OnServer.Attempts==attempts+(overflow>0 ? 1 : 0) &&
                (overflow==0 || start==50 || OnServer.LastCreated?.Quantity==overflow),
                "create only the excess near the body, "+label);
            Expect(!Harvest(h.Serial,other) && OnServer.Drops==initial+yieldCount &&
                AlienLink.Removals.Count==1,"single payout and cleanup, "+label);
        }

        user.LeftHandSlot=new Slot();
        var stack=Tissue(17);
        user.RightHandSlot=new Slot{Item=stack};
        var body=Body();
        bool rejected=false;
        stack.DuringSetQuantity=()=>rejected=!Harvest(body.Serial,other);
        Expect(Harvest(body.Serial,user) && rejected && stack.Quantity==27 && user.LeftHandSlot.IsEmpty(),
            "fill the held stack before an empty hand and reject a simultaneous claim");
        stack.Quantity=47;
        Expect(Harvest(Body().Serial,user) && stack.Quantity==50 &&
            user.LeftHandSlot.Item is {PrefabName:AlienRules.Organics,Quantity:7},"free hand takes only the excess");

        user.LeftHandSlot=new Slot{Item=grinder};
        var dragged=Tissue(9);
        dragged.IsBeingDragged=true;
        var disappearing=Tissue(9);
        disappearing.IsBeingDestroyed=true;
        foreach(var unavailable in new[]{new Slot{Item=Tissue(9),IsLocked=true},
            new Slot{Item=new Stackable{Quantity=9}},new Slot{Item=dragged},new Slot{Item=disappearing}})
        {
            var item=unavailable.Item;
            user.RightHandSlot=unavailable;
            int before=OnServer.Drops;
            Expect(Harvest(Body().Serial,user) && unavailable.Item==item && item.Quantity==9 &&
                OnServer.Drops==before+10,"leave locked, unrelated, dragged and disappearing stacks untouched");
        }

        stack=Tissue(49);
        user.RightHandSlot=new Slot{Item=stack};
        body=Body();
        int prior=OnServer.Drops;
        OnServer.Fail=true;
        Expect(!Harvest(body.Serial,user) && stack.Quantity==49 && OnServer.Drops==prior &&
            body.CorpseState==1,"failed overflow creation cannot partially pay the player");
        OnServer.Fail=false;
        var replacement=Tissue(2);
        OnServer.DuringCreate=()=>user.RightHandSlot.Item=replacement;
        Expect(Harvest(body.Serial,user) && stack.Quantity==49 && replacement.Quantity==2 &&
            OnServer.LastCreated?.Quantity==10 && OnServer.Drops==prior+10 && !Harvest(body.Serial,user),
            "if the hand changes during creation leave the whole award at the body exactly once");

        // Other slot callbacks can also change the count in place. Keep the
        // reserved drop nonempty and conserve the complete ten-unit yield.
        foreach(int changed in new[]{33,48,50})
        {
            stack=Tissue(47);
            user.RightHandSlot.Item=stack;
            OnServer.DuringCreate=()=>stack.Quantity=changed;
            Expect(Harvest(Body().Serial,user) && stack.Quantity<=50 &&
                OnServer.LastCreated is {Quantity:>0} drop && stack.Quantity+drop.Quantity==changed+10,
                "conserve harvest across an in-place inventory change to "+changed);
        }
    }
}

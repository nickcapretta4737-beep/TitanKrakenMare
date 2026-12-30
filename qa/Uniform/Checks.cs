using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Entities;
using HarmonyLib;
using LaunchPadBooster.Networking;
using UI;
using UnityEngine;
using Bath=KrakenMare.AuroraBathroom;

namespace KrakenMare;

internal static partial class AuroraUniform
{
    private const long Sender=87;
    private static int tests;
    private static Human human;
    private static Uniform uniform;
    private static Interactable button;
    private static Slot water,waste;
    private static Client peer;

    private static void Check(bool ok,string name)
    {
        if(!ok)throw new Exception(name);
        tests++;
    }
    private static void Setup(string world="KrakenMareDeep")
    {
        Reset();
        Wire.Requests.Clear();
        Wire.Replies.Clear();
        AlertMessage.Messages.Clear();
        Thing.Registry.Clear();
        Client.Clients.Clear();
        WorldManager.CurrentWorldId=world;
        WorldManager.Seed=-30201;
        WorldManager.IsGamePaused=false;
        GameManager.RunSimulation=GameManager.IsMainThread=true;
        GameManager.GameState=GameState.Running;
        Time.unscaledTime=32;
        NetworkManager.IsClient=NetworkManager.IsServer=false;
        AlienLink.Host=52;
        peer=Client.Clients[Sender]=new(){ClientId=1789,state=ClientState.Ready};
        human=InventoryManager.ParentHuman=new(){ReferenceId=9000000001,OwnerClientId=peer.ClientId,IsLocalPlayer=true};
        Thing.Registry[human.ReferenceId]=human;
        uniform=new Uniform{PrefabName=Id,ReferenceId=9000000002};
        human.UniformSlot.Put(uniform);
        uniform.Slots.Add(new Slot{Type=Slot.Class.None,Parent=uniform});
        uniform.Slots.Add(new Slot{Type=Slot.Class.CreditCard,Parent=uniform});
        Configure(uniform);
        button=uniform.Interactables.Last();
        water=uniform.Slots[^2];waste=uniform.Slots[^1];
        water.Put(new Item{ReferenceId=9000000003});waste.Put(new Item{ReferenceId=9000000004});
    }
    private static void Layout()
    {
        var garment=new Uniform{PrefabName=Id};
        var nativeButton=new Interactable{Parent=garment,Action=InteractableType.Button2};
        garment.Interactables.Add(nativeButton);
        var original=new[]{Slot.Class.None,Slot.Class.None,Slot.Class.AccessCard,Slot.Class.CreditCard}
            .Select(t=>new Slot{Parent=garment,Type=t}).ToArray();
        garment.Slots.AddRange(original);
        var card=new Item{ReferenceId=110};
        original[3].Put(card);
        Configure(garment);
        Check(garment.Slots.Count==6 && original.SequenceEqual(garment.Slots.Take(4)) &&
            garment.Slots[3].Get()==card,"pockets and cards");
        Check(garment.Interactables.Count==2 && garment.Interactables[0]==nativeButton,"original interactions");
        var key=garment.Interactables[1];
        Check(key.Parent==garment && key.Action==InteractableType.Button1 && key.CanKeyInteract &&
            key.StringKey=="KrakenToilet" && key.StringHash==Animator.StringToHash(key.StringKey),"button identity");
        for(int i=4;i<6;i++){
            var tank=garment.Slots[i];
            Check(tank.Type==Slot.Class.LiquidCanister && tank.Parent==garment && tank.Get()==null &&
                tank.SpecificTypePrefabHashes.Length==0 && tank.IsInteractable && tank.IsSwappable &&
                tank.AllowDragging && tank.HidesOccupant && (int)tank.Action==(int)InteractableType.Slot1+i,
                "empty liquid slot");
            Check(tank.StringKey==(i==4?"KrakenClean":"KrakenDirty") &&
                tank.StringHash==Animator.StringToHash(tank.StringKey),"canister label and order");
        }
    }
    private static void Life()
    {
        Check(!Worn(null),"no wearer");
        foreach(string world in new[]{"KrakenMare",Titan.Deep}){
            Setup(world);
            Check(Worn(human),"worn without powered suit");
            human.Hygiene=.12f;
            Equipped(human);
            Check(human.Hygiene==1.5f && human.HygieneWrites==2,"equip reaches shower bonus");
            human.Hygiene=.85f;
            Check(!Maintain(human) && human.Hygiene==1.5f,"life tick maintains bonus");
            for(int i=0;i<500;i++)Maintain(human);
            Check(human.HygieneWrites==4,"no redundant flags");
            float rate=-1;
            Check(!Rate(human,ref rate) && rate==0,"no hygiene penalty");
            var sb=new StringBuilder("Vitals\n");StringBuilder details=null;
            string status=null;
            Check(!Explain(human,sb,ref details) && sb==details && sb.ToString().StartsWith("Vitals\n") &&
                !Status(ref status) && status.Contains("150%") && sb.ToString().Contains(status),"tooltips");
            foreach(float heat in new[]{0,.01f,.1f,.25f,1f,300f})
                Check(Cooled(heat,human)==Math.Min(.1f,heat),"thirst heat supplement only");
            GameManager.RunSimulation=false;
            NetworkManager.IsClient=true;
            human.Hygiene=.51f;
            Equipped(human);
            Check(!Maintain(human) && human.Hygiene==.51f && human.HygieneWrites==5,"no client writes");
        }
        foreach(Action change in new Action[]{
            ()=>WorldManager.CurrentWorldId="Mars", ()=>human.IsDead=true, ()=>human.IsCursor=true,
            ()=>human.IsBeingDestroyed=true, ()=>human.IsArtificial=true, ()=>human.Destroyed=true,
            ()=>uniform.IsBroken=true, ()=>uniform.IsCursor=true, ()=>uniform.IsBeingDestroyed=true,
            ()=>uniform.Destroyed=true, ()=>uniform.ParentSlot=null, ()=>uniform.PrefabName="UniformOrangeJumpSuit",
            ()=>human.UniformSlot.Put(null), ()=>human.UniformSlot=null, ()=>human.UniformSlot.Put(new Item{PrefabName=Id})
        }){
            Setup();change();
            float rate=.6f;string status="old";StringBuilder details=null;
            Equipped(human);
            Check(!Worn(human) && Maintain(human) && Rate(human,ref rate) && rate==.6f &&
                human.HygieneWrites==0 && Cooled(.7f,human)==.7f,"ordinary survival left alone");
            Check(Explain(human,new(),ref details) && details==null && Status(ref status) &&
                status=="old","ordinary tooltips");
        }
    }

    private static void HeatHook()
    {
        Setup();
        var max=typeof(Mathf).GetMethod("Max",new[]{typeof(float),typeof(float)});
        var sequence=new CodeInstruction[]{
            new(OpCodes.Ldc_R4,1f),new(OpCodes.Ldc_R4,.1f),new(OpCodes.Ldarg_1),
            new(OpCodes.Call,max),new(OpCodes.Add),new(OpCodes.Ret)
        };
        var patched=Coolant(sequence).ToArray();
        Check(patched.Length==8 && patched[3].Calls(max) && patched[4].opcode==OpCodes.Ldarg_0 &&
            patched[5].Calls(typeof(AuroraUniform).GetMethod("Cooled",BindingFlags.Static|BindingFlags.NonPublic)),
            "one modifier injected after max");
        var method=new DynamicMethod("Dehydration",typeof(float),new[]{typeof(Human),typeof(float)},typeof(AuroraUniform));
        var il=method.GetILGenerator();
        foreach(var op in patched){
            if(op.operand is float f)il.Emit(op.opcode,f);
            else if(op.operand is MethodInfo call)il.Emit(op.opcode,call);
            else il.Emit(op.opcode);
        }
        var scale=method.CreateDelegate<Func<Human,float,float>>();
        Check(scale(human,.2f)==1.1f && scale(human,-1)==1.1f && scale(new Human(),.2f)==1.2f,
            "executable IL keeps base thirst and native minimum");
        foreach(var bad in new[]{sequence.Skip(4).ToArray(),sequence.Concat(sequence).ToArray()})
            Check(Coolant(bad).SequenceEqual(bad),"fallback for native IL changes");
        Check(Debug.Warnings==2,"heat hook warnings");
    }

    private static void Controls()
    {
        Setup();
        foreach(var other in new Interactable[]{null,new(){Parent=uniform,Action=InteractableType.Button2},
                new(){Parent=new Uniform(),Action=InteractableType.Button1},
                new(){Parent=new Item{PrefabName=Id},Action=InteractableType.Button1}}){
            Thing.DelayedActionInstance original=null;
            Check(Preview(other,ref original) && original==null && Press(other),"ordinary interactions unaffected");
        }
        for(int i=0;i<25;i++){
            Thing.DelayedActionInstance result=null;
            Check(!Preview(button,ref result) && result.Success && result.ActionMessage=="Use toilet",
                "hover feedback");
        }
        Check(Bath.Calls==0 && Wire.Requests.Count==0 && AlertMessage.Messages.Count==0,"hover cannot flush");
        Check(!Press(button) && Bath.Calls==1 && Bath.User==human && Bath.Clean==water && Bath.Dirty==waste,
            "local use by wearer");
        Bath.Finish("Done");
        Check(AlertMessage.Messages.Single().EndsWith("Done"),"local feedback");
        Check(!Press(button) && Bath.Calls==1,"ignore second press");
        Time.unscaledTime+=1;
        Bath.Failure="No space";
        Check(!Press(button) && Bath.Calls==2 && AlertMessage.Messages.Last().EndsWith("No space"),"retry after delay");
        foreach(Action change in new Action[]{
            ()=>human.IsLocalPlayer=false,()=>InventoryManager.ParentHuman=null,()=>WorldManager.IsGamePaused=true,
            ()=>human.UniformSlot.Put(new Uniform{PrefabName=Id}),()=>water.Put(null),()=>waste.Put(null),
            ()=>uniform.Slots.Clear(),()=>human.IsSleeping=true,()=>human.State=EntityState.Unconscious,
            ()=>human.IsUnresponsive=true,()=>uniform.IsBroken=true
        }){
            Setup();change();
            Check(!Press(button) && Bath.Calls==0 && Wire.Requests.Count==0,"ineligible local use");
        }
    }

    private static AuroraFlush Request()
    {
        NetworkManager.IsClient=true;
        GameManager.RunSimulation=false;
        Check(!Press(button) && Wire.Requests.Count==1 && Bath.Calls==0,"client forwards once");
        var packet=Wire.Requests.Single();
        Check(packet.Feedback==null && packet.Seed==WorldManager.Seed && packet.Deep==(WorldManager.CurrentWorldId==Titan.Deep)
            && packet.Body==human.ReferenceId && packet.Uniform==uniform.ReferenceId &&
            packet.Clean==water.Get().ReferenceId && packet.Dirty==waste.Get().ReferenceId,"wire identity");
        NetworkManager.IsClient=false;
        NetworkManager.IsServer=GameManager.RunSimulation=true;
        human.IsLocalPlayer=false;
        return packet;
    }
    private static void Remote()
    {
        foreach(string world in new[]{"KrakenMare",Titan.Deep}){
            Setup(world);
            var packet=Request();
            packet.Process(Sender);
            Check(Bath.Calls==0,"network thread does no work");
            Receive();
            Check(Bath.Calls==1 && Bath.User==human && Bath.Clean==water && Bath.Dirty==waste,"remote host use");
            Bath.Finish("Completed");
            var (target,reply)=Wire.Replies.Single();
            Check(target==peer && reply.Feedback=="Completed","reply to correct client");
            GameManager.RunSimulation=NetworkManager.IsServer=false;
            human.IsLocalPlayer=NetworkManager.IsClient=true;
            foreach(long sender in new[]{-1,Sender,AlienLink.Host}){
                reply.Copy().Process(sender);
                Receive();
            }
            Check(AlertMessage.Messages.Single().EndsWith("Completed"),"only trusted feedback");
            foreach(Action<AuroraFlush> corrupt in new Action<AuroraFlush>[]{
                p=>p.Body++,p=>p.Uniform++,p=>p.Feedback=new string('x',201),p=>p.Seed++,p=>p.Deep=!p.Deep}){
                var bad=reply.Copy();corrupt(bad);bad.Process(AlienLink.Host);Receive();
            }
            Check(AlertMessage.Messages.Count==1,"reject stale or invalid replies");
        }
        foreach(Action<AuroraFlush> change in new Action<AuroraFlush>[]{
            p=>p.Seed++,p=>p.Deep=!p.Deep,p=>p.Body++,p=>p.Body=0,p=>p.Uniform++,p=>p.Clean=0,p=>p.Dirty=0,
            p=>p.Feedback="forged",p=>peer.IsHost=true,p=>peer.state=ClientState.Loading,p=>Client.Clients.Clear(),
            p=>human.OwnerClientId++,p=>Thing.Registry.Clear(),p=>human.UniformSlot.Put(null),p=>human.IsSleeping=true,
            p=>human.IsUnresponsive=true,p=>human.State=EntityState.Dead,p=>uniform.IsBroken=true,p=>uniform.Slots.Clear(),
            p=>NetworkManager.IsClient=true,p=>NetworkManager.IsServer=false,p=>GameManager.RunSimulation=false,
            p=>GameManager.IsMainThread=false,p=>WorldManager.IsGamePaused=true,p=>GameManager.GameState=GameState.Loading,
            p=>WorldManager.CurrentWorldId="Europa"
        }){
            Setup();
            var packet=Request();change(packet);
            packet.Process(Sender);Receive();
            Check(Bath.Calls==0 && Wire.Replies.Count==0,"host validation");
        }
        foreach(bool clean in new[]{true,false}){
            Setup();var packet=Request();packet.Process(Sender);
            (clean?water:waste).Put(new Item{ReferenceId=22});
            Receive();
            Check(Bath.Calls==0 && Wire.Replies.Single().reply.Feedback.Contains("canisters changed"),"swapped canister");
        }
        Setup();Request().Process(Sender);Receive();
        human.OwnerClientId++;Bath.Finish("Old user");
        Check(Wire.Replies.Count==0,"late result after ownership change");
        Setup();var repeated=Request();
        for(int i=0;i<40;i++)repeated.Copy().Process(Sender);
        Receive();Check(Bath.Calls==4,"four requests at most per tick");
        for(int i=0;i<10;i++)Receive();
        Check(Bath.Calls==32,"inbox capacity");
        repeated.Process(Sender);Reset();Receive();
        Check(Bath.Calls==0,"reset drops pending requests");
    }
    private static long HotLoop()
    {
        long before=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<10000;i++){
            Maintain(human);Receive();
            if(Cooled(.2f,human)!=.1f)throw new InvalidOperationException();
        }
        return GC.GetAllocatedBytesForCurrentThread()-before;
    }
    public static void Main()
    {
        NativeContracts.Verify();
        Layout();Life();HeatHook();Controls();Remote();
        Setup();Equipped(human);HotLoop();
        long bytes=HotLoop();
        Check(bytes==0,$"hot hook allocations {bytes}");
        Console.WriteLine($"PASS {tests} Aurora uniform checks, native hook targets, cooling IL, slots, life ticks, hover, click, MP routing, {bytes} B in 10k idle loops.");
    }
}

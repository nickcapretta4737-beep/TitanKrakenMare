using UnityEngine;
namespace KrakenMare;

internal static partial class AlienDirector
{
    // Construct the old payload independently of the current writer. Both
    // versions paid for the first carcass before this save was captured.
    private static XmlSaveLoad.WorldData PreviousRoster(int version)
    {
        var data=new XmlSaveLoad.WorldData();
        using var buffer=new MemoryStream();
        using var w=new BinaryWriter(buffer);
        w.Write(WorldManager.Seed);
        w.Write(1600d);
        w.Write(1);
        w.Write(130d);
        w.Write(12);
        w.Write(false);
        if(version>=9){
            w.Write((byte)0);
            w.Write((byte)5); // Member two had already expired.
        }
        for(int i=0;i<12;i++){
            bool present=i<2 || (version==8 && i==2);
            w.Write(present);
            if(!present)continue;
            w.Write(AlienRules.Mantis); w.Write(i==0 ? 0 : 100); w.Write(false);
            w.Write((float)i); w.Write(0f); w.Write(0f);
            w.Write(0f); w.Write(1f);
            w.Write(0f); w.Write(42d); w.Write(0d);
            if(version==10)w.Write((byte)(i==0?1:0));
        }
        w.Write(81L); w.Write((byte)3);
        w.Flush();
        data.Carrier.LogicStack=$"TITAN-FAUNA-{version}/"+Convert.ToBase64String(buffer.ToArray());
        return data;
    }

    private static void CheckSiege(Human target)
    {
        const long player=35;
        var far=new Vector3(0,0,250);
        void Pack(int kind)
        {
            Withdrawing=false;
            ResetSiege();
            Array.Clear(animals);
            AlienLink.Sent=null;
            Titan.SurfaceTime+=300;
            for(int i=0;i<AlienRules.PackSize(kind);i++)
                animals[i]=new AlienHunter(kind,NextSerial(),new(i,0,0),new(0,0,1),0,i);
        }
        void Kill(int i,long shooter=player)=>WoundHunter(animals[i],animals[i].Feet,new(0,0,1),false,25,shooter);
        XmlSaveLoad.WorldData Save()
        {
            var data=new XmlSaveLoad.WorldData();
            Capture(data);
            Expect(data.Carrier.LogicStack.StartsWith("TITAN-FAUNA-13/"),"siege save header");
            return data;
        }
        void Reload(XmlSaveLoad.WorldData data)
        {
            Array.Clear(animals);
            ResetSiege();
            hitsTaken.Clear();
            LoadWildlife(data);
            world=OrbitalSimulation.System;
            Restore(previous,1200);
            Expect(hitsTaken.GetValueOrDefault(81)==3,"trailing character records preserved");
        }
        Pack(AlienRules.Stalker);
        animals[0].Call(target,previous);
        animals[1].Call(target,previous);
        Expect(animals[0].Howling && !animals[1].Howling,"one actual caller");
        Kill(0);
        Reload(Save());
        animals[1].Call(target,previous+29.99);
        Expect(!animals[1].Howling && !answered,"no silent reserve or early replacement after reload");
        previous+=30;
        animals[1].Call(target,previous);
        Expect(animals[1].Howling && !answered,"new caller starts from zero after thirty seconds");
        Kill(1);
        Expect(Withdrawing,"two interrupted calls order a retreat");
        previous-=30;
        Pack(AlienRules.Mantis);
        animals[0].Feet=new Vector3(5,21,44);
        animals[0].Burrow=1f;
        Reload(Save());
        var hidden=animals[0];
        Expect(hidden.Burrow==1f,"buried at shoreline before first live tick");
        for(int i=0;i<=30;i++){
            hidden.lastSeen=previous+i*.05;
            hidden.Cover(hidden.lastSeen,idle:true);
        }
        Expect(hidden.Burrow==0,"nearby observer without an attack target cannot strand a loaded hunter underground");
        Pack(AlienRules.Mantis);
        animals[0].Call(target,5);
        animals[0].Call(target,29.99);
        Expect(!answered && animals[0].Howling,"Mantis still howling just before 25 seconds");
        animals[0].Call(target,30);
        Expect(answered,"Mantis summon after 25 seconds");
        Kill(5);Kill(0);Kill(1);Kill(2);
        Expect(AlienLink.Sent==null,"no credit once heavy answered, even if killed first");
        Pack(AlienRules.Mantis);
        animals[0].Call(target,previous-24);
        var midCall=Save();
        Reload(midCall);
        Reload(Save());
        animals[0].Call(target,previous+20);
        animals[0].Call(target,previous+20.99);
        Expect(animals[0].Howling && !answered,"time waiting for a reconnect cannot finish a saved call");
        animals[0].Call(target,previous+21);
        Expect(answered,"reloaded caller completes its remaining second");
        // Preserve the later call independently of the original summon.
        previous+=50;
        Reload(Save());
        animals[0].Call(target,previous+1);
        animals[0].Call(target,previous+6.99);
        Expect(!SkyAnswered && animals[5]?.Kind==2,"no premature air call after loading");
        animals[0].Call(target,previous+7);
        Expect(SkyAnswered && animals[AlienRules.FlyerSlot]?.Kind==3,"minute-long call survives loading");
        Reload(Save());
        Expect(SkyAnswered && animals[AlienRules.FlyerSlot]?.Health==100 && answered,
            "air and ground reinforcements retain their own slots");
        Reload(midCall);
        var other=new Human{ReferenceId=target.ReferenceId+1};
        animals[0].Call(other,previous+20);
        animals[0].Call(other,previous+21);
        Expect(animals[0].Howling && !answered,"changed target invalidates saved call progress");
        Pack(AlienRules.Mantis);
        Kill(0);Kill(1);Kill(2);
        Expect(AlienLink.Sent==null,"no credit without a howl");
        Pack(AlienRules.Mantis);
        animals[1].Call(target,1);
        animals[0]=null;
        animals[6]=new AlienHunter(0,NextSerial(),default,new(0,0,1),0,0);
        Kill(6);Kill(1);Kill(2);
        Expect(AlienLink.Sent==null,"despawn and unrelated survey kill cannot complete the pack");
        Pack(AlienRules.Mantis);
        AlienTerrain.blocked=true;
        animals[0].Call(target,1);
        for(int i=26;i<=28;i++)animals[0].Call(target,i);
        AlienTerrain.blocked=false;
        Expect(!answered && animals[0].Howling,"failed ground placement still permits an air call");
        Reload(Save());
        Kill(0);Kill(1);Kill(2);
        Expect(AlienLink.Sent==null,"failed ground summon cannot count as a timely interruption");

        Pack(AlienRules.Stalker);
        Kill(0);
        animals[0]=null; // First body expired before the alarm.
        animals[2].Call(target,1);
        Kill(2);Kill(1);
        Reload(Save());
        Expect(packCall==CallState.Howling && packKills==7,"partial pack victory survives a reload");
        animals[4].Call(target,1);
        Kill(3,0);
        Expect(AlienLink.Sent==null,"last caller still alive");
        Kill(4);
        Expect(AlienLink.TakeHowlVictory(player,far) && !AlienLink.TakeHowlVictory(player,far),
            "one host receipt for long-range final shot");
        var packet=AlienLink.Sent;
        Expect(packet!=null && packet.Shooter==player && packet.Point.x==4,"victory packet round trip");
        packet.Process(AlienLink.host+1);
        packet.Deep=true;packet.Process(AlienLink.host);packet.Deep=false;
        packet.Seed++;packet.Process(AlienLink.host);packet.Seed--;
        Expect(!AlienLink.TakeHowlVictory(player,far),"reject other senders, maps and seeds");
        packet.Process(AlienLink.host);
        Expect(AlienLink.TakeHowlVictory(11,default),"nearby crew also receives victory");
        packet.Process(AlienLink.host);
        Expect(!AlienLink.TakeHowlVictory(11,default),"ignore duplicate after delivery");
        Reload(Save());
        Kill(4);
        Expect(!AlienLink.TakeHowlVictory(player,far),"a saved body cannot replay the win");

        Pack(AlienRules.Mantis);
        Reload(PreviousRoster(8));
        Expect(packKills==1 && packCall==CallState.Silent && animals[0] is {Health:0,CorpseState:0},
            "v8 derives only confirmed deaths and does not make a paid corpse harvestable");
        animals[1].Call(target,1);
        Kill(1);Kill(2);
        Expect(AlienLink.Sent!=null && !AlienLink.TakeHowlVictory(11,far),"distant bystander excluded");
        AlienLink.Sent.Process(AlienLink.host);
        Titan.SurfaceTime+=6;
        Expect(!AlienLink.TakeHowlVictory(player,far),"drop stale victory");

        Reload(PreviousRoster(10));
        Expect(animals[0] is {Health:0,CorpseState:1} && animals[1]?.Health==100 &&
            animals[AlienRules.FlyerSlot]==null && !SkyAnswered,"v10 twelve-slot save preserves unclaimed body and live hunter");
        Reload(PreviousRoster(9));
        Expect(packKills==5 && animals[2]==null && animals[0] is {Health:0,CorpseState:0,Death:1f} &&
            animals[0].Died==previous-42 && animals[1] is {Health:100,CorpseState:0},
            "v9 preserves a paid corpse, a living hunter and a prior kill without a body");
        Kill(0);
        Kill(1);
        Expect(animals[0].CorpseState==0 && animals[1].CorpseState==1,
            "only a fresh kill can provide material after an upgrade");
        // A processed survey corpse reserves its original slot for the
        // remaining four seconds of its lifetime. Another hunter is still live.
        animals[6]=new AlienHunter(0,NextSerial(),default,new(0,0,1));
        Kill(6);
        animals[6].CorpseState=2;
        animals[6].Died=previous-AlienRules.BodyLifetime+4d;
        animals[11]=new AlienHunter(0,NextSerial(),default,new(0,0,1));
        Reload(Save());
        Reload(Save());
        Expect(animals[0] is {Health:0,CorpseState:0} && animals[1] is {Health:0,CorpseState:1} &&
            animals[6] is {Health:0,CorpseState:2} && animals[11] is {Health:>0,CorpseState:0},
            "v10 preserves all three corpse states and a live survey hunter across repeated saves");
        Expect(nextHunt==previous+260 && animals[6].Died==previous-AlienRules.BodyLifetime+4d &&
            LiveRoom()==AlienRules.Capacity-1,"reserved slots preserve cooldown and age without counting as live");
        previous+=4d;
        Reload(Save());
        Expect(animals[6]==null && animals[1].CorpseState==1 && animals[0].CorpseState==0,
            "reserved body expires on its original deadline without affecting younger bodies");
        Expect(OnServer.Drops==0,"kills, upgrades and reloads cannot create organic material");
        CheckHarvest(target,Save,Reload);
        Pack(AlienRules.Mantis);
        raid.Begin(new(26,8,-15),surfaceAge);
        raid.Fight(surfaceAge+45);
        raid.Defenders.Add(17);
        for(int i=0;i<Count;i++){
            int species=AssaultRecord.Kind(i);
            if(species>=0)animals[i]=new AlienHunter(species,NextSerial(),new(i,2,0),new(0,0,1),previous,i);
        }
        raid.Owed[312]=1200;
        Kill(0);Kill(3);
        Reload(Save());
        Expect(raid.Defenders.Contains(17) && raid.Owed[312]==1200 && !raid.Complete && raid.Killed==9 &&
            animals[1]?.Kind==1 && animals[2]?.Kind==0 && animals[5]?.Kind==2 &&
            animals[AlienRules.FlyerSlot]?.Kind==3,"mixed assault, payment and deaths survive reload");
        Kill(1);Kill(2);Kill(5);Kill(AlienRules.FlyerSlot);
        Expect(raid.Complete,"last flying kill finishes the roster");
        CheckTakes();
    }
}

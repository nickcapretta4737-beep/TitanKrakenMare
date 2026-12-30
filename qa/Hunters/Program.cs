using UnityEngine;
namespace KrakenMare;
internal static partial class AlienDirector {
    static int total;
    static void Expect(bool pass,string what){
        if(!pass)throw new Exception("FAIL "+what);
        total++;
    }
    static void CheckPackVoice(){
        foreach(int kind in new[]{AlienRules.Stalker,AlienRules.Mantis}){
            var pack=new AlienHunter[AlienRules.SnapshotSlots];
            int size=AlienRules.PackSize(kind);
            for(int i=0;i<size;i++)pack[i]=new AlienHunter(kind,100+i,default,default){Howling=true};
            PackVoice voice=default;
            int cues=0,peak=0;
            for(int tick=0;tick<2500;tick++){
                double now=4095+tick*.01;
                voice.Update(pack,now);
                float wrapped=(float)(now%4096);
                int mouths=0;
                for(int i=0;i<size;i++){
                    int id=pack[i].Serial;
                    float phase=voice.Phase(wrapped,id,1f);
                    if(phase<3.34f)mouths++;
                    if(phase>=2.5f || !voice.CanPlay(id))continue;
                    Expect(id==100 && (tick==0 || tick==1400),"only the lead hunter warns at 0 and 14 seconds");
                    voice.Played();
                    cues++;
                    Expect(!voice.CanPlay(id),"no replay after leaving and re-entering range");
                }
                peak=Math.Max(peak,mouths);
                if(tick==150)Expect(voice.Phase(wrapped,100,1f)==1.5f,"howl across clock wrap");
            }
            Expect(peak==1 && cues==2,"two solo calls in the 25 second siege");
            voice=default;
            voice.Update(pack,10);
            voice.Played();
            pack[0].Health=0;
            voice.Update(pack,11);
            Expect(!voice.CanPlay(101) && voice.Phase(11f,100,1f)>3.34f,"death ends pose without a replacement howl");
            for(int i=1;i<size;i++)pack[i].Howling=false;
            voice.Update(pack,12);
            pack[1].Howling=true;
            voice.Update(pack,23.99);
            Expect(!voice.CanPlay(101),"interruption cannot reset the cooldown");
            voice.Update(pack,24);
            Expect(voice.CanPlay(101),"living caller takes the next turn");
        }
    }
    static void CheckShore(){
        foreach(bool legacy in new[]{false,true})
        foreach(string terrain in new[]{"surface",Titan.Deep}){
            WorldManager.CurrentWorldId=terrain;
            BlackwaterMission.Legacy=legacy;
            var beach=new Vector3(legacy?-97:5,21+Titan.Rise,legacy?42:44);
            foreach(int kind in new[]{AlienRules.Stalker,AlienRules.Mantis,AlienRules.Burrower}){
                BlackwaterMission.Reads=0;
                var h=new AlienHunter(kind,1,beach,default){Burrow=1f,hideUntil=80};
                Expect(h.Cover(1,watched:true) && h.Burrow is >0f and <1f,"natural emergence at the bridge");
                for(int i=1;i<=30;i++)h.Cover(1+i*.05,watched:true);
                Expect(h.Burrow==0 && h.hideUntil<3 && h.hideAgain==0,"shore cancels hiding and ignores watcher");
                h.Roaming=true;
                h.Burrow=1f;h.hideUntil=80;
                for(int i=0;i<=30;i++)h.Cover(4+i*.05);
                Expect(h.Burrow==0 && !h.Cover(20,idle:true),"roaming and idle hunters remain exposed");
                Expect(BlackwaterMission.Reads==1,"resolve the active bridge once");
            }
            foreach(var p in new[]{new Vector3(legacy?5:-97,21+Titan.Rise,42),new(0,26+Titan.Rise,0),
                new(73,30+Titan.Rise,35),new(beach.x,22+Titan.Rise,19),new(beach.x+45,21+Titan.Rise,42)}){
                var h=new AlienHunter(0,1,p,default);
                Expect(h.Cover(1,watched:true) && h.Burrow>0 && h.hideAgain>1,"stealth off the active approach");
                Expect(!h.Cover(2,charging:true) && h.Burrow==0,"charge breaks concealment");
                Expect(h.Cover(20,idle:true),"idle retreat still works elsewhere");
            }
        }
        WorldManager.CurrentWorldId="surface";
        BlackwaterMission.Legacy=false;
    }
    static void Main(){
        CheckShore();
        CheckPackVoice();
        TestRadio.Check(Expect);
        var a=new Vector3(0,0,0); var b=new Vector3(0,0,9);
        Expect(AlienTerrain.CrossesSpan(a,b) && AlienTerrain.CrossesSpan(b,a),"span from both directions");
        Expect(AlienTerrain.CrossesSpan(new(0,0,.91f),new(0,0,.93f)),"short toe crossing");
        Expect(AlienTerrain.CrossesSpan(new(0,0,3),new(0,0,3)),"standing on withdrawn panel");
        Expect(!AlienTerrain.CrossesSpan(new(2,0,0),new(2,0,9)),"adjacent deck");
        Expect(!AlienTerrain.CrossesSpan(new(0,3,0),new(0,3,9)),"overhead deck");
        Expect(AlienTerrain.CrossesSpan(new(1.159f,0,.90f),new(1.161f,0,.96f)),"diagonal grazing corner");
        var h=new AlienHunter(0,1,b,new(0,0,1)){Gait=4095.75f};
        Motion m=default;
        Expect(m.Sample(h,10).Position.z==9,"first render before tick");
        h.Gait=.25f;m.Update(h,10.1);
        Expect(Math.Abs(m.At(10.15).Gait)<.001,"stride across wrap");
        m=default;h.Feet=a;
        Expect(m.Sample(h,20).Position.z==0,"cleared slot reused");
        var target=new Human();animals[0]=h;
        h.Call(target,1);h.Call(target,16);h.Call(target,25.99);
        Expect(h.Howling && !answered,"no early howl");
        h.Call(target,25.991,false);h.Call(target,26);
        h.Call(target,50.99);
        Expect(h.Howling && !answered,"interrupted howl");
        h.Call(target,51);
        Expect(answered && animals[5]?.Kind==2 && h.Howling,"heavy at 25 seconds");
        h.Call(target,85.99);
        Expect(h.Howling && LiveRoom()==4 && !SkyAnswered,"no flyer before one minute");
        h.Call(target,86);
        var bird=animals[AlienRules.FlyerSlot];
        Expect(SkyAnswered && !h.Howling && bird is {Kind:AlienRules.Flyer,Health:100,Burrow:0f},"flyer at 60 seconds");
        h.Call(target,148);
        Expect(animals[AlienRules.FlyerSlot]==bird && !h.Howling,"one flyer per pack");
        animals[AlienRules.FlyerSlot]=null;
        animals[5]=null;ResetSiege();
        for(int i=6;i<11;i++)animals[i]=h;
        h.Call(target,78);h.Call(target,103);
        Expect(!answered && LiveRoom()==0 && packCall==CallState.CallingSky,"six ground slots full, air call continues");
        CheckSiege(target);
        AlienHunter Heavy()=>new(2,8,a,new(0,0,1));
        var jumper=Heavy();
        Expect(jumper.Jump() && jumper.Fly(42) && jumper.Feet.z>=6,"6m natural gap outside base");
        AlienTerrain.gap=6.25f;
        Expect(!Heavy().Jump(),"oversize gap");
        AlienTerrain.gap=6;
        AlienTerrain.blocked=true;
        Expect(!Heavy().Jump(),"retracted at launch");
        AlienTerrain.blocked=false; jumper=Heavy();
        Expect(jumper.Jump() && jumper.Fly(40.4) && jumper.Feet.z>0,"normal in flight");
        AlienTerrain.blocked=true;
        Expect(jumper.Fly(40.5) && jumper.Feet.z==0 && jumper.LeapPhase==0,"retracted midflight");
        foreach(int day in new[]{600,1200,86400}){
            double age=AlienRules.AdvanceAge(-1,day*2,false);
            age=AlienRules.AdvanceAge(age,day*2,true);
            Expect(AlienRules.Window(AlienRules.AdvanceAge(age,day-.001,false),day)<0 && AlienRules.Window(day,day)==0,"full grace");
        }
        Console.WriteLine(total+" hunter checks passed.");
    }
}

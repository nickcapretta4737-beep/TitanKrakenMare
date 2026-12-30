using System;
namespace KrakenMare;

// The same history bits, queue and call selection as MissionRadio. Replace
// Unity audio and preferences so the tests never touch a player's settings.
partial class TestRadio
{
    private bool pendingContact;
    private int history;
    private string historyKey, voice, text;
    private static class PlayerPrefs
    {
        internal static readonly Dictionary<string,int> Flags=new();
        internal static void SetInt(string key,int value)=>Flags[key]=value;
    }
    private TestRadio(string key)
    {
        historyKey=key;
        history=PlayerPrefs.Flags.GetValueOrDefault(key);
    }
    private void Play(string name,string caption){voice=name;text=caption;}
    private void Stop(){voice=null;explainingHowl=false;}

    internal static void Check(Action<bool,string> expect)
    {
        var radio=new TestRadio("one/crew1"){pendingContact=true};
        radio.HearPack(false,true,true);
        expect(!radio.ReportPack(),"quiet receiver");
        radio.HearPack(true,true,false);
        expect(!radio.pendingContact && radio.ReportPack() && radio.voice=="HuntCaller" &&
            radio.text.Contains("25 seconds") && radio.text.Contains("Frost Burrower") &&
            radio.text.Contains("glowing throat"),"first call identifies the real caller");
        radio.HearPack(true,true,false);
        expect(!radio.ReportPack(),"no second warning during howl");
        radio.HearPack(true,false,true);
        expect(radio.voice==null,"stop warning immediately on victory");
        radio.HearPack(true,false,false);
        expect(radio.ReportPack() && radio.voice=="PackClear","queued celebration survives busy channel");
        radio=new TestRadio("one/crew1");
        radio.HearPack(true,true,true);
        expect(!radio.ReportPack(),"flags survive reconnect");
        foreach(var key in new[]{"one/crew2","two/crew1"}){
            radio=new TestRadio(key);
            radio.HearPack(true,true,false);
            radio.HearPack(true,false,false);
            expect(!radio.ReportPack(),"no stale warning");
            radio.HearPack(true,true,false);
            expect(radio.ReportPack() && radio.voice=="HuntCaller","independent flags "+key);
        }

        var reports=new HuntBulletins();
        HuntNotice Listen(double now)=>reports.Take(now,default,out _,out _);
        reports.Receive(1,HuntNotice.AssaultWarning,default,100,45);
        expect(Listen(100)==HuntNotice.AssaultWarning && reports.DistantCall(100,out _)==1,"first assault warning");
        reports.Heard(1);
        reports.Receive(2,HuntNotice.AssaultWarning,default,105,40);
        expect(Listen(105)==HuntNotice.None && reports.DistantCall(105,out _)==0,"refresh is silent");
        expect(reports.DistantCall(130,out _)==2,"second approach from a distance");
        reports.Heard(2);
        reports.Receive(3,HuntNotice.AssaultStarted,default,145,0);
        reports.Receive(2,HuntNotice.AssaultWarning,default,140,5);
        expect(Listen(145)==HuntNotice.AssaultStarted && reports.DistantCall(145,out _)==0,"ignore old packets");
        reports.Receive(4,HuntNotice.AssaultWon,default,195,0);
        reports.Receive(5,HuntNotice.Retreat,default,196,0);
        expect(Listen(199)==HuntNotice.AssaultWon && Listen(200)==HuntNotice.None,"one victory over disengagement");
        reports.Reset();
        reports.Receive(1,HuntNotice.Retreat,new UnityEngine.Vector3(200,0,0),100,0);
        expect(Listen(101)==HuntNotice.None,"other players' distant encounters stay quiet");
        reports.Receive(2,HuntNotice.AssaultWarning,default,240,10);
        expect(Listen(240)==HuntNotice.AssaultWarning && reports.DistantCall(240,out _)==2,"late arrival");
        reports.Receive(3,HuntNotice.AssaultLost,default,265,0);
        expect(Listen(301)==HuntNotice.None,"no stale defeat after respawn");
        reports.Receive(4,HuntNotice.AssaultWon,default,double.NaN,0);
        expect(Listen(302)==HuntNotice.None,"invalid clock");
    }
}

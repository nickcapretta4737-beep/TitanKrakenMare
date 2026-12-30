using UnityEngine;

namespace KrakenMare;

internal sealed partial class MissionRadio
{
    private int history;
    private string heard;
    private void Play(string name,string caption)
    {
        heard=name;
        if(name=="WayfarerSafety" && !caption.Contains("don't drain"))throw new Exception("Missing battery warning");
        if(name=="Wayfarer" && !caption.Contains("reactor is damaged"))throw new Exception("Missing reactor briefing");
        var bytes=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,name+".wav"));
        if(bytes.Length<240000 || BitConverter.ToUInt16(bytes,22)!=1 || BitConverter.ToUInt32(bytes,24)!=24000 ||
           BitConverter.ToUInt16(bytes,34)!=16 || BitConverter.ToUInt32(bytes,40)!=bytes.Length-44)
            throw new Exception("Invalid Mercer call "+name);
    }

    private void Expect(MissionState s,string call)
    {
        heard=null;
        ObserveWayfarer(s);
        if(trackingWayfarer)ReportWayfarer(s.Link);
        if(heard!=call)throw new Exception("Mercer expected "+call+", heard "+heard);
        if(heard==null)return;
        history|=liveWayfarer;
        if(liveWayfarer==WayfarerIntro)wayfarerGap=Time.unscaledTime+1.25f;
        liveWayfarer=0;
    }

    internal static void CheckCalls()
    {
        var s=new MissionState();
        var mercer=new MissionRadio();
        mercer.Expect(s,null);
        s.StoryJob=12;
        mercer.Expect(s,"Wayfarer");
        mercer.Expect(s,null);
        Time.unscaledTime+=2;
        mercer.Expect(s,"WayfarerSafety");
        mercer.Expect(s,null);
        s.Link.Bind(100);
        s.Link.Delivered(7500,8999);
        mercer.Expect(s,null);
        s.Link.Delivered(7500,1);
        mercer.Expect(s,"WayfarerHalf");
        mercer.Expect(s,null);
        var late=new MissionRadio{history=WayfarerIntro|WayfarerWarning};
        late.Expect(s,null);
        s.Link.Delivered(7500,9000);
        mercer.Expect(s,"WayfarerFull");
        mercer.Expect(s,null);
        late.Expect(s,"WayfarerFull");
        new MissionRadio().Expect(s,null);
        Console.WriteLine("PASS Mercer audio, unlock, safety gap, half and full charge, replays and late joins.");
    }
}

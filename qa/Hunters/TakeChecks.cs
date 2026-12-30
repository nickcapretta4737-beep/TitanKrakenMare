namespace KrakenMare;

internal static partial class AlienDirector
{
    private static void CheckTakes()
    {
        var events=new List<string>{"Clear","Five","ScanBegan","ScanDone","AssaultWarning","AssaultStarted","AssaultWon","AssaultLost",
            "Survey","SurveyMast","SurveyRim","SurveyDunes","Approach","Down","Boarding","Paid","Consignment","Contact01"};
        for(int i=1;i<=11;i++){
            events.Add($"Storm{i:D2}");
            Expect(File.Exists($"../../Mod/Audio/Radio/Passed{i:D2}.wav"),"specific all clear "+i);
        }
        foreach(string call in events){
            var seen=new HashSet<string>();
            int count=RadioTakes.Count(call);
            Expect(count>=2 && (!call.StartsWith("Storm") || count>=3),"multiple takes "+call);
            string prior=null;
            for(int i=0;i<=count;i++){
                var name=RadioTakes.Name(call,i%count);
                Expect(prior!=name,"no consecutive repeat "+name);
                prior=name;
                if(i==count)break;
                Expect(seen.Add(name),"cycle is unique "+name);
                var data=File.ReadAllBytes(Path.Combine("../../Mod/Audio/Radio",name+".wav"));
                Expect(data.Length>24000 && BitConverter.ToInt16(data,20)==1 && BitConverter.ToInt16(data,22)==1 &&
                    BitConverter.ToInt32(data,24)==24000 && BitConverter.ToInt16(data,34)==16 &&
                    BitConverter.ToInt32(data,40)==data.Length-44,"playable radio file "+name);
            }
        }
    }
}

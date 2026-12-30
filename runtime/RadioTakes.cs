using System;

namespace KrakenMare;

// Persist one cursor per event across saves. Each take is heard once before
// cycling, and each type of weather advances independently.
internal static class RadioTakes
{
    internal static int Count(string call)=>call switch {
        "Clear" or "Five"=>6,
        "Approach" or "Down" or "Paid" or "Boarding" or "Consignment" or "Contact01" or
        "Survey" or "ScanBegan" or "ScanDone" or "AssaultWarning" or "AssaultStarted" or "AssaultWon" or "AssaultLost"=>3,
        "SurveyMast" or "SurveyDunes" or "SurveyRim"=>2,
        _=>call.StartsWith("Storm",StringComparison.Ordinal) ? 3 : 1
    };

    internal static string Name(string call,int index)
    {
        if(index<0 || index>=Count(call))index=0;
        return call switch {
            "Contact01"=>index==0 ? call : index==1 ? "Contact02" : "Contact03",
            "Survey"=>index==0 ? "SurveyMastB" : index==1 ? "SurveyDunesB" : "SurveyRimB",
            "ScanBegan"=>index==0 ? "SurveyCheck" : index==1 ? "SurveyCover" : "SurveyActive",
            "ScanDone"=>index==0 ? "SurveyFinish" : index==1 ? "SurveyReady" : "SurveyData",
            _=>index==0 ? call : call+(char)('A'+index)
        };
    }
}

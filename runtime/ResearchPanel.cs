using UnityEngine;

namespace KrakenMare;

internal static partial class MissionBoard
{
    private static int branch,studySlot;
    private static readonly string[] schools={"Xenobiology","Fabrication","Habitat","Defense","Fieldwork"};
    private static readonly int[,] paths={{0,3,1,4,2,5},{6,7,8,9,12,13},{10,11,14,15,16,17},
                                          {18,19,20,21,22,23},{24,25,26,27,28,29}};
    private static readonly string[] counts={"0 / 6","1 / 6","2 / 6","3 / 6","4 / 6","5 / 6","6 / 6"};
    private static GUIStyle studyText;
    private static void LabPanel(ExpeditionState e)
    {
        studyText??=new GUIStyle(journal){fontSize=15,alignment=TextAnchor.UpperLeft,wordWrap=true};
        for(int b=0;b<schools.Length;b++){
            if(Key(new Rect(26+b*143,101,136,32),schools[b],branch==b)){
                branch=b;studySlot=0;return;
            }
        }
        TrackerLine(new Rect(26,140,708,24),"Power a Blackwater Research Lab within 100 m. Hold the sample in one hand.",caption,Mint);
        int n=0;
        for(int i=0;i<6;i++)if(e.Knows(paths[branch,i]))n++;
        TrackerLine(new Rect(27,174,316,24),"CREW RESEARCH",eyebrow,muted);
        Text(new Rect(355,174,65,24),counts[n],prompt,Mint);
        // A vertical bus feeds the next discipline. The horizontal line joins ranks.
        for(int row=0;row<3;row++){
            float y=204+row*95;
            int first=paths[branch,2*row];
            int parent=ExpeditionState.Studies[first].Parent;
            if(parent>=0){
                // Habitat, defense and fieldwork offer a choice after the first study.
                if(row==2 && parent==paths[branch,0]){
                    var line=e.Knows(parent)?Mint:Slate;
                    Fill(new Rect(115,285,103,3),line);
                    Fill(new Rect(215,285,3,102),line);
                    Fill(new Rect(115,384,103,3),line);
                    Fill(new Rect(115,384,3,10),line);
                }else Fill(new Rect(115,y-24,3,24),e.Knows(parent)?Mint:Slate);
            }
            if(ExpeditionState.Studies[paths[branch,2*row+1]].Parent==first)
                Fill(new Rect(210,y+33,22,3),e.Knows(first)?Mint:Slate);
        }
        for(int i=0;i<6;i++){
            int id=paths[branch,i];
            var spec=ExpeditionState.Studies[id];
            var box=new Rect(26+(i%2)*204,204+(i/2)*95,186,71);
            bool active=e.Knows(id),can=e.CanStudy(id,true);
            var tint=active?Mint:can?Gold:muted;
            if(i==studySlot)Fill(new Rect(box.x-2,box.y-2,box.width+4,box.height+4),Gold);
            Fill(box,box.Contains(Event.current.mousePosition)?Color.Lerp(Slate,Paper,.09f):Slate);
            Fill(new Rect(box.x,box.y,4,box.height),tint);
            Text(new Rect(box.x+4,box.y+6,181,30),spec.Name,prompt,Paper);
            Text(new Rect(box.x+4,box.y+34,181,27),active?"ACTIVE":can?"AVAILABLE":"LOCKED",prompt,tint);
            if(GUI.Button(box,GUIContent.none,GUIStyle.none)){studySlot=i;return;}
        }
        TrackerLine(new Rect(26,471,400,23),"Select a study to see its cost and requirements.",caption,muted);
        int choice=paths[branch,studySlot];
        var selected=ExpeditionState.Studies[choice];
        bool done=e.Knows(choice),lamp=done && choice==ExpeditionState.Light;
        Fill(new Rect(432,176,302,316),stripe);
        Fill(new Rect(432,176,302,3),done?Mint:Gold);
        TrackerLine(new Rect(448,188,268,31),selected.Name,button,Paper);
        Text(new Rect(449,228,268,81),selected.Benefit,studyText,Paper);
        TrackerLine(new Rect(449,310,268,23),lamp?"LIGHT MATERIAL":done?"SAMPLE USED":"SAMPLE REQUIRED",eyebrow,muted);
        TrackerLine(new Rect(449,335,268,28),lamp?"1 × Alien Organic Material":selected.Price,caption,Gold);
        string rule=choice==ExpeditionState.Queen?"Requires the complete archive":selected.Requires;
        Text(new Rect(449,372,268,54),lamp?"Keep your other hand free.":done?"Active for the entire crew.":rule,studyText,Mint);
        var studyButton=new Rect(448,431,270,44);
        if(lamp){if(Key(studyButton,"Make light",true))Send(167);}
        else if(done)Text(studyButton,"RESEARCH COMPLETE",prompt,Mint);
        else if(!e.CanStudy(choice,true))Text(studyButton,"PREREQUISITE NEEDED",prompt,muted);
        else if(Key(studyButton,"Study",true))Send(choice<6?161+choice:194+choice);
    }
}

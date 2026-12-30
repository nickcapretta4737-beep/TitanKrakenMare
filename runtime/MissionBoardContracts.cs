using System;
using UnityEngine;

namespace KrakenMare;

internal static partial class MissionBoard
{
    private const float ContractWidth=896, ContractHeight=624;
    private static readonly string[] categories={"INGOTS","RAW ORE","HARVESTED PLANTS","SURVEYS"};
    private static bool contracts;
    private static int contractSerial=-1,contractRotation=-1,trackJob=-1,orderRevision=-1,pressedRevision=-1;
    private static float unlockAt,replyUntil,errorUntil;
    private static bool syncing;
    private static GUIStyle jobTitle,jobDetail,reward;

    private static void CloseContracts()
    {
        contracts=false;
        contractSerial=contractRotation=trackJob=orderRevision=pressedRevision=-1;
        errorUntil=0;
        confirm=0;
    }

    private static void OpenContracts()
    {
        if(shopping)CloseStore();
        GUI.FocusControl(null);
        special=false;
        contracts=true;
        confirm=0;
    }

    // Keep Store available in Free mode and to crew who muted the story.
    private static bool Tabs(float width,bool showContracts,bool showSpecial)
    {
        float x=width-26;
        float first=x-(showSpecial?570:showContracts?462:336);
        TrackerLine(new Rect(26,17,first-36,30),first<240?"KRAKEN MARE":"TITAN    /    KRAKEN MARE",eyebrow,Mint);
        if(Key(new Rect(x-118,16,118,32),"Close   [Esc]")){Reset();return true;}
        if(Key(new Rect(x-218,16,90,32),"Store",shopping) && !shopping)
        {
            CloseContracts();
            special=false;
            shopping=true;
            return true;
        }
        if(showContracts && Key(new Rect(x-344,16,116,32),"Contracts",contracts) && !contracts)
        {
            OpenContracts();
            return true;
        }
        if(showSpecial && Key(new Rect(x-452,16,98,32),"Special",special) && !special)
        {
            GUI.FocusControl(null);
            if(shopping)CloseStore();
            CloseContracts();
            special=true;
            return true;
        }
        if(Key(new Rect(first,16,108,32),"Missions",!shopping && !contracts && !special)
            && (shopping || contracts || special))
        {
            GUI.FocusControl(null);
            if(shopping)CloseStore();
            CloseContracts();
            special=false;
            return true;
        }
        return false;
    }

    // Switch to the briefing only once the host confirms which mission the
    // crew tracks. A rejected or stale click must leave the list accessible.
    private static bool TrackedContract()
    {
        return trackJob>=0 && MissionControl.State?.Job==trackJob;
    }

    private static void AwaitRoster()
    {
        orderRevision=MissionControl.Revision;
        unlockAt=Time.unscaledTime+.7f;
        replyUntil=Time.unscaledTime+3f;
        errorUntil=0;
    }

    private static bool OrderKey(Rect box,string label,bool primary=false)
    {
        if(syncing){Text(box,label,button,muted);return false;}
        return Key(box,label,primary) && pressedRevision==contractSerial;
    }

    private static void Track(int job,int action)
    {
        if(MissionControl.State?.Job==job){CloseContracts();return;}
        trackJob=job;
        Send(action);
    }

    private static string Load(MissionControl.Contract job)
    {
        if(job.Site!=null)return job.Name;
        return job.QtyB>0 ? $"{job.QtyA} {job.A}  +  {job.QtyB} {job.B}" : $"{job.QtyA} {job.A}";
    }

    private static void ContractsPanel()
    {
        var s=MissionControl.State;
        if(s==null)
        {
            Text(new Rect(26,73,820,42),"Connecting to Orbital Control",heading,Paper);
            return;
        }
        jobTitle??=new GUIStyle(button){alignment=TextAnchor.MiddleLeft,wordWrap=false,clipping=TextClipping.Clip};
        jobDetail??=new GUIStyle(jobTitle){fontStyle=FontStyle.Normal,fontSize=14};
        reward??=new GUIStyle(jobTitle){alignment=TextAnchor.MiddleRight,fontSize=14};
        // Never let a confirmation follow a slot reused by another player.
        if(contractSerial!=s.Serial || contractRotation!=s.Rotation || Time.unscaledTime>confirmUntil)
            confirm=0;
        contractSerial=s.Serial;
        contractRotation=s.Rotation;
        if(Event.current.type==EventType.MouseDown)pressedRevision=s.Serial;
        // Give the host a chance to acknowledge rapid consecutive actions.
        // A press held through a rotation cannot take a replacement offer.
        if(orderRevision>=0 && Time.unscaledTime>=unlockAt &&
            (s.Serial!=orderRevision || Time.unscaledTime>=replyUntil))
        {
            if(s.Serial==orderRevision || trackJob>=0 && s.Job!=trackJob)errorUntil=Time.unscaledTime+3f;
            orderRevision=trackJob=-1;
        }
        syncing=orderRevision>=0;
        bool locked=s.Stage is 2 or 3 or 4;
        bool early=s.StoryJob==0;
        int count=MissionControl.SlotCount(s);
        bool story=s.StoryJob!=MissionControl.LastWatch && s.StoryStage!=0;
        TrackerLine(new Rect(26,59,270,32),$"Crew assignments   {count}/3",heading,Paper);
        if(!story)
        {
            bool flight=s.StoryJob==MissionControl.LastWatch;
            if(s.Job>=MissionControl.AssignmentCount)
            {
                if(!locked && OrderKey(new Rect(697,59,173,32),flight?"Return flight":"Track story"))
                {Track(s.StoryJob,28);return;}
            }
            else if(!locked)Text(new Rect(697,59,173,32),flight?"Flight available":"Story paused",reward,Mint);
        }
        if(locked)Text(new Rect(306,59,385,32),"Rocket busy   •   Tracking and release locked",jobDetail,Gold);
        int card=0;
        if(story && ContractSlot(s,card++,-1,s.StoryJob,locked))return;
        // Display occupied cards first but keep the original wire index,
        // including holes left by contracts the crew has already released.
        for(int i=0;i<3;i++)
            if(s.Extras[i]>=0 && ContractSlot(s,card++,i,s.Extras[i],locked))return;
        while(card<3)
        {
            float x=26+card*285;
            Fill(new Rect(x,102,274,94),stripe);
            Text(new Rect(x+14,116,244,26),$"OPEN SLOT   {++card}",eyebrow,muted);
            Text(new Rect(x+14,144,244,32),"Choose an offer below.",jobDetail,Paper);
        }

        TrackerLine(new Rect(26,207,280,32),"Available contracts",heading,Paper);
        TrackerLine(new Rect(306,207,564,32),"New offers every two game days    •    Refresh in "+
            MissionControl.RefreshIn(s),reward,Mint);
        for(int group=0;group<categories.Length;group++)
        {
            float x=26+(group%2)*428;
            float y=247+(group/2)*168;
            Text(new Rect(x+3,y,230,22),categories[group],eyebrow,Mint);
            for(int row=0;row<3;row++)
                if(OfferRow(s,x,y+25+row*45,group*3+row,early,count>=3))return;
        }
        string hint=confirm is >=25 and <=27 ? "Release this contract? You cannot take the same offer again this rotation." :
            early ? "Check in at the mission computer to unlock contracts." :
            syncing ? "Updating crew assignments…" :
            Time.unscaledTime<errorUntil ? "The host did not confirm your request. Check the board and try again." :
            count>=3 ? "All slots are occupied. Finish or release work to open a slot." :
            "Contracts are shared by the crew. Accepted jobs stay active when the offers refresh.";
        Text(new Rect(26,587,844,26),hint,jobDetail,confirm>=25 || early ? Gold : Paper);
    }

    private static bool ContractSlot(MissionState s,int card,int slot,int id,bool locked)
    {
        var job=MissionControl.Jobs[id];
        bool current=s.Job==id,story=slot<0;
        float x=26+card*285;
        Fill(new Rect(x,102,274,94),stripe);
        Fill(new Rect(x,102,274,3),current ? Gold : Slate);
        string status=story ? "STORY" : "CONTRACT";
        var task=current ? s : s.Parked[slot+1];
        if(job.Site!=null && task?.Chip>0)status+="   /   CHIP READY";
        else if(job.Site!=null && task?.Scanned>0)status+=$"   /   {task.Scanned}/{job.Site.Duration} s";
        else if(current)status+="   /   TRACKING";
        TrackerLine(new Rect(x+11,109,168,20),status,eyebrow,current ? Gold : Mint);
        if(job.Pay>0)TrackerLine(new Rect(x+181,109,82,20),$"{job.Pay:N0} cr",reward,Gold);
        string name=story ? current ? MissionControl.Title(s) : job.Name : Load(job);
        TrackerLine(new Rect(x+11,129,252,25),name,jobTitle,Paper);
        if(locked && !current)
        {
            Text(new Rect(x+11,155,252,32),"On hold until the rocket clears",jobDetail,muted);
            return false;
        }
        if(OrderKey(new Rect(x+11,157,story || locked ? 252 : 122,30),current?"View":"Track"))
        {
            Track(id,story ? 28 : 22+slot);
            return true;
        }
        if(story || locked)return false;
        int release=25+slot;
        if(!OrderKey(new Rect(x+141,157,122,30),confirm==release?"Confirm":"Release",confirm==release))return false;
        Send(release);
        return true;
    }

    private static bool OfferRow(MissionState s,float x,float y,int index,bool early,bool full)
    {
        int id=MissionControl.Offer(s.Seed,s.Rotation,index);
        var job=MissionControl.Jobs[id];
        bool held=Array.IndexOf(s.Extras,id)>=0;
        string unavailable=held ? "Active" : (s.Claimed & (1<<index))!=0 ? "Claimed" :
            early ? "Locked" : MissionControl.SiteBusy(s,id) ? "Site busy" : full ? "Full" : null;
        Fill(new Rect(x,y,416,42),stripe);
        if(held)Fill(new Rect(x,y,3,42),Mint);
        TrackerLine(new Rect(x+9,y+1,226,job.Site!=null?20:40),Load(job),jobTitle,Paper);
        if(job.Site!=null)
            TrackerLine(new Rect(x+9,y+20,226,20),$"{job.SiteAddress}   •   {job.Site.Duration} s",jobDetail,muted);
        TrackerLine(new Rect(x+234,y+1,78,40),$"{job.Pay:N0} cr",reward,Gold);
        var action=new Rect(x+321,y+5,88,32);
        if(unavailable!=null)
        {
            Text(action,unavailable,prompt,held ? Mint : muted);
            return false;
        }
        if(!OrderKey(action,"Accept"))return false;
        Send(10+index);
        return true;
    }
}

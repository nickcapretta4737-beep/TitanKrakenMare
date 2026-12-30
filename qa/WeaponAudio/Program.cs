using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Weapons;
using Assets.Scripts.Sound;
using UnityEngine;

namespace KrakenMare;

internal static partial class AlienArms
{
    const string Smg="SMG", Shotgun="Shotgun", Sniper="Sniper", ArcPistol="ArcPistol", ArcCarbine="ArcCarbine";
    static bool Electric(string id)=>id is ArcPistol or ArcCarbine;
    static int assertions;
    static void Check(bool condition,string name)
    {
        assertions++;
        if(!condition)throw new Exception(name);
    }
    static double Energy(float[] data)=>data.Average(v=>(double)v*v);
    static double At(float[] data,double s)
    {
        var i=(int)Math.Round(s*48000);
        return Energy(data[i..(i+480)]);
    }
    static void Wave(AudioClip clip,string name,bool shot)
    {
        Check(clip.name=="Blackwater / "+name && clip==FieldAudio.Get(name),"Cached "+name);
        var x=clip.pcm;
        Check(x[0]==0 && x[^1]==0 && Energy(x[^200..])<.000001,"Boundaries "+name);
        Check(x.Max(Math.Abs)<.875 && x.Max(Math.Abs)>(shot?.58:.30),"Peak "+name);
        Check(Math.Abs(x.Average())<.0025,"DC "+name);
        if(!shot)return;
        Check(x.Take(48).Max(Math.Abs)>.11 && Energy(x[..2400])>12*Energy(x[^2400..]),"Attack and decay "+name);
        Check(Energy(x) is >.005 and <.027,"RMS "+name);
        if(name.StartsWith("Pump"))
            Check(At(x,.30)>.00045 && At(x,.48)>.00045,"Pump stroke "+name);
        if(name.StartsWith("Rifle"))
            Check(At(x,.396)>.0004 && At(x,.58)>.0004 && At(x,.68)>.00023,"Bolt "+name);
    }
    static void Main()
    {
        GameManager.IsBatchMode=true;
        ConfigureReports(new(),new(),"Pistol");
        Check(AudioClip.created==0,"headless");
        GameManager.IsBatchMode=false;
        foreach(var (id,bank) in new[]{("Pistol","Sidearm"),(Smg,"SMG"),(Shotgun,"Pump"),
            (Sniper,"Rifle"),(ArcPistol,"Arc"),(ArcCarbine,"Storm")})
        foreach(bool shared in new[]{true,false}){
            var gun=new ProjectileLauncher();
            gun.AudioSources.Add(new GameAudioSource(new AudioSource()){ExternalMixerGroupHash=17});
            if(!shared)gun.AudioSources.Add(new GameAudioSource(new AudioSource()));
            var fire=new GameAudioEvent{Name="Fire",StopIfInvalid=true,ClipsData=new(){
                RandomStartTime=true,Delay=.02f,RandomPitch=true,FadeIn=true,Looping=true}};
            var reload=new GameAudioEvent{Name="Reload",Channel=shared?0:1};
            var action=new Interactable();
            action.AssociatedAudioEvents.Add(fire);
            if(shared)action.AssociatedAudioEvents.Add(reload);
            else gun.AudioEvents.Add(reload);
            ConfigureReports(gun,action,id);
            var data=fire.ClipsData;
            Check(data.Clips.Count==3 && !data.RandomStartTime && data.Delay==0 &&
                !data.RandomPitch && !data.FadeIn && !data.Looping && !fire.StopIfInvalid,"Native event "+id);
            Check(gun.AudioSources.Count==2 && reload.Channel==1 && action.AssociatedAudioEvents.Count==1 &&
                gun.AudioSources[0].AudioSource!=gun.AudioSources[1].AudioSource,"Independent reload "+id);
            if(shared)Check(gun.AudioSources[1].ExternalMixerGroupHash==17,"External mix "+id);
            var levels=new List<double>();
            for(int k=0;k<3;k++){
                var clip=data.Clips[k];
                Wave(clip,bank+(k+1),true);
                levels.Add(Energy(clip.pcm));
                for(int j=0;j<k;j++)
                    Check(!clip.pcm.SequenceEqual(data.Clips[j].pcm),"Variation "+id);
            }
            Check(10*Math.Log10(levels.Max()/levels.Min())<2.4,"Variation balance "+id);
            foreach(bool empty in new[]{false,true}){
                PlayReloadSound(gun,empty);
                var cue=gun.Last.ClipsData.Clips.Single();
                Wave(cue,bank+(empty && !Electric(id)?"Chamber":"Load"),false);
                double duration=id is Shotgun or Sniper?1.85:1.15;
                Check(cue.pcm.Length==Math.Round(48000*duration) && At(cue.pcm,.65*duration)>.001,"Seat "+id);
                if(!Electric(id)){
                    double close=(duration>1.5?.96:.81)*duration;
                    Check((At(cue.pcm,close)>.0002)==empty,"Dry bolt only "+id);
                }
            }
        }
        Check(AudioClip.created==28,"No per-gun duplication");
        var active=FieldAudio.Get("Sidearm1");
        FieldAudio.Dispose();
        Check(!active,"Cleanup");
        Console.WriteLine($"PASS {assertions} weapon sound checks across 18 reports, 10 reload variants and native channel fixtures.");
    }
}

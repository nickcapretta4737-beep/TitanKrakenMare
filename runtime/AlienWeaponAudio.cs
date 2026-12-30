using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Weapons;
using Assets.Scripts.Sound;
using UnityEngine;

namespace KrakenMare;

internal static partial class AlienArms
{
    private const string RackEvent="Blackwater chamber";

    // Install at prefab creation. The game's replicated activation still
    // controls the report, spatialisation, suit mix and user volume.
    private static void ConfigureReports(ProjectileLauncher gun,Interactable action,string id)
    {
        var events=action.AssociatedAudioEvents;
        var reload=gun.AudioEvents.Find(e=>e.Name=="Reload") ?? events.Find(e=>e.Name=="Reload");
        events.RemoveAll(e=>e.Name=="Reload");
        if(GameManager.IsBatchMode || Application.isBatchMode)return;
        try{
            string bank=id switch {
                Smg=>"SMG", Shotgun=>"Pump", Sniper=>"Rifle",
                ArcPistol=>"Arc", ArcCarbine=>"Storm", _=>"Sidearm"
            };
            var shots=new List<AudioClip>(3);
            for(int i=1;i<=3;i++){
                var clip=FieldAudio.Get(bank+i);
                if(clip)shots.Add(clip);
            }
            foreach(var fire in events){
                if(fire.Name!="Fire" || fire.ClipsData==null || shots.Count==0)continue;
                // The flash switches off at 90 ms, well before the bolt
                // and the last reflected report have finished playing.
                fire.StopIfInvalid=false;
                var data=fire.ClipsData;
                data.Clips=shots;
                data.RandomStartTime=data.RandomPitch=data.FadeIn=data.FadeOut=false;
                data.FadePitch=data.FadeDown=data.Looping=data.LoopingOneShots=false;
                data.Delay=0;
            }
            var shot=events.Find(e=>e.Name=="Fire");
            if(shot==null || shot.Channel<0 || shot.Channel>=gun.AudioSources.Count)return;
            var insert=FieldAudio.Get(bank+"Load");
            // A partially installed sound bank must never publish a null
            // clip list. The native event initialiser reads it in Awake.
            if(!insert && reload?.ClipsData==null)return;
            if(reload==null)reload=new GameAudioEvent{Name="Reload",Channel=shot.Channel};
            // Reloading immediately after the last shot must never cut its
            // report off. Reuse a distinct donor channel where available.
            if(reload.Channel==shot.Channel || reload.Channel<0 || reload.Channel>=gun.AudioSources.Count)
                reload.Channel=ReloadChannel(gun,shot.Channel);
            if(insert)reload.ClipsData=LoadCue(insert);
            reload.Parent=gun;
            reload.NameHash=Animator.StringToHash("Reload");
            if(!gun.AudioEvents.Contains(reload))gun.AudioEvents.Add(reload);
            if(!insert || Electric(id))return;
            var rack=FieldAudio.Get(bank+"Chamber");
            if(rack)gun.AudioEvents.Add(new GameAudioEvent{
                Parent=gun,Name=RackEvent,NameHash=Animator.StringToHash(RackEvent),
                Channel=reload.Channel,ClipsData=LoadCue(rack)
            });
        }catch(Exception ex){
            Debug.LogWarning("Blackwater weapon sound unavailable for "+id+". "+ex.Message);
        }
    }

    private static GameAudioClipsData LoadCue(AudioClip clip)=>new(){
        Name=clip.name,NameHash=Animator.StringToHash(clip.name),Clips=new List<AudioClip>{clip}
    };

    private static int ReloadChannel(ProjectileLauncher gun,int index)
    {
        var donor=gun.AudioSources[index];
        var original=donor.AudioSource;
        if(!original)return index;
        var component=original.gameObject.AddComponent<AudioSource>();
        component.playOnAwake=false;
        component.volume=donor.SourceVolume;
        component.pitch=1f;
        component.priority=original.priority;
        component.spatialBlend=original.spatialBlend;
        component.minDistance=original.minDistance;
        component.maxDistance=original.maxDistance;
        component.dopplerLevel=original.dopplerLevel;
        component.outputAudioMixerGroup=original.outputAudioMixerGroup;
        component.rolloffMode=original.rolloffMode;
        if(original.rolloffMode==AudioRolloffMode.Custom)
            component.SetCustomCurve(AudioSourceCurveType.CustomRolloff,original.GetCustomCurve(AudioSourceCurveType.CustomRolloff));
        gun.AudioSources.Add(new GameAudioSource(component){
            Name="Blackwater reload",SpatialCurve=donor.SpatialCurve,ReverbCurve=donor.ReverbCurve,
            OcclusionType=donor.OcclusionType,LocalMixerGroupHash=donor.LocalMixerGroupHash,
            ExternalMixerGroupHash=donor.ExternalMixerGroupHash,VacuumMixerGroupHash=donor.VacuumMixerGroupHash,
            OccludedMixerGroupHash=donor.OccludedMixerGroupHash
        });
        return gun.AudioSources.Count-1;
    }

    private static void PlayReloadSound(ProjectileLauncher gun,bool empty)
    {
        int rack=Animator.StringToHash(RackEvent);
        gun.PlaySound(empty && gun.GetAudioEvent(rack)!=null ? rack : Animator.StringToHash("Reload"));
    }
}

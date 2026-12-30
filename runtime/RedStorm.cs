using System;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects.Entities;
using UnityEngine;

namespace KrakenMare;

internal sealed class RedStorm : IDisposable
{
    private ThunderAudio audio;
    private Visuals view;
    private LightningShake shake;
    private RedLightningNetwork net;
    private LightningImpacts impacts;
    private long played=-1, handled=-1;
    private bool soundError, strikeError;
    internal RedStorm(){
        try{net=new RedLightningNetwork(Local);}catch(Exception e){Debug.LogWarning("Kraken lightning sync unavailable. "+e);}
    }
    private void Local(Vector3 point,Vector3 normal,int key,long id){
        // Both the host's local player and remote clients arrive here with
        // a confirmed contact. Cloud flashes and thunder never call this.
        if(view==null || !float.IsFinite(point.sqrMagnitude))return;
        if((shake??=new LightningShake()).Contact(point))view.Strike(point,key<0);
    }
    private void Strike(Vector3 p,Vector3 normal,int key,long human){

        net?.Send(p,normal,key,human);
        if(Human.LocalHuman && (Human.LocalHuman.CenterPosition-p).sqrMagnitude<14400)Local(p,normal,key,human);
    }
    internal void Tick(Front f,Visuals visuals){
        view=visuals;
        shake?.Tick();
        if(!strikeError)try{
            if(NetworkManager.IsClient)net?.Drain();
            if(GameManager.RunSimulation && !NetworkManager.IsClient){
                bool loading = impacts == null;
                impacts ??= new LightningImpacts(Strike, f);
                if (Lightning.Latest(f, out int index, out float age)) {
                    long key = ((long)f.StormSeed << 32) + (uint)index;
                    if (handled != key) {
                        handled = key;
                        // Never replay a contact when restoring a mid-flash save.
                        if (!loading && age < 1f) impacts.Discharge(f, index);
                    }
                }
            }
        }catch(Exception e){strikeError=true;Debug.LogError("Kraken storm protection failure. "+e);}
        if(visuals==null||soundError)return;
        try{
            if(audio==null && f.Kind is 4 or 7 && f.Mode!=0)audio=new ThunderAudio();
            if(audio==null|| (f.Electric<=0 && audio.Ready && !audio.IsPlaying))return;
            StormSound.Update();
            audio.Poll();
            bool super = f.Kind==7;
            if(!Lightning.Latest(f,out int index,out float age)||age<(super ? 1.15f : 1.6f)||age>3f||!audio.Ready)return;
            long key=((long)f.StormSeed<<32)+(uint)index;
            if(key==played)return;
            played=key;
            var camera=CameraController.CurrentCamera;
            if(!camera || !WorldManager.HasGravityAtHeight(camera.transform.position.y))return;
            Vector3 p=camera.transform.position;
            bool shelter=RoomController.World!=null && RoomController.IsRoomValid(RoomController.World.GetRoom(p));
            var rng=new System.Random(unchecked(index*4231+f.StormSeed));
            float a=index==0?0:(float)(rng.NextDouble()*Math.PI*2);
            float radius=super ? 118f : 170f;
            audio.Play(p+new Vector3(radius*Mathf.Sin(a),57,radius*Mathf.Cos(a)),shelter,rng,super?131:180,.68f);
        }catch(Exception e){soundError=true;Debug.LogWarning("Kraken thunder offline. "+e);}
    }
    public void Dispose(){
        shake?.Dispose();impacts?.Dispose();net?.Dispose();audio?.Dispose();StormSound.Reset();
    }
}

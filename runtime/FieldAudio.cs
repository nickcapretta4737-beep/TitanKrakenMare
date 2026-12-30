using System;
using System.Collections.Generic;
using System.IO;
using Assets.Scripts;
using UnityEngine;
using Object=UnityEngine.Object;

namespace KrakenMare;

// Short spatial samples are pre-cut to their onsets. Load each asset only
// once per client. A missing sound must never prevent a weapon from loading.
internal static class FieldAudio
{
    private static readonly Dictionary<string,AudioClip> sounds=new();
    internal static AudioClip Get(string name)
    {
        if(Application.isBatchMode || GameManager.IsBatchMode)return null;
        if(sounds.TryGetValue(name,out var clip))return clip;
        try{
            string dir=Path.GetDirectoryName(typeof(FieldAudio).Assembly.Location);
            var data=File.ReadAllBytes(Path.Combine(dir,"Audio","Field",name+".wav"));
            if(data.Length is <=44 or >384044 || BitConverter.ToInt16(data,20)!=1 ||
                BitConverter.ToInt16(data,22)!=1 || BitConverter.ToInt32(data,24)!=48000 ||
                BitConverter.ToInt16(data,34)!=16 || BitConverter.ToInt32(data,40)!=data.Length-44)
                throw new InvalidDataException("Expected mono PCM at 48 kHz");
            var pcm=new float[(data.Length-44)/2];
            for(int i=0;i<pcm.Length;i++)pcm[i]=BitConverter.ToInt16(data,44+2*i)/32768f;
            clip=AudioClip.Create("Blackwater / "+name,pcm.Length,1,48000,false);
            if(!clip || !clip.SetData(pcm,0))throw new InvalidDataException("Unable to load clip");
        }catch(Exception ex){
            if(clip)Object.Destroy(clip);
            clip=null;
            Debug.LogWarning("Titan field sound unavailable ("+name+"). "+ex.Message);
        }
        sounds[name]=clip;
        return clip;
    }
    internal static void Dispose()
    {
        foreach(var clip in sounds.Values)if(clip)Object.Destroy(clip);
        sounds.Clear();
    }
}

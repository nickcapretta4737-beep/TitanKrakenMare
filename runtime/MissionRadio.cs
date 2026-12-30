using System;
using System.Collections.Generic;
using System.IO;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Serialization;
using Assets.Scripts.Sound;
using UnityEngine;
using Object = UnityEngine.Object;

namespace KrakenMare;

// Each client hears its own receiver. Weather comes from the same synchronized
// Front as the weather station. Progress comes from the host's objective bits.
internal sealed partial class MissionRadio : IDisposable
{
    private const int Rate = 24000;
    private const int Landed = 1, Repaired = 2, Produced = 4, ComputerBriefed = 8, WildlifeBriefed = 16, ContactReported = 32;
    private const int HowlExplained=64, PackCelebrated=128;
    private const int CallerExplained=256, NoiseExplained=512, RetreatExplained=1024, BridgeExplained=2048;
    private bool explainingHowl, pendingHowl;
    private bool pendingVictory;
    private readonly string root = Path.Combine(Path.GetDirectoryName(typeof(MissionRadio).Assembly.Location), "Audio", "Radio");
    private readonly Dictionary<string, float[]> recordings = new();
    private readonly Queue<string> recentVoices = new();
    private readonly GameObject receiver;
    private readonly AudioSource speaker;
    private readonly float volume;
    private readonly bool captions;
    private static readonly int Group = Animator.StringToHash("World");
    private AudioClip playing;
    private GUIStyle style;
    private readonly GUIContent subtitle=new();
    private string lastCaption;
    private int lastAlert;
    private float captionHeight,captionWidth;
    private string message, historyKey;
    private int history;
    private int? warned, activeStorm;
    private int nightWarned,nightCleared;
    private bool nightCall;
    private float reception=1f;
    private double previous = -1;
    private bool pendingContact;
    private bool paused, pendingClear, mutedWarning, storyCall, firstWatch;
    private float readyTime;
    private float remaining, nextCall;
    // The network serial also advances on beacon restarts, offer rotation
    // and changes to other contracts. Only announce each actual phase once.
    // Keep the time for each job so switching the tracker back stays quiet.
    private readonly Dictionary<int,(int Stage,double Start)> heard = new();
    private readonly Dictionary<int,double> scansHeard=new();
    private readonly Dictionary<int,long> chipsHeard=new();
    private (int Report,double Start) lastReport;
    private int queuedReport, stormKind, stormCategory;
    private int warningSeconds=-1;
    private static int requested = -1;
    private static int diaryRequest=-1, playingDiary=-1;
    internal static bool Listening(int file)=>diaryRequest==file || playingDiary==file;
    internal static void Listen(int file)=>diaryRequest=Listening(file)?0:file;
    internal static void Replay(int job)
    {
        if (job>=0 && job<MissionControl.Jobs.Length) requested=job;
    }

    internal MissionRadio(float gain, bool showText)
    {
        volume = Mathf.Clamp01(gain);
        captions = showText;
        receiver = new GameObject("Blackwater / Suit receiver") { hideFlags = HideFlags.HideAndDontSave };
        speaker = receiver.AddComponent<AudioSource>();
        speaker.playOnAwake = false;
        speaker.spatialBlend = 0f;
        speaker.dopplerLevel = 0f;
        speaker.priority = 40;
        speaker.loop = false;
    }

    internal static bool OnTitan(Human listener)
    {
        if (!listener || !listener.IsLocalPlayer || listener.IsBeingDestroyed || listener.IsDead ||
            !Titan.IsWorld(WorldManager.CurrentWorldId) ||
            GridController.World == null || listener.GridController != GridController.World) return false;
        float y = listener.Position.y;
        return float.IsFinite(y) && y < 1500f && WorldManager.HasGravityAtHeight(y) &&
            !Cell.IsInCrewModule(listener.Cell, out _);
    }

    internal void Tick(Front front, bool hold)
    {
        Human listener = InventoryManager.ParentHuman;
        pendingContact = false;
        pendingHowl = false;
        if (TitanListener.Quiet)
        {
            bulletin=HuntNotice.None;
            pendingVictory=false;
            requested=-1;
            diaryRequest=-1;
            if (storyCall) Stop();
            if(MissionControl.State is {} quiet)
            {
                heard[quiet.Job]=(quiet.Stage,quiet.Start);
                lastReport=(quiet.Debrief,quiet.Start);
            }
            queuedReport=0;
        }
        if (!OnTitan(listener))
        {
            bulletin=HuntNotice.None;
            trackingWayfarer=false;
            pendingVictory=false;
            readyTime=0;
            requested = -1;
            diaryRequest=-1;
            if (remaining > 0 || playing) Stop();
            activeStorm = null;
            pendingClear = false;
            previous = -1;
            return;
        }
        if (hold != paused)
        {
            paused = hold;
            if (paused) speaker.Pause();
            else speaker.UnPause();
        }
        if (hold) return;
        if (listener.ParentSlot?.Parent is LanderCapsule capsule && (capsule.IsDescending || !capsule.IsOpen))
        {
            readyTime=0;
            return;
        }
        bool listening=listener.State==EntityState.Alive && !listener.IsSleeping;
        readyTime=listening ? readyTime+Time.unscaledDeltaTime : 0;
        ObserveWayfarer(listening && !TitanListener.Quiet && TitanModes.Story ? MissionControl.State : null);

        if (historyKey == null)
        {
            string session = Assets.Scripts.Objects.World.CurrentId;
            if (string.IsNullOrEmpty(session)) session = WorldManager.CurrentWorldId + "." + WorldManager.Seed;
            historyKey = Titan.Id + ".radio." + session + "." + listener.OwnerClientId;
            history = PlayerPrefs.GetInt(historyKey, 0);
        }

        // The landing briefing and the first live contact are separate calls.
        // Remember contact across respawns, reconnects and simulated time skips.
        pendingContact=(history & ContactReported)==0 && !TitanListener.Quiet && listening &&
            listener.ParentSlot==null && AlienDirector.Nearby;
        HearPack(listening && !TitanListener.Quiet,AlienDirector.HowlingNearby,
            (history & PackCelebrated)==0 && AlienDirector.TakeHowlVictory(listener));
        ReceiveBulletin(listener,listening && !TitanListener.Quiet);

        bool continuous = previous >= 0 && front.Seconds >= previous && front.Seconds - previous < 5;
        bool forecasts=WeatherRelay.Live;
        reception=front.Night.Reception;
        if(nightCall && (!front.Night.Warning || nightWarned!=front.Night.Sequence))Stop();
        if(!forecasts)
        {
            activeStorm=null;
            pendingClear=false;
            if(remaining>0 && !storyCall){
                if(warningSeconds>=0)warned=null;
                Stop();
            }
        }
        else if (front.Mode == 2)
        {
            activeStorm = front.StormSeed;
            stormKind = front.Kind;
            stormCategory = front.Category;
            pendingClear = false;
        }
        else if (activeStorm.HasValue)
        {
            pendingClear = continuous && front.Mode == 0 && front.StormSeed != activeStorm;
            activeStorm = null;
        }
        previous = front.Seconds;
        // A crew member may start the next job before the radio is free.
        // Retain the completed assignment while safety warnings play.
        if (!TitanListener.Quiet && TitanModes.Story && MissionControl.State is {Debrief:not 0} done &&
            (done.Debrief,done.Start)!=lastReport && front.Seconds-done.Start is >=-1 and <20)
        {
            lastReport=(done.Debrief,done.Start);
            queuedReport=done.Debrief;
        }
        // A ten-second orbital message can cost the player most of a hunt
        // warning. Yield immediately and retry the unfinished message later.
        if (playingDiary>0 && diaryRequest>=0)Stop();
        if (diaryRequest==0)diaryRequest=-1;
        if ((liveWayfarer!=0 || playingDiary>0) && (pendingHowl || pendingContact || bulletin>=HuntNotice.AssaultWarning ||
            forecasts && (front.Mode==1 && front.Until>=10 && warned!=front.StormSeed ||
                front.Night.Warning && front.Night.Until>=10 && nightWarned!=front.Night.Sequence))) Stop();
        if (remaining > 0)
        {
            if(warningSeconds>=0)
            {
                // A late join can put this caption beside the final countdown.
                // Use the same forecast clock, including pauses and time skips.
                if(front.Mode!=1 || warned!=front.StormSeed){Stop();return;}
                if(warningSeconds!=(int)Math.Ceiling(front.Until))message=Warning(front,listener.Position);
            }
            RefreshVolume();
            remaining -= Time.unscaledDeltaTime;
            if (remaining <= 0)
            {
                // Leaving Titan mid-briefing must not consume a first-load call.
                if(firstWatch)Remember(WildlifeBriefed);
                if(liveWayfarer!=0)
                {
                    Remember(liveWayfarer);
                    if(liveWayfarer==WayfarerIntro)wayfarerGap=Time.unscaledTime+1.25f;
                }
                Stop();
            }
            return;
        }
        if (ReportPack())return;
        if (ReportAssault())return;
        if (pendingContact)
        {
            pendingContact = false;
            Remember(ContactReported);
            Play("Contact01", "Hunter nearby  •  Watch your flanks\nHead hits deal double damage. Check your line of fire.");
            return;
        }
        if (Time.unscaledTime < nextCall) return;
        nextCall = Time.unscaledTime + .25f;

        if(forecasts && listening){
            if(front.Night.Warning && front.Night.Until>=10 && nightWarned!=front.Night.Sequence){
                nightWarned=front.Night.Sequence;
                Play(null,"Blackwater, we’ve lost the horizon. Three observation satellites just went dark.\n"+
                    "Charge your batteries and keep the perimeter lit. The Long Night is coming.");
                nightCall=true;
                storyCall=false;
                return;
            }
            if(ForecastNetwork.NightResult>0 && nightCleared!=front.Night.Sequence){
                nightCleared=front.Night.Sequence;
                Play(null,"Blackwater, I have your lights again. The Long Night is over.\n"+
                    (ForecastNetwork.NightResult==2 ? "Dispatch has released 5,000 credits to the surviving crew." :
                        "Check your perimeter before anyone goes outside."));
                storyCall=false;
                return;
            }
        }

        // Never backfill an alert from a storm that has already arrived.
        if (forecasts && front.Mode == 1 && front.Until >= 10 && warned != front.StormSeed)
        {
            warned = front.StormSeed;
            pendingClear = false;
            bool full = front.Until >= Front.Warning - 12;
            Play("Storm" + front.Kind.ToString("D2"), Warning(front,listener.Position), full);
            return;
        }
        if (pendingClear)
        {
            pendingClear = false;
            string allClear="Clear";
            if(stormKind is >=1 and <=11){
                string specific="Passed"+stormKind.ToString("D2");
                string cursor=Titan.Id+".mercer.end."+specific;
                bool detail=PlayerPrefs.GetInt(cursor,0)==0;
                if(detail)allClear=specific;
                PlayerPrefs.SetInt(cursor,detail ? 1 : 0);
            }
            Play(allClear, $"Category {stormCategory} storm has passed  •  "+AfterStorm(stormKind));
            return;
        }

        // First surface load in either mode, including a late join or a save
        // without a pod. A real encounter and immediate weather take priority.
        if(TitanListener.Quiet || readyTime<1.5f)return;
        if(diaryRequest is 1 or 3){
            int file=diaryRequest;
            diaryRequest=-1;
            if(volume>0 && MissionControl.State?.Expedition.ReadFile(file)==true){
                Play(file==1?"EllisWard":"EllisDive","");
                playingDiary=file;
                return;
            }
        }
        if((history & WildlifeBriefed)==0)
        {
            firstWatch=true;
            Play("FirstWatch","Hunters can emerge a day after the first crew lands. Watch for dirt spraying up.\nCheck your jetpack for the handgun and ammo box.   •   R to reload early");
            return;
        }
        if (queuedReport==0 && requested<0 && ReportTactics(listener))return;
        if (!TitanModes.Story) return;
        var mission = MissionControl.State;
        if (queuedReport!=0)
        {
            int id=queuedReport-1;
            queuedReport=0;
            if(id==-2)
            {
                Remember(Repaired | Landed);
                Play("DonePC","Welcome back, Blackwater. Your terminal is online.");
                return;
            }
            if(id>=0 && id<MissionControl.Jobs.Length)
            {
                if(id==1)Remember(Produced | Repaired | Landed);
                string recording=id==0 && BlackwaterMission.Local==BlackwaterMission.Crew.Robot ? "DoneRobot" :
                    id==MissionControl.WaterJob ? "DoneWater" : id<16?"Done"+id:null;
                Play(recording,MissionControl.Debrief(id));
                return;
            }
        }
        if (mission?.Stage==MissionControl.ComputerSetup)
        {
            bool replay=requested==0;
            requested=-1;
            if (replay || (history & ComputerBriefed)==0)
            {
                Remember(Landed | ComputerBriefed);
                Play("Computer","Fit the Titan Mission Motherboard. Power up and unlock the computer.\nWithin 4 m, select Missions or press F7. Choose Check in.");
            }
            return;
        }
        if (requested>=0)
        {
            int briefing = requested;
            requested = -1;
            if (mission?.Job!=briefing) return;
            if (mission.Stage==1) heard[mission.Job]=(mission.Stage,mission.Start);
            if (briefing==0) Remember(Landed);
            if (briefing==1) Remember(Landed | Repaired);
            Briefing(briefing);
            return;
        }
        if(mission is {Stage:1} && MissionControl.Jobs[mission.Job].Site is {} surveySite){
            int job=mission.Job;
            if(mission.Chip>0 && (!chipsHeard.TryGetValue(job,out long chip) || chip!=mission.Chip)){
                chipsHeard[job]=mission.Chip;
                if(scansHeard.TryGetValue(job,out double started) && started==mission.Start){
                    Play("ScanDone",MissionControl.Jobs[job].Name+"  •  Scan complete\nCollect the data chip and return it by rocket.");
                    return;
                }
            }else if(mission.Recording && mission.Scanned<=8 &&
                (!scansHeard.TryGetValue(job,out double prior) || prior!=mission.Start)){
                scansHeard[job]=mission.Start;
                heard[job]=(mission.Stage,mission.Start);
                Play("ScanBegan",$"{MissionControl.Jobs[job].Name}  •  Defend the dish\nKeep it still and powered for the {surveySite.Duration} second scan.");
                return;
            }
        }
        // Give incoming flights and boarding instructions the channel first.
        // Leave a new assignment unheard until the power warning has played.
        if (trackingWayfarer && mission!=null && (mission.Stage<2 ||
            heard.TryGetValue(mission.Job,out var flight) && flight==(mission.Stage,mission.Start)) &&
            ReportWayfarer(mission.Link)) return;
        if (mission!=null && (!heard.TryGetValue(mission.Job,out var phase) || phase!=(mission.Stage,mission.Start)))
        {
            heard[mission.Job]=(mission.Stage,mission.Start);
            bool recent=front.Seconds-mission.Start is >=-1 and <21;
            var contract=MissionControl.Jobs[mission.Job];
            bool freight=contract.Pay>0 && !MissionControl.LocalJob(mission);
            if(recent && mission.Stage==3 && mission.Job==MissionControl.LastWatch)
            {
                Play("Boarding","One-way flight to open space  •  Check EVA gear and fuel\nBoard with an empty hand. Stay seated 8 seconds to launch. Exit to cancel.");
                return;
            }
            if (recent && mission.Stage==2 && front.Seconds-mission.Start<15)
            {
                Play("Approach",$"Stand clear  •  {mission.Surface}   X {mission.Point.x:F0}   Z {mission.Point.z:F0}");
                return;
            }
            if (recent && mission.Stage==3 && freight)
            {
                Play("Down",contract.Site!=null ? $"Load the {contract.Name} chip  •  Confirm at the terminal" :
                    "Unload supplies  •  Pack the orange crate and confirm at the terminal");
                return;
            }
            if (recent && mission.Stage==4 && freight)
            {
                Play("Paid",mission.Note);
                return;
            }
            if (mission.Stage==5)
            {
                if (recent) Play("SignOff","Blackwater online  •  Channel open");
                return;
            }
            if (mission.Stage==1 && mission.Job>=1 && mission.Chip==0)
            {
                if (mission.Job==1) Remember(Landed | Repaired);
                Briefing(mission.Job);
                return;
            }
        }
        if (mission is { Job:>=2 }) return;
        var home = BlackwaterMission.Find(BlackwaterMission.Home);
        var harvest = BlackwaterMission.Find(BlackwaterMission.Harvest);
        if (home == null) return;
        // A native completion can arrive before the corresponding host
        // snapshot. Never send the greenhouse call during computer setup.
        if (home.Completed && (mission==null || mission.Job==0)) return;
        if (home.Completed && (history & Repaired) == 0)
        {
            Remember(Landed | Repaired);
            if (harvest?.Completed != true)
            {
                Play("Refuge", "Blackwater online  •  Grow switchgrass and produce charcoal");
                return;
            }
        }
        if (home.Completed && harvest?.Completed == true && (history & Produced) == 0)
        {
            Remember(Landed | Repaired | Produced);
            Play("Harvest", "Hay and charcoal secured  •  Keep the switchgrass growing");
            return;
        }
        if ((history & Landed) == 0 && !home.Completed)
        {
            Remember(Landed);
            Play(LandingTake, $"{LandingNote}\nShift + F7 for storm updates only");
        }
    }

    private static string LandingNote
    {
        get
        {
            var shore=SitesPlan.Locations[1];
            string address=BlackwaterMission.Address;
            string route=address==$"X {shore.X}, Z {shore.Z}" ? "  •  Mind the gap on the northbound bridge" : "";
            return $"Blackwater HQ  •  {address}{route}\n{BlackwaterMission.Direction}. A shelter anywhere on Titan counts.";
        }
    }

    private string Warning(in Front front,Vector3 position)
    {
        warningSeconds=(int)Math.Ceiling(front.Until);
        string bearing=Front.Compass(front.BearingAt(position.x,position.z));
        string wear=front.Category==5?"\nExposed gear and structures can take damage. Get under cover.":"";
        return $"Category {front.Category}  •  {front.Name}  •  From {bearing}  •  Arrives in {warningSeconds/60}:{warningSeconds%60:00}\n"+
            Prepare(front.Kind)+wear;
    }

    private static string Prepare(int kind)=>kind switch
    {
        1=>"Dust arrives before the rain. Get loose equipment under cover.",
        2=>"Wind power will drop out. Charge batteries and switch off spare loads.",
        3=>"Two squalls coming. Stay under cover through the lull.",
        4=>"Get under cover or within range of a lightning rod.",
        5=>"Carry a spare suit battery. Mark the route home before the whiteout.",
        6=>"Dust will cut solar output. Charge a spare cell and mark your way home.",
        7=>"Lightning and blowing snow. Get indoors with a spare suit battery.",
        8=>"A narrow rain band is coming. Check your methane collectors.",
        9=>"Move supplies uphill. Leave room in the tanks for runoff.",
        10=>"Stow loose gear. The wind can destroy entire stacks and fill open pits.",
        11=>"Secure loose gear and get inside a sealed room. Stay clear of the funnel.",
        _=>"Secure loose gear and take cover."
    };

    private static string AfterStorm(int kind)=>kind switch
    {
        4 or 7=>"Check exposed devices. A strike can switch them off.",
        1 or 8 or 9=>"Check tank capacity and drain flooded rooms.",
        2 or 5 or 6=>"Check your suit charge and station batteries.",
        10=>"Check excavations for windblown sediment.",
        11=>"Inspect the outer walls and check your suit for damage.",
        _=>"Inspect the station for damage."
    };
    private static string LandingTake => BlackwaterMission.Local switch {
        BlackwaterMission.Crew.Robot=>"Robot", BlackwaterMission.Crew.Both=>"Mixed",
        BlackwaterMission.Crew.Zrilian=>"Zrilian", _=>"Landing"
    };

    private void Briefing(int job)
    {
        var contract=MissionControl.Jobs[job];
        if(contract.Site is {} site)
        {
            string takeName=site.Take==null ? "Survey" : "Survey"+site.Take;
            Play(takeName,$"{contract.Name}  •  {site.Address}\n{contract.Brief}\nDefend the Survey Beacon for {site.Duration} s. Return the chip by rocket.");
            return;
        }
        if(job>=16)
        {
            if(job==MissionControl.ReserveJob){
                Play("Reserve","Charge a Station Battery to at least 90% within 100 m of the computer.\nStandard or large. You can switch it off once charged.");
                return;
            }
            string cargo=contract.A==null ? "" : $"\nShip {contract.QtyA} {contract.A} and {contract.QtyB} {contract.B} by rocket.";
            Play(job==MissionControl.WaterJob?"Water":contract.A!=null?"Consignment":null,$"{contract.Name}  •  {contract.Brief}{cargo}");
            return;
        }
        string take=job switch
        {
            0=>LandingTake, 1=>"Refuge", 2=>"WeatherKit", 3=>"Consignment", 4=>"Signal",
            5=>"Reinforce", 6=>"Shield", 7=>"Seals", 12=>"Grid", 13=>"Bedrock", 14=>"Garden",15=>"Seed", _=>"LastWatch"
        };
        string subtitle=job switch
        {
            0=>LandingNote,
            1=>"Grow switchgrass. Keep one hay and one charcoal.\nRecycle spare hay, centrifuge the slag and smelt the biomass.",
            2=>"Power an outdoor Weather Station within 100 m of the computer.\nAim a powered dish at the Wayfarer for storm calls. A small dish works.\n"+WeatherRelay.Target,
            13=>"Run a Deep Miner near Blackwater HQ at X 16, Z 24.\nSwitch on a Centrifuge to separate cobalt and nickel from the dirty ore.",
            8=>"Last watch  •  Stay on Titan or take a one-way flight to open space",
            >=12=>contract.Brief,
            _=>$"{contract.Name}  •  {contract.Brief}\nShip {contract.QtyA} {contract.A} and {contract.QtyB} {contract.B} by rocket."
        };
        Play(take,subtitle);
    }

    // Keep a win until the current call ends, even through a pause. A howl
    // warning only makes sense while the crew can still hear the pack.
    private void HearPack(bool listening,bool howling,bool won)
    {
        pendingVictory=listening && (history & PackCelebrated)==0 && (pendingVictory || won);
        pendingHowl=listening && !pendingVictory && (history & CallerExplained)==0 && howling;
        if(pendingHowl || pendingVictory)pendingContact=false;
        if(pendingVictory && explainingHowl)Stop();
    }

    private bool ReportPack()
    {
        if(pendingVictory){
            pendingVictory=false;
            Remember(PackCelebrated);
            Play("PackClear","Yes! You got the whole pack!\nYou stopped the call before the Frost Burrower arrived.");
            return true;
        }
        if(!pendingHowl)return false;
        pendingHowl=false;
        Remember(HowlExplained | CallerExplained | ContactReported);
        explainingHowl=true;
        Play("HuntCaller","Shoot the caller with the glowing throat to stop the howl.\nFrost Burrower at 25 seconds. Rifthawk at 60. The next caller needs 30 seconds to start.");
        return true;
    }

    private void Remember(int bits)
    {
        history |= bits;
        // This preference only suppresses repeated dialogue on the listening
        // machine. It is never consulted to complete an objective or pay a crew.
        PlayerPrefs.SetInt(historyKey, history);
    }

    private void RefreshVolume()
    {
        float gain = Settings.SoundOn ? volume : 0f;
        if (!speaker.outputAudioMixerGroup && AudioManager.Instance?.MixerGroups.TryGetValue(Group, out var group) == true)
            speaker.outputAudioMixerGroup = group;
        if (!speaker.outputAudioMixerGroup)
            gain *= Mathf.Clamp01(Settings.CurrentData.MasterVolume / 100f) * Mathf.Clamp01(Settings.CurrentData.SoundVolume / 100f);
        speaker.volume = gain*reception;
    }

    // All supplied clips are mono 24 kHz, signed 16-bit PCM with a 44-byte
    // header. Reuse the same key and release for every message, including
    // future contracts. Only load a take when it is first needed.
    private float[] Read(string name)
    {
        if (recordings.TryGetValue(name, out var samples)) return samples;
        byte[] bytes = File.ReadAllBytes(Path.Combine(root, name + ".wav"));
        if (bytes.Length <= 44 || bytes.Length > 2 * Rate * 45 + 44 ||
            BitConverter.ToInt16(bytes, 20) != 1 || BitConverter.ToInt16(bytes, 22) != 1 ||
            BitConverter.ToInt32(bytes, 24) != Rate || BitConverter.ToInt16(bytes, 34) != 16 ||
            BitConverter.ToInt32(bytes, 40) != bytes.Length - 44)
            throw new InvalidDataException("Unexpected radio asset format for " + name);
        samples = new float[(bytes.Length - 44) / 2];
        for (int i = 0; i < samples.Length; i++) samples[i] = BitConverter.ToInt16(bytes, 44 + i * 2) / 32768f;
        // Keep the call sign and squelch resident. Bound memory even on a
        // long save where every dialogue variation has eventually played.
        if(name is not ("Open" or "Release" or "Five")){
            if(recentVoices.Count>=10)recordings.Remove(recentVoices.Dequeue());
            recentVoices.Enqueue(name);
        }
        recordings[name] = samples;
        return samples;
    }

    private void Play(string name, string caption, bool includeTime = false)
    {
        storyCall=name==null || name!="Clear" && !name.StartsWith("Storm",StringComparison.Ordinal)
            && !name.StartsWith("Passed",StringComparison.Ordinal);
        message = caption;
        remaining = Mathf.Clamp(caption.Length/16f,5f,13f);
        if (name==null || volume <= 0f) return;
        try
        {
            const string leadKey=Titan.Id+".mercer.take.Five";
            int opening=includeTime ? PlayerPrefs.GetInt(leadKey,1) : 0;
            float[] key = Read("Open"), lead = includeTime ? Read(RadioTakes.Name("Five",opening)) : Array.Empty<float>();
            string keyName=Titan.Id+".mercer.take."+name;
            int variants=RadioTakes.Count(name);
            int index=variants==1 ? 0 : PlayerPrefs.GetInt(keyName,1);
            string take=RadioTakes.Name(name,index);
            float[] voice = Read(take), end = Read("Release");
            int length = key.Length + lead.Length + voice.Length + end.Length;
            playing = AudioClip.Create("Kraken Mare / " + name, length, 1, Rate, false);
            int offset = 0;
            foreach (var piece in new[] { key, lead, voice, end })
            {
                if (piece.Length > 0 && !playing.SetData(piece, offset)) throw new InvalidDataException(name);
                offset += piece.Length;
            }
            RefreshVolume();
            speaker.clip = playing;
            speaker.Play();
            if(variants>1)PlayerPrefs.SetInt(keyName,(index+1)%variants);
            if(includeTime)PlayerPrefs.SetInt(leadKey,(opening+1)%RadioTakes.Count("Five"));
            // The short Refuge take ends well before its recipe can be read.
            remaining = captions ? Mathf.Max(remaining,playing.length+.15f) : playing.length+.15f;
        }
        catch (Exception ex)
        {
            if (!mutedWarning) Debug.LogWarning("Kraken Mare radio unavailable. " + ex.Message);
            mutedWarning = true;
        }
    }

    internal void Show()
    {
        if (Event.current.type!=EventType.Repaint || !captions || remaining <= 0 || paused ||
            string.IsNullOrEmpty(message) || storyCall && TitanListener.Quiet) return;
        int font = Mathf.Clamp(Screen.height / 66, 13, 22);
        style ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleCenter, wordWrap = true };
        float width = Mathf.Min(Screen.width * .84f, font * 53f);
        int alert=pendingHowl ? 2 : pendingContact ? 1 : 0;
        if(lastCaption!=message || alert!=lastAlert || width!=captionWidth || style.fontSize!=font){
            lastCaption=message;
            lastAlert=alert;
            captionWidth=width;
            style.fontSize=font;
            style.normal.textColor=new Color(1f,.86f,.61f,1f);
            subtitle.text="MERCER   /   ORBITAL CONTROL\n"+message+(alert==2 ?
                "\nDrop the glowing caller! Frost Burrower at 25 seconds, Rifthawk at 60." :
                alert==1 ? "\nAlien contact nearby   •   Watch the ground" : "");
            captionHeight=Mathf.Max(font*3.15f,style.CalcHeight(subtitle,width)+8f);
        }
        float top=Mathf.Clamp(AlienArms.WeaponHudTop-captionHeight-10f,0f,Screen.height*.76f);
        style.Draw(new Rect((Screen.width-width)/2f,top,width,captionHeight),subtitle,false,false,false,false);
    }

    private void Stop()
    {
        playingDiary=-1;
        nightCall=false;
        speaker.Stop();
        liveNotice=HuntNotice.None;
        liveWayfarer=0;
        speaker.clip = null;
        if (playing) Object.Destroy(playing);
        playing = null;
        explainingHowl=false;
        firstWatch=false;
        warningSeconds=-1;
        storyCall=false;
        remaining = 0;
        message = null;
    }

    public void Dispose()
    {
        diaryRequest=-1;
        requested=-1;
        Stop();
        Object.Destroy(receiver);
        recordings.Clear();
        recentVoices.Clear();
    }
}

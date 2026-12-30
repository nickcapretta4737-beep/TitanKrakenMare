namespace KrakenMare;

internal static partial class Rescue
{
    // Test the visibility decision made before projecting a marker in Unity.
    private static void ResetHud(){}
    private static void Check(bool ok,string reason)
    {
        if(!ok)throw new Exception(reason);
    }

    private static Human Crew(long id,ulong owner,bool local=false)
    {
        var person=new Human{ReferenceId=id,OwnerClientId=owner,IsLocalPlayer=local};
        person.OrganBrain=new Brain{ReferenceId=id+100,ParentEntity=person};
        person.Organs.Add(person.OrganBrain);
        Human.AllHumans.Add(person);
        Thing.Registry.Add(id,person);
        if(local)InventoryManager.ParentHuman=person;
        return person;
    }

    private static (Human,Human) Begin(bool networkClient=false)
    {
        Reset();
        Human.AllHumans.Clear();
        Thing.Registry.Clear();
        Transport.Sent.Clear();
        Time.timeAsDouble=10;
        GameManager.RunSimulation=!networkClient;
        NetworkManager.IsClient=networkClient;
        var patient=Crew(1,10);
        var medic=Crew(2,20,true);
        if(networkClient)patient.State=EntityState.Unconscious;
        else KnockDown(patient);
        return (patient,medic);
    }

    private static void KnockDown(Human patient)
    {
        patient.DamageState.Brute=100;
        Check(!BodyDamage(patient) && patient.State==EntityState.Unconscious && Remaining(patient)==60,
            "co-op critical injury must enter one minute of triage");
        // The injury starts on this frame. Its preceding delta predates the injury.
        Time.deltaTime=.5f;
        Tick(false);
        Check(Remaining(patient)==60 && Transport.Sent.Last().Seconds==60,"first pulse shortened");
    }

    private static HealthInjector Dose(Human medic)
    {
        var dose=new HealthInjector{RootParentHuman=medic,ParentSlot=medic.LeftHandSlot,ReferenceId=500};
        medic.LeftHandSlot.Item=dose;
        Thing.Registry.Add(dose.ReferenceId,dose);
        return dose;
    }

    private static void Advance(float seconds)
    {
        Time.deltaTime=seconds;
        Time.timeAsDouble+=seconds;
        Tick(false);
    }

    private static void TestWindow()
    {
        var (p,m)=Begin();
        Human.AllHumans.Remove(m);
        Reset();
        p.State=EntityState.Alive;
        Check(BodyDamage(p) && !Critical(p),"solo death should not enter triage");
        Human.AllHumans.Add(m);
        p.State=EntityState.Unconscious;
        Check(!CanGuide(m,p),"normal knockout is not a rescue");
        p.State=EntityState.Alive;
        KnockDown(p);
        Advance(.25f);
        Check(Transport.Sent.Last().Seconds==60 && CanGuide(m,p),"initial alert");
        Advance(58.75f);
        Check(Remaining(p)==1 && !BodyDamage(p) && Remaining(p)==1,"repeat damage refreshed the timer");
        Tick(true);
        Check(Remaining(p)==1,"paused rescue expired");
        Advance(.75f);
        Check(CanGuide(m,p) && p.State==EntityState.Unconscious,"early timeout");
        Advance(.25f);
        Check(p.IsDead && !CanGuide(m,p) && !down.ContainsKey(1) && Transport.Sent.Last().Seconds==0,
            "timeout must kill, clear and notify at 60 seconds");
        Console.WriteLine("PASS solo, ordinary knockout, repeat injury, pause and 60-second timeout");
    }

    private static void TestVisibility()
    {
        var (p,m)=Begin();
        var second=Crew(3,30);
        KnockDown(second);
        Advance(.5f);
        Check(CanGuide(m,p) && CanGuide(m,second),"all simultaneous casualties");
        p.IsLocalPlayer=true;
        Check(!CanGuide(p,p) && !CanGuide(p,second),"downed viewer");
        p.IsLocalPlayer=false;
        m.IsSleeping=true;
        Check(!CanGuide(m,p),"sleeping viewer");
        m.IsSleeping=false;
        p.OrganBrain.IsOnline=false;
        Check(!CanGuide(m,p),"offline target");
        p.OrganBrain.IsOnline=true;
        Check(CanGuide(m,p),"reconnected target");
        m.IsLocalPlayer=false;
        Check(!CanGuide(m,p),"remote viewer");
        m.IsLocalPlayer=true;
        p.State=EntityState.Dead;
        var replacement=Crew(4,p.OwnerClientId);
        Check(!CanGuide(m,p) && !CanGuide(m,replacement),"respawn inherited marker");
        Advance(.1f);
        Check(Transport.Sent.Any(s=>s.Id==1 && s.Seconds==0) && CanGuide(m,second),"respawn lost other marker");
        second.IsBeingDestroyed=true;
        Advance(.1f);
        Check(!CanGuide(m,second) && down.IsEmpty,"body destruction");
        Console.WriteLine("PASS multiple casualties, viewer state, disconnect, respawn and destroyed body");
    }

    private static void TestInjection()
    {
        var (p,m)=Begin();
        var dose=Dose(m);
        Advance(58f);
        Thing.DelayedActionInstance result=null;
        var action=new Attack(m.LeftHandSlot,m.RightHandSlot,p.CenterPosition,p,1f,null,false,false);
        Inject(p,action,true,ref result);
        Check(result.Success && result.Duration==1 && dose.IsBeingDestroyed && p.DamageState.Brute==50,
            "successful dose and restored health");
        Check(!CanGuide(m,p) && p.State==EntityState.Alive && down.IsEmpty && Transport.Sent.Last().Seconds==0,
            "revival must clear the marker and send zero immediately");
        Check(!GiveUp(p),"pre-revival prompt cannot respawn a revived character");
        Expeditions.Known=1;
        var (second,doctor)=Begin();
        var treatment=Dose(doctor);
        Thing.DelayedActionInstance improved=null;
        Inject(second,new Attack(doctor.LeftHandSlot,doctor.RightHandSlot,second.CenterPosition,second,1f,null,false,false),true,ref improved);
        Check(improved.Success && treatment.IsBeingDestroyed && second.DamageState.Brute==25,"Alien physiology restores 75% health");
        Expeditions.Known=0;

        foreach(bool late in new[]{false,true}){
            (p,m)=Begin();
            dose=Dose(m);
            Advance(59);
            new RescueRequest{Patient=1,Medic=2,Injector=dose.ReferenceId,Seed=42}.Process(20);
            Advance(late?1:.5f);
            Check(p.State==(late?EntityState.Dead:EntityState.Alive) && dose.IsBeingDestroyed!=late,
                "remote injection at timeout");
            Check(!CanGuide(m,p) && Transport.Sent.Last().Seconds==0,"remote clear");
        }
        Console.WriteLine("PASS local and remote revivals, 50% health, late request and delayed respawn prompt");
    }

    private static void TestSave()
    {
        var (p,m)=Begin();
        Advance(47.5f);
        var copy=new BrainSaveData{ReferenceId=p.OrganBrain.ReferenceId,ParentReferenceId=p.ReferenceId};
        Save(copy);
        Check(copy.LogicStack==Marker+"12.5","countdown precision");
        foreach(var (value,expected) in new[]{("12.5",13),("60",60),("92.5",60),("120",60),("0",0),
            ("121",0),("NaN",0),("bad",0)}){
            Reset();
            copy.LogicStack=Marker+value;
            Load(new XmlSaveLoad.WorldData{Things=[copy]});
            Advance(0);
            Check(Remaining(p)==expected && CanGuide(m,p)==(expected>0),"restored countdown "+value);
        }
        Reset();
        copy.LogicStack=Marker+"20";
        copy.ReferenceId++;
        Load(new XmlSaveLoad.WorldData{Things=[copy]});
        Advance(0);
        Check(!CanGuide(m,p),"wrong saved brain");
        Console.WriteLine("PASS save precision, legacy cap, invalid saves and mismatched brain");
    }

    private static void TestClient()
    {
        var (p,m)=Begin(true);
        void Pulse(long sequence,int seconds,long sender=1,long body=1){
            using var stream=new MemoryStream();
            new RescuePulse{Seed=42,Id=body,Sequence=sequence,Seconds=seconds}.Serialize(new RocketBinaryWriter(stream));
            stream.Position=0;
            var copy=new RescuePulse();
            copy.Deserialize(new RocketBinaryReader(stream));
            copy.Process(sender);
        }
        Pulse(1,60,99);
        Pulse(2,61);
        Advance(.25f);
        Check(!CanGuide(m,p),"untrusted or invalid timer");
        Pulse(3,58);
        Pulse(2,59);
        Advance(.25f);
        Check(remoteActive && CanGuide(m,p) && Remaining(p)==58,"out of order positive pulses");
        Advance(1.25f);
        Check(Remaining(p)==57,"countdown between pulses");
        Pulse(4,0);
        Advance(.25f);
        Check(!remoteActive && !CanGuide(m,p),"zero must clear even before the native body wakes");
        Pulse(3,58);
        Advance(.25f);
        Check(!CanGuide(m,p),"delayed pulse must not restore a cleared marker");
        Pulse(5,60);
        Advance(.25f);
        Check(CanGuide(m,p),"new critical injury on same body");
        p.State=EntityState.Alive;
        Check(!CanGuide(m,p),"wake before zero");
        p.State=EntityState.Unconscious;
        Advance(6f);
        Check(!CanGuide(m,p),"lost connection must not freeze a marker");
        Pulse(6,55);
        var second=Crew(3,30);
        second.State=EntityState.Unconscious;
        Pulse(7,60,body:3);
        Advance(.25f);
        Check(CanGuide(m,p) && CanGuide(m,second),"two remote markers");
        Pulse(8,0,body:3);
        Advance(.25f);
        Check(remoteActive && CanGuide(m,p) && !CanGuide(m,second),"remote cleanup must be per body");
        Pulse(9,1);
        Advance(.25f);
        Advance(1f);
        Check(!CanGuide(m,p),"last second must expire even if the zero pulse is lost");
        Pulse(10,35);
        Reset();
        Advance(.25f);
        Check(!remoteActive && !CanGuide(m,p),"queued pulse survived world reset");
        Console.WriteLine("PASS serialized timers, ordering, terminal zero, new injury, expiry and world reset");
    }

    public static void Main()
    {
        TestWindow();
        TestVisibility();
        TestInjection();
        TestSave();
        TestClient();
        TestBandages();
    }
}

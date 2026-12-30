namespace KrakenMare;

internal static partial class AlienArms
{
    private static int checks;
    private static void Check(bool pass,string message)
    {
        if(!pass)throw new Exception(message);
        checks++;
    }

    // Measurements from Stationeers' character rig. Local X runs toward
    // the wrist. Only the slot's Z and finger spread mirror across hands.
    sealed class Rig
    {
        internal readonly Transform collar,shoulder,elbow,wrist,slot,index;
        internal Rig(float side,Slot hand)
        {
            string suffix=side<0?"l":"r";
            collar=new(null,"clavicle_"+suffix,new(.0258f*side,0,0));
            shoulder=new(collar,"arm",new(.1184f*side,0,0));
            elbow=new(shoulder,"elbow",new(0,-.1819f,0));
            wrist=new(elbow,"hand",new(0,0,.1693f));
            index=new(new(wrist,"index_01_"+suffix,new(-.0886f,-.0064f,.0309f*side)),"fingertip",new(-.0531f,0,0));
            _=new Transform(new(wrist,"middle_01_"+suffix,new(-.0887f,-.0073f,.0081f*side)),"middle",new(-.0598f,0,0));
            hand.Location=slot=new(wrist,"slot",new(-.0836f,.0298f,-.0015f*side));
        }
        internal void Reset()=>collar.localRotation=shoulder.localRotation=elbow.localRotation=wrist.localRotation=Quaternion.identity;
        internal void CheckLengths(){
            Check(Math.Abs(Vector3.Distance(shoulder.position,elbow.position)-.1819f)<.0001f,"upper arm stretch");
            Check(Math.Abs(Vector3.Distance(elbow.position,wrist.position)-.1693f)<.0001f,"forearm stretch");
        }
    }

    static void Scenario(string id,bool left,bool pov,int fps,bool heldTool)
    {
        string context=$"{id}, left={left}, local={pov}, {fps}fps, tool={heldTool}";
        float side=left?-1:1;
        var human=new Human{IsLocalPlayer=pov};
        var trigger=left?human.LeftHandSlot:human.RightHandSlot;
        var other=left?human.RightHandSlot:human.LeftHandSlot;
        InventoryManager.ActiveHandSlot=trigger;
        trigger.Other=other; other.Other=trigger;
        var firing=new Rig(side,trigger);
        var support=new Rig(-side,other);
        if(heldTool)other.Content=new Thing();
        var gun=new ProjectileLauncher{RootParentHuman=human,ParentSlot=trigger,PrefabName=id,transform=new(trigger.Location)};
        trigger.Content=gun;
        FitFiringGrip(gun);
        Vector3 off=gun.LocalOffSetInHand,rot=gun.LocalRotationInHand;
        if(!left){off.z*=-1;rot.x*=-1;rot.y*=-1;}
        gun.transform.SetLocalPositionAndRotation(off,Quaternion.Euler(rot));
        var shell=new Transform(gun.transform,ShellName);
        var action=new Transform(shell,SlideName);
        var mag=new Transform(shell,InsertName);
        double clock=10;
        double before=0;float slip=0;Vector3 oldGrip=default;
        bool checkingReload=false;
        Time.timeAsDouble=clock;
        CameraController.CurrentCamera.transform.rotation=Quaternion.identity;
        CameraController.CurrentCamera.transform.position=new(0,.265f,.1045f);
        Equipped(gun,human);
        Check(held.Count==1,"tracking");
        void Frame(double at){
            Time.timeAsDouble=at;
            firing.Reset();support.Reset();
            TickMotion();
            firing.CheckLengths();support.CheckLengths();
            if(checkingReload && at-before<.009f && at>before)
                slip=Math.Max(slip,Vector3.Distance(oldGrip,shell.TransformPoint(Palm)));
            before=at;oldGrip=shell.TransformPoint(Palm);
            if(heldTool)Check(support.wrist.rotation==Quaternion.identity,"occupied hand moved: "+context);
            Check(float.IsFinite(shell.position.magnitude),"finite transform");
        }
        for(int i=0;i<=fps;i++)Frame(clock+(double)i/fps);
        clock+=1;
        Vector3 origin=shell.TransformPoint(Palm);
        Check(origin.x*side>0 && origin.y<.1f && origin.z>0,"correct hand and hemisphere "+context+" "+origin);
        if(pov){
            // Project the slide or the front of the receiver from the native
            // reference eye, checking the narrowest 50-degree vertical FOV.
            float x=id is Pistol or ArcPistol ? .1f:-.16f;
            float y=id==Sniper?.081f:.036f;
            Vector3 point=shell.TransformPoint(new(x,y,0))-CameraController.CurrentCamera.transform.position;
            Check(point.z>.1f && point.y/point.z is >-.466f and <-.082f &&
                side*point.x/point.z is >.1f and <.62f,"framing "+context+" "+point);
        }
        if(!heldTool && id is Smg or ArcCarbine or Shotgun or Sniper){
            var point=id switch{
                Shotgun=>new Vector3(-.293f,-.065f,0),
                Sniper=>new Vector3(-.293f,-.032f,0),
                Smg=>new Vector3(-.220f,-.034f,0),
                _=>new Vector3(-.238f,-.039f,0)
            };
            float error=Vector3.Distance(shell.TransformPoint(point),support.slot.position);
            Check(error<.015f,"support slip "+context+" "+error);
        }
        void Fire()=>AnimateDischarge(gun,new(){Action=InteractableType.Activate,State=1});
        void Follow(float seconds){
            for(int i=1;i<=fps*seconds;i++)Frame(clock+(double)i/fps);
            Frame(clock+seconds);
            clock+=seconds;
        }
        if(pov && id!=Sniper){
            var eye=CameraController.CurrentCamera.transform;
            var (rear,front,line)=id switch{
                Pistol=>(.113f,-.123f,.0485f),Smg=>(.036f,-.253f,.078f),
                ArcPistol=>(.097f,-.146f,.0675f),ArcCarbine=>(.041f,-.292f,.092f),
                _=>(.065f,-.474f,.0625f)
            };
            void Aligned(){
                foreach(float x in new[]{rear,front}){
                    var point=shell.TransformPoint(new(x,line,0))-eye.position;
                    var local=Quaternion.Inverse(eye.rotation)*point;
                    Check(Math.Abs(local.x)<.0001f && Math.Abs(local.y)<.0001f && local.z>.105f,
                        "sight alignment "+context+" "+local);
                }
                Check(Vector3.Distance(shell.TransformPoint(Palm),trigger.Location.position)<.009f,"grip "+context);
                if(!heldTool && id is Smg or ArcCarbine or Shotgun){
                    var contact=shell.InverseTransformPoint(support.slot.position);
                    float underside=id==Shotgun?-.065f:id==Smg?-.034f:-.039f;
                    Check(Math.Abs(contact.z)<.01f && Math.Abs(contact.y-underside)<.01f && contact.x<.035f,
                        "aim support "+context+" "+contact);
                }
            }
            void Raise(bool up){
                int frames=(int)Math.Ceiling(fps*.16f);
                var previous=shell.TransformPoint(Palm);
                for(int i=1;i<=frames;i++){
                    float u=(float)i/frames;
                    float ease=u*u*(3-2*u);
                    Scope.iron=up?ease:1-ease;
                    Frame(clock+.16*i/frames);
                    var current=shell.TransformPoint(Palm);
                    Check(Vector3.Distance(current,previous)*frames<.44f,"sight transition "+context);
                    previous=current;
                }
                clock+=.16;
            }
            Raise(true);
            Aligned();
            foreach(float pitch in new[]{-80f,-55f,0,30,60}){
                eye.rotation=Quaternion.Euler(pitch,17,5);
                Frame(clock+=1d/fps);
                Aligned();
            }
            eye.rotation=Quaternion.identity;
            Follow(.5f);
            Aligned();
            Fire();
            Frame(clock+.042);
            Check((shell.rotation*(-Vector3.right)).y>.01f,"sight recoil "+context);
            if(id==Shotgun){
                Frame(clock+.30);
                Check(Vector3.Distance(action.TransformPoint(new(-.293f,-.065f,0)),support.slot.position)<.015f,"aimed pump stroke "+context);
            }
            Frame(clock+=.64);
            Aligned();
            gun.Slots[0].Content=new Thing{ReferenceId=4};
            Frame(clock);
            Follow((float)ReloadTime(gun)*.45f);
            Check(Math.Abs(shell.TransformPoint(Palm).x)>.03f,"sights clear for reload "+context);
            Follow((float)ReloadTime(gun)*.65f);
            Aligned();
            Raise(false);
            Check(shell.localPosition==Vector3.zero && shell.localRotation==Quaternion.identity,"sight exit "+context);
            origin=shell.TransformPoint(Palm);
        }else if(pov){
            // At rest a braced rifle should breathe without drifting away.
            var start=shell.rotation*(-Vector3.right);
            Follow(1f);
            float drift=((shell.rotation*(-Vector3.right))-start).magnitude;
            Check(drift>.0005f && drift<.009f,"gentle rifle motion "+context);
            origin=shell.TransformPoint(Palm);
        }else{
            Scope.iron=1;
            Frame(clock);
            Check(Vector3.Distance(shell.TransformPoint(Palm),origin)<.0001f,"observer aim isolation "+context);
            Scope.iron=0;
        }
        Fire();
        Frame(clock+.015);
        var tip=firing.index.TransformPoint(new(-.045f,0,0));
        float triggerError=Vector3.Distance(tip,shell.TransformPoint(new(.015f,-.059f,0)));
        Check(triggerError<.005f,"trigger finger off "+context+" "+triggerError);
        Frame(clock+.042);
        Check((shell.rotation*(-Vector3.right)).y>.005f,"no kick "+context);
        if(id==Sniper){
            Frame(clock+.396);
            Check(Math.Abs(action.localPosition.x-.100f)<.0001f,"bolt stroke");
            var knob=action.TransformPoint(new(.040f,.012f,.071f*side));
            Check(Vector3.Distance(firing.slot.position,knob)<.014f,"bolt hand slip "+context);
            Frame(clock+.8);
            Check(action.localPosition.magnitude<.001f,"bolt not locked");
        }else if(id==Shotgun){
            Frame(clock+.30);
            Check(Math.Abs(action.localPosition.x-.095f)<.0001f,"pump stroke");
            Check(Vector3.Distance(action.TransformPoint(new(-.293f,-.065f,0)),support.slot.position)<.015f,"pump slip "+context);
        }else if(Electric(id))Check(action.localPosition.x<=.012f,"sleeve overtravel");
        else Check(action.localPosition.x>.043f,"slide has not opened");
        Frame(clock+1.2);
        clock+=1.2;
        Check(Vector3.Distance(origin,shell.TransformPoint(Palm))<.005f,"drift after recoil "+context);
        checkingReload=true;
        reloadSound=0;
        gun.Slots[0].Content=new Thing{ReferenceId=2};
        Frame(clock);
        double duration=ReloadTime(gun);
        Follow((float)(duration*(id is Sniper or Shotgun?.48:.403)));
        Check(mag.localScale==Vector3.zero,"hidden between inserts");
        Follow((float)(duration*.64));
        Check(mag.localScale==Vector3.one && mag.localPosition.magnitude<.0001f,"insert return");
        Check(reloadSound==1,"single reload sound");
        if(fps==120)Check(slip<.021f,"reload snapped by "+slip+" m "+context);
        checkingReload=false;
        gun.Slots[0].Content=null;
        Fire();
        Follow(.92f);
        if(id is Sniper or Pistol or Smg)Check(action.localPosition.x>.04f,"empty hold");
        gun.Slots[0].Content=new Thing{ReferenceId=3};
        Frame(clock);
        Follow((float)duration+.06f);
        Check(action.localPosition.magnitude<.0001f,"empty reload closing");
        // Turn and walk, then stand still to catch cumulative transform drift.
        human.CenterPosition=Vector3.zero;
        for(int i=1;i<=fps;i++){
            float u=(float)i/fps;
            human.CenterPosition=Vector3.forward*(3*u);
            CameraController.CurrentCamera.transform.rotation=Quaternion.Euler(8*u,35*u,0);
            Frame(clock+u);
        }
        clock++;
        human.IsRagdoll=true;
        Frame(clock+.01);
        Check(firing.wrist.rotation==Quaternion.identity && support.wrist.rotation==Quaternion.identity,"ragdoll override");
        // Stow immediately at the peak, while a left-handed rifle's action
        // is still mirrored and the shooter's hand is on its bolt.
        human.IsRagdoll=false;
        clock+=.012;
        Frame(clock);Fire();
        Frame(clock+(id==Sniper?.396:.04));
        gun.ParentSlot=null;
        Frame(clock+.401);
        Check(held.Count==0 && action.localScale==Vector3.one && action.localRotation==Quaternion.identity &&
            shell.localPosition==Vector3.zero && shell.localRotation==Quaternion.identity,"restore");
    }

    public static void Main()
    {
        foreach(var id in new[]{Pistol,Smg,Shotgun,Sniper,ArcPistol,ArcCarbine})
        foreach(bool left in new[]{false,true})
        foreach(bool pov in new[]{false,true})
        foreach(int fps in new[]{30,120}){
            Scenario(id,left,pov,fps,false);
            if(id is not (Shotgun or Sniper))Scenario(id,left,pov,fps,true);
        }
        Console.WriteLine($"{checks} pose checks passed for six guns, both hands, support, sight, action, reload and stow.");
    }
}

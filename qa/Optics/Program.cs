namespace KrakenMare;

internal static partial class AlienArms
{
    private static Camera view,sky,ui;
    private static ProjectileLauncher rifle;
    private static Renderer barrel,body,hidden;
    private static Image dot,off,extra;
    private static int checks;

    private static void Check(bool ok,string reason)
    {
        if(!ok)throw new Exception("Optics: "+reason);
        checks++;
    }

    private static void Setup()
    {
        Scope.Reset();
        ViewKick.Stop();
        WorldManager.IsGamePaused=false;
        GameManager.GameState=GameState.Running;
        Cursor.visible=false;
        Application.isFocused=OnTitan=true;
        CameraController.CinematicMode=CameraController.IsThirdPerson=false;
        CameraController.CameraSensitivity=2.4f;
        CameraController.CurrentCamera=view=new(){fieldOfView=83};
        sky=new(){fieldOfView=63};
        ui=new(){fieldOfView=46,orthographic=true};
        CameraController.Instance.ControlledCameras=[view,sky,null,ui,sky];
        rifle=new(){parts=[barrel=new(),hidden=new(){forceRenderingOff=true}]};
        body=rifle.RootParentHuman.CosmeticsBehaviour.BodyRenderer;
        InventoryManager.CurrentMode=InventoryManager.Mode.Normal;
        InventoryManager.Instance=new();
        InventoryManager.Instance.UiCursor.parts=[dot=new(),off=new(){enabled=false},extra=new()];
        InventoryManager.ActiveHandSlot=new(){held=rifle};
        GUI.calls.Clear();
        Time.timeAsDouble=10;
    }

    static void Toggle(){KeyManager.press=true;Scope.Update();}
    static bool Five(float f,float before)=>MathF.Abs(MathF.Tan(before*MathF.PI/360)/MathF.Tan(f*MathF.PI/360)-5)<.001f;
    static void Enter()
    {
        Toggle();
        Check(Scoped && Five(view.fieldOfView,83) && Five(sky.fieldOfView,63) && ui.fieldOfView==46,"5x projection");
        Check(Mathf.Approximately(CameraController.CameraSensitivity,.48f),"scaled sensitivity");
        Check(!dot.enabled && !off.enabled && !Cursor.visible,"native pip");
        Check(barrel.forceRenderingOff && body.forceRenderingOff && hidden.forceRenderingOff,"occlusion");
    }

    static void Restored(string reason,bool hip=false)
    {
        Check(!Scope.Active && !Scoped && view.fieldOfView==83 && sky.fieldOfView==63 && ui.fieldOfView==46,reason+" lens");
        Check(CameraController.CameraSensitivity==2.4f,reason+" sensitivity");
        Check(dot.enabled==!hip && !off.enabled && extra.enabled,reason+" native pip");
        Check(!barrel.forceRenderingOff && !body.forceRenderingOff && hidden.forceRenderingOff,reason+" renderers");
    }

    static void CheckMask()
    {
        Setup();
        Scope.Update();
        Check(!dot.enabled && !Scoped && !Scope.Active,"no pip or magnification at rifle hip");
        Check(Scope.Direction(rifle,view)==view.transform.forward,"no hidden hip spread");
        var cursor=InventoryManager.Instance.UiCursor;
        Check(extra.enabled && !off.enabled && cursor.lookups==1,"only native cursor image suppressed");
        Enter();
        Event.current.type=EventType.Layout;
        Scope.Show();
        Check(GUI.calls.Count==0,"layout must not paint");
        Event.current.type=EventType.Repaint;
        Texture2D mask=null;
        foreach(var (w,h) in new[]{(1920,1080),(2560,1440),(3440,1440),(1080,1920),(3840,2160)})
        {
            (Screen.width,Screen.height)=(w,h);
            GUI.calls.Clear();
            Scope.Show();
            Check(!dot.enabled && GUI.color==Color.original && GUI.calls.Count==9,"rim, lens and two outlined hairlines");
            var center=GUI.calls.Single(c=>c.texture!=Texture2D.whiteTexture);
            mask??=center.texture;
            Check(center.texture==mask,"no per-frame texture");
            Check(center.area.width==center.area.height && MathF.Abs(center.area.x*2+center.area.width-w)<.01f &&
                MathF.Abs(center.area.y*2+center.area.height-h)<.01f,"centred round scope on entry");
            int n=(int)MathF.Sqrt(mask.pixels.Length);
            Check(mask.pixels[0].a==255 && mask.pixels[n*n/2+n/2].a==0,"dark rim, transparent lens");
            var bar=GUI.calls[^2].area;
            var post=GUI.calls[^1].area;
            Check(bar.height is >=1 and <=2 && post.width==bar.height && bar.width>center.area.width*.9f &&
                post.height==bar.width,"thin vertical and horizontal lines");
            float dx=0,dy=0;
            for(int i=1;i<=120;i++){
                Time.timeAsDouble=10+i*.1;
                Scope.Update();
                GUI.calls.Clear();
                Scope.Show();
                var a=GUI.calls[^2].area;
                var b=GUI.calls[^1].area;
                var lens=GUI.calls[4].area;
                float x=b.x+b.width/2,y=a.y+a.height/2;
                Check(MathF.Abs(x-lens.x-lens.width*.5f)<.001f && MathF.Abs(y-lens.y-lens.height*.5f)<.001f,
                    "reticle remains on optical axis");
                dx=MathF.Max(dx,MathF.Abs(x-w*.5f));
                dy=MathF.Max(dy,MathF.Abs(y-h*.5f));
                var aim=Scope.Direction(rifle,view);
                float pixels=h/(2*MathF.Tan(view.fieldOfView*MathF.PI/360));
                Check(MathF.Abs(w*.5f+pixels*aim.x/aim.z-x)<.002f &&
                    MathF.Abs(h*.5f-pixels*aim.y/aim.z-y)<.002f,"projected shot meets intersection");
                Time.timeAsDouble+=.01;
                Check(Scope.Direction(rifle,view)==aim,"use last visible aim until repaint");
            }
            float edge=Math.Min(w,h);
            Check(dx/edge is >.0019f and <.0021f && dy/edge is >.0026f and <.0028f,"subtle breathing bounds");
            Time.timeAsDouble=10;
        }
        Toggle();
        Restored("scope down",true);
        Check(cursor.lookups==1,"cached pip across 600 frames and zoom toggle");
        Scope.Reset();
        Check(!mask && dot.enabled,"release mask texture and restore pip");
    }

    static void CheckHip()
    {
        Setup();
        Scope.Update();
        InventoryManager.ActiveHandSlot.held=new(){PrefabName="Pistol"};
        Scope.Update();
        Restored("switched away at hip");
        Setup();
        Scope.Update();
        WorldManager.IsGamePaused=true;
        Scope.Show();
        Restored("pause with rifle lowered");
        Setup();
        dot.enabled=false;
        Scope.Update();
        Scope.Reset();
        Check(!dot.enabled && extra.enabled,"respect externally disabled cursor");
        Setup();
        Scope.Update();
        Image replacement=new();
        InventoryManager.Instance.UiCursor=new(){parts=[replacement]};
        Scope.Update();
        Check(dot.enabled && !replacement.enabled,"HUD swap restores original and suppresses new dot");
        InventoryManager.ActiveHandSlot=null;
        Scope.Update();
        Check(replacement.enabled,"replacement HUD released");
        Setup();
        rifle.RootParentHuman.IsLocalPlayer=false;
        Toggle();
        Restored("remote observer");
    }

    static void CheckIron()
    {
        foreach(string name in new[]{"Pistol","SMG","Shotgun","ArcPistol","ArcCarbine"})
        foreach(int hz in new[]{30,60,120}){
            Setup();
            rifle.PrefabName=name;
            Scope.Update();
            Restored(name+" hip");
            Toggle();
            float last=0;
            for(int tick=1;tick<=hz/4;tick++){
                Time.timeAsDouble=10+tick/(double)hz;
                Scope.Update();
                float weight=Scope.IronSight(rifle);
                Check(weight>=last && weight<=1 && (tick!=1 || weight is >0 and <1),"smooth raise "+name);
                last=weight;
            }
            Scope.Show();
            Check(last==1 && !Scoped && Scope.Active && Scope.IronSight(new())==0,"iron pose only for active gun");
            Check(!dot.enabled && GUI.calls.Count==0 && !barrel.forceRenderingOff && !body.forceRenderingOff,
                "visible model and hands, no lens, crosshair or pip");
            Check(MathF.Abs(MathF.Tan(83*MathF.PI/360)/MathF.Tan(view.fieldOfView*MathF.PI/360)-1.35f)<.001f &&
                Mathf.Approximately(CameraController.CameraSensitivity,2.4f/1.35f) && ui.fieldOfView==46,"iron magnification");
            Check(Scope.Direction(rifle,view)==view.transform.forward,"iron aim stays on axis");
            Toggle();
            Time.timeAsDouble+=.08;
            Scope.Update();
            Check(MathF.Abs(Scope.IronSight(rifle)-.5f)<.001f,"smooth lower");
            Time.timeAsDouble+=.12;
            Scope.Update();
            Restored(name+" sight down");
            Toggle();
            Time.timeAsDouble+=.1;
            Scope.Update();
            InventoryManager.Instance.InGameMenuOpen=true;
            Scope.Show();
            Restored(name+" interrupt in transition");
        }
    }

    static void Interrupt(string reason,Action interrupt,bool paused=false)
    {
        Setup();
        Enter();
        interrupt();
        if(paused)Scope.Show();else Scope.Update();
        Restored(reason,reason is "replacement rifle" or "camera swap");
        Check(GUI.calls.Count==0,reason+" stale overlay");
    }

    static void CheckSwitch()
    {
        Setup();
        rifle.PrefabName="SMG";
        Toggle();
        Time.timeAsDouble+=.08;
        Scope.Update();
        float raised=Scope.IronSight(rifle);
        Toggle();
        Time.timeAsDouble+=.03;
        Scope.Update();
        float partial=Scope.IronSight(rifle);
        Toggle();
        Check(raised>partial && partial>0 && Scope.IronSight(rifle)==partial,"reverse the transition without a snap");
        InventoryManager.ActiveHandSlot.held=new();
        Scope.Update();
        Restored("swap straight to sniper",true);
        Toggle();
        Check(Scoped && Five(view.fieldOfView,83),"rifle zoom starts from original FOV");
        InventoryManager.ActiveHandSlot.held=rifle;
        Scope.Update();
        Restored("swap from sniper to SMG");
        Toggle();
        Time.timeAsDouble+=.25;
        Scope.Update();
        view.fieldOfView=79;
        CameraController.CameraSensitivity=1.4f;
        Scope.Reset();
        Check(view.fieldOfView==79 && CameraController.CameraSensitivity==1.4f && dot.enabled,
            "external changes survive iron sight teardown");
    }

    static void CheckSteadyFrames()
    {
        foreach(string id in new[]{"Sniper","SMG"}){
            Setup();
            rifle.PrefabName=id;
            Event.current.type=EventType.Repaint;
            Toggle();
            void Frame(){
                Time.timeAsDouble+=1d/120;
                Scope.Update();
                GUI.calls.Clear();
                Scope.Show();
            }
            for(int i=0;i<300;++i)Frame();
            long bytes=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<3600;++i)Frame();
            bytes=GC.GetAllocatedBytesForCurrentThread()-bytes;
            Check(bytes==0 && InventoryManager.Instance.UiCursor.lookups==1,
                $"{id} idle sight allocations {bytes} bytes, expected one cursor lookup");
            Check(Scope.Active && !dot.enabled && GUI.calls.Count==(id=="Sniper"?9:0),id+" steady state");
        }
    }

    static void CheckKick()
    {
        Setup();
        var original=view.transform.localRotation;
        var remote=new ProjectileLauncher();
        remote.RootParentHuman.IsLocalPlayer=false;
        ViewKick.Fire(remote,Firearm.Rifle);
        Check(Camera.Listeners==0,"remote shooter");
        CameraController.IsThirdPerson=true;
        ViewKick.Fire(rifle,Firearm.Rifle);
        Check(Camera.Listeners==0,"third person");
        CameraController.IsThirdPerson=false;
        ViewKick.Fire(rifle,Firearm.Rifle);
        ViewKick.Fire(rifle,Firearm.Rifle);
        Check(Camera.Listeners==2 && view.transform.localRotation==original,"one hook pair and no aim mutation");
        Time.timeAsDouble+=.041;
        sky.Begin();
        Check(sky.transform.localRotation==original && view.transform.localRotation==original,"observer");
        view.Begin();
        var kicked=view.transform.localRotation;
        Check(kicked!=original,"shooter sees kick");
        sky.End();
        Check(view.transform.localRotation==kicked,"other camera cannot finish kick");
        view.Begin();
        Check(view.transform.localRotation==kicked,"cancelled pre-cull does not stack");
        view.End();
        Check(view.transform.localRotation==original,"post-render exact restore");
        view.Begin();
        ViewKick.Tick();
        Check(view.transform.localRotation==original,"missed post-render restored by tick");
        view.Begin();
        var moved=Quaternion.Euler(20,1,0);
        view.transform.localRotation=moved;
        view.End();
        Check(view.transform.localRotation==moved,"independent camera changes kept");
        WorldManager.IsGamePaused=true;
        view.Begin();
        Check(view.transform.localRotation==moved,"pause");
        ViewKick.Tick();
        Check(Camera.Listeners==0,"pause unsubscribes");
        foreach(var kind in Enum.GetValues<Firearm>()){
            Setup();
            if(kind==Firearm.Rifle)Enter();
            ViewKick.Fire(rifle,kind);
            Time.timeAsDouble+=.041;
            view.Begin();
            Check(view.transform.localRotation!=original,kind+" kick");
            if(kind==Firearm.Rifle){
                float Deflection(Quaternion p)=>1-MathF.Abs(System.Numerics.Quaternion.Dot(original.Value,p.Value));
                Check(Deflection(view.transform.localRotation)<Deflection(kicked),"5x compensation");
            }
            Time.timeAsDouble+=.25;
            ViewKick.Tick();
            Check(view.transform.localRotation==original && Camera.Listeners==0,kind+" bounded lifetime");
        }
        Setup();
        ViewKick.Fire(rifle,Firearm.Pump);
        view.Begin();
        InventoryManager.ActiveHandSlot=null;
        ViewKick.Tick();
        Check(view.transform.localRotation==original && Camera.Listeners==0,"stowed mid-render");
        Setup();
        ViewKick.Fire(rifle,Firearm.SMG);
        view.Begin();
        ViewKick.Stop();
        Check(view.transform.localRotation==original && Camera.Listeners==0,"shutdown mid-render");
    }

    static void Main()
    {
        CheckMask();
        CheckHip();
        CheckIron();
        CheckSwitch();
        CheckSteadyFrames();
        Interrupt("stowed",()=>InventoryManager.ActiveHandSlot=null);
        Interrupt("replacement rifle",()=>InventoryManager.ActiveHandSlot.held=new());
        Interrupt("both hands required",()=>rifle.Supported=false);
        Interrupt("disconnect",()=>GameManager.GameState=GameState.Disconnected,true);
        Interrupt("HUD lost",()=>InventoryManager.Instance=null,true);
        Interrupt("pause without motion tick",()=>WorldManager.IsGamePaused=true,true);
        Interrupt("menu",()=>InventoryManager.Instance.InGameMenuOpen=true,true);
        Interrupt("world changed",()=>OnTitan=false);
        Interrupt("camera swap",()=>CameraController.CurrentCamera=new());
        Interrupt("third person",()=>CameraController.IsThirdPerson=true);
        Interrupt("lost focus",()=>Application.isFocused=false,true);
        Interrupt("weakened",()=>rifle.RootParentHuman.IsUnresponsive=true);
        Interrupt("broken",()=>rifle.IsBroken=true);
        Interrupt("destroyed",()=>UnityEngine.Object.Destroy(rifle));
        Setup();
        Enter();
        Scope.Reset();
        Restored("shutdown");
        Setup();
        Enter();
        view.fieldOfView=75;
        CameraController.CameraSensitivity=3;
        Toggle();
        Check(view.fieldOfView==75 && CameraController.CameraSensitivity==3,"external settings respected");
        Setup();
        rifle.PrefabName="FlareGun";
        Toggle();
        Restored("non-mod weapon");
        CheckKick();
        Console.WriteLine($"PASS {checks} scope, reticle, cursor, input and camera recoil checks.");
    }
}

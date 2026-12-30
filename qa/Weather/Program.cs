global using System;
global using System.Collections.Generic;

enum CameraEvent {BeforeForwardAlpha,AfterSkybox}
enum CameraType {Game,UI}
enum GameState {Running,Paused,Menu}
enum DepthTextureMode {None,Depth,Normals}
class Camera {
  public int buffers=2;
  public bool dead, orthographic;
  public bool isActiveAndEnabled=true;
  public CameraType cameraType=CameraType.Game;
  public DepthTextureMode depthTextureMode=(DepthTextureMode)3;
  public static Camera main;
  public static implicit operator bool(Camera camera)=>camera is not null && !camera.dead;
  public void RemoveCommandBuffer(CameraEvent e,object cmd) { if(dead) throw new Exception("Touched dead camera"); buffers--; }
}
class MeshRenderer {
  public static implicit operator bool(MeshRenderer r)=>r is not null;
  public bool forceRenderingOff,enabled;
  public float intensity, cookieSize, color;
  public object cookie;
}
static class CameraController { public static Camera CurrentCamera; }
static class Time { public static int frameCount; }
static class WorldManager { public static string CurrentWorldId="Titan"; }
static class GameManager { public static GameState GameState=GameState.Running; }
static class Titan { public static bool IsWorld(string id)=>id=="Titan"; }
static class Mathf { public static bool Approximately(float a,float b)=> Math.Abs(a-b)<1e-5f; }
static class RenderSettings { public static float ambientIntensity,ambientSkyColor,ambientEquatorColor,ambientGroundColor; }
static class Debug { public static void LogWarning(string w)=>throw new Exception(w); }

partial class Visuals {
  Camera viewing=new();
  int viewingFrame=1;
  bool sceneAttached=true, attached=true, depthRequested=true, lit=true, tintSky=true, failed;
  object veil=new(),scene=new(),cookie=new();
  MeshRenderer fillLight=new(){enabled=true},contactLight=new(){enabled=true},flare=new(),sunLight=new(){intensity=2,color=2},cloudSun;
  float temporaryTint=2,temporaryLux=2,originalLux=1,originalTint=1,nativeSize=1;
  float savedAmbient=1,skyBefore=1,equatorBefore=1,groundBefore=1,temporaryAmbient=2,temporarySky=2,temporaryEquator=2,temporaryGround=2;
  List<MeshRenderer> suspended=new(){new(){forceRenderingOff=true}};
  static int failures=0;
  static void Check(bool good,string why) { Console.WriteLine((good?"PASS ":"FAIL ")+why); if(!good) failures++; }
  static int Main(){
    foreach(string test in new[]{"ordinary post","menu event","paused","wrong post","next frame auxiliary","scene changed","orthographic reuse","non-Titan reuse","menu reuse","dead camera","other camera same frame","already depth"}){
      var v=new Visuals();
      var cam=CameraController.CurrentCamera=v.viewing;
      var light=v.sunLight;
      var body=v.suspended[0];
      var flare=v.flare;
      var cloud=v.cloudSun=new(){cookie=v.cookie,cookieSize=896};
      GameManager.GameState=GameState.Running;
      WorldManager.CurrentWorldId="Titan";
      Time.frameCount=1;
      RenderSettings.ambientIntensity=RenderSettings.ambientSkyColor=RenderSettings.ambientEquatorColor=RenderSettings.ambientGroundColor=2;
      switch(test){
        case "ordinary post":v.EndCamera(cam);v.EndCamera(cam);break;
        case "menu event":GameManager.GameState=GameState.Menu;v.LeavingSurface();break;
        case "paused":GameManager.GameState=GameState.Paused;v.LeavingSurface();break;
        case "wrong post":v.EndCamera(new Camera());break;
        case "next frame auxiliary":Time.frameCount++;v.Draw(new Camera());break;
        case "scene changed":RenderSettings.ambientIntensity=RenderSettings.ambientSkyColor=3;v.EndCamera(cam);break;
        case "orthographic reuse":cam.orthographic=true;v.Draw(cam);break;
        case "non-Titan reuse":WorldManager.CurrentWorldId="Moon";v.Draw(cam);break;
        case "menu reuse":GameManager.GameState=GameState.Menu;v.Draw(cam);break;
        case "dead camera":cam.dead=true;v.Draw(new Camera());break;
        case "other camera same frame":v.Draw(new Camera());break;
        case "already depth":v.depthRequested=false;v.EndCamera(cam);break;
      }
      if(test is "paused" or "wrong post" or "other camera same frame"){
        Check(v.viewing==cam && cam.buffers==2 && light.intensity==2,test); continue;
      }
      int ambient=test=="scene changed"?3:1;
      Check((cam.dead || cam.buffers==0 && (int)cam.depthTextureMode==(test=="already depth"?3:2)) && v.viewing is null &&
        !body.forceRenderingOff && !v.fillLight.enabled && !v.contactLight.enabled && flare.enabled && light.intensity==1 && light.color==1 &&
        cloud.cookie==null && cloud.cookieSize==1 && RenderSettings.ambientIntensity==ambient && RenderSettings.ambientSkyColor==ambient &&
        RenderSettings.ambientGroundColor==1 && RenderSettings.ambientEquatorColor==1,test);
    }
    Sphere.Test(); return failures;
  }
}

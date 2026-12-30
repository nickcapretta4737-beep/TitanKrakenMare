using KrakenMare;
using NaniteConstruction;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;

// Test the actual OnGUI shortcut policy. Stationeers' global UI checks
// continue to run separately in MissionBoard and CrewChart.
int assertions=0;
void Expect(bool success,string description)
{
    if(!success)throw new InvalidOperationException(description);
    assertions++;
}
var down=new Event{type=EventType.KeyDown};
var keys=Assets.Scripts.KeyManager.AllKeys;
Expect(GuideBinding.Choose()==KeyCode.F6,"default field guide");
keys.Add(new(KeyCode.F6));
Expect(GuideBinding.Choose()==KeyCode.F8,"respect a custom F6 binding");
keys.Add(new(KeyCode.F8));
Expect(GuideBinding.Choose()==KeyCode.F10,"respect a custom F8 binding");
foreach(var candidate in Enum.GetValues<KeyCode>())keys.Add(new(candidate));
Expect(GuideBinding.Choose()==KeyCode.None,"leave all bindings intact when full");
keys.Clear();
Expect(GuideBinding.Choose()==KeyCode.F6,"restore F6 when freed");
var up=new Event{type=EventType.KeyUp};
bool Down()=>ChartShortcut.Toggle(down,false);
bool Up()=>ChartShortcut.Toggle(up,false);
Expect(!Up(),"orphan release");
var second=new ShortcutPress();
var otherDown=new Event{type=EventType.KeyDown,keyCode=KeyCode.A};
var otherUp=new Event{type=EventType.KeyUp,keyCode=KeyCode.A};
Expect(!second.Toggle(otherDown,false,KeyCode.A)&&!Up()&&second.Toggle(otherUp,false,KeyCode.A),"independent guide press");
GUIUtility.keyboardControl=7;
second.Toggle(otherDown,false,KeyCode.A);
GUIUtility.keyboardControl=0;
Expect(!second.Toggle(otherUp,false,KeyCode.A),"guide key typed in a field");
Expect(!Down()&&!Down()&&Up()&&!Up(),"repeat toggles only once");
Down(); ChartShortcut.Reset();
Expect(!Up(),"reset discards a held key");
Expect(!ChartShortcut.Toggle(new(){type=EventType.KeyDown,keyCode=KeyCode.A},false)&&!Up(),"other key");
Expect(!ChartShortcut.Toggle(new(){type=EventType.Used},false)&&!Up(),"consumed event");
Expect(!Down()&&!ChartShortcut.Toggle(new(){type=EventType.Repaint},false)&&Up(),"intervening repaint");
foreach(var key in new[]{new Event{alt=true},new Event{control=true},new Event{command=true}}){
    key.type=EventType.KeyDown;
    Expect(!ChartShortcut.Toggle(key,false)&&!Up(),"modified press");
    key.type=EventType.KeyUp;
    Expect(!Down()&&!ChartShortcut.Toggle(key,false)&&!Up(),"modified release");
    Expect(!ChartShortcut.Toggle(key,true),"modified map close");
}
void Block(string name,Action<bool> block)
{
    block(true);
    Expect(!Down()&&!Up(),name+" owns key");
    Expect(!Down(),name+" down");
    block(false);
    Expect(!Up(),name+" lost focus before key-up");
    block(true);Down();block(false);
    Expect(!Down()&&!Up(),name+" held through repeats");
    Down();block(true);
    Expect(!Up(),name+" acquired focus");
    block(false);
    Expect(!Down()&&Up(),name+" focus restored");
}
Block("window",x=>Application.isFocused=!x);
Block("cursor",x=>Cursor.visible=x);
Block("unlocked",x=>Cursor.lockState=x?CursorLockMode.None:CursorLockMode.Locked);
Block("confined",x=>Cursor.lockState=x?CursorLockMode.Confined:CursorLockMode.Locked);
Block("IMGUI",x=>GUIUtility.keyboardControl=x?23:0);
Block("IME",x=>Input.compositionString=x?"m":"");
Block("TMP",x=>EventSystem.current.currentSelectedGameObject=x?new(){component=new TMP_InputField()}:null);
Block("UGUI",x=>EventSystem.current.currentSelectedGameObject=x?new(){component=new InputField()}:null);
Block("Swarm planner",x=>NanitePlanner.BlocksPlayerInput=x);
Block("Swarm tablet",x=>NaniteHubPanel.ModalOverlayOpen=x);
EventSystem.current.currentSelectedGameObject=new(){component=new object()};
Expect(!Down()&&Up(),"ordinary selection");
EventSystem.current=null;
Expect(!Down()&&Up(),"no event system");
Cursor.visible=true;
Cursor.lockState=CursorLockMode.None;
Expect(ShortcutPress.FreeForClick(),"click with mouse mode");
NanitePlanner.BlocksPlayerInput=true;
Expect(!ShortcutPress.FreeForClick(),"guide click while planner open");
NanitePlanner.BlocksPlayerInput=false;
GUIUtility.keyboardControl=13;
Expect(!ShortcutPress.FreeForClick(),"field owns mouse");
Expect(ChartShortcut.Toggle(up,true)&&!Up(),"map closes while its cursor is unlocked");
Expect(down.type==EventType.KeyDown && up.type==EventType.KeyUp,"events remain available to text fields");
Console.WriteLine($"PASS {assertions} crew map input checks including typing, focus changes, IME and Construction Swarm.");

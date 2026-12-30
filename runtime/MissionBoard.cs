using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.UI;
using Assets.Scripts.Util;
using HarmonyLib;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace KrakenMare;

// Unity remaps the board reference when cloning the item. Bind each live
// button separately because runtime click listeners are not prefab data.
internal sealed class MissionScreenButton : UnityEngine.UI.Button
{
    [SerializeField] internal LogicMotherboard Board;

    protected override void Awake()
    {
        base.Awake();
        onClick.AddListener(Press);
    }

    private void Press() => MissionBoard.ScreenClick(Board);
}

[HarmonyPatch]
internal static partial class MissionBoard
{
    internal const string Id = "ItemKrakenMissionBoard";
    internal const string BeaconId = "ItemKrakenPickupBeacon";
    internal const string SurveyId = "ItemKrakenSurveyBeacon";
    internal const string ChipId = "ItemKrakenSurveyChip";
    private const string InputOwner = Titan.Id + ".terminal";
    private const string FreeMessage = "Free mode • Power a satellite dish at 120° H / 40° V for storm calls.";
    private sealed class TerminalModal : IModal { public bool UnlockCursor => true; }
    private static readonly TerminalModal Modal = new();
    private static CursorManager blocked;
    private static long opened, clicked;
    private static int cancelFrame = -1;
    private static int confirm;
    private static int displayedRevision = -1;
    private static bool pressedManifestReady;
    private static float confirmUntil;
    private static Vector2 scroll;
    private static string previousStatus;
    private static GUIStyle eyebrow, heading, copy, button, prompt;
    private static GUIStyle trackerTitle, trackerNumber, trackerBody;
    private static MissionState tracked;
    private static int trackedSerial;
    private static float refreshTracker;
    private static string missionNumber, missionName;
    private static readonly GUIContent instruction = new();
    private static readonly Color Ink = new(.033f, .080f, .102f);
    private static readonly Color Slate = new(.078f, .164f, .192f);
    private static readonly Color Mint = new(.52f, .90f, .83f);
    private static readonly Color Gold = new(1f, .737f, .352f);
    private static readonly Color Paper = new(.909f, .952f, .965f);

    internal static void Install()
    {
        Prefab.OnPrefabsLoaded -= RegisterDuringLoad;
        Prefab.OnPrefabsLoaded += RegisterDuringLoad;
        if (Prefab.Character && Prefab.PrefabsGameObject && Prefab.Character == Prefab.Find<Thing>("Character"))
            Register(true);
    }

    internal static void Dispose()
    {
        Prefab.OnPrefabsLoaded -= RegisterDuringLoad;
        PickupSignalView.Release();
        SurveyDishView.Release();
        Reset();
    }

    private static void RegisterDuringLoad() => Register(false);

    private static void Register(bool late)
    {
        Clone<LogicMotherboard>("MotherboardLogic", Id, late, Configure);
        Clone<Beacon>("ItemBeacon", BeaconId, late, null);
        Clone<Item>("ItemDataDisk", PickupSignal.Id, late, item =>
        {
            item.SlotType = Slot.Class.None;
            item.CreatedReagentMixture = new Reagents.ReagentMixture(new Reagents.Recipe(iron: 2, copper: 1, silicon: 1));
            PickupSignalView.Configure(item);
        });
        Clone<Beacon>("ItemBeacon", SurveyId, late, beacon =>
        {
            beacon.CreatedReagentMixture = new Reagents.ReagentMixture(new Reagents.Recipe(iron: 2, copper: 1, silicon: 2));
            SurveyDishView.Configure(beacon);
        });
        Clone<Item>("ItemDataDisk",TitanStore.DeepChip,late,chip=>{
            chip.SlotType=Slot.Class.None;
            chip.CreatedReagentMixture=new Reagents.ReagentMixture();
        });
        Clone<ChemLight>("ItemChemLightGreen",Expeditions.Lamp,late,light=>{
            light.CreatedReagentMixture=new Reagents.ReagentMixture();
        });
        foreach(var id in Expeditions.Chips)
            Clone<Item>("ItemDataDisk",id,late,chip=>{
                chip.SlotType=Slot.Class.None;
                chip.CreatedReagentMixture=new Reagents.ReagentMixture();
            });
        Clone<Item>("ItemDataDisk", ChipId, late, chip =>
        {
            // A mission recording travels as cargo. Keep it out of console
            // disk slots and prevent replacement scans from yielding metals.
            chip.SlotType = Slot.Class.None;
            chip.CreatedReagentMixture = new Reagents.ReagentMixture();
        });
    }

    // Register every mission item before native load and multiplayer join, including on a headless server.
    private static void Clone<T>(string donor, string id, bool late, Action<T> configure) where T : Thing
    {
        T clone = null;
        try
        {
            if (Prefab.Find<Thing>(id)) return;
            clone = Object.Instantiate(Rod.FindSource<T>(donor), Prefab.PrefabsGameObject.transform);
            Rod.SetIdentity(clone, id);
            configure?.Invoke(clone);
            clone.OnPrefabLoad();
            Rod.Publish(clone);
            if (late) clone.OnAllPrefabsLoaded();
            if (Prefab.Find<T>(id) != clone) throw new InvalidOperationException("Native prefab lookup failed.");
        }
        catch (Exception ex)
        {
            if (clone && !Prefab.AllPrefabs.Contains(clone)) Object.Destroy(clone.gameObject);
            Debug.LogError($"Kraken Mare could not register {id}. {ex}");
        }
    }

    [HarmonyPrefix, HarmonyPatch(typeof(Thing), nameof(Thing.Awake))]
    private static void ResetRenderers(Thing __instance)
    {
        if (__instance.PrefabName is Id or BeaconId or SurveyId or ChipId) Rod.ClearRenderers(__instance);
    }

    private static void Configure(LogicMotherboard board)
    {
        board.LogicStates = new();
        board.CurrentLogicState = null;
        board.IsPaused = true;
        // Keep the donor's serialized references alive, but only our display can be attached to the PC.
        foreach (var old in board.Screens)
            if (old && old.transform.IsChildOf(board.transform)) old.SetActive(false);
        board.Screens = new List<GameObject>();
        if (Application.isBatchMode || GameManager.IsBatchMode) return;
        try
        {
            var original = board.GetComponentInChildren<TMP_Text>(true);
            TMP_FontAsset font = original ? original.font : null;
            var display = Region(board.transform, "Titan mission control", 0, 0, 1, 1);
            var backing = display.gameObject.AddComponent<UnityEngine.UI.Image>();
            backing.color = Ink;
            backing.raycastTarget = false;
            var strip = Region(display, "Signal", 0, .94f, 1, 1).gameObject.AddComponent<UnityEngine.UI.Image>();
            strip.color = Gold;
            strip.raycastTarget = false;
            Line(display, font, "KRAKEN MARE    /    ORBITAL CONTROL", .74f, .88f, Mint);
            Line(display, font, "TITAN   /   FLIGHT OPS", .07f, .19f, Paper);
            var key = Region(display, "Missions", .13f, .27f, .87f, .67f);
            var face = key.gameObject.AddComponent<UnityEngine.UI.Image>();
            face.raycastTarget = true;
            var launch = key.gameObject.AddComponent<MissionScreenButton>();
            launch.Board = board;
            launch.targetGraphic = face;
            launch.navigation = new UnityEngine.UI.Navigation { mode = UnityEngine.UI.Navigation.Mode.None };
            var colors = launch.colors;
            colors.normalColor = Gold;
            colors.highlightedColor = Paper;
            colors.pressedColor = Mint;
            colors.fadeDuration = .08f;
            launch.colors = colors;
            Line(key, font, "MISSIONS", .17f, .83f, Ink);
            board.Screens.Add(display.gameObject);
        }
        catch (Exception ex)
        {
            // F7 still works if the game's UI assets are unavailable during early loading.
            Debug.LogWarning("Kraken Mare physical monitor unavailable. " + ex);
        }
    }

    private static RectTransform Region(Transform parent, string name, float left, float bottom, float right, float top)
    {
        var go = new GameObject(name, typeof(RectTransform)) { layer = parent.gameObject.layer };
        var box = (RectTransform)go.transform;
        box.SetParent(parent, false);
        box.anchorMin = new Vector2(left, bottom);
        box.anchorMax = new Vector2(right, top);
        box.offsetMin = box.offsetMax = Vector2.zero;
        return box;
    }

    private static void Line(Transform parent, TMP_FontAsset font, string text, float bottom, float top, Color color)
    {
        var label = Region(parent, text, .07f, bottom, .93f, top).gameObject.AddComponent<TextMeshProUGUI>();
        if (font) label.font = font;
        label.raycastTarget = false;
        label.enableAutoSizing = true;
        label.fontSizeMin = 1;
        label.fontSizeMax = 160;
        label.alignment = TextAlignmentOptions.Center;
        label.fontStyle = FontStyles.Bold;
        label.color = color;
        label.text = text;
    }

    // The host checks the physical slot and power state, independent of local screen visibility.
    internal static bool IsReady(long boardId, out Vector3 origin) =>
        TryComputer(boardId, out origin, out _);

    internal static bool IsReady(long boardId, out Vector3 origin, Human user)
    {
        origin = default;
        // Native IsAuthorized(null) allows non-player interactions. Mission orders
        // always require a live operator, including on the host.
        if (!user || user.IsBeingDestroyed || user.IsDead || user.IsUnresponsive || user.IsSleeping ||
            !float.IsFinite(user.CenterPosition.sqrMagnitude) ||
            !TryComputer(boardId, out var position, out var pc) || !pc.IsAuthorized(user)) return false;
        origin = position;
        return true;
    }

    private static bool TryComputer(long boardId, out Vector3 origin, out Computer computer)
    {
        origin = default;
        computer = null;
        if (!Titan.IsWorld(WorldManager.CurrentWorldId) ||
            !Thing.TryFind(boardId, out LogicMotherboard board) || !board || board.PrefabName != Id ||
            board.IsCursor || board.IsBeingDestroyed || board.IsBroken ||
            board.ParentComputer is not Computer pc || !pc || pc.CurrentMotherboard != board ||
            board.ParentSlot?.Parent != pc || board.ParentSlot.Get() != board ||
            pc.IsCursor || pc.IsBeingDestroyed || !pc.IsStructureCompleted || pc.IsBroken || pc.IsLocked ||
            !pc.OnOff || !pc.Powered || pc.Error != 0 || !float.IsFinite(pc.Position.sqrMagnitude)) return false;
        computer = pc;
        origin = pc.Position;
        return true;
    }

    // Use the computer's normal screen raycast. The next GUI pass validates
    // this exact board through the same interaction and access checks as F7.
    internal static void ScreenClick(LogicMotherboard board)
    {
        if (opened == 0 && board && board.ParentComputer is Computer pc && pc &&
            pc.ShowComputerScreen && pc.CurrentMotherboard == board &&
            CursorManager.Instance && CursorManager.CursorThing == pc)
            clicked = board.ReferenceId;
    }

    internal static void Reset()
    {
        clicked = 0;
        tracked = null;
        guidePress.Reset();
        if (opened == 0 && !MapOpen && !guideOpen) return;
        if(guideOpen){ guideOpen=false; FieldBook.Reset(); }
        MapOpen=false;
        opened = 0;
        CloseStore();
        CloseContracts();
        special = false;
        confirm = 0;
        scroll = Vector2.zero;
        previousStatus = null;
        if (blocked) blocked.BlockCursorRaycast = false;
        blocked = null;
        MouseModeController.RemoveModal(Modal);
        MouseModeController.Reset();
        KeyManager.RemoveInputState(InputOwner);
    }

    // The native input dispatcher evaluates the active input state separately
    // for each Cancel callback. Closing restores Game input, so consume this
    // release in both paths even when the IMGUI event arrives first.
    [HarmonyPrefix, HarmonyPatch(typeof(InventoryManager), nameof(InventoryManager.CancelKeyActions))]
    private static bool GameCancel() => AllowCancel();

    [HarmonyPrefix, HarmonyPatch(typeof(InventoryManager), nameof(InventoryManager.CancelKeyActionsTypingState))]
    private static bool TypingCancel() => AllowCancel();

    private static bool AllowCancel()
    {
        if (cancelFrame == Time.frameCount) return false;
        if (opened == 0 && !MapOpen && !guideOpen) return true;
        cancelFrame = Time.frameCount;
        Reset();
        return false;
    }

    internal static void Show()
    {
        if (Application.isBatchMode || GameManager.IsBatchMode || !Titan.IsWorld(WorldManager.CurrentWorldId) ||
            GameManager.GameState != GameState.Running || WorldManager.IsGamePaused || !InventoryManager.Instance ||
            !InventoryManager.ParentHuman || InventoryManager.ParentHuman.IsUnresponsive || InventoryManager.ParentHuman.IsSleeping ||
            !CursorManager.Instance || InventoryManager.Instance.InGameMenuOpen || InputWindowBase.IsInputWindow ||
            Stationpedia.IsOpen || ConsoleWindow.IsOpen || ((opened != 0 || MapOpen || guideOpen) && KeyManager.InputState != KeyInputState.Typing))
        {
            ChartShortcut.Reset();
            Reset();
            return;
        }
        try { Terminal(); }
        catch
        {
            Reset();
            throw;
        }
    }

    private static void Terminal()
    {
        var evt = Event.current;
        if (evt.type == EventType.KeyUp && (evt.keyCode == KeyCode.Escape || evt.keyCode == KeyMap.Cancel) &&
            !AllowCancel())
        {
            evt.Use();
            return;
        }
        long screen = clicked;
        clicked = 0;
        if(opened==0 && !MapOpen){
            if(GuideWindow(evt))return;
        }else guidePress.Reset();
        if(opened==0 && ChartWindow(evt))return;
        bool toggle = evt.type == EventType.KeyUp && evt.keyCode == KeyCode.F7;
        if (opened==0)
        {
            TitanListener.Feedback();
            if(KeyManager.InputState==KeyInputState.Game && !CursorManager.Instance.BlockCursorRaycast)StormBanner();
            if (toggle && evt.shift && KeyManager.InputState==KeyInputState.Game &&
                TitanModes.Story && MissionRadio.OnTitan(InventoryManager.ParentHuman))
            {
                evt.Use();
                TitanListener.SetQuiet(!TitanListener.Quiet);
                return;
            }
            if (evt.type==EventType.Repaint && TitanStore.ShowReceipt && InventoryManager.ShowUi &&
                KeyManager.InputState==KeyInputState.Game && !CursorManager.Instance.BlockCursorRaycast &&
                !AlienArms.Scoped && !CameraController.CinematicMode && MissionRadio.OnTitan(InventoryManager.ParentHuman))
                DeliveryBanner();
            if (TitanListener.Quiet && !toggle && screen == 0) return;
            if (evt.type == EventType.Repaint && !TitanListener.Quiet && InventoryManager.ShowUi &&
                KeyManager.InputState == KeyInputState.Game && !CursorManager.Instance.BlockCursorRaycast &&
                MissionControl.State is { Stage: not 5 } state && MissionControl.Story &&
                MissionRadio.OnTitan(InventoryManager.ParentHuman))
                Tracker(state);
        }
        if (opened != 0 && toggle)
        {
            evt.Use();
            Reset();
            return;
        }
        long boardId = opened;
        if (opened == 0)
        {
            if (!KeyManager.IsMenuInputAllowed || KeyManager.InputState != KeyInputState.Game ||
                CursorManager.Instance.BlockCursorRaycast) return;
            var target = CursorManager.CursorThing;
            var board = target is Computer pc ? pc.CurrentMotherboard as LogicMotherboard : target as LogicMotherboard;
            if (!board || board.PrefabName != Id || (screen != 0 && screen != board.ReferenceId)) return;
            boardId = board.ReferenceId;
        }
        var human = InventoryManager.ParentHuman;
        if (!IsReady(boardId, out var position, human) ||
            (human.CenterPosition - position).sqrMagnitude > Computer.GRAPHICS_RAYCAST_SQR_RANGE)
        {
            if(opened!=0)Reset();
            return;
        }
        if (opened == 0 && (toggle || screen != 0))
        {
            ChartShortcut.Reset();
            if (toggle) evt.Use();
            opened = boardId;
            blocked = CursorManager.Instance;
            blocked.BlockCursorRaycast = true;
            KeyManager.SetInputState(InputOwner, KeyInputState.Typing);
            MouseModeController.AddModal(Modal);
            MouseModeController.Reset();
        }
        if (opened == 0 && evt.type != EventType.Repaint) return;
        var color = GUI.color;
        var matrix = GUI.matrix;
        int depth = GUI.depth;
        try
        {
            GUI.depth = -60;
            EnsureStyles();
            if (opened == 0)
            {
                var box = new Rect(Screen.width * .5f - 146, Screen.height * .5f + 74, 292, 32);
                Fill(box, Ink);
                Fill(new Rect(box.x, box.y, 4, 32), Gold);
                Text(box, "Select Missions   /   F7", prompt, Paper);
            }
            else Panel();
        }
        finally
        {
            GUI.color = color;
            GUI.matrix = matrix;
            GUI.depth = depth;
        }
    }

    private static void EnsureStyles()
    {
        if (copy != null) return;
        eyebrow = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
        heading = new GUIStyle(eyebrow) { fontSize = 25 };
        button = new GUIStyle(eyebrow) { fontSize = 15, alignment = TextAnchor.MiddleCenter };
        prompt = new GUIStyle(button) { fontSize = 14 };
        copy = new GUIStyle(GUI.skin.label) { fontSize = 17, richText = false, wordWrap = true, alignment = TextAnchor.UpperLeft };
    }

    private static void Fill(Rect area, Color color)
    {
        GUI.color = color;
        GUI.DrawTexture(area, Texture2D.whiteTexture);
        GUI.color = Color.white;
    }

    private static void Text(Rect area, string value, GUIStyle style, Color color)
    {
        style.normal.textColor = color;
        GUI.Label(area, value, style);
    }

    private static bool Key(Rect box, string value, bool main = false)
    {
        bool hover = box.Contains(Event.current.mousePosition);
        var background = main ? Gold : Slate;
        Fill(box, hover ? Color.Lerp(background, Color.white, .17f) : background);
        Text(box, value, button, main ? Ink : Paper);
        return GUI.Button(box, GUIContent.none, GUIStyle.none);
    }

    private static readonly GUIContent fitting = new();

    private static void TrackerLine(Rect area, string value, GUIStyle style, Color color)
    {
        int size=style.fontSize;
        fitting.text=value;
        try
        {
            while(style.fontSize>12 && style.CalcSize(fitting).x>area.width) style.fontSize--;
            Text(area,value,style,color);
        }
        finally { style.fontSize=size; }
    }

    private static void Tracker(MissionState state)
    {
        var site = state.Stage == 1 ? MissionControl.Jobs[state.Job].Site : null;
        Vector3 chip=default;
        if (site != null && (state.Chip!=0 ? !FieldSurvey.LooseChip(state,out chip) : state.Scanned>=site.Duration))
            site=null;
        if (site != null && (AlienArms.Scoped || CameraController.CinematicMode)) return;
        // Refresh text on transitions immediately, and live sensor readings
        // at most twice a second. Repaint only, with no buttons or input capture.
        if (!ReferenceEquals(tracked,state) || trackedSerial != state.Serial || Time.unscaledTime >= refreshTracker)
        {
            tracked = state;
            trackedSerial = state.Serial;
            refreshTracker = Time.unscaledTime + .5f;
            missionNumber = state.Job==MissionControl.LastWatch?"EPILOGUE":state.Job>=MissionControl.AssignmentCount?"OPEN CONTRACT":
                $"MISSION   {MissionControl.Assignment(state)+1:000} / {MissionControl.AssignmentCount}";
            missionName = MissionControl.Title(state);
            instruction.text = MissionControl.NextStep(state);
        }
        EnsureStyles();
        trackerNumber ??= new GUIStyle(eyebrow) { wordWrap=false, clipping=TextClipping.Clip };
        trackerTitle ??= new GUIStyle(trackerNumber) { fontSize = 18 };
        trackerBody ??= new GUIStyle(copy) { fontSize = 16, alignment = TextAnchor.MiddleLeft };
        var color = GUI.color;
        var matrix = GUI.matrix;
        int depth = GUI.depth;
        try
        {
            const float w = 590;
            float scale = Mathf.Min(Screen.width * .83f / w, Mathf.Clamp(Screen.height / 1080f, .80f, 1.5f));
            float top = Screen.height * .078f;
            // Keep room below the survey card for the rescue alert at 18%.
            if (site != null) top = Mathf.Max(0, Mathf.Min(top, Screen.height * .18f - 92f * scale));
            var origin = new Vector3((Screen.width - w * scale) * .5f, top, 0);
            GUI.depth = -55;
            GUI.matrix = Matrix4x4.TRS(origin, Quaternion.identity, Vector3.one * scale);
            float h = site != null ? 44f : Mathf.Max(24, trackerBody.CalcHeight(instruction, w-38));
            Fill(new Rect(0,0,w,h+43),new Color(Ink.r,Ink.g,Ink.b,.89f));
            Fill(new Rect(0,0,4,h+43),Gold);
            TrackerLine(new Rect(19,7,138,25),missionNumber,trackerNumber,Gold);
            TrackerLine(new Rect(159,6,306,26),missionName,trackerTitle,Paper);
            Progress(state,w-122,17,104);
            if (site != null) SurveyMarker.Draw(site,state,chip);
            else Text(new Rect(18,32,w-38,h),instruction.text,trackerBody,Paper);
        }
        finally { GUI.color = color; GUI.matrix = matrix; GUI.depth = depth; }
    }

    private static void Progress(MissionState state,float x,float y,float width)
    {
        if (state.Job>=MissionControl.AssignmentCount)
        {
            // The open-job IDs sit above the campaign range. Show occupied
            // slots instead of drawing a full campaign bar for every extra.
            float part=(width-8)/3;
            int slots=MissionControl.SlotCount(state);
            for(int i=0;i<3;i++)
                Fill(new Rect(x+(part+4)*i,y,part,5),i<slots ? Mint : Slate);
            return;
        }
        float progress=(MissionControl.Assignment(state)+1f)/MissionControl.AssignmentCount;
        Fill(new Rect(x,y,width,5),Slate);
        Fill(new Rect(x,y,Mathf.Max(2,width*progress),5),Mint);
        Fill(new Rect(x+Mathf.Max(0,width*progress-4),y,4,5),Gold);
    }

    private static void Panel()
    {
        bool story = MissionControl.Story;
        bool quiet = story && TitanListener.Quiet;
        bool showSpecial = story && !quiet && MissionControl.State is { StoryJob: not 0 };
        if (!showSpecial) special = false;
        if (contracts && (!story || quiet || TrackedContract())) CloseContracts();
        float width = contracts ? ContractWidth : 760;
        float height = contracts ? ContractHeight : special ? 560 : shopping ? 532 : quiet ? 275 : story ? 472 : 192;
        float scale = Mathf.Min(1.35f, Mathf.Min(Screen.width / (width + 70f), Screen.height / 690f));
        float centre = Screen.height * (contracts ? .47f : .415f);
        var origin = new Vector3((Screen.width - width * scale) * .5f, centre - height * scale * .5f, 0);
        GUI.matrix = Matrix4x4.TRS(origin, Quaternion.identity, Vector3.one * scale);
        Fill(new Rect(0, 0, width, height), Ink);
        Fill(new Rect(0, 0, width, 4), Gold);
        if (Tabs(width,story && !quiet,showSpecial)) return;
        if(shopping){ StorePanel(); return; }
        if(contracts){ ContractsPanel(); return; }
        if(special){ ExpeditionPanel(MissionControl.State); return; }
        if (!story)
        {
            Text(new Rect(28, 73, 704, 72), FreeMessage, heading, Paper);
            return;
        }
        if (quiet)
        {
            Text(new Rect(26, 65, 704, 38), "Staying on Titan", heading, Paper);
            Text(new Rect(28, 111, 704, 78), WeatherRelay.Live ?
                "Storm calls are online. Mission calls and reminders are off for you. The crew can continue without you." :
                "Storm calls are offline. Complete Weather watch as a crew and keep a dish powered at 120° H / 40° V.", copy, Paper);
            if (Key(new Rect(28, 200, 704, 48), "Resume Story", true))
            {
                TitanListener.SetQuiet(false);
                previousStatus=null;
            }
            return;
        }
        string status = MissionControl.Status ?? "";
        if (previousStatus != status || displayedRevision != MissionControl.Revision)
        {
            displayedRevision = MissionControl.Revision;
            previousStatus = status;
            scroll = Vector2.zero;
            confirm = 0;
        }
        TrackerLine(new Rect(26, 60, 508, 38), status, heading, Paper);
        var state = MissionControl.State;
        if (state != null)
        {
            string phase=state.Stage switch
            {
                0=>"AWAITING CREW", 1=>MissionControl.LocalJob(state) || MissionControl.NeedsScan(state)?"IN PROGRESS":"READY TO CALL",
                2=>"ON APPROACH", 3=>MissionControl.Boarding?"BOARDING":state.ManifestReady?"CARGO READY":"LOADING",
                4=>"ASCENDING", MissionControl.ComputerSetup=>"AWAITING CHECK-IN", _=>"SERVICE OPEN"
            };
            Fill(new Rect(550, 62, 182, 32), Slate);
            Text(new Rect(550, 62, 182, 32), phase, prompt, Mint);
            Progress(state,28,106,704);
        }
        var details = new GUIContent(MissionControl.Details ?? "");
        float bodyHeight = Mathf.Max(213, copy.CalcHeight(details, 676) + 6);
        scroll = GUI.BeginScrollView(new Rect(26, 122, 708, 214), scroll, new Rect(0, 0, 676, bodyHeight));
        try
        {
            copy.normal.textColor = Paper;
            GUI.Label(new Rect(0, 0, 676, bodyHeight), details, copy);
        }
        finally { GUI.EndScrollView(); }
        if (Time.unscaledTime > confirmUntil) confirm = 0;
        bool boarding = MissionControl.Boarding;
        string action = MissionControl.ActionLabel;
        // An automatic crate check can change the primary button without
        // advancing the mission revision. Never turn a held Check manifest
        // click into shipment approval, or carry it over to a new job.
        if (Event.current.type == EventType.MouseDown)
        {
            pressedRevision = displayedRevision;
            pressedManifestReady = state?.ManifestReady == true;
        }
        if (state is {Stage:0, Job: < MissionControl.AssignmentCount and not MissionControl.LastWatch} &&
            MissionControl.SlotCount(state)>=3)
        {
            if (Key(new Rect(28,352,466,48),"Free a slot in Contracts")) OpenContracts();
        }
        else if (string.IsNullOrWhiteSpace(action))
            Text(new Rect(28, 352, 466, 48), boarding ? "BOARD AT THE CAPSULE" : state is { Stage:1 } && MissionControl.NeedsScan(state)
                ? "DEPLOY SURVEY BEACON" : "ORBITAL CONTROL    /    STAND BY", button, Mint);
        else if (Key(new Rect(28, 352, 466, 48), action, true) &&
            pressedRevision == displayedRevision && pressedManifestReady == state.ManifestReady)
            Send(1);
        if (Key(new Rect(504, 352, 228, 48), confirm == 4 ? "Confirm storms only" :
            MissionControl.OpenWork ? "Storm updates only" : "Stay on Titan"))
            Send(4);
        bool replace=state is {Stage:1, Chip:>0};
        bool vending=MissionControl.VendingOption(state) && !state.ManifestReady;
        bool extraAction=replace || vending;
        if (MissionControl.OpenWork)
        {
            if(Key(new Rect(28,412,346,38),"Browse contracts",true))OpenContracts();
        }
        else if (Key(new Rect(28, 412, extraAction?202:346, 38), "Replay briefing")) Send(3);
        if (replace && Key(new Rect(240,412,250,38),confirm==7?"Void chip and rescan?":"Replace lost chip")) Send(7);
        if (vending && Key(new Rect(240,412,250,38),confirm==MissionIntent.ShipFromVending?
            "Confirm and ship":"Use vending stock",true)) Send(MissionIntent.ShipFromVending);
        if (MissionControl.CanAbort)
        {
            int extra=state.Stage==1 ? Array.IndexOf(state.Extras,state.Job) : -1;
            int command=extra>=0 ? 25+extra : 2;
            string recall=state.Stage==1?(extra>=0?"Release contract":"Pause assignment"):state.Stage==2?"Cancel approach":"Recall rocket";
            if (Key(new Rect(extraAction?500:386, 412, extraAction?232:346, 38), confirm == command ? "Confirm" : recall)) Send(command);
        }
    }

    private static void Send(int action)
    {
        if ((action is 2 or 4 or 7 or MissionIntent.ShipFromVending or >=25 and <=27) && confirm != action)
        {
            confirm = action;
            confirmUntil = Time.unscaledTime + 5;
            return;
        }
        confirm = 0;
        if (action==4)
        {
            TitanListener.SetQuiet(true);
            Reset();
            return;
        }
        if (contracts && action is >=10 and <=28) AwaitRoster();
        MissionControl.Request(opened, action);
    }
}

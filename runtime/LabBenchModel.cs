using Assets.Scripts.Objects.Electrical;
using UnityEngine;
using UnityEngine.Rendering;
using static KrakenMare.RodVisuals;
using M = KrakenMare.RodVisuals.ModelBuilder<KrakenMare.LabBench.Paint>;

namespace KrakenMare;

// Unity remaps these references to each placed lab. The display is a single
// additional mesh, present only on graphical clients. No material instances.
internal sealed class LabDisplay : MonoBehaviour
{
    [SerializeField] internal PassiveSpeaker Lab;
    [SerializeField] internal MeshRenderer Readout;
    private void LateUpdate()
    {
        if (!Readout) return;
        bool lit = Lab && !Lab.IsCursor && !Lab.IsBroken && Lab.IsStructureCompleted && Lab.OnOff && Lab.Powered;
        if (Readout.enabled != lit) Readout.enabled = lit;
    }
}

internal static partial class LabBench
{
    internal enum Paint { Ink, Steel, Shell, Teal, Leaf, Amber, Glow }
    private static Shader fallback;
    private static Material[] palette;

    private static M Builder()
    {
        if (palette != null && palette[0]) return new M(palette);
        if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return new M(new Material[7]);
        var shader = FindShader("Standard") ?? FindShader("Legacy Shaders/Diffuse") ?? FindShader("Sprites/Default") ?? fallback;
        if (!shader) throw new System.InvalidOperationException("No shader for Blackwater Research Lab.");
        var glow = Material(shader,"Lab phosphor",new Color32(115,255,204,255),.12f,.38f);
        if (glow.HasProperty("_EmissionColor"))
        {
            glow.EnableKeyword("_EMISSION");
            glow.SetColor("_EmissionColor",new Color(.14f,.84f,.48f));
        }
        palette = new[]
        {
            Material(shader,"Carbon",new Color32(22,36,48,255),.32f,.33f),
            Material(shader,"Nickel",new Color32(139,165,177,255),.68f,.52f),
            Material(shader,"Lab enamel",new Color32(228,234,221,255),.15f,.44f),
            Material(shader,"Deep teal",new Color32(11,123,123,255),.3f,.45f),
            Material(shader,"Chlorophyll",new Color32(135,219,86,255),.03f,.22f),
            Material(shader,"Amber",new Color32(245,158,44,255),.21f,.38f),
            glow
        };
        return new M(palette);
    }

    private static GameObject Workstation(PassiveSpeaker bench, Stage stage)
    {
        var m = Builder();
        string name = "Blackwater laboratory " + stage;
        m.Box(new(0,-.92f,0),new(1.72f,.16f,.96f),Paint.Ink);
        foreach (int s in new[]{-1,1})
            m.Box(new(.76f*s,-.877f,0),new(.15f,.12f,1.02f),Paint.Steel);
        if (stage == Stage.Wreck)
        {
            m.Box(new(0,-.81f,0),new(1.62f,.07f,.91f),Paint.Steel,Quaternion.Euler(0,5,4));
            m.Box(new(.31f,-.69f,0),new(.77f,.21f,.54f),Paint.Ink,Quaternion.Euler(10,-12,7));
            return AddRenderer(bench.transform,name,m.Build(name),true);
        }
        m.Box(new(0,-.45f,0),new(1.72f,.79f,.98f),Paint.Teal);
        m.Box(new(0,-.042f,0),new(1.82f,.084f,1.1f),Paint.Shell);
        m.Box(new(0,-.089f,0),new(1.79f,.029f,1.08f),Paint.Ink);
        for(int i=0;i<3;i++)
        {
            float y = -.23f-i*.232f;
            m.Box(new(.397f,y,.51f),new(.83f,.218f,.05f),Paint.Shell);
            m.Box(new(.397f,y+.04f,.544f),new(.38f,.032f,.028f),Paint.Steel);
            m.Box(new(.06f,y+.04f,.538f),new(.085f,.03f,.012f),i == 0 ? Paint.Amber : Paint.Teal);
        }
        m.Box(new(-.458f,-.52f,.51f),new(.735f,.53f,.053f),Paint.Ink);
        for(int i=0;i<10;i++)
            m.Box(new(-.46f,-.33f-i*.04f,.542f),new(.57f,.013f,.017f),Paint.Steel);
        for(int i=0;i<3;i++)
            m.Box(new(-.6f+.6f*i,-.47f,-.5f),new(.53f,.60f,.025f),Paint.Ink);
        // The kit alone provides a recessed dovetail for the analyzer.
        m.Box(new(.46f,.017f,0),new(.76f,.034f,.8f),Paint.Ink);
        for(int s=-1;s<=1;s+=2)
            m.Box(new(.46f+s*.24f,.042f,0),new(.038f,.04f,.7f),Paint.Steel);
        if (stage == Stage.Frame) return AddRenderer(bench.transform,name,m.Build(name),true);

        // Specimen stage, optical head and inspection cage.
        Vector3 Axis(float y) => new(.46f,y,.015f);
        m.Tube(Axis(.04f),Axis(.113f),.35f,.305f,24,Paint.Shell);
        m.Tube(Axis(.113f),Axis(.14f),.289f,.289f,24,Paint.Teal);
        m.Tube(Axis(.14f),Axis(.158f),.22f,.218f,20,Paint.Ink);
        m.Tube(Axis(.158f),Axis(.206f),.12f,.142f,16,Paint.Steel);
        m.Tube(Axis(.204f),Axis(.211f),.126f,.126f,16,Paint.Ink);
        for(int s=-1;s<=1;s+=2)
        {
            m.Tube(new(.46f+s*.30f,.078f,0),new(.46f+s*.30f,.55f,0),.021f,.021f,10,Paint.Steel);
            m.Box(new(.46f+s*.23f,.302f,-.245f),new(.065f,.44f,.08f),Paint.Teal);
        }
        m.Tube(Axis(.53f),Axis(.575f),.349f,.349f,24,Paint.Ink);
        m.Tube(Axis(.575f),Axis(.641f),.35f,.27f,24,Paint.Shell);
        m.Tube(Axis(.642f),Axis(.657f),.20f,.20f,20,Paint.Teal);
        m.Tube(Axis(.483f),Axis(.53f),.055f,.108f,12,Paint.Steel);
        m.Tube(Axis(.21f),Axis(.40f),.008f,.005f,7,Paint.Leaf);
        for(int i=0;i<5;i++)
        {
            float a = i*2.4f;
            var leaf = new Vector3(Mathf.Cos(a)*.12f,.068f,Mathf.Sin(a)*.12f);
            var stem=Axis(.238f+i*.029f);
            m.Tube(stem,stem+leaf*.5f,.004f,.036f,6,Paint.Leaf);
            m.Tube(stem+leaf*.5f,stem+leaf,.036f,.002f,6,Paint.Leaf);
        }
        // Wide screen on a stalk, sample rack and colour-coded keyboard.
        m.Box(new(-.38f,.112f,-.29f),new(.18f,.224f,.11f),Paint.Steel);
        m.Box(new(-.38f,.393f,-.285f),new(.86f,.545f,.117f),Paint.Shell);
        m.Box(new(-.38f,.391f,-.219f),new(.80f,.485f,.022f),Paint.Ink);
        m.Box(new(-.48f,.035f,.30f),new(.64f,.067f,.265f),Paint.Ink);
        for(int j=0;j<3;j++)
        for(int i=0;i<9;i++)
            m.Box(new(-.749f+i*.067f,.078f,.219f+j*.079f),new(.057f,.019f,.063f),
                i==0 ? Paint.Amber : j==0 ? Paint.Teal : Paint.Shell);
        m.Box(new(-.41f,.026f,.028f),new(.67f,.05f,.117f),Paint.Teal);
        for(int i=0;i<6;i++)
        {
            float x = -.68f+i*.107f;
            m.Tube(new(x,.045f,.028f),new(x,.16f,.028f),.029f,.029f,10,Paint.Steel);
            m.Tube(new(x,.16f,.028f),new(x,.185f,.028f),.034f,.034f,10,(i%3) switch
                {0=>Paint.Amber,1=>Paint.Leaf,_=>Paint.Teal});
        }
        if (stage == Stage.Analyzer) return AddRenderer(bench.transform,name,m.Build(name),true);
        m.Box(new(-.48f,-.166f,.515f),new(.673f,.133f,.05f),Paint.Ink);
        m.Box(Switch,new(.18f,.088f,.063f),Paint.Leaf);
        m.Tube(Plug+Vector3.back*.30f,Plug,.057f,.051f,12,Paint.Ink);
        m.Tube(Plug+Vector3.back*.066f,Plug,.048f,.048f,12,Paint.Amber);
        var body=AddRenderer(bench.transform,name,m.Build(name),true);
        if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
        {
            var display=body.AddComponent<LabDisplay>();
            display.Lab=bench;
            var light=Builder();
            light.Ring(Axis(.513f),Axis(.531f),.289f,.225f,24,Paint.Glow);
            light.Box(new(-.36f,-.16f,.549f),new(.14f,.028f,.016f),Paint.Glow);
            Vector3 Helix(int i,int s) => new(-.704f+.027f*i,.44f+.112f*s*Mathf.Cos(.355f*i),-.198f);
            for(int i=0;i<24;i++)
            {
                for(int s=-1;s<=1;s+=2) light.Beam(Helix(i,s),Helix(i+1,s),.009f,Paint.Glow);
                if(i%2==0) light.Beam(Helix(i,1),Helix(i,-1),.004f,Paint.Glow);
                float height=.02f+.059f*Mathf.Abs(Mathf.Sin(2.55f*i));
                light.Box(new(-.704f+.027f*i,.208f+height*.5f,-.198f),new(.014f,height,.01f),Paint.Glow);
            }
            display.Readout=AddRenderer(body.transform,"Active readout",light.Build("Gene scan"),false).GetComponent<MeshRenderer>();
            display.Readout.enabled=false;
        }
        return body;
    }

    private static void Case(Transform parent)
    {
        var m=Builder();
        m.Box(default,new(.36f,.125f,.222f),Paint.Teal);
        m.Box(new(0,.043f,0),new(.362f,.059f,.225f),Paint.Shell);
        foreach(int s in new[]{-1,1})
        {
            m.Box(new(.14f*s,.005f,0),new(.029f,.145f,.232f),Paint.Ink);
            m.Box(new(.082f*s,.01f,.117f),new(.03f,.052f,.022f),Paint.Amber);
        }
        m.Tube(new(0,.073f,0),new(0,.08f,0),.079f,.078f,20,Paint.Teal);
        m.Box(new(0,.081f,0),new(.108f,.006f,.036f),Paint.Shell);
        m.Box(new(0,.081f,0),new(.036f,.006f,.108f),Paint.Shell);
        AddRenderer(parent,"Lab transit case",m.Build("Lab transit case"),false);
    }

    private static Sprite Icon(bool kit)
    {
        var image = new Color32[128*128];
        Color32 ink = new(22,36,48,255), white = new(228,234,221,255), teal = new(14,139,135,255),
            leaf = new(159,238,112,255), amber = new(244,159,45,255);
        void Rect(Color32 c,int x,int y,int w,int h) =>
            FillIconFace(image,128,c,new(x,y),new(x+w,y),new(x+w,y+h),new(x,y+h));
        if (kit)
        {
            Rect(ink,6,21,116,81); Rect(teal,9,24,110,49); Rect(white,9,72,110,27);
            Rect(ink,20,21,11,81); Rect(ink,97,21,11,81);
            Rect(amber,34,63,9,16); Rect(amber,85,63,9,16);
            Rect(white,45,42,38,12); Rect(white,58,29,12,38);
        }
        else
        {
            Rect(ink,7,12,114,53); Rect(teal,10,18,108,43); Rect(white,5,57,118,8);
            Rect(ink,15,23,42,27); Rect(leaf,20,39,17,6);
            for(int i=0;i<3;i++) Rect(white,65,21+i*11,48,8);
            Rect(ink,9,65,56,39); Rect(teal,13,70,48,30);
            Rect(ink,71,65,48,52); Rect(white,69,109,52,10); Rect(amber,76,67,38,5);
            for(int i=0;i<35;i++) Rect(leaf,18+i,82+(int)(8*Mathf.Sin(.29f*i)),3,4);
            Rect(leaf,93,76,4,18);
            FillIconFace(image,128,leaf,new(95,90),new(96,101),new(111,105),new(106,93));
            FillIconFace(image,128,leaf,new(95,85),new(82,88),new(78,99),new(92,96));
        }
        return CreateIcon(image,128,kit?KitId:BenchId);
    }
}

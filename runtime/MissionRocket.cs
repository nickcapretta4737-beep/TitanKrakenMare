using System;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using UnityEngine;
using UnityEngine.Rendering;
using Shell = KrakenMare.RodVisuals.ModelBuilder<KrakenMare.MissionRocket.Coat>;

namespace KrakenMare;

// Only visual parts live here. The host owns the actual cargo crate or
// crew capsule. Never duplicate a physical seat or a networked object.
internal sealed class MissionRocket : IDisposable
{
    internal enum Coat { Ivory, Orange, Graphite, Alloy, Brass, Glass, Lamp, Signal }
    private const Coat White = Coat.Ivory, Red = Coat.Orange, Dark = Coat.Graphite,
        Metal = Coat.Alloy, Gold = Coat.Brass, Glass = Coat.Glass, Lamp = Coat.Lamp, Signal = Coat.Signal;
    private const float CoreZ = -.55f, ExitY = .80f, CrewExit = .135f;
    private static readonly int[] Signs = { -1, 1 };
    private static readonly int Glow = Shader.PropertyToID("_EmissionColor");
    private GameObject root, plume, distantPod;
    private Transform hull;
    private Light engine, bay;
    private Material[] palette;
    private Material exhaust;
    private Mesh bodyMesh, gearMesh, jets;
    private bool crew;
    private int signal;

    internal MissionRocket() { }

    internal void Tick(MissionState mission, double now)
    {
        if (mission == null || mission.Stage is not (2 or 3 or 4) ||
            !float.IsFinite(mission.Point.sqrMagnitude) || !double.IsFinite(now-mission.Start))
        {
            if (root) Dispose();
            return;
        }
        bool returning = mission.Job == MissionControl.LastWatch;
        if (root && crew != returning) Dispose();
        bool passenger = returning && mission.Stage == 4 && mission.Capsule > 0 && mission.Rider > 0;
        if (returning && mission.Stage == 3 && mission.Capsule == 0)
        {
            if (root) root.SetActive(false);
            return;
        }
        if (!root) { crew = returning; Build(); }
        else if (!root.activeSelf) root.SetActive(true);
        float age = Mathf.Max(0f, (float)(now-mission.Start));
        bool inbound = mission.Stage == 2, landed = mission.Stage == 3;
        if (crew && distantPod)
        {
            // The game culls ordinary pods beyond the local render radius.
            // Keep the silhouette over the engine until the real seat draws.
            bool proxy = inbound || !Thing.TryFind<LanderCapsule>(mission.Capsule,out var pod) ||
                !pod || pod.IsOccluded;
            if (passenger && InventoryManager.ParentHuman?.ReferenceId == mission.Rider) proxy = false;
            if (distantPod.activeSelf != proxy) distantPod.SetActive(proxy);
        }

        // Position depends on orbital time alone, including after a late join.
        // Brake throughout descent. On departure let the motors reach thrust
        // while the feet are still down before accelerating up the shaft.
        float flight = inbound ? Mathf.Clamp01(1f-age/22f) :
            landed ? 0f : Mathf.Clamp01((age-1f)/13f);
        float height = passenger ? MissionFlight.Climb(mission.Point,age) : 150f*flight*flight;
        float power = inbound ? .74f : landed ? .74f*(1f-Smooth(age/.42f)) : Smooth(age/1.2f);
        if (passenger) power *= 1f-Smooth((age-20f)/6f);
        float compression = crew || inbound ? 0f : landed ?
            Smooth(age/.21f)*(.078f+.048f*(1f-Smooth((age-.21f)/.42f))) :
            .078f*(1f-Smooth(age));
        root.transform.position = mission.Point + Vector3.up*height;
        hull.localPosition = Vector3.down*compression;

        int next = landed ? (mission.ManifestReady ? 2 : 1) : 0;
        if (next != signal)
        {
            signal = next;
            SetGlow(palette[(int)Signal], next == 2 ? new Color(.12f,1f,.36f) :
                next == 1 ? new Color(.25f,.82f,1f) : new Color(1f,.25f,.025f), 2.2f);
        }
        bay.enabled = landed;
        bool lit = power > .005f;
        engine.enabled = lit;
        if (plume.activeSelf != lit) plume.SetActive(lit);
        if (!lit) return;
        float pulse = Titan.ReduceFlashes ? 1f : 1f+.035f*Mathf.Sin(21f*age)+.023f*Mathf.Sin(37f*age);
        float length = Mathf.Min(height+(crew?CrewExit:ExitY)-compression-.055f, (1.2f+4.1f*power)*pulse);
        plume.transform.localScale = new Vector3(1f,length,1f);
        exhaust.color = new Color(1f,1f,1f, power);
        engine.intensity = power*pulse*(Titan.ReduceFlashes ? 1.35f : 3.2f);
    }

    private static float Smooth(float x)
    {
        x = Mathf.Clamp01(x);
        return x*x*(3f-2f*x);
    }

    private static void SetGlow(Material mat, Color tint, float strength)
    {
        mat.color = tint;
        if (!mat.HasProperty(Glow)) return;
        mat.EnableKeyword("_EMISSION");
        mat.SetColor(Glow,tint*strength);
    }

    private void Build()
    {
        Shader solid = RodVisuals.FindShader("Standard") ?? RodVisuals.FindShader("Legacy Shaders/Diffuse")
            ?? RodVisuals.FindShader("Unlit/Color");
        Shader glow = RodVisuals.FindShader("Sprites/Default");
        if (!solid || !glow) throw new InvalidOperationException("Missing Titan flight shaders.");
        root = new GameObject(crew ? "Blackwater / crew return" : "Blackwater / courier 07");
        root.SetActive(false);
        Material Paint(string name, byte r, byte g, byte b, float metal, float gloss) =>
            RodVisuals.Material(solid, "Courier "+name, new Color32(r,g,b,255),metal,gloss);
        palette = new[]
        {
            Paint("frost ceramic",226,222,207,.16f,.44f),
            Paint("rescue orange",237,76,26,.18f,.46f),
            Paint("graphite",39,47,56,.51f,.36f),
            Paint("titanium",151,166,174,.73f,.58f),
            Paint("feed line",209,148,66,.64f,.54f),
            Paint("visor",40,131,172,.42f,.86f),
            Paint("running lights",255,242,201,0,.4f),
            Paint("cargo clearance",255,133,21,0,.35f)
        };
        SetGlow(palette[(int)Glass],new Color(.06f,.38f,.53f),.85f);
        SetGlow(palette[(int)Lamp],new Color(1f,.90f,.67f),2.1f);
        signal = -1;
        var body = new Shell(palette);
        if (crew) CapsuleMount(body);
        else
        {
            var gear = new Shell(palette);
            Fuselage(body);
            LoadingBay(body);
            foreach (int x in Signs)
            {
                Tank(body,x);
                foreach (int z in Signs)
                {
                    Motor(body,x,z);
                    LandingLeg(gear,x,z);
                }
            }
            var frame = gear.Build("Courier / landing carriage");
            gearMesh = frame.Mesh;
            RodVisuals.AddRenderer(root.transform,"Courier / oleo struts",frame,true);
        }
        var skin = body.Build("Courier / pressure hull");
        bodyMesh = skin.Mesh;
        hull = RodVisuals.AddRenderer(root.transform,"Courier / flight assembly",skin,true).transform;
        if (crew) BuildDistantPod();

        exhaust = new Material(glow) { name = "Courier / exhaust" };
        jets = BuildJets(crew);
        plume = RodVisuals.AddRenderer(hull,"Courier / exhaust",
            new RodVisuals.Model(jets,new[] {exhaust}),false);
        plume.transform.localPosition = Vector3.up*(crew ? CrewExit : ExitY);
        plume.GetComponent<MeshRenderer>().receiveShadows = false;
        engine = Illumination("Plume light", new Vector3(0,crew ? .09f : .66f,CoreZ), new Color(.44f,.75f,1f), 7f);
        bay = Illumination("Boarding light",new Vector3(0,crew ? .85f : 2.18f,1.34f),new Color(1f,.86f,.67f),3.8f);
        bay.intensity = 1.05f;
        root.SetActive(true);
    }

    private Light Illumination(string name, Vector3 at, Color color, float range)
    {
        var node = new GameObject(name);
        node.transform.SetParent(hull,false);
        node.transform.localPosition = at;
        var lamp = node.AddComponent<Light>();
        lamp.type = LightType.Point;
        lamp.shadows = LightShadows.None;
        lamp.range = range;
        lamp.color = color;
        return lamp;
    }

    // Render only the existing static meshes during approach or distant
    // flight. Nothing from the prefab is instantiated, mutated or saved.
    private void BuildDistantPod()
    {
        var pod = Prefab.Find<LanderCapsule>(MissionFlight.PrefabId);
        if (!pod) return;
        distantPod = new GameObject("Return / distant cabin");
        distantPod.transform.SetParent(hull,false);
        distantPod.transform.localPosition = MissionFlight.SeatBase;
        foreach (var mesh in pod.GetComponentsInChildren<MeshFilter>(true))
        {
            var skin = mesh.GetComponent<MeshRenderer>();
            if (!skin || !mesh.sharedMesh || !skin.enabled) continue;
            var node = mesh.transform;
            while (node && node != pod.transform && node.gameObject.activeSelf) node = node.parent;
            if (node != pod.transform) continue;
            var display = RodVisuals.AddRenderer(distantPod.transform,"Return / cabin",
                new RodVisuals.Model(mesh.sharedMesh,skin.sharedMaterials),true).transform;
            var local = pod.transform.worldToLocalMatrix * mesh.transform.localToWorldMatrix;
            display.localPosition = local.MultiplyPoint3x4(Vector3.zero);
            display.localRotation = Quaternion.Inverse(pod.transform.rotation)*mesh.transform.rotation;
            display.localScale = local.lossyScale;
        }
    }

    private static void CapsuleMount(Shell m)
    {
        Vector3 A(float y) => new(0,y,CoreZ);
        // Recess the throat in a flared, ribbed nozzle. The thrust deck
        // meets the stock capsule floor, leaving the +Z hatch unobstructed.
        m.Ring(A(CrewExit),A(.19f),.38f,.30f,24,Metal);
        m.Tube(A(.19f),A(.44f),.35f,.16f,24,Dark);
        for (int i=0;i<3;i++)
            m.Ring(A(.23f+i*.061f),A(.253f+i*.061f),.337f-i*.045f,.25f-i*.045f,20,Metal);
        m.Tube(A(.42f),A(.53f),.21f,.27f,16,Gold);
        m.Tube(A(.49f),A(.54f),.45f,.66f,20,Dark);
        m.Tube(A(.54f),A(.60f),.66f,.66f,20,Red);
        m.Tube(A(.60f),A(.65f),.67f,.63f,20,Metal);
        foreach (int x in Signs)
        foreach (int z in Signs)
        {
            Vector3 foot = MissionLanding.Foot(x,z)+Vector3.up*.10f;
            Vector3 joint = A(.575f)+new Vector3(.40f*x,0,.31f*z);
            Vector3 B(float t) => Vector3.Lerp(foot,joint,t);
            m.Tube(foot-Vector3.up*.10f,foot,.26f,.17f,12,Dark);
            m.Tube(foot,joint,.055f,.095f,10,Metal);
            m.Tube(B(.23f),B(.82f),.10f,.115f,10,White);
            m.Tube(B(.26f),B(.33f),.115f,.115f,10,Red);
            m.Tube(B(.72f),B(.76f),.12f,.12f,10,Dark);
            m.Tube(B(.42f),joint+Vector3.up*.17f,.035f,.048f,8,Gold);
            m.Box(foot+Vector3.up*.043f,new Vector3(.13f,.08f,.13f),Signal);
        }
    }

    private static void Fuselage(Shell m)
    {
        Vector3 Axis(float y) => new(0,y,CoreZ);
        void Belt(float a,float b,float r,float s,Coat c) => m.Tube(Axis(a),Axis(b),r,s,20,c);
        Belt(1.29f,1.61f,.78f,1.08f,Dark);
        Belt(1.61f,1.76f,1.13f,1.13f,Metal);
        Belt(1.76f,2.35f,1.05f,1.05f,Dark);
        Belt(2.35f,2.54f,1.14f,1.14f,Red);
        Belt(2.54f,3.92f,1.09f,1.09f,White);
        Belt(3.92f,4.19f,1.10f,1.10f,Red);
        Belt(4.19f,4.24f,1.11f,1.11f,Dark);
        Belt(4.24f,4.34f,1.11f,1.07f,White);
        Belt(4.34f,4.48f,1.07f,1.07f,Dark);
        Belt(4.48f,4.98f,1.065f,.96f,Glass);
        Belt(4.98f,5.11f,.97f,.93f,Dark);
        Belt(5.11f,5.34f,.97f,.90f,White);
        Belt(5.34f,5.99f,.90f,.62f,White);
        Belt(5.99f,6.18f,.62f,.52f,Red);
        Belt(6.18f,6.48f,.52f,.28f,White);
        Belt(6.48f,6.55f,.28f,.20f,Dark);
        Belt(6.55f,6.61f,.16f,.11f,Signal);
        m.Tube(Axis(6.6f),Axis(7.02f),.029f,.012f,8,Metal);
        m.Tube(Axis(7f),Axis(7.07f),.035f,.024f,8,Lamp);

        // The windshield is segmented by tapered structural mullions.
        for (int i = 0; i < 10; i++)
        {
            Quaternion q = Quaternion.Euler(0,18f+i*36f,0);
            Vector3 outward = q*Vector3.forward;
            m.Tube(Axis(4.45f)+outward*1.045f,Axis(5.04f)+outward*.932f,.067f,.053f,6,Dark);
            if ((i&1) == 0)
                m.Box(Axis(4.276f)+outward*1.104f,new Vector3(.18f,.042f,.025f),Lamp,q);
        }
        foreach (int side in Signs)
        {
            Vector3 port = new(0,3.24f,CoreZ+side*1.084f);
            m.Box(port,new Vector3(.93f,.82f,.10f),Dark);
            m.Box(port+new Vector3(0,.335f,side*.058f),new Vector3(.83f,.066f,.02f),Red);
            // Two stencil digits, read correctly from both sides.
            void Stroke(float x,float y,float w,float h) => m.Box(port+new Vector3(-side*x,y,side*.06f),
                new Vector3(w,h,.025f),White);
            Stroke(-.18f,.19f,.25f,.06f);
            Stroke(-.18f,-.26f,.25f,.06f);
            Stroke(-.30f,-.035f,.06f,.45f);
            Stroke(-.06f,-.035f,.06f,.45f);
            Stroke(.18f,.19f,.28f,.06f);
            m.Box(port+new Vector3(-side*.22f,-.045f,side*.06f),new Vector3(.064f,.51f,.025f),
                White,Quaternion.Euler(0,0,side*20f));
            for (int j=0; j<5; j++)
            {
                Quaternion q = Quaternion.Euler(0,side*42f,0);
                m.Box(Axis(3.16f+j*.098f)+q*Vector3.forward*1.095f,
                    new Vector3(.36f,.045f,.065f),Metal,q);
            }
        }
    }

    private static void Tank(Shell m, int side)
    {
        Vector3 A(float y) => new(side*1.51f,y,CoreZ);
        void Band(float a,float b,float r,float s,Coat c) => m.Tube(A(a),A(b),r,s,14,c);
        Band(1.65f,1.91f,.16f,.41f,Metal);
        Band(1.91f,2.27f,.41f,.445f,Red);
        Band(2.27f,4.14f,.445f,.445f,White);
        Band(4.14f,4.48f,.445f,.41f,Red);
        Band(4.48f,4.72f,.41f,.25f,Red);
        Band(4.72f,4.80f,.25f,.10f,Metal);
        Band(4.80f,4.93f,.08f,.08f,Dark);
        foreach (float y in new[] { 2.52f,3.82f })
        {
            Band(y,y+.13f,.475f,.475f,Dark);
            m.Box(new Vector3(side*1.16f,y+.06f,CoreZ),new Vector3(.60f,.23f,.34f),Metal);
            m.Box(new Vector3(side*1.96f,y+.06f,CoreZ),new Vector3(.10f,.19f,.15f),Metal);
        }
        m.Box(new Vector3(side*1.95f,3.19f,CoreZ),new Vector3(.045f,.84f,.18f),Red);
        foreach (int z in Signs)
        {
            var line = new Vector3(.15f*side,0,z*.455f);
            m.Tube(A(2.07f)+line,A(4.35f)+line,.033f,.033f,8,Gold);
            m.Tube(A(4.35f)+line,A(4.60f)+line*.65f,.034f,.034f,8,Gold);
            m.Tube(A(2.07f)+line,A(1.63f)+new Vector3(-.31f*side,0,.69f*z),.043f,.043f,8,Metal);
        }
    }

    private static Vector3 Nozzle(int x, int z) => new(.96f*x,0,CoreZ+.70f*z);

    private static void Motor(Shell m,int x,int z)
    {
        Vector3 A(float y) => Nozzle(x,z)+Vector3.up*y;
        m.Tube(A(1.50f),new Vector3(.58f*x,2.02f,CoreZ+.38f*z),.245f,.28f,10,Dark);
        m.Tube(A(1.22f),A(1.61f),.19f,.255f,12,Metal);
        m.Tube(A(.87f),A(1.29f),.316f,.14f,16,Dark);
        m.Ring(A(ExitY),A(.875f),.348f,.295f,16,Metal);
        m.Ring(A(.85f),A(.89f),.296f,.235f,16,Dark);
        for (int i=0; i<3; i++)
            m.Tube(A(1.30f+i*.086f),A(1.34f+i*.086f),.252f,.26f,12,Gold);
    }

    private static void LandingLeg(Shell m,int x,int z)
    {
        Vector3 pivot = new(.82f*x,2.66f,CoreZ+.63f*z);
        Vector3 foot = MissionLanding.Foot(x,z)+Vector3.up*.16f;
        Vector3 Bend(float t) => Vector3.Lerp(foot,pivot,t);
        m.Tube(foot-Vector3.up*.16f,foot-Vector3.up*.09f,.38f,.38f,10,Dark);
        m.Tube(foot-Vector3.up*.09f,foot,.385f,.20f,10,Metal);
        m.Tube(foot,pivot,.091f,.102f,10,Metal);
        m.Tube(Bend(.32f),Bend(.93f),.145f,.129f,10,White);
        m.Tube(Bend(.30f),Bend(.37f),.154f,.154f,10,Dark);
        m.Tube(Bend(.39f),Bend(.49f),.152f,.152f,10,Red);
        m.Tube(Bend(.52f),Bend(.55f),.15f,.15f,10,Red);
        Vector3 pin = new(.13f*x,0,-.13f*z);
        m.Tube(foot-pin,foot+pin,.099f,.099f,10,Dark);
        m.Tube(pivot-pin,pivot+pin,.173f,.173f,10,Metal);
        m.Tube(Bend(.22f),new Vector3(.55f*x,1.55f,CoreZ+.73f*z),.054f,.067f,8,Dark);
        m.Tube(Bend(.49f),new Vector3(1.41f*x,2.08f,CoreZ+.31f*z),.054f,.06f,8,Gold);
        m.Box(foot+new Vector3(.15f*x,.08f,.12f*z),new Vector3(.12f,.046f,.10f),Lamp);
    }

    private static void LoadingBay(Shell m)
    {
        // The open side faces +Z. Leave the whole space around the real
        // crate at (0,.75,1.95) free, including the player approach and lid.
        m.Box(new Vector3(0,1.75f,.58f),new Vector3(1.82f,1.44f,.19f),Dark);
        m.Box(new Vector3(0,1.77f,.69f),new Vector3(1.48f,1.10f,.066f),Metal);
        for (int i=0; i<6; i++)
            m.Box(new Vector3(0,1.37f+i*.14f,.73f),new Vector3(1.37f,.036f,.033f),Dark);
        m.Box(new Vector3(0,2.41f,.76f),new Vector3(1.91f,.18f,.44f),Red);
        m.Box(new Vector3(0,2.31f,.915f),new Vector3(1.30f,.045f,.085f),Lamp);
        foreach (int x in Signs)
        {
            m.Box(new Vector3(x*.875f,1.73f,.73f),new Vector3(.145f,1.37f,.21f),White);
            m.Box(new Vector3(x*.875f,2.09f,.851f),new Vector3(.096f,.34f,.028f),Signal);
            for (int j=0; j<4; j++)
                m.Box(new Vector3(x*.875f,1.21f+.15f*j,.845f),new Vector3(.155f,.074f,.026f),
                    Dark,Quaternion.Euler(0,0,25f*x));
        }
    }

    // One transparent shell per jet, narrowing through the luminous core.
    // One crew engine or four freight engines share the same plume profile.
    private static Mesh BuildJets(bool crew)
    {
        const int n = 12;
        float[] depth = { 0f,.10f,.26f,.37f,.53f,.72f,1f };
        float[] radius = { .247f,.28f,.14f,.195f,.108f,.089f,.003f };
        Color32[] tint = {
            new(253,255,255,245), new(166,240,255,225), new(209,253,255,192),
            new(72,171,255,148), new(99,144,255,90), new(104,93,235,45), new(91,83,235,0)
        };
        int engines = crew ? 1 : 4;
        var vertices = new Vector3[n*depth.Length*engines];
        var colors = new Color32[vertices.Length];
        var indices = new int[n*(depth.Length-1)*engines*6];
        int v=0, k=0;
        for (int e=0;e<engines;e++)
        {
            Vector3 axis = crew ? Nozzle(0,0) : Nozzle(Signs[e/2],Signs[e%2]);
            for (int j=0; j<depth.Length; j++)
            for (int i=0; i<n; i++,v++)
            {
                float a = i*(2f*Mathf.PI/n);
                vertices[v] = axis+new Vector3(radius[j]*Mathf.Cos(a),-depth[j],radius[j]*Mathf.Sin(a));
                colors[v] = tint[j];
                if (j == 0) continue;
                int b = i+1 == n ? v+1-n : v+1;
                indices[k++]=v-n; indices[k++]=b-n; indices[k++]=v;
                indices[k++]=b-n; indices[k++]=b; indices[k++]=v;
            }
        }
        return new Mesh { name = "Courier / plasma", vertices = vertices, colors32 = colors, triangles = indices };
    }

    public void Dispose()
    {
        if (root) { root.SetActive(false); UnityEngine.Object.Destroy(root); }
        if (bodyMesh) UnityEngine.Object.Destroy(bodyMesh);
        if (gearMesh) UnityEngine.Object.Destroy(gearMesh);
        if (jets) UnityEngine.Object.Destroy(jets);
        if (exhaust) UnityEngine.Object.Destroy(exhaust);
        if (palette != null)
            foreach (Material m in palette) if (m) UnityEngine.Object.Destroy(m);
        root = plume = distantPod = null;
        bodyMesh = gearMesh = jets = null;
        hull = null;
        engine = bay = null;
        exhaust = null;
        palette = null;
    }
}

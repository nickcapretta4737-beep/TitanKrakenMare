using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using static KrakenMare.RodVisuals;
using Stage = KrakenMare.SentryKitMesh.Stage;
using Part = KrakenMare.SentryKitMesh.Part;
using Object = UnityEngine.Object;

namespace KrakenMare;

internal static partial class SentryKitVisuals
{
    private enum Finish { Body, Carbon, Steel, Cyan, Copper, Ceramic, Lens }
    internal static Shader Fallback;
    private static Material[] materials;
    private static readonly string Directory = Path.Combine(Path.GetDirectoryName(typeof(SentryKit).Assembly.Location)
        ?? "", "GameData", "Worlds", Titan.World, "Turret");

    private static Texture2D Load(string file, bool linear = false, bool mipmaps = true)
    {
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, mipmaps, linear)
        {
            name = "Kraken Arc Sentry " + file,
            filterMode = FilterMode.Trilinear, anisoLevel = 4,
            wrapMode = TextureWrapMode.Clamp
        };
        try
        {
            if (ImageConversion.LoadImage(texture, File.ReadAllBytes(Path.Combine(Directory, file)), true))
                return texture;
            throw new InvalidDataException("Failed to decode " + file);
        }
        catch
        {
            Object.Destroy(texture);
            throw;
        }
    }

    private static Material[] Palette()
    {
        if (materials != null) return materials;
        var shader = FindShader("Standard") ?? FindShader("Legacy Shaders/Diffuse") ?? FindShader("Sprites/Default") ?? Fallback;
        if (!shader) throw new InvalidOperationException("Arc sentry material shader unavailable.");
        var body = Material(shader, "Arc sentry", new Color32(76, 132, 152, 255), .32f, .48f);
        if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
        {
            try
            {
                body.mainTexture = Load("Albedo.jpg");
                body.color = new Color32(177, 230, 250, 255);
                if (body.HasProperty("_MetallicGlossMap"))
                {
                    var mask = Load("Metallic.png", linear: true);
                    body.SetTexture("_MetallicGlossMap", mask);
                    body.SetTexture("_OcclusionMap", mask);
                    body.SetFloat("_GlossMapScale", 1f);
                    body.EnableKeyword("_METALLICGLOSSMAP");
                }
                if (body.HasProperty("_BumpMap"))
                {
                    body.SetTexture("_BumpMap", Load("Normal.png", linear: true));
                    body.EnableKeyword("_NORMALMAP");
                }
            }
            catch (Exception error)
            {
                Debug.LogWarning($"Titan turret texture missing or damaged. {error.Message}");
            }
        }
        var lens = Material(shader, "Discharge lens", new Color32(62, 235, 255, 255), .34f, .92f);
        if (lens.HasProperty("_EmissionColor"))
        {
            lens.EnableKeyword("_EMISSION");
            lens.SetColor("_EmissionColor", new Color(.02f, .60f, .95f));
        }
        return materials = new[]
        {
            body,
            Material(shader, "Graphite", new Color32(30, 42, 56, 255), .26f, .28f),
            Material(shader, "Cold steel", new Color32(126, 151, 167, 255), .60f, .53f),
            Material(shader, "Arc switch", new Color32(16, 205, 233, 255), .09f, .36f),
            Material(shader, "Copper", new Color32(198, 100, 52, 255), .58f, .65f),
            Material(shader, "Ceramic", new Color32(228, 230, 216, 255), .16f, .43f),
            lens
        };
    }

    internal static SentryKitMesh LoadTurret()
    {
        // Dedicated servers only need stage objects and the physical colliders.
        if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return null;
        try { return new SentryKitMesh(Path.Combine(Directory, "Defense.mesh")); }
        catch (Exception error)
        {
            // A partial installation must still register both native prefab IDs.
            Debug.LogWarning($"Titan turret mesh unavailable. Using a simple model. {error.Message}");
            return null;
        }
    }

    internal static GameObject Create(Transform parent, Stage stage, SentryKitMesh data)
    {
        var palette = Palette();
        string name = $"Kraken Arc Sentry {stage}";
        if (data == null)
        {
            var proxy = new ModelBuilder<Finish>(palette);
            proxy.Box(new(0, -.9f, 0), new(1.33f, .20f, 1.04f), Finish.Carbon);
            if (stage != Stage.Wreck) proxy.Box(new(0, -.715f, 0), new(.69f, .215f, .69f), Finish.Steel);
            if (stage is Stage.Housing or Stage.Ready)
                proxy.Box(new(0, -.32f, 0), new(.80f, .56f, .59f), Finish.Body);
            if (stage == Stage.Ready)
            {
                var tip = SentryKit.Muzzle;
                proxy.Tube(tip - Vector3.right * .60f, tip, .06f, .05f, 12, Finish.Steel);
                proxy.Box(new(0, -.84f, .59f), new(.34f, .32f, .18f), Finish.Carbon);
                proxy.Box(SentryKit.Switch, new(.20f, .10f, .06f), Finish.Cyan);
                var plug = SentryKit.CableContact(.50f);
                proxy.Tube(plug + Vector3.back * .10f, plug, .035f, .035f, 12, Finish.Copper);
            }
            return AddRenderer(parent, name, proxy.Build(name), true);
        }

        if (stage != Stage.Ready)
            return AddRenderer(parent, name, Section(name, data, stage, Part.All), true);

        var stand = AddRenderer(parent, name, Section(name, data, stage, Part.Base), true);
        var head = AddRenderer(stand.transform, SentryKit.Head, Section(SentryKit.Head, data, stage, Part.Head), true);
        var yoke = new ModelBuilder<Finish>(palette);
        Trunnion(yoke);
        AddRenderer(head.transform, "Elevation bearing", yoke.Build("Elevation bearing"), true);
        var barrels = AddRenderer(head.transform, SentryKit.Barrels, Section(SentryKit.Barrels, data, stage, Part.Barrels), true);

        // The four barrel centres in the source model are symmetric around
        // the pivot. Fit separate copper windings and cyan ceramic insulators.
        var coils = new ModelBuilder<Finish>(palette);
        var offset = SentryKit.Muzzle - SentryKit.Pivot;
        for (int side = -1; side <= 1; side += 2)
            for (int row = -1; row <= 1; row += 2)
            {
                Vector3 Axis(float x) => SentryKit.Pivot + new Vector3(x, row * offset.y, side * offset.z);
                for (int i = 0; i < 4; i++)
                {
                    float x = .554f + i * .058f;
                    coils.Ring(Axis(x), Axis(x + .021f), .048f, .019f, 12, Finish.Copper);
                }
                coils.Ring(Axis(.866f), Axis(.891f), .056f, .045f, 16, Finish.Lens);
                coils.Ring(Axis(.948f), Axis(offset.x), .033f, .020f, 16, Finish.Lens);
            }
        AddRenderer(barrels.transform, "Ion coils", coils.Build("Ion coils"), true);
        return stand;
    }

    // Stationary fork on the yaw head. The gap between the cheeks leaves
    // room for the full four-barrel cluster to rotate about the same pin.
    private static void Trunnion(ModelBuilder<Finish> model)
    {
        var pivot = SentryKit.Hinge;
        model.Tube(pivot-Vector3.forward*.175f, pivot+Vector3.forward*.175f, .068f, .068f, 16, Finish.Carbon);
        foreach (int sign in new[] { -1, 1 })
        {
            Vector3 Side(float z) => pivot + Vector3.forward * (sign*z);
            model.Box(Side(.194f) + Vector3.left * .156f, new(.315f, .235f, .065f), Finish.Carbon);
            model.Tube(Side(.16f), Side(.23f), .12f, .12f, 16, Finish.Steel);
            model.Ring(Side(.23f), Side(.242f), .087f, .057f, 16, Finish.Copper);
            model.Tube(Side(.23f), Side(.247f), .045f, .04f, 8, Finish.Carbon);
        }
    }

    // The placement hologram retains the whole model at its rest pose.
    internal static Mesh Preview(SentryKitMesh data) =>
        Section("Arc sentry preview", data, Stage.Ready, Part.All).Mesh;

    private static Model Section(string name, SentryKitMesh data, Stage stage, Part section)
    {
        var palette = Palette();
        var mesh = new Mesh { name = name, vertices = data.Vertices, normals = data.Normals, uv = data.UV };
        var surfaces = data.Surfaces(stage, section);
        var finishes = new List<Material>();
        mesh.subMeshCount = Array.FindAll(surfaces, indices => indices != null).Length;
        for (int i = 0; i < surfaces.Length; i++)
        {
            if (surfaces[i] == null) continue;
            mesh.SetTriangles(surfaces[i], finishes.Count, calculateBounds: false);
            finishes.Add(palette[i]);
        }
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        return new Model(mesh, finishes.ToArray());
    }

    internal static void Kit(Transform parent)
    {
        var model = new ModelBuilder<Finish>(Palette());
        model.Box(Vector3.zero, new(.35f, .13f, .21f), Finish.Carbon);
        model.Box(new(0, .043f, 0), new(.36f, .06f, .218f), Finish.Ceramic);
        foreach (float x in new[] { -.132f, .132f })
            model.Box(new(x, .005f, 0), new(.034f, .148f, .228f), Finish.Cyan);
        model.Tube(new(0, .073f, 0), new(0, .086f, 0), .068f, .068f, 16, Finish.Lens);
        model.Ring(new(0, .073f, 0), new(0, .09f, 0), .081f, .058f, 16, Finish.Carbon);
        AddRenderer(parent, "Arc sentry field case", model.Build("Arc sentry field case"), false);
    }

    internal static Sprite Icon(bool kit)
    {
        if (!kit)
        {
            try
            {
                var texture = Load("Icon.png", mipmaps: false);
                return Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(.5f, .5f), texture.width);
            }
            catch (Exception error)
            {
                Debug.LogWarning($"Titan turret thumbnail unavailable. {error.Message}");
            }
        }

        const int size = 64;
        var pixels = new Color32[size * size];
        void RectFill(int x, int y, int w, int h, Color32 color) =>
            FillIconFace(pixels, size, color, new(x, y), new(x + w, y), new(x + w, y + h), new(x, y + h));
        var dark = new Color32(27, 42, 59, 255);
        var cyan = new Color32(16, 205, 233, 255);
        RectFill(4, 13, 56, 32, dark);
        RectFill(4, 22, 56, 24, new Color32(227, 232, 226, 255));
        RectFill(10, 12, 6, 35, cyan);
        RectFill(48, 12, 6, 35, cyan);
        RectFill(22, 25, 20, 18, dark);
        var bolt = new Color32(110, 248, 255, 255);
        FillIconFace(pixels, size, bolt, new(31, 41), new(37, 41), new(32, 33), new(26, 33));
        FillIconFace(pixels, size, bolt, new(32, 35), new(38, 35), new(28, 26));
        return CreateIcon(pixels, size, kit ? "Kraken Arc Sentry kit" : "Kraken Arc Sentry");
    }
}

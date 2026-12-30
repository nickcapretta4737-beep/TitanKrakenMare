using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace KrakenMare;

// Only draw in the local surface camera. In particular, no scene renderers,
// lights, colliders or particle emitters are left in the world when it's saved.
internal sealed partial class Visuals : IDisposable
{
    private Front weather;
    private bool started, ready, failed;
    private readonly List<Object> owned = new();
    private readonly List<MeshRenderer> suspended = new();
    private readonly List<MeshRenderer> nativePlanets = new();
    private readonly List<Transform> planetRoots = new();
    private readonly List<MeshRenderer> planetParts = new();
    private int rescanPlanets;
    private Shader sprite;
    private Camera viewing;
    private int viewingFrame;
    private Behaviour flare;
    private Light sunLight;
    private Light fillLight;
    private CommandBuffer scene;
    private bool sceneAttached;
    private Color originalTint, temporaryTint;
    private float originalLux, temporaryLux;
    private readonly bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
    private readonly float[] toLinear = new float[1024];
    private Vector3 eye, sun, surfaceWind;
    private float day, mist, rain, snow, blanket, dust, breeze, air, submerged, clip, time;
    private double visualTime;
    private int layer;
    private Color horizon, zenith, glint, liquid, saturnLight;
    partial void StartClouds();
    partial void DrawClouds();
    partial void DrawFlashFlood();
    partial void EndClouds();
    partial void ClearClouds();

    internal void Tick(Front front)
    {
        weather = front;
        if (started || failed || Application.isBatchMode) return;
        started = true;
        Camera.onPreCull += Draw;
        Camera.onPostRender += EndCamera;
        GameManager.OnGameStateChange += LeavingSurface;
    }

    private void LeavingSurface()
    {
        if(GameManager.GameState is GameState.Running or GameState.Paused)return;
        RecoverCamera();
    }

    private void RecoverCamera()
    {
        try{EndCamera(viewing);}
        catch(Exception e){Debug.LogWarning("Titan camera cleanup interrupted. "+e.Message);}
    }

    private T Own<T>(T obj, string description) where T : Object
    {
        obj.name = "Kraken Mare " + description;
        obj.hideFlags = HideFlags.HideAndDontSave;
        owned.Add(obj);
        return obj;
    }

    private Material Paint(string label, int queue, Texture texture = null)
    {
        Material mat = Own(new Material(sprite), label);
        mat.mainTexture = texture ? texture : Texture2D.whiteTexture;
        if (mat.HasProperty("_RendererColor")) mat.SetColor("_RendererColor", Color.white);
        if (mat.HasProperty("_Flip")) mat.SetVector("_Flip", Vector4.one);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
        mat.renderQueue = queue;
        return mat;
    }

    private Mesh MeshFor(string label, Vector3[] v, Vector2[] uv, int[] indices)
    {
        Mesh m = Own(new Mesh(), label);
        m.MarkDynamic();
        m.vertices = v;
        m.uv = uv;
        m.triangles = indices;
        return m;
    }

    // Explicit camera commands also run for a second Camera.Render in a
    // single frame. Submit in back-to-front order before glass and overlays.
    private void Submit(Mesh mesh, Material paint, Matrix4x4 matrix) =>
        scene.DrawMesh(mesh, matrix, paint, 0, 0);

    private static float Smooth(float a, float b, float value)
    {
        float t = Mathf.Clamp01((value - a) / (b - a));
        return t * t * (3f - 2f * t);
    }

    // Sprites/Default expects raw vertex colour in the renderer's colour
    // space. Keep floats through the upload to avoid banding in dark skies.
    private Color Tint(Color rgb, float opacity)
    {
        if (linear)
        {
            rgb.r = toLinear[(int)(Mathf.Clamp01(rgb.r) * 1023f)];
            rgb.g = toLinear[(int)(Mathf.Clamp01(rgb.g) * 1023f)];
            rgb.b = toLinear[(int)(Mathf.Clamp01(rgb.b) * 1023f)];
        }
        rgb.a = opacity;
        return rgb;
    }

    private void Draw(Camera camera)
    {
        // A cancelled render can skip onPostRender. Retire that pass before
        // rejecting a recycled camera, even if its Unity object was destroyed.
        // Preserve the outer pass during nested renders by other cameras.
        if (viewing is not null && (!viewing || camera == viewing || viewingFrame != Time.frameCount))
            RecoverCamera();
        Camera active = CameraController.CurrentCamera;
        if (!active || !active.isActiveAndEnabled) active = Camera.main;
        if (!camera || camera != active || camera.orthographic || failed || camera.cameraType!=CameraType.Game ||
            (GameManager.GameState != GameState.Running && GameManager.GameState != GameState.Paused) ||
            !Titan.IsWorld(WorldManager.CurrentWorldId)) return;

        eye = camera.transform.position;
        clip = camera.farClipPlane;
        layer = (camera.cullingMask & 1) != 0 ? 0 : LayerMask.NameToLayer("Terrain");
        if (layer < 0 || (camera.cullingMask & (1 << layer)) == 0 || !float.IsFinite(eye.sqrMagnitude) ||
            !float.IsFinite(clip) || clip < 10f || !WorldManager.HasGravityAtHeight(eye.y)) return;
        air = 1f - Smooth(360f, 630f, eye.y);
        if (air <= 0f) return;
        long start=FrameWatch.Start();
        try
        {
            if (!ready)
            {
                sprite = Shader.Find("Sprites/Default");
                if (!sprite || !sprite.isSupported) throw new InvalidOperationException("Missing Sprites/Default shader");
                for (int k = 0; k < toLinear.Length; ++k) toLinear[k] = Mathf.GammaToLinearSpace(k / 1023f);
                BuildSky();
                BuildWater();
                BuildRain();
                scene = new CommandBuffer { name = "Kraken Mare surface" };
                ready = true;
            }
            if (viewing) EndCamera(viewing);
            viewing = camera;
            viewingFrame = Time.frameCount;
            Sample();
            StormLight();
            StartClouds();
            StartCamera();
            scene.Clear();
            long skyStart=FrameWatch.Start();
            if (submerged == 0f)
            {
                DrawSky();
                DrawClouds();
                DrawLightning();
            }
            else
            {
                // The underwater pass replaces the shared dome's colours.
                skySample = default;
                DrawUnderwater();
            }
            long snowStart=FrameWatch.Start();
            if(submerged==0f)DrawSnowCover();
            long waterStart=FrameWatch.Start();
            DrawWater();
            long effectsStart=FrameWatch.Start();
            if (submerged == 0f)
            {
                DrawFlashFlood();
                DrawGroundStrike();
                DrawRain();
                DrawFlurries();
            }
            else DrawSediment();
            DrawWaterline();
            viewing.AddCommandBuffer(CameraEvent.BeforeForwardAlpha, scene);
            sceneAttached = true;
            FrameWatch.Surface(start,skyStart,snowStart,waterStart,effectsStart);
            if (!logged || (!loggedStorm && burst > .2f))
            {
                logged = true;
                loggedStorm |= burst > .2f;
                Debug.Log($"Kraken Mare scene commands {scene.sizeInBytes} bytes. Sky {sprite.name}, eye {eye}, far {clip}, lightning {channelGain:F2}, haze {mist:F2}.");
            }
        }
        catch (Exception error)
        {
            failed = true;
            Dispose();
            Debug.LogWarning("Kraken Mare surface rendering disabled. " + error);
        }
    }

    private void Sample()
    {
        // Instruments publish at 10 Hz, but waves and rain track the full
        // orbital clock. No advancing through a pause or after a reload.
        visualTime = Titan.SurfaceTime;
        if (!double.IsFinite(visualTime) || Math.Abs(visualTime-weather.Seconds)>.2) visualTime = weather.Seconds;
        time = (float)(visualTime % 65536.0);
        mist = Mathf.Clamp01(weather.Haze);
        rain = Mathf.Clamp01(weather.RainAt(eye.x,eye.z));
        snow = Mathf.Clamp01(weather.Snow);
        blanket = Mathf.Clamp01(weather.SnowCover);
        dust = Mathf.Clamp01(weather.Dust);
        var wind=weather.WindAt(eye.x,eye.z);
        surfaceWind=new Vector3(wind.X,0,wind.Z)*wind.Speed;
        breeze = Mathf.Clamp01(wind.Speed * .09f);
        if(weather.InCyclone)mist=Mathf.Clamp01(mist+.31f*rain+.15f*breeze);
        // A sharp boundary. Never crossfade the sky or cloud layers through
        // the liquid. Sea.Open protects rooms, dry excavations and cabins.
        submerged = eye.y < weather.SeaLevel && Sea.Open(eye) ? 1f : 0f;
        sun = OrbitalSimulation.IsValid ? OrbitalSimulation.WorldSunVector.normalized : Vector3.zero;
        if (!(sun.sqrMagnitude > .5f)) sun = new Vector3(.68f, .24f, .69f).normalized;
        day = Smooth(-.235f, .225f, sun.y)*(1f-weather.Night.Depth);
        float dusk = Smooth(-.29f, -.05f, sun.y) * (1f - Smooth(-.05f, .25f, sun.y));
        float obscured = .68f * mist + .32f * rain;
        Color noon = Color.Lerp(new Color(.92f, .628f, .322f), new Color(.61f, .49f, .332f), obscured);
        horizon = Color.Lerp(new Color(.215f, .233f, .292f), noon, day);
        horizon = Color.Lerp(horizon, new Color(.778f, .342f, .143f), .60f * dusk);
        zenith = Color.Lerp(new Color(.055f, .075f, .131f),
            Color.Lerp(new Color(.497f, .302f, .148f), new Color(.284f, .246f, .24f), obscured), day);
        glint = Color.Lerp(new Color(.72f, .273f, .099f), new Color(1f, .867f, .58f), day);
        liquid = Color.Lerp(new Color(.031f, .044f, .063f), new Color(.048f, .063f, .074f), day);
        saturnLight = Color.Lerp(new Color(.644f, .536f, .415f), new Color(1f, .931f, .725f), day);
        // Suspended tholins absorb the blue end of the spectrum. In a
        // snowfall the bright crystal deck scatters the amber sunlight.
        horizon = Color.Lerp(horizon, Color.Lerp(new Color(.23f,.132f,.103f),
            new Color(.764f,.367f,.124f), day), dust);
        zenith = Color.Lerp(zenith, Color.Lerp(new Color(.104f,.064f,.065f),
            new Color(.334f,.143f,.071f), day), dust);
        horizon = Color.Lerp(horizon, Color.Lerp(new Color(.245f,.274f,.347f),
            new Color(.786f,.728f,.636f), day), snow * .92f);
        zenith = Color.Lerp(zenith, Color.Lerp(new Color(.083f,.111f,.173f),
            new Color(.33f,.368f,.42f), day), snow * .92f);
        glint = Color.Lerp(glint, new Color(1f,.944f,.84f), snow * .69f);
        if(weather.Night.Active){
            float shadow=weather.Night.Depth;
            horizon=Color.Lerp(horizon,new Color(.103f,.146f,.216f),shadow);
            zenith=Color.Lerp(zenith,new Color(.019f,.028f,.070f),shadow);
            glint=Color.Lerp(glint,new Color(.25f,.42f,.65f),shadow);
        }
        SampleDive();
    }

    // The depth texture contains the *seabed*, not the transparent waves.
    // Fog the opaque terrain before the lake so submerged ridges cannot
    // bleed through in red patches. Waves use their own surface distances.
    private bool logged, loggedStorm;
    private CommandBuffer veil;
    private Material filter;
    private bool fogUnavailable, depthRequested, attached;
    // Keep both atmospheric and underwater haze entirely in the surface
    // camera's command buffer. RenderSettings is shared with menu cameras.
    private float LocalStorm()
    {
        if(weather.Mode!=2)return Mathf.Max(snow,weather.Night.Depth);
        float strength=weather.Kind switch {
            8=>rain,
            11=>Mathf.Max(rain,Mathf.InverseLerp(2,20,surfaceWind.magnitude)),
            2=>weather.Cold,
            _=>Mathf.Max(Mathf.Max(dust,snow),Mathf.Max(rain,Mathf.Max(weather.Electric,breeze)))
        };
        return Mathf.Clamp01(Mathf.Max(strength,weather.Night.Depth));
    }
    private static readonly int Copy = Shader.PropertyToID("_KrakenMareSceneCopy");
    private void HidePlanets(List<Transform> planets)
    {
        // Native orbits rotate their roots every frame. Reuse their child
        // lists across renders, invalidating immediately on a body swap.
        bool rebuild=planets.Count!=planetRoots.Count || Time.frameCount>=rescanPlanets;
        for(int i=0;!rebuild && i<planets.Count;i++)
            rebuild=!ReferenceEquals(planets[i],planetRoots[i]);
        if(rebuild){
            rescanPlanets=Time.frameCount+120;
            planetRoots.Clear();
            nativePlanets.Clear();
            foreach(var body in planets){
                planetRoots.Add(body);
                if(!body)continue;
                body.GetComponentsInChildren(true,planetParts);
                nativePlanets.AddRange(planetParts);
            }
        }
        foreach(var renderer in nativePlanets){
            if(!renderer || renderer.forceRenderingOff)continue;
            suspended.Add(renderer);
            renderer.forceRenderingOff=true;
        }
    }

    private void StartCamera()
    {
        if (air > .7f)
        {
            var box = SkyBoxController.Instance;
            if (box && box.Starfields != null)
                foreach (StarfieldSkybox field in box.Starfields)
                {
                    MeshRenderer r = field?.Renderer;
                    if (!r || r.forceRenderingOff) continue;
                    suspended.Add(r);
                    r.forceRenderingOff = true;
                }
            // Native planet geometry is separate from the skybox. In
            // particular, don't let a second, unattenuated Saturn appear
            // through the sky as the real orbit advances behind the haze.
            if (box && box.Planets != null) HidePlanets(box.Planets);
            Behaviour f = OrbitalSimulation.WorldSunFlare;
            if (f && f.enabled) { flare = f; flare.enabled = false; }
        }
        sunLight = OrbitalSimulation.WorldSun;
        if (sunLight)
        {
            originalTint = sunLight.color;
            originalLux = sunLight.intensity;
            temporaryTint = Color.Lerp(originalTint, new Color(1f, .743f, .47f), air * .68f);
            temporaryTint = Color.Lerp(temporaryTint, new Color(1f, .26f, .16f), (.32f * charge + .32f * burst) * air);
            temporaryLux = originalLux * (1f - air * (.35f * mist + .18f * rain + .33f*dust))
                * (1f+1.12f*day*air);
            temporaryLux *= 1f-weather.Night.Depth*air;
            temporaryLux += .11f * burst * air;
            if (submerged > 0f)
            {
                temporaryTint = new Color(.38f, .71f, .74f);
                temporaryLux *= .40f * diveLight;
            }
            sunLight.color = temporaryTint;
            sunLight.intensity = temporaryLux;
        }
        bool indoors = RoomController.World != null && RoomController.IsRoomValid(RoomController.World.GetRoom(eye));
        // Nighttime Saturn-shine across the lowlands. Keep the orbital sun
        // and panel calculations independent of this camera-local fill.
        if (!indoors && (day < .995f || submerged > 0f))
        {
            if (!fillLight)
            {
                var node = Own(new GameObject(), "Saturn-shine");
                fillLight = node.AddComponent<Light>();
                fillLight.type = LightType.Directional;
                fillLight.shadows = LightShadows.None;
                node.transform.rotation = Quaternion.LookRotation(new Vector3(-.27f, -.65f, -.72f));
            }
            fillLight.cullingMask = sunLight ? sunLight.cullingMask : viewing.cullingMask;
            fillLight.color = Color.Lerp(new Color(.65f, .78f, 1f), new Color(1f, .46f, .39f), charge * .81f);
            fillLight.intensity = (.265f*(1f-.65f*weather.Night.Depth) + .115f * burst) * (1f - day) * air * (1f - submerged);
            if (submerged > 0f)
            {
                fillLight.color = new Color(.32f, .68f, .76f);
                fillLight.intensity = (.085f + day * .27f) * diveLight;
            }
            fillLight.enabled = true;
        }
        if (fogUnavailable || submerged==0f && LocalStorm()<=.08f)return;
        try
        {
            if (!filter)
            {
                Shader fog = Shader.Find("CameraFilterPack/Atmosphere_Fog");
                if (!fog || !fog.isSupported) { fogUnavailable = true; return; }
                filter = Own(new Material(fog), "methane haze");
                veil = new CommandBuffer { name = "Kraken Mare aerial perspective" };
                veil.GetTemporaryRT(Copy, -1, -1, 0, FilterMode.Bilinear, RenderTextureFormat.DefaultHDR);
                // Run the filter on a depthless target. Only the colour
                // copy returns to the camera, preserving its depth buffer.
                veil.Blit(BuiltinRenderTextureType.CameraTarget, Copy, filter, 0);
                veil.Blit(Copy, BuiltinRenderTextureType.CameraTarget);
                veil.ReleaseTemporaryRT(Copy);
            }
            float range = Mathf.Max(105f,Visibility());
            filter.SetFloat("_Near", Mathf.Lerp(indoors ? 34f : 16f, .5f * DiveVisibilityScale, submerged) / clip);
            filter.SetFloat("_Far", Mathf.Lerp(range, 1.42f * diveRange, submerged) / clip);
            filter.SetFloat("_DepthLevel", Mathf.Lerp(.32f * Smooth(.08f,1f,LocalStorm()), 1f, submerged) * air);
            filter.SetColor("_ColorRGB", Color.Lerp(horizon, liquid, submerged));
            filter.SetVector("_ScreenResolution",new Vector4(viewing.pixelWidth,viewing.pixelHeight,0f,0f));
            if ((viewing.depthTextureMode & DepthTextureMode.Depth) == 0)
            {
                depthRequested = true;
                viewing.depthTextureMode |= DepthTextureMode.Depth;
            }
            viewing.AddCommandBuffer(CameraEvent.AfterSkybox, veil);
            attached = true;
        }
        catch (Exception failure)
        {
            fogUnavailable = true;
            Debug.LogWarning("Kraken Mare atmospheric depth filter unavailable. " + failure.Message);
        }

    }

    private float Visibility()
    {
        float clear = 1f - mist;
        return 60f + 630f * clear * clear + Mathf.Max(0f, eye.y - 90f) * 4f;
    }

    private void EndCamera(Camera camera)
    {
        if (camera != viewing) return;
        // Detach render passes before accessing any lights or world
        // objects which may already have been destroyed during unload.
        if (viewing && sceneAttached) viewing.RemoveCommandBuffer(CameraEvent.BeforeForwardAlpha, scene);
        sceneAttached = false;
        if (viewing && attached) viewing.RemoveCommandBuffer(CameraEvent.AfterSkybox, veil);
        if (viewing && depthRequested) viewing.depthTextureMode &= ~DepthTextureMode.Depth;
        attached = depthRequested = false;
        EndClouds();
        if (contactLight) contactLight.enabled = false;
        if (fillLight) fillLight.enabled = false;
        if (sunLight)
        {
            if (sunLight.color == temporaryTint) sunLight.color = originalTint;
            if (Mathf.Approximately(sunLight.intensity, temporaryLux)) sunLight.intensity = originalLux;
        }
        sunLight = null;
        if (flare) flare.enabled = true;
        flare = null;
        foreach (MeshRenderer r in suspended) if (r) r.forceRenderingOff = false;
        suspended.Clear();
        viewing = null;
    }

    public void Dispose()
    {
        if (!started) return;
        started = false;
        Camera.onPreCull -= Draw;
        Camera.onPostRender -= EndCamera;
        GameManager.OnGameStateChange -= LeavingSurface;
        EndCamera(viewing);
        strikeTime = double.NegativeInfinity;
        veil?.Release();
        veil = null;
        scene?.Release();
        scene = null;
        ClearSnow();
        ClearClouds();
        filter = null;
        foreach (Object item in owned) if (item) Object.Destroy(item);
        owned.Clear();
        ready = false;
    }
}

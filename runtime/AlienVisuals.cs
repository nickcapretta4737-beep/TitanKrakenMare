using System;
using System.Collections.Generic;
using Assets.Scripts;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace KrakenMare;

// No GameObjects, colliders, behaviours or save data. The server and each
// viewer use the same strike pose for shot placement. Only viewers need a rig.
internal sealed partial class AlienVisuals : IDisposable
{
    private const float Tau = 2f*Mathf.PI;
    private readonly int kind;
    private readonly List<Object> owned = new();
    private bool disposed, collapsed, usingShell;
    private Mesh skin;
    // Materials and maps belong to the pack. Corpses use a property override,
    // so their eyes can go dark without changing any living hunter.
    private static readonly List<Object> shellAssets=new();
    private static Material armour;
    private static MaterialPropertyBlock darkEyes;
    private static int shellUsers;
    private static bool vertexPaint;
    private Shape model;
    private readonly Matrix4x4[] transforms = new Matrix4x4[MaxBones];
    private readonly Matrix4x4[] normalBasis = new Matrix4x4[MaxBones];
    private Vector3[] vertices, normals;
    private double lastPose = double.NegativeInfinity;
    private float stride,settle;
    private bool airborne;
    private bool uploadDue;
    private static readonly Plane[] viewPlanes=new Plane[6];
    private static int frustumFrame=-1, frustumCamera;
    private static float shadowDistance;

    private bool NeedsMesh(Camera camera,Vector3 feet,float distance2)
    {
        int frame=Time.frameCount,id=camera.GetInstanceID();
        if(frame!=frustumFrame || id!=frustumCamera){
            GeometryUtility.CalculateFrustumPlanes(camera,viewPlanes);
            frustumFrame=frame;
            frustumCamera=id;
            shadowDistance=QualitySettings.shadows==ShadowQuality.Disable ? 0 : QualitySettings.shadowDistance;
        }
        // Same pose envelope for shadows and frustum culling, regardless of facing.
        float radius=shadowDistance>0f ? shadowDistance+2f*AlienRules.PoseRadius(kind) : 0f;
        return distance2<=radius*radius || GeometryUtility.TestPlanesAABB(viewPlanes,
            kind==AlienRules.Flyer ? new Bounds(feet+Vector3.up*1.5f,new Vector3(12f,9f,12f)) :
                new Bounds(feet+Vector3.up*(.4f*size),new Vector3(10f,7f,10f)*size));
    }

    private readonly float size;
    internal AlienVisuals(int kind) { this.kind = kind; size=AlienRules.Size(kind); }

    private static float Ease(float from,float to,float x)
    {
        float t = Mathf.Clamp01((x-from)/(to-from));
        return t*t*(3f-2f*t);
    }

    private static float Coil(float attack) =>
        Ease(0f,.21f,attack)*(1f-Ease(.21f,.43f,attack));
    private static float Strike(float attack) =>
        Ease(.19f,.46f,attack)*(1f-Ease(.50f,.95f,attack));
    // Leave a beat to spread and brace the claws before the shell goes under.
    private static float Dig(int species,float burrow) =>
        (species == 1 ? 2.48f : species == 2 ? 1.52f : 1.94f)*Ease(.16f,.98f,burrow);

    internal static Vector3 Head(int kind,Vector3 feet,Vector3 forward,float burrow,float attack) =>
        feet+HeadOffset(kind,forward,burrow,attack)*AlienRules.Size(kind);

    private static Vector3 HeadOffset(int kind,Vector3 forward,float burrow,float attack)
    {
        float coil = Coil(attack), hit = Strike(attack);
        if(kind==AlienRules.Flyer)return forward*(.80f-.16f*coil+.20f*hit)+
            Vector3.up*(1.65f+.14f*coil-.12f*hit);
        float reach = kind switch { 1=>.24f, 2=>.54f, _=>.64f };
        float height = kind switch { 1=>1.94f, 2=>.56f, _=>1.02f };
        float dip = kind switch { 1=>-.27f, 2=>.12f, _=>.11f };
        return forward*(reach-.13f*coil+.29f*hit)+
            Vector3.up*(height-.12f*coil+dip*hit-Dig(kind,burrow));
    }

    // The launch point follows the jaw thrust. Keep the aim stable through
    // a wingbeat even if the server advances at a different render cadence.
    internal static Vector3 Mouth(int kind,Vector3 feet,Vector3 forward,float attack) =>
        Head(kind,feet,forward,0f,attack)+(forward*.32f-Vector3.up*.18f)*AlienRules.Size(kind);

    internal static Vector3 Body(int kind,Vector3 feet,Vector3 forward,float burrow,float attack) =>
        feet+BodyOffset(kind,forward,burrow,attack)*AlienRules.Size(kind);

    private static Vector3 BodyOffset(int kind,Vector3 forward,float burrow,float attack)
    {
        if(kind==AlienRules.Flyer)return forward*(-.05f-.09f*Coil(attack)+.08f*Strike(attack))+
            Vector3.up*(1.5f+.08f*Coil(attack)-.04f*Strike(attack));
        float height = kind switch { 1=>1.23f, 2=>.55f, _=>.90f };
        return forward*(-.05f-.065f*Coil(attack)+.15f*Strike(attack))+
            Vector3.up*(height-.09f*Coil(attack)-Dig(kind,burrow));
    }

    private T Own<T>(T item,string label) where T : Object
    {
        item.hideFlags = HideFlags.HideAndDontSave;
        item.name = "Kraken Mare / "+label;
        owned.Add(item);
        return item;
    }

    private static readonly Color32[] pigments = {
        new(24,19,24,255),new(42,37,41,255),new(65,59,65,255),new(95,83,85,255),
        new(117,56,36,255),new(180,90,53,255),new(133,54,32,255),new(200,104,65,255),
        new(227,153,103,255),new(246,220,181,255),new(187,143,104,255),new(45,54,69,255),
        new(80,104,138,255),new(151,180,210,255),new(222,230,238,255),new(212,255,25,255),
        new(62,255,245,255)
    };

    // A lightly mottled finish with a separate map for the little eyes.
    // All scales, horns and joints in a pose are submitted in one draw.
    private static Material ShellPaint()
    {
        static T Keep<T>(T item,string name) where T : Object
        {
            item.hideFlags=HideFlags.HideAndDontSave;
            item.name="Kraken Mare / "+name;
            shellAssets.Add(item);
            return item;
        }
        vertexPaint=false;
        var shader = RodVisuals.FindShader("Standard") ?? RodVisuals.FindShader("Standard (Specular setup)")
            ?? RodVisuals.FindShader("Legacy Shaders/Diffuse")
            ?? RodVisuals.FindShader("Unlit/Texture");
        if (!shader)
        {
            shader = RodVisuals.FindShader("Hidden/Internal-Colored") ?? RodVisuals.FindShader("Sprites/Default");
            vertexPaint = true;
        }
        if (!shader) throw new InvalidOperationException("Titan creature surface shader unavailable.");
        var result = Keep(new Material(shader),"chitin");
        if (vertexPaint)
        {
            if(result.HasProperty("_Color"))result.SetColor("_Color",Color.white);
            if(result.HasProperty("_ZWrite"))result.SetInt("_ZWrite",1);
            if(result.HasProperty("_ZTest"))result.SetInt("_ZTest",(int)CompareFunction.LessEqual);
            if(result.HasProperty("_SrcBlend"))result.SetInt("_SrcBlend",(int)BlendMode.One);
            if(result.HasProperty("_DstBlend"))result.SetInt("_DstBlend",(int)BlendMode.Zero);
            if(result.HasProperty("_Cull"))result.SetInt("_Cull",(int)CullMode.Back);
            return result;
        }
        const int size = 128;
        var field = new Color32[size*size];
        var light = new Color32[size*size];
        uint state = 1787;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            int patch = (x/32)+4*(y/32);
            if(patch==(int)Finish.Eye && x%32>=16)patch=(int)Finish.Cyan;
            state = unchecked(state*1664525u+1013904223u);
            float gain = .86f+.14f*(state>>24)/255f+.09f*(y%32)/32f;
            Color c = pigments[patch];
            Color coat = c*gain;
            coat.a = 1;
            field[y*size+x] = coat;
            light[y*size+x] = patch >= (int)Finish.Eye ? c : Color.black;
        }
        Texture2D Bake(Color32[] data,string label)
        {
            var tile = Keep(new Texture2D(size,size,TextureFormat.RGBA32,false),label);
            tile.SetPixels32(data);
            tile.filterMode = FilterMode.Bilinear;
            tile.wrapMode = TextureWrapMode.Clamp;
            tile.Apply(false,true);
            return tile;
        }
        result.mainTexture = Bake(field,"shell pigments");
        if (result.HasProperty("_Metallic")) result.SetFloat("_Metallic",.12f);
        if (result.HasProperty("_Glossiness")) result.SetFloat("_Glossiness",.38f);
        if (result.HasProperty("_EmissionMap") && result.HasProperty("_EmissionColor"))
        {
            result.EnableKeyword("_EMISSION");
            result.SetTexture("_EmissionMap",Bake(light,"eyes"));
            result.SetColor("_EmissionColor",new Color(1.7f,2.1f,.78f));
            darkEyes=new MaterialPropertyBlock();
            darkEyes.SetColor("_EmissionColor",Color.black);
        }
        return result;
    }

    private void Prepare(int detail)
    {
        model = ModelFor(kind, detail);
        int count = model.Points.Length;
        if (vertices == null || vertices.Length < count)
        {
            vertices = new Vector3[count];
            normals = new Vector3[count];
        }
        if (!skin)
        {
            if(!usingShell){usingShell=true;shellUsers++;}
            if(!armour)armour=ShellPaint();
            skin = Own(new Mesh(),"land predator");
            skin.MarkDynamic();
        }
        else skin.Clear();
        skin.SetVertices(model.Points);
        skin.SetUVs(0,model.UV);
        if (vertexPaint)
        {
            var colors = new Color32[count];
            bool linear=QualitySettings.activeColorSpace == ColorSpace.Linear;
            for (int i=0; i<count; ++i)
            {
                Vector2 uv = model.UV[i];
                int patch=(int)(4*uv.x)+4*(int)(4*uv.y);
                Color c=pigments[patch==(int)Finish.Eye && uv.x>=.875f ? (int)Finish.Cyan : patch];
                colors[i] = linear ? c.linear : c;
            }
            skin.colors32 = colors;
        }
        skin.SetTriangles(model.Indices,0,false);
        skin.bounds=kind==AlienRules.Flyer ? new Bounds(Vector3.up*1.5f,new Vector3(10f,8f,6f)) :
            new Bounds(Vector3.up*(.4f*size),Vector3.one*(6.6f*size));
    }

    private void Mount(int bone,Vector3 p,Quaternion rotation,float length=1f)
    {
        // Solve the skeleton in model units. Convert each bone here, once,
        // for the drawn mesh, dedicated-host ray tests and collapsed bodies.
        float axis=length*size;
        transforms[bone] = Matrix4x4.TRS(p*size,rotation,new Vector3(size,size,axis));
        normalBasis[bone] = Matrix4x4.TRS(Vector3.zero,rotation,new Vector3(1f/size,1f/size,1f/axis));
    }

    private void Span(int bone,Vector3 a,Vector3 b)
    {
        var axis = b-a;
        float length = Mathf.Max(.001f,axis.magnitude);
        if (length <= .001f) axis = Vector3.forward;
        // A transverse pole avoids flipping a knee through vertical.
        var up = Vector3.Cross(axis,Vector3.right);
        if (up.sqrMagnitude < .00001f) up = Vector3.up;
        Mount(bone,a,Quaternion.LookRotation(axis,up),length);
    }

    private void Upload()
    {
        model.Pose(transforms,normalBasis,vertices,normals);
        const MeshUpdateFlags keep = MeshUpdateFlags.DontRecalculateBounds;
        skin.SetVertices(vertices,0,model.Points.Length,keep);
        skin.SetNormals(normals,0,model.Points.Length,keep);
    }

    internal void Draw(Vector3 feet,Vector3 forward,float speed,float burrow,float attack,float death,double now,float gait,
        bool howling=false,float leapPhase=0,int serial=0)
    {
        if (disposed || Application.isBatchMode || GameManager.IsBatchMode || !float.IsFinite(feet.sqrMagnitude)) return;
        Camera camera = CameraController.CurrentCamera;
        if (!camera || !camera.isActiveAndEnabled) camera = Camera.main;
        if (!camera) return;
        int layer = (camera.cullingMask & 1) != 0 ? 0 : LayerMask.NameToLayer("Terrain");
        if (layer < 0 || (camera.cullingMask & (1<<layer)) == 0) return;
        DrawBlood(camera,layer,feet,now);
        float distance2 = (feet-camera.transform.position).sqrMagnitude;
        bool scoped=AlienArms.Scoped;
        if (burrow >= 1f || (!scoped && distance2 > 90000f)) { lastPose = double.NegativeInfinity; return; }
        forward.y = 0f;
        forward = forward.sqrMagnitude > .0001f ? forward.normalized : Vector3.forward;
        float apparent=kind==AlienRules.Flyer ? 1.75f : size;
        int detail=Detail(distance2/(apparent*apparent),scoped,model?.Detail ?? -1);
        bool changed=!skin || detail!=model.Detail;
        if (changed) Prepare(detail);
        var orientation = Quaternion.LookRotation(forward);
        // Even at reduced animation rates sample the host's travelled phase.
        // Sprinting needs enough samples per cycle to avoid a backwards gait.
        double delta = now-lastPose;
        float interval = distance2>6400f ? (speed>4f ? .046f : .08f) : distance2>1225f ? .03f : 0f;
        if (!collapsed && (changed || delta<0 || delta>0 && (delta>=interval || attack>0f || burrow>0f || death>0f)))
        {
            stride = Mathf.Repeat(gait,1f);
            bool jumping=leapPhase>0f;
            localContact = kind!=AlienRules.Flyer && !jumping && distance2<1600f && death<.99f && burrow<.64f;
            frameOrigin=feet;
            frameFacing=orientation;
            frameInverse=Quaternion.Inverse(orientation);
            if(localContact && (airborne || delta>.3 || delta<0))Array.Clear(contacts,0,contacts.Length);
            airborne=jumping;
            float target=howling && !jumping && death<=0f ? 1f : 0f;
            settle=delta<0d || delta>.3d || jumping ? target :
                Mathf.MoveTowards(settle,target,(float)delta*(target>0f ? 3.4f : 5.5f));
            lastPose = now;
            Animate(speed,burrow,attack,death,(float)(now%4096d),howling,leapPhase,serial);
            uploadDue=true;
            if(death>=1f)collapsed=true;
        }
        // The host can hit a target outside its own camera. Keep the bone
        // transforms current above, defer only vertex skinning and upload.
        uploadDue|=changed;
        if(!NeedsMesh(camera,feet,distance2))return;
        if(uploadDue){Upload();uploadDue=false;}
        Graphics.DrawMesh(skin,Matrix4x4.TRS(feet,orientation,Vector3.one),armour,layer,camera,0,collapsed ? darkEyes : null,
            ShadowCastingMode.On,true);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        foreach(var item in owned) if(item) Object.Destroy(item);
        owned.Clear();
        if(usingShell && --shellUsers==0)
        {
            foreach(var item in shellAssets)if(item)Object.Destroy(item);
            shellAssets.Clear();
            armour=null;
            darkEyes=null;
        }
    }
}

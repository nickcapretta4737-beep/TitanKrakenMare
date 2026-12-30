using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace KrakenMare;

// The named skull is the entire saved item. It owns pickup, physics, disposal
// and replication. Only clients rendering that skull need a second mesh.
[HarmonyPatch]
internal static class CrewDisplay
{
    [HarmonyPostfix, HarmonyPatch(typeof(DynamicThing), nameof(DynamicThing.OnStartRender))]
    private static void Show(DynamicThing __instance)
    {
        if (__instance is not HumanSkull skull || !skull || skull.IsCursor || GameManager.IsBatchMode ||
            SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || !Titan.IsWorld(WorldManager.CurrentWorldId)) return;
        // The name can arrive after rendering starts on a joining client.
        if (!skull.TryGetComponent<CrewRemains>(out var view)) view = skull.gameObject.AddComponent<CrewRemains>();
        view.Owner = skull;
        view.enabled = true;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(DynamicThing), nameof(DynamicThing.OnStopRender))]
    private static void Hide(DynamicThing __instance)
    {
        if (__instance is HumanSkull skull && skull && skull.TryGetComponent<CrewRemains>(out var view))
            view.enabled = false;
    }
}

internal sealed class CrewRemains : MonoBehaviour
{
    internal enum SupportPose { Floor, Chair, Bed, ThickChair }
    // The skull is a native pickup. Scale only the generated body, in
    // every pose, so moving the same crew member never changes their size.
    internal const float BodyScale = .80f;
    internal static float CushionHeight(SupportPose pose) => pose == SupportPose.ThickChair ? .343f : .305f;
    internal HumanSkull Owner;
    private GameObject body;
    private Mesh geometry;
    private Material bone, joint;
    private int pose;
    private SupportPose support;
    private float nextProbe;
    private Vector3 footward, anchor;
    private float floor;
    private bool failed;

    private void OnDisable() => Hide();
    private void Hide()
    {
        if (body && body.activeSelf) body.SetActive(false);
        nextProbe = 0;
    }

    private void LateUpdate()
    {
        if (failed || !Owner) return;
        int named = Owner.CustomName switch { "BW07 / Ellis" => 1, "BW09 / Park" => 2, _ => 0 };
        if (named == 0 || Owner.IsBeingDestroyed || Owner.IsCursor || !Titan.Read(out _))
        {
            Hide();
            return;
        }
        try
        {
            // The native furniture slot owns the real head, including its
            // interaction target. Place only the decorative bones here.
            if (CrewSeats.TryPose(Owner, out var seat, out Vector3 origin, out Quaternion rotation))
            {
                if (!body || pose != named || support != seat) Create(named, seat);
                body.transform.SetPositionAndRotation(origin, rotation);
                if (!body.activeSelf) body.SetActive(true);
                return;
            }
            if (support != SupportPose.Floor && body && body.activeSelf) Hide();
            if (Owner.ParentSlot != null || Owner.IsBeingDragged || Owner.GridController != GridController.World)
            {
                Hide();
                return;
            }
            var head = Owner.transform.position;
            var rigid = Owner.ActiveRigidbody;
            if (!float.IsFinite(head.sqrMagnitude) || rigid && !rigid.isKinematic && rigid.velocity.sqrMagnitude > .16f)
            {
                Hide();
                return;
            }
            if (Time.time >= nextProbe || (head - anchor).sqrMagnitude > .01f || pose != 0 && named != pose)
            {
                // Skull on its back, with the chin pointing towards the feet.
                // Keep the body still as the small skull collider settles.
                if (!body || !body.activeSelf || (head - anchor).sqrMagnitude > .01f)
                {
                    footward = Vector3.ProjectOnPlane(-Owner.transform.up, Vector3.up);
                    if (footward.sqrMagnitude < .04f) footward = Vector3.Cross(Owner.transform.right, Vector3.up);
                    if (footward.sqrMagnitude < .04f) footward = Vector3.forward;
                    footward.Normalize();
                }
                anchor = head;
                nextProbe = Time.time + .35f;
                if (!Support(.23f, out floor) || !Support(.77f, out float hip) || !Support(1.54f, out float heel) ||
                    Mathf.Abs(hip - floor) > .09f || Mathf.Abs(heel - floor) > .09f)
                {
                    if (body) body.SetActive(false);
                    return;
                }
                if (!body || named != pose || support != SupportPose.Floor) Create(named, SupportPose.Floor);
                if (!body.activeSelf) body.SetActive(true);
            }
            if (!body || !body.activeSelf) return;
            body.transform.SetPositionAndRotation(new Vector3(head.x, floor + .003f, head.z), Quaternion.LookRotation(footward));
        }
        catch (Exception error)
        {
            failed = true;
            Hide();
            Debug.LogWarning("Blackwater crew mesh unavailable. " + error.Message);
        }
    }

    private bool Support(float distance, out float height)
    {
        var point = anchor + footward * (distance * BodyScale) + Vector3.up * .09f;
        bool hit = Physics.Raycast(point, Vector3.down, out var contact, .36f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        height = contact.point.y;
        return hit && contact.normal.y > .83f && height < anchor.y - .025f;
    }

    private void Create(int named, SupportPose surface)
    {
        Release();
        var shader = RodVisuals.FindShader("Standard") ?? RodVisuals.FindShader("Legacy Shaders/Diffuse")
            ?? RodVisuals.FindShader("Sprites/Default");
        if (!shader) throw new InvalidOperationException("No supported surface shader.");
        bone = RodVisuals.Material(shader, "Aged ivory", new Color32(204, 194, 161, 255), 0, .18f);
        joint = RodVisuals.Material(shader, "Weathered joints", new Color32(157, 139, 108, 255), 0, .12f);
        var model = new Anatomy(named == 2, surface);
        geometry = model.Build();
        body = RodVisuals.AddRenderer(Owner.transform, "Blackwater crew remains",
            new RodVisuals.Model(geometry, new[] { bone, joint }), true);
        pose = named;
        support = surface;
    }

    private void OnDestroy() => Release();
    private void Release()
    {
        if (body) { body.SetActive(false); Destroy(body); }
        if (geometry) Destroy(geometry);
        if (bone) Destroy(bone);
        if (joint) Destroy(joint);
        pose = 0;
    }

    // Metres from the surface beneath the head on a bed or deck, or the
    // centre of a chair cushion. In each case +z points towards the feet.
    internal sealed class Anatomy
    {
        internal readonly List<Vector3> Vertices = new(11000);
        internal readonly List<int>[] Triangles = { new(47000), new(11000) };
        private readonly bool park;

        internal Anatomy(bool second) : this(second, SupportPose.Floor) { }

        internal Anatomy(bool second, SupportPose surface)
        {
            park = second;
            Torso();
            bool seated = surface is SupportPose.Chair or SupportPose.ThickChair;
            if (seated)
                for (int i = 0; i < Vertices.Count; ++i) Vertices[i] = Sit(Vertices[i]);
            foreach (int side in new[] { -1, 1 })
            {
                if (surface == SupportPose.Floor)
                {
                    Arm(side);
                    Leg(side);
                }
                else
                {
                    RestingArm(side, seated);
                    RestingLeg(side, seated, CushionHeight(surface) / BodyScale);
                }
            }
            // Bake the proportions into the mesh only when a pose changes.
            // The pillow is higher than the blanket. Raise the neck towards
            // the skull, tapering back to the mattress at the shoulders.
            for (int i = 0; i < Vertices.Count; ++i)
            {
                Vector3 p = Vertices[i] * BodyScale;
                if (surface == SupportPose.Bed)
                    p.y += .09f * (1f - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.047f, .19f, p.z)));
                Vertices[i] = p;
            }
        }

        internal Mesh Build()
        {
            var mesh = new Mesh { name = "Blackwater skeleton", subMeshCount = 2 };
            mesh.SetVertices(Vertices);
            for (int i = 0; i < Triangles.Length; ++i) mesh.SetTriangles(Triangles[i], i, false);
            mesh.RecalculateBounds();
            mesh.RecalculateNormals();
            return mesh;
        }

        private void Join(int start, int count, int finish)
        {
            var tris = Triangles[finish];
            for (int i = 0; i < count; i++)
            {
                int a = start + i, b = start + (i + 1) % count;
                tris.Add(a); tris.Add(b); tris.Add(a + count);
                tris.Add(b); tris.Add(b + count); tris.Add(a + count);
            }
        }

        private void Sweep(Vector3[] path, float[] radii, int finish = 0, int count = 7)
        {
            Vector3 refAxis = Mathf.Abs((path[1] - path[0]).normalized.y) > .9f ? Vector3.right : Vector3.up;
            for (int j = 0; j < path.Length; j++)
            {
                Vector3 tangent = (path[Math.Min(j + 1, path.Length - 1)] - path[Math.Max(0, j - 1)]).normalized;
                Vector3 u = Vector3.Cross(tangent, refAxis).normalized;
                refAxis = Vector3.Cross(u, tangent).normalized;
                int start = Vertices.Count;
                for (int i = 0; i < count; ++i)
                {
                    float theta = i * (2f * Mathf.PI / count);
                    Vertices.Add(path[j] + radii[j] * (u * Mathf.Cos(theta) - refAxis * Mathf.Sin(theta)));
                }
                if (j > 0) Join(start - count, count, finish);
                if (j != 0 && j != path.Length - 1) continue;
                var tris = Triangles[finish];
                for (int i = 1; i + 1 < count; i++)
                {
                    tris.Add(start); tris.Add(start + i + (j == 0 ? 1 : 0));
                    tris.Add(start + i + (j == 0 ? 0 : 1));
                }
            }
        }

        private void Shaft(Vector3 a, Vector3 b, float r, int finish = 0)
        {
            var d = b - a;
            Sweep(new[] { a, a + .09f*d, a + .46f*d, b - .12f*d, b },
                new[] { 1.42f*r, r, .83f*r, 1.02f*r, 1.38f*r }, finish);
        }

        private void Oval(Vector3 center, float rx, float ry, float rz, int finish = 0, float yaw = 0)
        {
            const int n = 10;
            float c = Mathf.Cos(yaw), s = Mathf.Sin(yaw);
            int bottom = Vertices.Count;
            Vertices.Add(center - Vector3.up*ry);
            for (int j = 1; j < 6; ++j)
            {
                float latitude = (j - 3) * Mathf.PI / 6, radius = Mathf.Cos(latitude);
                int start = Vertices.Count;
                for (int i = 0; i < n; ++i)
                {
                    float a = i * 2 * Mathf.PI / n;
                    float x = rx * radius * Mathf.Cos(a), z = -rz * radius * Mathf.Sin(a);
                    Vertices.Add(center + new Vector3(c*x - s*z, ry * Mathf.Sin(latitude), s*x + c*z));
                }
                if (j > 1) Join(start - n, n, finish);
            }
            int top = Vertices.Count;
            Vertices.Add(center + Vector3.up*ry);
            var tris = Triangles[finish];
            for (int i = 0; i < n; ++i)
            {
                int next = (i + 1) % n;
                tris.Add(bottom); tris.Add(bottom + 1 + next); tris.Add(bottom + 1 + i);
                tris.Add(top); tris.Add(top - n + i); tris.Add(top - n + next);
            }
        }

        private static float BackHeight(float z) => .048f + .029f * Mathf.Cos((z - .11f) * 12.5f);

        private void Torso()
        {
            // Seven cervical, twelve thoracic and five lumbar vertebrae.
            for (int i = 0; i < 24; ++i)
            {
                float z = i < 7 ? .081f + i*.019f : i < 19 ? .215f + (i-7)*.025f : .523f + (i-19)*.033f;
                float r = i < 7 ? .014f : i < 19 ? .019f : .024f;
                Vector3 v = new(0, BackHeight(z) + .009f, z);
                Oval(v, r, .8f*r, .86f*r);
                Shaft(v - Vector3.right*r*1.44f, v + Vector3.right*r*1.44f, r*.35f, 1);
            }
            Shaft(new(0, .132f, .224f), new(0, .179f, .342f), .019f);
            Shaft(new(0, .179f, .342f), new(0, .151f, .448f), .012f);
            Oval(new(0,.057f,.696f), .058f,.029f,.065f, 1);
            for (int side = -1; side <= 1; side += 2)
            {
                float X(float magnitude) => side*magnitude;
                Oval(new(X(.095f), .026f, .28f), .055f, .019f, .079f, 0, X(.34f));
                Sweep(new[] {new Vector3(0,.133f,.229f),new(X(.082f),.113f,.213f),new(X(.177f),.071f,.24f)},
                    new[] {.012f,.009f,.013f});
                for (int i = 0; i < 12; ++i)
                {
                    float z = .215f + i*.025f;
                    float fullness = Mathf.Sin(i * .251f);
                    float width = .083f + .060f * fullness;
                    float top = .129f + .055f * fullness;
                    int count = i<7 ? 11 : 17-i;
                    var arc = new Vector3[count];
                    var thickness = new float[count];
                    for (int j = 0; j < count; ++j)
                    {
                        float t = j / 10f, a = t*Mathf.PI;
                        float height = Mathf.Lerp(BackHeight(z)+.007f, top, .5f - .5f*Mathf.Cos(a));
                        float drift = t * (.025f + .005f*i) + Mathf.Sin(a)*.02f;
                        arc[j] = new Vector3(X(.011f + width*Mathf.Sin(a)), height, z + drift);
                        thickness[j] = .0074f - t*.002f;
                    }
                    Sweep(arc, thickness);
                }
                // Iliac wings and the open arches of the pelvis.
                Oval(new(X(.088f),.048f,.703f),.068f,.038f,.081f,0,X(.39f));
                Sweep(new[] {new Vector3(X(.12f),.062f,.693f), new(X(.105f),.071f,.764f),
                    new(X(.067f),.039f,.82f), new(X(.021f),.061f,.826f), new(0,.115f,.787f),
                    new(X(.062f),.108f,.755f), new(X(.105f),.071f,.764f)},
                    new[] {.027f,.027f,.021f,.015f,.019f,.016f,.023f});
            }
        }

        // Bend only the axial skeleton. Keep the pelvis on the cushion,
        // sink the shoulder on the tilted side and carry the neck forward
        // under the chin. The same transformation locates the limb sockets.
        private static Vector3 Sit(Vector3 p)
        {
            float rise = Mathf.Clamp01((.777f-p.z)/.777f);
            float lean = Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.67f,.18f,p.z));
            float neck = Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.24f,.009f,p.z));
            return new Vector3(p.x + .035f*lean + .014f*neck,
                .065f + (.777f-p.z)*.955f - .064f*lean*p.x - .22f*neck*(p.y-.061f),
                -.067f + (p.y-.061f) - .027f*Mathf.Sin(rise*Mathf.PI) + .025f*lean + .042f*neck);
        }

        private void RestingArm(int side, bool seated)
        {
            bool folded = side == (park ? -1 : 1);
            Vector3 shoulder = new(side*.177f,.071f,.243f);
            Vector3 elbow, wrist, fingers, palm;
            if (seated)
            {
                shoulder = Sit(shoulder);
                // One forearm lies on a thigh. The opposite elbow falls
                // outside the seat, with the wrist hanging below the hip.
                elbow = folded ? new(side*.235f+.025f,.286f,.037f) : new(side*.294f,.30f,-.044f);
                wrist = folded ? new(side*.145f,.108f,.206f) : new(side*.304f,.038f,.025f);
                fingers = folded ? new(-side*.12f,-.18f,1f) : new(-side*.08f,-1f,.08f);
                palm = folded ? Vector3.down : Vector3.left*side;
            }
            else
            {
                // Keep the elbows on the mattress. One hand settles over
                // the abdomen and the other lies open alongside the hip.
                elbow = folded ? new(side*.277f,.025f,.515f) : new(side*.227f,.025f,.534f);
                wrist = folded ? new(side*.063f,.145f,.611f) : new(side*.205f,.018f,.799f);
                fingers = folded ? new(-side*.95f,-.12f,.39f) : new(side*.12f,.025f,1f);
                palm = folded ? Vector3.down : Vector3.up;
            }

            Oval(shoulder,.026f,.027f,.026f,1);
            Shaft(shoulder,elbow,.014f);
            Oval(elbow,.023f,.021f,.022f);
            Vector3 forearm = wrist-elbow;
            Vector3 across = Vector3.Cross(fingers,palm).normalized;
            Vector3 middle = elbow+.47f*forearm;
            // A bowed radius and ulna leave an open slit between the bones.
            foreach (int sign in new[] { -1, 1 })
            {
                Vector3 spread = across*sign;
                Sweep(new[] {elbow+.009f*spread,elbow+.13f*forearm+.012f*spread,
                    middle+.016f*spread,wrist-.12f*forearm+.014f*spread,wrist+.012f*spread},
                    new[] {.012f,.008f,.007f,.009f,.012f});
            }
            Hand(wrist,fingers.normalized,palm,across,side,seated && !folded);
        }

        private void Hand(Vector3 wrist, Vector3 forward, Vector3 palm, Vector3 across, int side, bool hanging)
        {
            palm = Vector3.Cross(across,forward).normalized;
            Oval(wrist,.019f,.013f,.018f,1);
            // Metacarpals fan out from two rows of carpal bones. Curl each
            // fingertip progressively toward the little finger.
            for (int i = 0; i < 4; i++)
            {
                float offset = side*(i-1.5f);
                Vector3 basePoint = wrist+.009f*offset*across+.009f*forward;
                Oval(basePoint,.008f,.007f,.009f);
                Vector3 ray = (forward+offset*.082f*across).normalized;
                Vector3 knuckle = basePoint+ray*(.068f-.005f*Mathf.Abs(i-1));
                float curl = (hanging ? .33f : .08f)+i*(hanging ? .10f : .039f);
                float scale = 1f-.08f*Mathf.Abs(i-1)-.09f*(i==3 ? 1f : 0f);
                Vector3 Bend(float amount) => Mathf.Cos(amount)*ray + Mathf.Sin(amount)*palm;
                Vector3 first = knuckle+.039f*scale*Bend(curl);
                Vector3 last = first+.023f*scale*Bend(curl*1.9f);
                Vector3 tip = last+.017f*scale*Bend(curl*2.55f);
                Shaft(basePoint,knuckle,.005f);
                Shaft(knuckle,first,.0047f);
                Shaft(first,last,.0039f);
                Shaft(last,tip,.0032f);
            }
            Vector3 thumb = wrist-.015f*side*across+.004f*palm;
            Vector3 joint = thumb+.034f*forward-.025f*side*across+.006f*palm;
            Vector3 pad = joint+.028f*forward-.006f*side*across+.003f*palm;
            Shaft(thumb,joint,.006f);
            Shaft(joint,pad,.005f);
            Shaft(pad,pad+.019f*forward+.006f*palm,.004f);
        }

        private void RestingLeg(int side, bool seated, float height)
        {
            bool loose = side == (park ? 1 : -1);
            Vector3 hip = new(side*.106f,.061f,.777f);
            Vector3 knee, ankle, patella;
            Quaternion foot;
            if (seated)
            {
                hip = Sit(hip);
                // Lower cushions raise the knees while both feet touch the deck.
                float lift = .45f - height;
                knee = loose ? new(side*.191f,.022f+lift,.327f) : new(side*.126f,.041f+lift,.333f);
                ankle = loose ? new(side*.217f,.059f-height,.460f) : new(side*.151f,.059f-height,.302f);
                patella = Vector3.forward;
                foot = Quaternion.AngleAxis(side*(loose ? 24f : 9f),Vector3.up);
            }
            else
            {
                // The usable blanket ends at bed-local X 1.397 m. Let one
                // knee fall outwards and the other rise, with both heels
                // resting on the blanket clear of the foot of the bed.
                knee = loose ? new(side*.314f,.191f,1.093f) : new(side*.191f,.296f,1.094f);
                ankle = loose ? new(side*.113f,.048f,1.408f) : new(side*.089f,.048f,1.414f);
                patella = new Vector3(knee.x - .5f*(hip.x + ankle.x), knee.y - .054f, 0f).normalized;
                // The toes fall apart under their own weight. Both heels
                // remain on the mattress while the arches turn outwards.
                float angle = (loose ? 43f : 24f)*Mathf.Deg2Rad;
                foot = Quaternion.LookRotation(new Vector3(side*Mathf.Sin(angle),Mathf.Cos(angle),.055f),Vector3.back);
            }
            Oval(hip,.032f,.032f,.031f,1);
            var trochanter = hip + Vector3.right*(side*.033f) + (seated ? Vector3.forward : Vector3.back)*.013f;
            Shaft(hip,trochanter,.017f);
            Shaft(trochanter,knee,.019f);
            Oval(knee,.036f,.034f,.035f,1);
            Oval(knee+patella*.031f,.021f,seated ? .023f : .012f,seated ? .012f : .023f);
            Shaft(knee,ankle,.015f);
            Shaft(knee+Vector3.right*(side*.027f),ankle+foot*Vector3.right*(side*.021f),.008f);
            Oval(ankle,.027f,.027f,.028f,1);
            Foot(ankle,foot,side);
        }

        private void Foot(Vector3 ankle, Quaternion rotation, int side)
        {
            Vector3 At(float x,float y,float z) => ankle+rotation*new Vector3(side*x,y,z);
            // Calcaneus, talus and midfoot. Rotate the heel ellipsoid too,
            // so a reclining foot bears weight on its back, not its sole.
            int start = Vertices.Count;
            Oval(ankle,.027f,.026f,.041f);
            var heel = At(0,-.032f,-.006f);
            for (int i = start; i < Vertices.Count; ++i)
                Vertices[i] = heel+rotation*(Vertices[i]-ankle);
            Oval(At(-.004f,-.014f,.029f),.023f,.018f,.023f);
            for (int i = 0; i < 5; i++)
            {
                float x = .019f*(i-2);
                float length = .145f-.004f*i-.002f*i*i;
                Vector3 root = At(x*.53f,-.022f-.003f*i,.048f);
                Vector3 ball = At(x,-.048f,length);
                Vector3 toe = At(x*1.06f,-.048f,length+.027f-.002f*i);
                Oval(root,.012f,.013f,.017f);
                Shaft(root,ball,i==0 ? .009f : .0065f);
                Shaft(ball,toe,i==0 ? .0072f : .0053f);
                Shaft(toe,At(x*1.1f,-.049f,length+.048f-.004f*i),i==0 ? .006f : .004f);
            }
        }

        private void Arm(int side)
        {
            bool folded = side == (park ? 1 : -1);
            Vector3 shoulder = new(side*.177f,.071f,.243f);
            Vector3 elbow = folded ? new(side*.348f,.029f,.478f) : new(side*.262f,.026f,.525f);
            Vector3 wrist = folded ? new(side*.116f,.114f,.591f) :
                park ? new(side*.404f,.018f,.752f) : new(side*.218f,.021f,.788f);
            Oval(shoulder,.026f,.027f,.026f,1);
            Shaft(shoulder,elbow,.014f);
            Oval(elbow,.023f,.021f,.022f);
            Vector3 down = (wrist - elbow).normalized;
            Vector3 across = Vector3.Cross(Vector3.up, down).normalized;
            Shaft(elbow - .010f*across, wrist - .014f*across,.008f);
            Shaft(elbow + .010f*across, wrist + .014f*across,.0088f);
            Oval(wrist,.022f,.014f,.02f,1);
            down = Vector3.ProjectOnPlane(down, Vector3.up).normalized;
            for (int i = -2; i <= 2; i++)
            {
                float f = i * .017f;
                Vector3 start = wrist + .56f*f*across;
                Vector3 knuckle = wrist + f*across + down*(i==side*2 ? .043f : .069f);
                Vector3 middle = knuckle + down*(.039f-.004f*Mathf.Abs(i)) + .23f*f*across;
                Vector3 tip = middle + down*(.039f-.006f*Mathf.Abs(i)) + Vector3.up*.009f;
                Shaft(start,knuckle,.005f);
                Shaft(knuckle,middle,.0044f);
                Shaft(middle,tip,.0037f);
            }
        }

        private void Leg(int side)
        {
            bool bent = park && side < 0;
            Vector3 hip = new(side*.106f,.061f,.777f);
            Vector3 knee = bent ? new(-.328f,.069f,1.137f) : new(side*.115f,.047f,1.196f);
            Vector3 ankle = bent ? new(-.205f,.046f,1.503f) :
                new(side*(park ? .149f : side>0 ? .199f : .093f),.046f,1.59f);
            Oval(hip,.032f,.032f,.031f,1);
            Vector3 trochanter = hip + new Vector3(side*.033f,-.011f,.024f);
            Shaft(hip,trochanter,.017f);
            Shaft(trochanter,knee,.019f);
            Oval(knee,.036f,.034f,.035f,1);
            Oval(knee+Vector3.up*.031f,.021f,.012f,.022f);
            Shaft(knee,ankle,.015f);
            Shaft(knee + Vector3.right*(side*.027f), ankle + Vector3.right*(side*.021f), .008f);
            Oval(ankle,.027f,.027f,.028f,1);
            var heel = ankle + new Vector3(0,-.017f,.039f);
            Oval(heel,.027f,.024f,.047f);
            Vector3 toes = new Vector3(side*.83f,.49f,.22f).normalized;
            for (int i = -2; i <= 2; i++)
            {
                Vector3 basePoint = heel + toes*.024f + Vector3.forward*(.008f*i);
                Vector3 ball = heel + toes*.113f + Vector3.forward*(.018f*i);
                Shaft(basePoint,ball,.0068f);
                Shaft(ball,ball+toes*(.043f-.004f*i),.0055f);
            }
        }
    }
}

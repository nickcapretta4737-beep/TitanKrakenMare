using Assets.Scripts;
using Assets.Scripts.Inventory;
using UnityEngine;

namespace KrakenMare;

internal static partial class MissionBoard
{
    // Replace the two instruction lines in the existing mission card. This
    // inherits its HUD, map, quiet-mode and on-planet visibility checks.
    private static class SurveyMarker
    {
        private static FieldSurvey current;
        private static string travel, arrived, place, distance, compass;
        private static int metres = -1, bearing = -1;
        private static GUIStyle direction, detail;

        internal static void Draw(FieldSurvey site, MissionState state,Vector3 chip)
        {
            var player = InventoryManager.ParentHuman;
            if(!player)return;
            bool collect=state.Chip!=0;
            var p=player.Position;
            var offset=collect ? new Vector2(chip.x-p.x,chip.z-p.z) : site.Offset(p);
            if (!float.IsFinite(offset.sqrMagnitude)) return;
            bool inside = collect ? offset.sqrMagnitude<=2.25f : site.InRange(offset);
            Color highlight = inside ? Mint : Gold;
            direction ??= new GUIStyle(eyebrow) { fontSize = 14, wordWrap = false };
            detail ??= new GUIStyle(trackerBody) { fontSize = 15, wordWrap = false, clipping = TextClipping.Clip };
            if (current != site)
            {
                current = site;
                travel = "TARGET    •    " + site.Address;
                arrived = "SITE REACHED    •    " + site.Address;
                place = $"Place the dish on dry ground. Press Start Scan ({site.Duration} s).";
            }

            // Never say 20 m while standing just outside a 20 m circle.
            int range = Mathf.CeilToInt(offset.magnitude);
            if (metres != range) { metres = range; distance = $"{range} m"; }
            float heading = Mathf.Atan2(offset.x,offset.y)*Mathf.Rad2Deg;
            int degrees = (Mathf.RoundToInt(heading)+360)%360;
            if (degrees != bearing)
            {
                bearing = degrees;
                compass = $"{Front.Compass(degrees)}  {degrees:000}°";
            }

            Fill(new Rect(19,36,38,38),Slate);
            bool centred = offset.sqrMagnitude < .25f;
            if (centred)
                Fill(new Rect(34,51,8,8),highlight);
            else
            {
                // Use local camera yaw even when another player is doing
                // the scan. Looking straight down falls back to body yaw.
                var camera = CameraController.CurrentCamera;
                var forward = camera && camera.isActiveAndEnabled ? camera.transform.forward : Vector3.zero;
                if (forward.x*forward.x + forward.z*forward.z < .0001f)
                    forward = player.EntityRotation * Vector3.forward;
                float yaw = Mathf.Atan2(forward.x,forward.z)*Mathf.Rad2Deg;
                Arrow(Mathf.DeltaAngle(yaw,heading),highlight);
            }
            Text(new Rect(64,32,92,24),distance,trackerTitle,Paper);
            Text(new Rect(64,55,92,20),centred ? (collect ? "HERE" : "CENTRE") : compass,eyebrow,highlight);
            if(collect)
            {
                TrackerLine(new Rect(159,32,420,21),"SCAN COMPLETE    •    DATA CHIP",direction,Mint);
                string pickup=!inside ? "Follow the arrow to the chip. Return it by rocket." :
                    chip.y>p.y+2f ? "Pick up the chip above you. Then call the rocket." :
                    chip.y<p.y-2f ? "Pick up the chip below you. Then call the rocket." :
                    "Pick up the chip nearby. Then call the rocket.";
                TrackerLine(new Rect(159,53,420,23),pickup,detail,Paper);
                return;
            }
            TrackerLine(new Rect(159,32,420,21),inside ? arrived : travel,direction,highlight);
            string action = state.Scanned > 0 || state.Recording ? state.Note : inside ? place :
                "Bring a Survey Beacon to the marked area.";
            TrackerLine(new Rect(159,53,420,23),action,detail,Paper);
            if(state.Recording || state.Scanned>0)
            {
                // Show actual time recorded, including partial progress retained
                // during a power loss. Keep the campaign counter separate.
                Fill(new Rect(159,78,410,3),Slate);
                Fill(new Rect(159,78,410*Mathf.Clamp01(state.Scanned/(float)site.Duration),3),
                    state.Recording ? Mint : Gold);
            }
        }

        // Draw with the same scaled IMGUI matrix as the mission card. Using
        // strokes keeps the arrow independent of fonts and glyph coverage.
        private static void Arrow(float angle, Color colour)
        {
            var saved = GUI.matrix;
            try
            {
                var axis = saved * Matrix4x4.TRS(new Vector3(38,55,0),
                    Quaternion.AngleAxis(angle,Vector3.forward),Vector3.one);
                GUI.matrix = axis;
                Fill(new Rect(-2,-11,4,24),colour);
                for (int side = -1; side <= 1; side += 2)
                {
                    GUI.matrix = axis * Matrix4x4.TRS(new Vector3(0,-11,0),
                        Quaternion.AngleAxis(side*45f,Vector3.forward),Vector3.one);
                    Fill(new Rect(-2,-1,4,15),colour);
                }
            }
            finally { GUI.matrix = saved; }
        }
    }
}

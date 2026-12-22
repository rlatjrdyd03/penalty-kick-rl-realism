using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PenaltyKickRL.Preview
{
    /// <summary>
    /// Minimal dark broadcast HUD and camera controller for the realism-upgraded team scene.
    /// Automatically disabled in headless/batchmode training runs.
    /// Supports cameras [1] Rear / [2] Side / [3] Keeper / [4] 16-Arena Overview,
    /// playback speed (0.35x / 1.0x / 2.5x), [H] HUD toggle, and `--capture-showcase <dir>`.
    /// </summary>
    public class RealismBroadcastHUD : MonoBehaviour
    {
        public PenaltyEnv focusedEnv;
        public Camera mainCam;

        struct ShotDot { public Vector3 hitLocal; public KickResult res; }
        readonly List<ShotDot> recentShots = new List<ShotDot>();
        int goals, saves, misses;
        int camMode = 1;
        float speedScale = 1f;
        bool showHud = true;

        string captureDir;
        int captured;
        float captureTimer;

        Texture2D whiteTex;
        GUIStyle titleStyle, labelStyle, numStyle, smallStyle, pillStyle, pillActiveStyle;

        void Start()
        {
            if (Application.isBatchMode) { enabled = false; return; }
            if (mainCam == null) mainCam = Camera.main;
            if (focusedEnv == null) focusedEnv = FindFirstObjectByType<PenaltyEnv>();
            if (focusedEnv != null)
            {
                focusedEnv.EpisodeEnded += OnEpisodeEnded;
                ApplyCamera();
            }

            string[] args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "--capture-showcase")
                {
                    captureDir = args[i + 1];
                    System.IO.Directory.CreateDirectory(captureDir);
                    break;
                }
            }
        }

        void OnDestroy()
        {
            if (focusedEnv != null) focusedEnv.EpisodeEnded -= OnEpisodeEnded;
        }

        void OnEpisodeEnded(KickResult r, Vector3 hitLocal, float time)
        {
            if (r == KickResult.Goal) goals++;
            else if (r == KickResult.Save) saves++;
            else misses++;
            recentShots.Add(new ShotDot { hitLocal = hitLocal, res = r });
            if (recentShots.Count > 32) recentShots.RemoveAt(0);
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.digit1Key.wasPressedThisFrame) { camMode = 1; ApplyCamera(); }
                else if (kb.digit2Key.wasPressedThisFrame) { camMode = 2; ApplyCamera(); }
                else if (kb.digit3Key.wasPressedThisFrame) { camMode = 3; ApplyCamera(); }
                else if (kb.digit4Key.wasPressedThisFrame) { camMode = 4; ApplyCamera(); }
                else if (kb.hKey.wasPressedThisFrame) showHud = !showHud;
                else if (kb.rKey.wasPressedThisFrame) { goals = saves = misses = 0; recentShots.Clear(); }
            }

            if (!string.IsNullOrEmpty(captureDir))
            {
                captureTimer += Time.unscaledDeltaTime;
                if (captureTimer >= 0.35f)
                {
                    captureTimer = 0f;
                    captured++;
                    if (captured == 8) { camMode = 2; ApplyCamera(); }
                    string path = System.IO.Path.Combine(captureDir, $"frame_{captured:D3}.png");
                    ScreenCapture.CaptureScreenshot(path);
                }
            }
        }

        void ApplyCamera()
        {
            if (mainCam == null || focusedEnv == null || focusedEnv.goalCenter == null) return;
            Transform g = focusedEnv.goalCenter;
            Vector3 posLocal, lookLocal;
            switch (camMode)
            {
                case 2:
                    posLocal = new Vector3(-6.2f, 2.6f, 11.5f);
                    lookLocal = new Vector3(-4.5f, 1.1f, 0f);
                    break;
                case 3:
                    posLocal = new Vector3(4.8f, 2.3f, 0f);
                    lookLocal = new Vector3(-11f, 1.0f, 0f);
                    break;
                case 4:
                    posLocal = new Vector3(50f, 95f, 90f);
                    lookLocal = new Vector3(85f, 0f, 90f);
                    break;
                default:
                    posLocal = new Vector3(-18.2f, 3.1f, 0f);
                    lookLocal = new Vector3(0f, 1.25f, 0f);
                    break;
            }
            mainCam.transform.position = g.TransformPoint(posLocal);
            mainCam.transform.LookAt(g.TransformPoint(lookLocal), Vector3.up);
        }

        void EnsureStyles()
        {
            if (whiteTex != null) return;
            whiteTex = new Texture2D(1, 1);
            whiteTex.SetPixel(0, 0, Color.white);
            whiteTex.Apply();

            titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, normal = { textColor = new Color(0.82f, 0.87f, 0.94f) } };
            labelStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, normal = { textColor = new Color(0.70f, 0.76f, 0.84f) } };
            numStyle = new GUIStyle(GUI.skin.label) { fontSize = 18, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
            smallStyle = new GUIStyle(GUI.skin.label) { fontSize = 11, alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(0.65f, 0.72f, 0.80f) } };
            pillStyle = new GUIStyle(GUI.skin.button) { fontSize = 12, fontStyle = FontStyle.Bold };
            pillActiveStyle = new GUIStyle(GUI.skin.button) { fontSize = 12, fontStyle = FontStyle.Bold, normal = { textColor = Color.black } };
        }

        void DrawBox(Rect r, Color c)
        {
            Color prev = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, whiteTex);
            GUI.color = prev;
        }

        void OnGUI()
        {
            if (!showHud || focusedEnv == null) return;
            EnsureStyles();

            // 1. Top-left Scorebug
            Rect sb = new Rect(18, 18, 330, 128);
            DrawBox(sb, new Color(0.06f, 0.08f, 0.11f, 0.90f));
            GUI.Label(new Rect(sb.x + 12, sb.y + 8, 300, 20), "PENALTY-KICK-RL · REALISM PSRO", titleStyle);
            DrawBox(new Rect(sb.x + 12, sb.y + 30, sb.width - 24, 1), new Color(1f, 1f, 1f, 0.14f));

            int total = goals + saves + misses;
            float conv = total > 0 ? 100f * goals / total : 0f;
            string[] hdrs = { "GOAL", "SAVE", "MISS", "CONV%" };
            string[] vals = { goals.ToString(), saves.ToString(), misses.ToString(), $"{conv:F1}%" };
            for (int i = 0; i < 4; i++)
            {
                float x = sb.x + 12 + i * 76;
                GUI.Label(new Rect(x, sb.y + 38, 72, 18), hdrs[i], smallStyle);
                GUI.Label(new Rect(x, sb.y + 56, 72, 26), vals[i], numStyle);
            }

            string lastTag = total > 0
                ? $"{focusedEnv.LastResult.ToString().ToUpper()}  {focusedEnv.LastLaunchSpeedKmh:F1} km/h  {focusedEnv.LastLaunchSpinRpm:F0} rpm  ({focusedEnv.LastHitLocal.z:+0.00;-0.00}m, {focusedEnv.LastHitLocal.y:F2}m)"
                : "READY · 1:1 SWEPT MESH + 3D MAGNUS";
            GUI.Label(new Rect(sb.x + 12, sb.y + 96, sb.width - 24, 22), lastTag, labelStyle);

            // 2. Bottom-right 3:1 Goal Shot Map
            Rect mapBox = new Rect(Screen.width - 288, Screen.height - 150, 270, 132);
            DrawBox(mapBox, new Color(0.06f, 0.08f, 0.11f, 0.90f));
            GUI.Label(new Rect(mapBox.x + 12, mapBox.y + 8, 240, 20), "SHOT MAP (LAST 32)", titleStyle);
            Rect goalRect = new Rect(mapBox.x + 21, mapBox.y + 36, 228, 76);
            DrawBox(goalRect, new Color(0.11f, 0.15f, 0.20f, 0.95f));
            DrawBox(new Rect(goalRect.x, goalRect.y, goalRect.width, 2), Color.white);
            DrawBox(new Rect(goalRect.x, goalRect.y, 2, goalRect.height), Color.white);
            DrawBox(new Rect(goalRect.xMax - 2, goalRect.y, 2, goalRect.height), Color.white);
            foreach (var s in recentShots)
            {
                float nx = Mathf.Clamp01((s.hitLocal.z + 3.66f) / 7.32f);
                float ny = Mathf.Clamp01(1f - s.hitLocal.y / 2.44f);
                Color dc = s.res == KickResult.Goal ? new Color(0.13f, 0.77f, 0.37f)
                         : s.res == KickResult.Save ? new Color(0.96f, 0.62f, 0.04f)
                         : new Color(0.58f, 0.64f, 0.72f);
                DrawBox(new Rect(goalRect.x + nx * goalRect.width - 4, goalRect.y + ny * goalRect.height - 4, 8, 8), dc);
            }

            // 3. Bottom-left minimal control bar
            Rect bar = new Rect(18, Screen.height - 54, 620, 36);
            DrawBox(bar, new Color(0.06f, 0.08f, 0.11f, 0.90f));
            string[] camLabels = { "Rear [1]", "Side [2]", "Keeper [3]", "16x [4]" };
            for (int i = 0; i < 4; i++)
            {
                if (GUI.Button(new Rect(bar.x + 8 + i * 84, bar.y + 5, 78, 26), camLabels[i], camMode == i + 1 ? pillActiveStyle : pillStyle))
                {
                    camMode = i + 1;
                    ApplyCamera();
                }
            }
            float[] spds = { 0.35f, 1.0f, 2.5f };
            for (int i = 0; i < 3; i++)
            {
                if (GUI.Button(new Rect(bar.x + 356 + i * 62, bar.y + 5, 56, 26), $"{spds[i]:0.##}x", Mathf.Approximately(speedScale, spds[i]) ? pillActiveStyle : pillStyle))
                {
                    speedScale = spds[i];
                    Time.timeScale = speedScale;
                }
            }
            GUI.Label(new Rect(bar.x + 548, bar.y + 8, 68, 22), "[H] HUD", smallStyle);
        }
    }
}

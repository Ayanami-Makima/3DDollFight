using System;
using DollFight;
using System.Runtime.InteropServices;
using UnityEngine;

namespace AstraUnity
{
    public sealed partial class AstraLivePlayer
    {
        // Same layout as hand_tracking/preview.py. The tracker already has the
        // calibrated UVC image and hand/body projections. Never open a second camera.
        const int CameraWidth = 640, CameraHeight = 480, HeaderBytes = 16;
        const int FrameBytes = CameraWidth * CameraHeight * 3;
        bool cameraTracked;
        Texture2D cameraImage;
        IntPtr cameraMap, cameraView;
        int cameraSequence;
        float nextCameraOpen, lastCameraImage;
        GUIStyle cameraLabel, cameraTitle;
        static readonly Color PanelInk = new Color32(10, 13, 23, 255);
        static readonly int SessionId = System.Diagnostics.Process.GetCurrentProcess().Id;
        static string CameraMap(string player) => @"Local\DollFightCamera_" + SessionId + "_" + player;

        // The two sensor components survive scene loads. Only P1 owns the layout.
        void SetCameraPanel(bool visible)
        {
            DuelPresentationLayout.CameraPanelVisible = visible;
            foreach (var rig in live)
                if (rig != null && !visible) rig.ReleaseCameraPanel();
        }

        void UpdateCameraPanel()
        {
            if (Input.GetKeyDown(KeyCode.F1))
            {
                bool diagnostics = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                bool debug = diagnostics && !showDebugPanel;
                foreach (var rig in live)
                    if (rig != null) rig.showDebugPanel = debug;
                SetCameraPanel(!diagnostics && !DuelPresentationLayout.CameraPanelVisible);
            }
            if (!DuelPresentationLayout.CameraPanelVisible) return;
            foreach (var rig in live)
                if (rig != null && rig.isActiveAndEnabled) rig.ReadCameraPanel();
        }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr OpenFileMappingW(uint access, bool inherit, string name);
        [DllImport("kernel32.dll")]
        static extern IntPtr MapViewOfFile(IntPtr file, uint access, uint high, uint low, UIntPtr bytes);
        [DllImport("kernel32.dll")]
        static extern bool UnmapViewOfFile(IntPtr view);
        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr handle);
#endif
        void ReleaseCameraPanel()
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            if (cameraView != IntPtr.Zero) UnmapViewOfFile(cameraView);
            if (cameraMap != IntPtr.Zero) CloseHandle(cameraMap);
#endif
            cameraMap = cameraView = IntPtr.Zero;
            if (cameraImage != null) Destroy(cameraImage);
            cameraImage = null;
            cameraSequence = 0;
            nextCameraOpen = 0;
        }

        void ReadCameraPanel()
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            float now = Time.realtimeSinceStartup;
            if (cameraView == IntPtr.Zero)
            {
                if (now < nextCameraOpen) return;
                const uint readWrite = 6;
                nextCameraOpen = now + .5f;
                cameraMap = OpenFileMappingW(readWrite, false, CameraMap(PlayerTag));
                if (cameraMap == IntPtr.Zero) return;
                cameraView = MapViewOfFile(cameraMap, readWrite, 0, 0, (UIntPtr)(HeaderBytes + FrameBytes));
                if (cameraView == IntPtr.Zero) { ReleaseCameraPanel(); nextCameraOpen = now + .5f; return; }
                // Request a fresh image, never replay the last frame after toggling F1.
                cameraSequence = Marshal.ReadInt32(cameraView);
                lastCameraImage = now;
            }
            if (now - lastCameraImage > 1.2f) { ReleaseCameraPanel(); return; }
            Marshal.WriteByte(cameraView, 4, 1);
            int seq = Marshal.ReadInt32(cameraView);
            if (seq == cameraSequence || seq == 0 || (seq & 1) != 0) return;
            if (cameraImage == null)
                cameraImage = new Texture2D(CameraWidth, CameraHeight, TextureFormat.RGB24, false)
                    { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            cameraImage.LoadRawTextureData(IntPtr.Add(cameraView, HeaderBytes), FrameBytes);
            bool tracked = Marshal.ReadByte(cameraView, 8) != 0;
            if (Marshal.ReadInt32(cameraView) != seq) return;
            cameraImage.Apply(false, false);
            cameraSequence = seq;
            cameraTracked = tracked;
            lastCameraImage = now;
#endif
        }

        static void PanelFill(Rect bounds, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(bounds, Texture2D.whiteTexture);
        }

        void DrawCameraPanel()
        {
            if (Event.current.type != EventType.Repaint || (game != null && game.SettingsOpen)) return;
            var matrix = GUI.matrix;
            var color = GUI.color;
            int depth = GUI.depth;
            GUI.matrix = Matrix4x4.identity;
            GUI.depth = -4000;
            try
            {
                if (cameraTitle == null)
                {
                    if (uiFont == null) uiFont = Font.CreateDynamicFontFromOSFont("Microsoft YaHei", 16);
                    cameraLabel = new GUIStyle { font = uiFont, alignment = TextAnchor.MiddleCenter };
                    cameraTitle = new GUIStyle
                    {
                        font = Resources.Load<Font>("DollFight/Fonts/BarlowCondensed-ExtraBoldItalic"),
                        alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Clip
                    };
                    cameraLabel.normal.textColor = cameraTitle.normal.textColor = Color.white;
                }
                DrawFeed(0);
                if (dualCamera || live[1] != null) DrawFeed(1);
            }
            finally { GUI.depth = depth; GUI.matrix = matrix; GUI.color = color; }
        }

        void DrawFeed(int slot)
        {
            var rig = live[slot];
            Rect feed = DuelPresentationLayout.CameraFeed(DuelPresentationLayout.GamePixels, slot);
            bool fresh = rig != null && rig.cameraImage != null && rig.cameraSequence != 0 &&
                         Time.realtimeSinceStartup - rig.lastCameraImage < .55f;
            Color accent = slot == 0 ? new Color32(255,72,139,255) : new Color32(76,215,255,255);
            float edge = Mathf.Max(1, Mathf.Round(feed.width / 160f));
            PanelFill(new Rect(feed.x - edge, feed.y - edge, feed.width + 2 * edge, feed.height + 2 * edge),
                fresh && rig.cameraTracked ? accent : PanelInk);
            GUI.color = Color.white;
            if (fresh) GUI.DrawTexture(feed, rig.cameraImage, ScaleMode.ScaleToFit, false);
            else
            {
                PanelFill(feed, new Color32(17,21,32,255));
                GUI.color = new Color32(166,177,198,255);
                cameraLabel.fontSize = Mathf.Max(11, Mathf.RoundToInt(feed.width * .055f));
                GUI.Label(feed, "等待摄像头信号", cameraLabel);
            }

            float h = Mathf.Max(16, Mathf.Round(feed.width * .10f));
            float w = Mathf.Round(h * 1.5f);
            var badge = new Rect(slot == 0 ? feed.x : feed.xMax - w, feed.y, w, h);
            PanelFill(badge, accent);
            cameraTitle.fontSize = Mathf.RoundToInt(h * .8f);
            GUI.color = PanelInk;
            GUI.Label(badge, slot == 0 ? "P1" : "P2", cameraTitle);
        }
    }
}

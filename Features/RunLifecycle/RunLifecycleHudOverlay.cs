using System;
using DLAMultiplayer.Features.Networking;
using DLAMultiplayer.Features.RemoteTanks;
using UnityEngine;

namespace DLAMultiplayer.Features.RunLifecycle
{
    internal sealed class RunLifecycleHudOverlay
    {
        private Texture2D _bgTex;
        private Texture2D _whiteTex;
        private GUIStyle _bannerBoxStyle;
        private GUIStyle _worldTagStyle;
        private GUIStyle _shadowStyle;

        public void Draw(
            bool isLocalDowned,
            float localReviveProgress,
            bool hasRunEnded,
            bool showContinueWaitNotice,
            Func<byte, float> getProgress)
        {
            if (hasRunEnded)
            {
                if (showContinueWaitNotice) DrawContinueWaitToast();
                return;
            }

            if (isLocalDowned) DrawLocalDownedBanner(localReviveProgress);
            DrawRemoteDownedTags(getProgress);
        }

        private void DrawLocalDownedBanner(float progress)
        {
            EnsureAssets();
            float w = 540f;
            float h = progress > 0.01f ? 58f : 42f;
            float x = (Screen.width - w) * 0.5f;
            float y = 58f;

            string msg = progress > 0.01f
                ? $"DOWNED — Ally Tank reviving you ({Mathf.RoundToInt(progress * 100f)}%)..."
                : "YOU ARE DOWNED — An ally Tank must stand nearby (3.2m) for 3s to revive you!";

            _bannerBoxStyle.normal.textColor = progress > 0.01f
                ? new Color(0.45f, 0.96f, 0.55f)
                : new Color(1.0f, 0.42f, 0.42f);
            GUI.Box(new Rect(x, y, w, h), msg, _bannerBoxStyle);

            if (progress > 0.01f)
            {
                DrawProgressBar(x + 24f, y + h - 14f, w - 48f, 7f, progress);
            }
        }

        private void DrawRemoteDownedTags(Func<byte, float> getProgress)
        {
            var rt = RemoteTankManager.Instance;
            Camera cam = Camera.main;
            if (rt == null || cam == null) return;

            EnsureAssets();
            foreach (var kv in rt.Avatars)
            {
                var avatar = kv.Value;
                if (avatar == null || !avatar.IsDead) continue;

                Vector3 world = (avatar.MassCenter != null ? avatar.MassCenter.position : avatar.transform.position) + Vector3.up * 1.65f;
                Vector3 screen = cam.WorldToScreenPoint(world);
                if (screen.z <= 0f) continue;

                float sx = screen.x;
                float sy = Screen.height - screen.y;
                float prog = getProgress(avatar.PlayerId);
                string label = prog > 0.01f
                    ? $"[REVIVING {Mathf.RoundToInt(prog * 100f)}%]"
                    : "[DOWNED — Stand Close to Revive]";

                Rect r = new Rect(sx - 125f, sy - 40f, 250f, 18f);
                GUI.Label(new Rect(r.x + 1f, r.y + 1f, r.width, r.height), label, _shadowStyle);
                GUI.Label(r, label, _worldTagStyle);

                if (prog > 0.01f) DrawProgressBar(sx - 48f, sy - 20f, 96f, 6f, prog);
            }
        }

        private void DrawContinueWaitToast()
        {
            EnsureAssets();
            float w = 440f;
            float x = (Screen.width - w) * 0.5f;
            _bannerBoxStyle.normal.textColor = new Color(0.98f, 0.80f, 0.30f);
            GUI.Box(new Rect(x, Screen.height - 86f, w, 38f), "Waiting for Host #1 to Continue or Retry...", _bannerBoxStyle);
        }

        private void DrawProgressBar(float x, float y, float w, float h, float progress)
        {
            GUI.color = new Color(0.08f, 0.08f, 0.08f, 0.9f);
            GUI.DrawTexture(new Rect(x - 1f, y - 1f, w + 2f, h + 2f), _whiteTex);
            GUI.color = new Color(0.32f, 0.92f, 0.45f, 1f);
            GUI.DrawTexture(new Rect(x, y, w * Mathf.Clamp01(progress), h), _whiteTex);
            GUI.color = Color.white;
        }

        private void EnsureAssets()
        {
            if (_bgTex == null)
            {
                _bgTex = MakeTex(new Color(0.06f, 0.08f, 0.12f, 0.92f));
            }
            if (_whiteTex == null)
            {
                _whiteTex = MakeTex(Color.white);
            }
            if (_bannerBoxStyle != null) return;

            _bannerBoxStyle = new GUIStyle(GUI.skin.box)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 15,
                fontStyle = FontStyle.Bold
            };
            _bannerBoxStyle.normal.background = _bgTex;

            _worldTagStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 12, fontStyle = FontStyle.Bold };
            _worldTagStyle.normal.textColor = new Color(1.0f, 0.45f, 0.40f);
            _shadowStyle = new GUIStyle(_worldTagStyle);
            _shadowStyle.normal.textColor = new Color(0f, 0f, 0f, 0.9f);
        }

        private static Texture2D MakeTex(Color c)
        {
            var tex = new Texture2D(1, 1);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.SetPixel(0, 0, c);
            tex.Apply();
            return tex;
        }
    }
}

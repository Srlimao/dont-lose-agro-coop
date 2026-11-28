using UnityEngine;

namespace DLAMultiplayer.Features.Lobby
{
    internal static class CoopMenuTheme
    {
        private static bool _initialized;

        public static Texture2D WhiteTex { get; private set; }
        public static GUIStyle WindowPanel { get; private set; }
        public static GUIStyle CollapsedPanel { get; private set; }
        public static GUIStyle Card { get; private set; }
        public static GUIStyle Title { get; private set; }
        public static GUIStyle SectionHeader { get; private set; }
        public static GUIStyle Body { get; private set; }
        public static GUIStyle Muted { get; private set; }
        public static GUIStyle TextField { get; private set; }
        public static GUIStyle ButtonPrimary { get; private set; }
        public static GUIStyle ButtonSecondary { get; private set; }
        public static GUIStyle ButtonDanger { get; private set; }
        public static GUIStyle TabActive { get; private set; }
        public static GUIStyle TabInactive { get; private set; }
        public static GUIStyle BadgeHost { get; private set; }
        public static GUIStyle BadgeClient { get; private set; }
        public static GUIStyle BadgeOnline { get; private set; }
        public static GUIStyle BadgeInGame { get; private set; }

        private static readonly Color Obsidian = new Color(0.07f, 0.067f, 0.09f, 0.96f);
        private static readonly Color CardBg = new Color(0.11f, 0.102f, 0.141f, 0.96f);
        private static readonly Color Gold = new Color(0.784f, 0.608f, 0.235f, 1f);
        private static readonly Color GoldBright = new Color(0.953f, 0.804f, 0.455f, 1f);
        private static readonly Color Bronze = new Color(0.42f, 0.333f, 0.169f, 1f);
        private static readonly Color Parchment = new Color(0.918f, 0.894f, 0.827f, 1f);
        private static readonly Color ParchmentMuted = new Color(0.659f, 0.627f, 0.557f, 1f);
        private static readonly Color Emerald = new Color(0.173f, 0.431f, 0.286f, 1f);
        private static readonly Color EmeraldHover = new Color(0.235f, 0.553f, 0.369f, 1f);
        private static readonly Color Crimson = new Color(0.478f, 0.141f, 0.141f, 1f);
        private static readonly Color CrimsonHover = new Color(0.62f, 0.196f, 0.196f, 1f);

        public static void EnsureInitialized()
        {
            if (_initialized && WhiteTex != null) return;
            _initialized = true;

            WhiteTex = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            WhiteTex.SetPixel(0, 0, Color.white);
            WhiteTex.Apply();

            var winTex = CreateBorderedTex(Obsidian, Gold, new Color(0.32f, 0.25f, 0.13f, 1f));
            var cardTex = CreateBorderedTex(CardBg, Bronze, new Color(0.22f, 0.19f, 0.25f, 1f));
            var inputTex = CreateBorderedTex(new Color(0.05f, 0.048f, 0.068f, 1f), Bronze, new Color(0.16f, 0.14f, 0.18f, 1f));

            WindowPanel = MakeBoxStyle(winTex, Parchment, new RectOffset(12, 12, 10, 10));
            CollapsedPanel = MakeBoxStyle(winTex, Parchment, new RectOffset(10, 10, 6, 6));
            Card = MakeBoxStyle(cardTex, Parchment, new RectOffset(8, 8, 6, 6));

            Title = new GUIStyle(GUI.skin.label) { fontSize = 14, fontStyle = FontStyle.Bold };
            Title.normal.textColor = GoldBright;

            SectionHeader = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Bold };
            SectionHeader.normal.textColor = GoldBright;

            Body = new GUIStyle(GUI.skin.label) { fontSize = 12, wordWrap = true };
            Body.normal.textColor = Parchment;

            Muted = new GUIStyle(GUI.skin.label) { fontSize = 11, wordWrap = true };
            Muted.normal.textColor = ParchmentMuted;

            TextField = new GUIStyle(GUI.skin.textField) { fontSize = 12, padding = new RectOffset(6, 6, 4, 4), border = new RectOffset(3, 3, 3, 3) };
            TextField.normal.background = inputTex;
            TextField.focused.background = inputTex;
            TextField.normal.textColor = Parchment;
            TextField.focused.textColor = Color.white;

            ButtonPrimary = MakeButtonStyle(Emerald, EmeraldHover, Gold, Color.white, FontStyle.Bold, 12);
            ButtonSecondary = MakeButtonStyle(new Color(0.16f, 0.15f, 0.21f, 1f), new Color(0.23f, 0.21f, 0.29f, 1f), Bronze, Parchment, FontStyle.Bold, 12);
            ButtonDanger = MakeButtonStyle(Crimson, CrimsonHover, new Color(0.82f, 0.35f, 0.35f, 1f), Color.white, FontStyle.Bold, 12);

            TabActive = MakeButtonStyle(new Color(0.24f, 0.19f, 0.11f, 1f), new Color(0.29f, 0.23f, 0.13f, 1f), Gold, GoldBright, FontStyle.Bold, 12);
            TabInactive = MakeButtonStyle(new Color(0.11f, 0.10f, 0.14f, 1f), new Color(0.17f, 0.15f, 0.21f, 1f), Bronze, ParchmentMuted, FontStyle.Normal, 12);

            BadgeHost = MakeBadgeStyle(GoldBright);
            BadgeClient = MakeBadgeStyle(new Color(0.45f, 0.84f, 1f));
            BadgeOnline = MakeBadgeStyle(new Color(0.42f, 0.88f, 0.52f));
            BadgeInGame = MakeBadgeStyle(GoldBright);
        }

        public static void DrawGoldDivider()
        {
            GUILayout.Space(4f);
            Rect r = GUILayoutUtility.GetRect(1f, 1f, GUILayout.ExpandWidth(true));
            Color prev = GUI.color;
            GUI.color = Bronze;
            GUI.DrawTexture(r, WhiteTex);
            GUI.color = prev;
            GUILayout.Space(4f);
        }

        public static void DrawMiniHpBar(Rect r, int hp, int maxHp, bool isDead)
        {
            Color prev = GUI.color;
            GUI.color = new Color(0.05f, 0.05f, 0.07f, 0.95f);
            GUI.DrawTexture(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f), WhiteTex);
            float frac = maxHp > 0 ? Mathf.Clamp01((float)hp / maxHp) : 0f;
            GUI.color = isDead ? Color.gray : new Color(0.22f, 0.80f, 0.42f, 1f);
            GUI.DrawTexture(new Rect(r.x, r.y, r.width * frac, r.height), WhiteTex);
            GUI.color = prev;
        }

        private static GUIStyle MakeBoxStyle(Texture2D bg, Color textColor, RectOffset pad)
        {
            var s = new GUIStyle(GUI.skin.box) { padding = pad, border = new RectOffset(3, 3, 3, 3) };
            s.normal.background = bg;
            s.normal.textColor = textColor;
            return s;
        }

        private static GUIStyle MakeButtonStyle(Color bg, Color hover, Color border, Color text, FontStyle fontStyle, int fontSize)
        {
            var nTex = CreateBorderedTex(bg, border, bg * 1.15f);
            var hTex = CreateBorderedTex(hover, GoldBright, hover * 1.1f);
            var s = new GUIStyle(GUI.skin.button)
            {
                fontStyle = fontStyle,
                fontSize = fontSize,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(8, 8, 4, 4),
                border = new RectOffset(3, 3, 3, 3)
            };
            s.normal.background = nTex;
            s.hover.background = hTex;
            s.active.background = hTex;
            s.normal.textColor = text;
            s.hover.textColor = Color.white;
            s.active.textColor = Color.white;
            return s;
        }

        private static GUIStyle MakeBadgeStyle(Color color)
        {
            var s = new GUIStyle(GUI.skin.label) { fontSize = 11, fontStyle = FontStyle.Bold };
            s.normal.textColor = color;
            return s;
        }

        private static Texture2D CreateBorderedTex(Color fill, Color outerBorder, Color innerHighlight)
        {
            const int size = 16;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Point
            };
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool outer = x == 0 || x == size - 1 || y == 0 || y == size - 1;
                    bool inner = x == 1 || x == size - 2 || y == 1 || y == size - 2;
                    tex.SetPixel(x, y, outer ? outerBorder : (inner ? innerHighlight : fill));
                }
            }
            tex.Apply();
            return tex;
        }
    }
}

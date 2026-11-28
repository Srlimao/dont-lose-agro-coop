using DLAMultiplayer.Features.Networking;
using DLAMultiplayer.Features.RemoteTanks;
using DLAMultiplayer.PluginBootstrap;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace DLAMultiplayer.Features.Lobby
{
    public sealed class LobbyOverlayHud : MonoBehaviour
    {
        private string _nameInput;
        private string _udpPortInput = "7777";
        private string _udpJoinInput = "127.0.0.1:7777";
        private string _steamLobbyInput = "";
        private bool _panelExpanded = true;
        private bool _forcedCursorUnlock;
        private bool _loggedFirstDraw;

        private Texture2D _bgTex;
        private GUIStyle _boxStyle;
        private GUIStyle _headerStyle;
        private GUIStyle _labelStyle;
        private GUIStyle _miniStyle;

        private void Awake()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            UpdateExpandedDefaultForScene(SceneManager.GetActiveScene().buildIndex);
        }

        private void OnDestroy() => SceneManager.sceneLoaded -= OnSceneLoaded;

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            _forcedCursorUnlock = false;
            UpdateExpandedDefaultForScene(scene.buildIndex);
        }

        private void UpdateExpandedDefaultForScene(int buildIndex) =>
            _panelExpanded = buildIndex == (int)SceneIndices.MainMenu;

        private void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && (kb.f8Key.wasPressedThisFrame || kb.f9Key.wasPressedThisFrame || kb.insertKey.wasPressedThisFrame))
            {
                _panelExpanded = !_panelExpanded;
            }
        }

        private void LateUpdate()
        {
            if (SceneManager.GetActiveScene().buildIndex == (int)SceneIndices.MainMenu) return;

            if (_panelExpanded)
            {
                Cursor.visible = true;
                Cursor.lockState = CursorLockMode.None;
                _forcedCursorUnlock = true;
            }
            else if (_forcedCursorUnlock)
            {
                _forcedCursorUnlock = false;
                var screens = GameManager.TryGetObject<UIScreenStack>();
                if (screens == null || !screens.HasActiveScreens)
                {
                    var cm = GameManager.TryGetObject<CursorManager>();
                    var gsp = GameManager.TryGetObject<GameSettingsProvider>();
                    if (cm != null && gsp != null)
                    {
                        if (gsp.GameSettings.IsActionTargeting) cm.DisableCursor();
                        else cm.EnableCursor();
                    }
                }
            }
        }

        private void OnGUI()
        {
            var net = NetworkSessionManager.Instance;
            if (net == null) return;
            EnsureStyles();
            if (_nameInput == null) _nameInput = net.LocalDisplayName;

            if (!_loggedFirstDraw)
            {
                _loggedFirstDraw = true;
                DLAMultiplayerPlugin.Log?.LogInfo("LobbyOverlayHud OnGUI rendering active.");
            }

            if (!_panelExpanded)
            {
                DrawCollapsedStrip(net);
                return;
            }

            float width = 345f;
            float height = net.IsRunning ? 330f : 365f;
            GUILayout.BeginArea(new Rect(14f, 14f, width, height), _boxStyle);

            GUILayout.BeginHorizontal();
            GUILayout.Label("DLA MULTIPLAYER (F8 / F9)", _headerStyle);
            if (GUILayout.Button("—", GUILayout.Width(28f))) _panelExpanded = false;
            GUILayout.EndHorizontal();

            GUILayout.Label($"Status: {net.StatusSummary}", _labelStyle);
            DrawNameRow(net);
            GUILayout.Space(4f);

            if (!net.IsRunning) DrawDisconnectedControls(net);
            else DrawConnectedRoster(net);

            GUILayout.EndArea();
        }

        private void DrawNameRow(NetworkSessionManager net)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("Name:", _labelStyle, GUILayout.Width(44f));
            _nameInput = GUILayout.TextField(_nameInput ?? string.Empty, 24, GUILayout.Width(205f));
            if (GUILayout.Button("Apply", GUILayout.Width(58f))) net.SetLocalDisplayName(_nameInput);
            GUILayout.EndHorizontal();
        }

        private void ApplyNameIfChanged(NetworkSessionManager net)
        {
            if (_nameInput != null && _nameInput != net.LocalDisplayName) net.SetLocalDisplayName(_nameInput);
        }

        private void DrawCollapsedStrip(NetworkSessionManager net)
        {
            if (!net.IsRunning)
            {
                GUI.Box(new Rect(14f, 14f, 185f, 28f), "DLA Co-op [F8 / F9]", _boxStyle);
                return;
            }

            float h = 24f + net.Roster.Count * 18f;
            GUILayout.BeginArea(new Rect(14f, 14f, 275f, h), _boxStyle);
            GUILayout.Label($"Co-op ({NetworkSessionManager.FormatRoleTag(net.LocalPlayerId)}) [F8 / F9]", _miniStyle);
            var remoteMgr = RemoteTankManager.Instance;
            foreach (var p in net.Roster)
            {
                int hp = p.CurrentHp;
                int maxHp = p.MaxHp;
                if (p.PlayerId != net.LocalPlayerId && remoteMgr != null && remoteMgr.TryGetAvatar(p.PlayerId, out var av))
                {
                    hp = av.CurrentHp;
                    maxHp = av.MaxHp;
                }
                GUILayout.Label($"[{NetworkSessionManager.FormatRoleTag(p.PlayerId)}] {p.DisplayName} [{p.ChosenShield}] {hp}/{maxHp}", _miniStyle);
            }
            GUILayout.EndArea();
        }

        private void DrawDisconnectedControls(NetworkSessionManager net)
        {
            string steamState = SteamManager.Initialized ? "Ready" : "Launch via Steam";
            GUILayout.Label($"Steam P2P Co-op ({steamState})", _headerStyle);
            if (GUILayout.Button("Host Steam Friends Lobby", GUILayout.Height(26f)))
            {
                ApplyNameIfChanged(net);
                net.HostSteamLobby();
            }
            GUILayout.BeginHorizontal();
            _steamLobbyInput = GUILayout.TextField(_steamLobbyInput, GUILayout.Width(200f));
            if (GUILayout.Button("Join Steam")) { ApplyNameIfChanged(net); net.JoinSteamLobby(_steamLobbyInput); }
            GUILayout.EndHorizontal();

            GUILayout.Space(8f);
            GUILayout.Label("Direct UDP / Loopback (Local Testing)", _headerStyle);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Port:", _labelStyle, GUILayout.Width(38f));
            _udpPortInput = GUILayout.TextField(_udpPortInput, GUILayout.Width(70f));
            if (GUILayout.Button("Host UDP"))
            {
                ApplyNameIfChanged(net);
                net.HostUdp(int.TryParse(_udpPortInput, out int p) ? p : 7777);
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            _udpJoinInput = GUILayout.TextField(_udpJoinInput, GUILayout.Width(200f));
            if (GUILayout.Button("Join UDP")) { ApplyNameIfChanged(net); net.JoinUdp(_udpJoinInput); }
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);
            GUILayout.Label("Tip: Launch 2nd instance & Join 127.0.0.1:7777", _miniStyle);
        }

        private void DrawConnectedRoster(NetworkSessionManager net)
        {
            if (!string.IsNullOrEmpty(net.InviteCode))
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label($"Code: {net.InviteCode}", _miniStyle);
                if (GUILayout.Button("Copy", GUILayout.Width(52f))) GUIUtility.systemCopyBuffer = net.InviteCode;
                GUILayout.EndHorizontal();
            }

            if (net.SupportsSteamInvite && GUILayout.Button("Invite Steam Friends")) net.OpenSteamInvite();

            GUILayout.Space(6f);
            GUILayout.Label($"Party Tanks ({net.Roster.Count}/4)", _headerStyle);
            var remoteMgr = RemoteTankManager.Instance;
            foreach (var p in net.Roster)
            {
                int hp = p.CurrentHp;
                int maxHp = p.MaxHp;
                if (p.PlayerId != net.LocalPlayerId && remoteMgr != null && remoteMgr.TryGetAvatar(p.PlayerId, out var av))
                {
                    hp = av.CurrentHp;
                    maxHp = av.MaxHp;
                }
                string me = p.PlayerId == net.LocalPlayerId ? " (You)" : "";
                GUILayout.Label($"[{NetworkSessionManager.FormatRoleTag(p.PlayerId)}] {p.DisplayName}{me} — {p.ChosenShield} ({hp}/{maxHp})", _labelStyle);
            }

            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Disconnect", GUILayout.Height(26f))) net.Disconnect();
        }

        private void EnsureStyles()
        {
            if (_boxStyle != null && _bgTex != null) return;

            _bgTex = new Texture2D(1, 1);
            _bgTex.hideFlags = HideFlags.HideAndDontSave;
            _bgTex.SetPixel(0, 0, new Color(0.08f, 0.09f, 0.12f, 0.92f));
            _bgTex.Apply();

            _boxStyle = new GUIStyle(GUI.skin.box) { padding = new RectOffset(10, 10, 8, 8) };
            _boxStyle.normal.background = _bgTex;
            _boxStyle.normal.textColor = Color.white;

            _headerStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, fontSize = 13 };
            _headerStyle.normal.textColor = new Color(0.95f, 0.78f, 0.30f);

            _labelStyle = new GUIStyle(GUI.skin.label) { fontSize = 12 };
            _labelStyle.normal.textColor = Color.white;

            _miniStyle = new GUIStyle(GUI.skin.label) { fontSize = 11 };
            _miniStyle.normal.textColor = new Color(0.82f, 0.86f, 0.92f);
        }
    }
}

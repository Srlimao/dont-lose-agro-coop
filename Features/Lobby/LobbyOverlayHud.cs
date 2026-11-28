using System.Collections.Generic;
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
        private enum CoopTab { Party, Lobbies, Friends, DirectUdp }

        private readonly SteamDirectoryService _directory = new SteamDirectoryService();
        private readonly Dictionary<ulong, float> _invitedUntil = new Dictionary<ulong, float>();

        private CoopTab _activeTab = CoopTab.Party;
        private string _nameInput;
        private string _udpPortInput = "7777";
        private string _udpJoinInput = "127.0.0.1:7777";
        private string _steamLobbyInput = "";
        private string _lobbySearchFilter = "";
        private bool _hostPublicLobby = true;
        private bool _onlyFriendsInDla;
        private Vector2 _lobbyScroll;
        private Vector2 _friendsScroll;
        private bool _panelExpanded = true;
        private bool _forcedCursorUnlock;
        private bool _loggedFirstDraw;

        private void Awake()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            _panelExpanded = SceneManager.GetActiveScene().buildIndex == (int)SceneIndices.MainMenu;
        }

        private void OnDestroy() => SceneManager.sceneLoaded -= OnSceneLoaded;

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            _forcedCursorUnlock = false;
            _panelExpanded = scene.buildIndex == (int)SceneIndices.MainMenu;
        }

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
            CoopMenuTheme.EnsureInitialized();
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

            GUILayout.BeginArea(new Rect(18f, 18f, 455f, 475f), CoopMenuTheme.WindowPanel);
            DrawHeaderBar(net);
            DrawNameRow(net);
            CoopMenuTheme.DrawGoldDivider();
            DrawTabBar();
            GUILayout.Space(6f);

            switch (_activeTab)
            {
                case CoopTab.Party: DrawPartyTab(net); break;
                case CoopTab.Lobbies:
                    LobbyBrowserAndFriendsTabs.DrawBrowserTab(net, _directory, ref _lobbySearchFilter, ref _lobbyScroll, () => ApplyNameIfChanged(net));
                    break;
                case CoopTab.Friends:
                    LobbyBrowserAndFriendsTabs.DrawFriendsTab(net, _directory, ref _onlyFriendsInDla, ref _friendsScroll, _invitedUntil, () => ApplyNameIfChanged(net));
                    break;
                case CoopTab.DirectUdp:
                    LobbyBrowserAndFriendsTabs.DrawUdpTab(net, ref _udpPortInput, ref _udpJoinInput, () => ApplyNameIfChanged(net));
                    break;
            }

            GUILayout.EndArea();
        }

        private void DrawHeaderBar(NetworkSessionManager net)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("DON'T LOSE AGGRO — CO-OP", CoopMenuTheme.Title);
            GUILayout.FlexibleSpace();
            GUILayout.Label(SteamManager.Initialized ? "Steam Online" : "Offline Mode", SteamManager.Initialized ? CoopMenuTheme.BadgeOnline : CoopMenuTheme.Muted);
            GUILayout.Space(6f);
            if (GUILayout.Button("—", CoopMenuTheme.ButtonSecondary, GUILayout.Width(28f), GUILayout.Height(22f))) _panelExpanded = false;
            GUILayout.EndHorizontal();
            GUILayout.Label($"Status: {net.StatusSummary}  [F8 / F9]", CoopMenuTheme.Muted);
        }

        private void DrawNameRow(NetworkSessionManager net)
        {
            GUILayout.Space(3f);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Tank Name:", CoopMenuTheme.Body, GUILayout.Width(76f));
            _nameInput = GUILayout.TextField(_nameInput ?? string.Empty, 24, CoopMenuTheme.TextField, GUILayout.Width(262f));
            if (GUILayout.Button("Apply", CoopMenuTheme.ButtonSecondary, GUILayout.Width(74f), GUILayout.Height(24f))) net.SetLocalDisplayName(_nameInput);
            GUILayout.EndHorizontal();
        }

        private void DrawTabBar()
        {
            GUILayout.BeginHorizontal();
            DrawTabButton(CoopTab.Party, "Party");
            DrawTabButton(CoopTab.Lobbies, "Lobbies");
            DrawTabButton(CoopTab.Friends, "Friends");
            DrawTabButton(CoopTab.DirectUdp, "Direct UDP");
            GUILayout.EndHorizontal();
        }

        private void DrawTabButton(CoopTab tab, string label)
        {
            GUIStyle style = _activeTab == tab ? CoopMenuTheme.TabActive : CoopMenuTheme.TabInactive;
            if (GUILayout.Button(label, style, GUILayout.Height(26f)) && _activeTab != tab)
            {
                _activeTab = tab;
                if (tab == CoopTab.Lobbies && _directory.Lobbies.Count == 0 && !_directory.IsSearchingLobbies)
                    _directory.RefreshLobbies(_lobbySearchFilter);
                else if (tab == CoopTab.Friends)
                    _directory.RefreshFriends();
            }
        }

        private void DrawPartyTab(NetworkSessionManager net)
        {
            if (!net.IsRunning) DrawDisconnectedParty(net);
            else DrawConnectedParty(net);
        }

        private void DrawDisconnectedParty(NetworkSessionManager net)
        {
            GUILayout.BeginVertical(CoopMenuTheme.Card);
            GUILayout.Label("Host Steam Co-op Session", CoopMenuTheme.SectionHeader);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Lobby Visibility:", CoopMenuTheme.Body, GUILayout.Width(112f));
            if (GUILayout.Button(_hostPublicLobby ? "Public (Listed)" : "Friends Only", CoopMenuTheme.ButtonSecondary, GUILayout.Width(145f), GUILayout.Height(24f)))
                _hostPublicLobby = !_hostPublicLobby;
            GUILayout.EndHorizontal();
            GUILayout.Space(6f);
            GUI.enabled = SteamManager.Initialized;
            if (GUILayout.Button("Host Steam Co-op Lobby", CoopMenuTheme.ButtonPrimary, GUILayout.Height(30f)))
            {
                ApplyNameIfChanged(net);
                net.HostSteamLobby(_hostPublicLobby);
            }
            GUI.enabled = true;
            if (!SteamManager.Initialized) GUILayout.Label("Launch via Steam to host or join Steam lobbies.", CoopMenuTheme.Muted);
            GUILayout.EndVertical();

            GUILayout.Space(8f);
            GUILayout.BeginVertical(CoopMenuTheme.Card);
            GUILayout.Label("Join by Steam Lobby Code", CoopMenuTheme.SectionHeader);
            GUILayout.BeginHorizontal();
            _steamLobbyInput = GUILayout.TextField(_steamLobbyInput, CoopMenuTheme.TextField, GUILayout.Width(295f));
            GUI.enabled = SteamManager.Initialized;
            if (GUILayout.Button("Join", CoopMenuTheme.ButtonPrimary, GUILayout.Height(25f)))
            {
                ApplyNameIfChanged(net);
                net.JoinSteamLobby(_steamLobbyInput);
            }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
        }

        private void DrawConnectedParty(NetworkSessionManager net)
        {
            if (!string.IsNullOrEmpty(net.InviteCode))
            {
                GUILayout.BeginVertical(CoopMenuTheme.Card);
                GUILayout.BeginHorizontal();
                GUILayout.Label($"Lobby: {net.InviteCode}", CoopMenuTheme.Muted);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Copy", CoopMenuTheme.ButtonSecondary, GUILayout.Width(58f), GUILayout.Height(22f)))
                    GUIUtility.systemCopyBuffer = net.InviteCode;
                if (net.SupportsSteamInvite && GUILayout.Button("Steam Invite", CoopMenuTheme.ButtonPrimary, GUILayout.Width(104f), GUILayout.Height(22f)))
                    net.OpenSteamInvite();
                GUILayout.EndHorizontal();
                GUILayout.EndVertical();
                GUILayout.Space(4f);
            }

            GUILayout.Label($"Party Tanks ({net.Roster.Count}/4)", CoopMenuTheme.SectionHeader);
            var remoteMgr = RemoteTankManager.Instance;
            foreach (var p in net.Roster)
            {
                int hp = p.CurrentHp, maxHp = p.MaxHp;
                bool isDead = hp <= 0;
                if (p.PlayerId != net.LocalPlayerId && remoteMgr != null && remoteMgr.TryGetAvatar(p.PlayerId, out var av))
                {
                    hp = av.CurrentHp; maxHp = av.MaxHp; isDead = av.IsDead;
                }

                GUILayout.BeginVertical(CoopMenuTheme.Card);
                GUILayout.BeginHorizontal();
                GUILayout.Label($"[{NetworkSessionManager.FormatRoleTag(p.PlayerId)}]", p.PlayerId == 0 ? CoopMenuTheme.BadgeHost : CoopMenuTheme.BadgeClient, GUILayout.Width(60f));
                string me = p.PlayerId == net.LocalPlayerId ? " (You)" : "";
                GUILayout.Label($"{p.DisplayName}{me}  —  {p.ChosenShield}", CoopMenuTheme.Body);
                GUILayout.FlexibleSpace();
                GUILayout.Label($"{hp}/{maxHp}", CoopMenuTheme.Muted);
                GUILayout.EndHorizontal();
                Rect barRect = GUILayoutUtility.GetRect(1f, 5f, GUILayout.ExpandWidth(true));
                CoopMenuTheme.DrawMiniHpBar(barRect, hp, maxHp, isDead);
                GUILayout.EndVertical();
                GUILayout.Space(3f);
            }

            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Disconnect", CoopMenuTheme.ButtonDanger, GUILayout.Height(28f))) net.Disconnect();
        }

        private void DrawCollapsedStrip(NetworkSessionManager net)
        {
            if (!net.IsRunning)
            {
                GUI.Box(new Rect(18f, 18f, 195f, 30f), "Co-op Menu  [F8 / F9]", CoopMenuTheme.CollapsedPanel);
                return;
            }

            float h = 34f + net.Roster.Count * 24f;
            GUILayout.BeginArea(new Rect(18f, 18f, 290f, h), CoopMenuTheme.CollapsedPanel);
            GUILayout.Label($"Co-op ({NetworkSessionManager.FormatRoleTag(net.LocalPlayerId)})  [F8 / F9]", CoopMenuTheme.SectionHeader);
            var remoteMgr = RemoteTankManager.Instance;
            foreach (var p in net.Roster)
            {
                int hp = p.CurrentHp, maxHp = p.MaxHp;
                bool isDead = hp <= 0;
                if (p.PlayerId != net.LocalPlayerId && remoteMgr != null && remoteMgr.TryGetAvatar(p.PlayerId, out var av))
                {
                    hp = av.CurrentHp; maxHp = av.MaxHp; isDead = av.IsDead;
                }
                GUILayout.Label($"[{NetworkSessionManager.FormatRoleTag(p.PlayerId)}] {p.DisplayName} [{p.ChosenShield}] {hp}/{maxHp}", CoopMenuTheme.Muted);
                Rect r = GUILayoutUtility.GetRect(1f, 3f, GUILayout.ExpandWidth(true));
                CoopMenuTheme.DrawMiniHpBar(r, hp, maxHp, isDead);
            }
            GUILayout.EndArea();
        }

        private void ApplyNameIfChanged(NetworkSessionManager net)
        {
            if (_nameInput != null && _nameInput != net.LocalDisplayName) net.SetLocalDisplayName(_nameInput);
        }
    }
}

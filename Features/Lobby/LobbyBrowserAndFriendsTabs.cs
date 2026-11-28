using System;
using System.Collections.Generic;
using DLAMultiplayer.Features.Networking;
using UnityEngine;

namespace DLAMultiplayer.Features.Lobby
{
    internal static class LobbyBrowserAndFriendsTabs
    {
        public static void DrawBrowserTab(
            NetworkSessionManager net,
            SteamDirectoryService dir,
            ref string searchFilter,
            ref Vector2 scroll,
            Action onBeforeJoin)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("Filter:", CoopMenuTheme.Muted, GUILayout.Width(42f));
            searchFilter = GUILayout.TextField(searchFilter ?? string.Empty, 32, CoopMenuTheme.TextField, GUILayout.Width(240f));
            GUI.enabled = !dir.IsSearchingLobbies;
            if (GUILayout.Button(dir.IsSearchingLobbies ? "Searching..." : "Refresh", CoopMenuTheme.ButtonPrimary, GUILayout.Width(115f)))
            {
                dir.RefreshLobbies(searchFilter);
            }
            GUI.enabled = true;
            GUILayout.EndHorizontal();

            GUILayout.Label(dir.LastLobbyStatus, CoopMenuTheme.Muted);
            GUILayout.Space(4f);

            scroll = GUILayout.BeginScrollView(scroll, GUILayout.ExpandHeight(true));
            if (dir.Lobbies.Count == 0)
            {
                GUILayout.BeginVertical(CoopMenuTheme.Card);
                GUILayout.Label("No Steam lobbies listed. Click Refresh or host your own Public lobby in the Party tab.", CoopMenuTheme.Muted);
                GUILayout.EndVertical();
            }
            else
            {
                foreach (var lobby in dir.Lobbies)
                {
                    DrawLobbyCard(net, lobby, onBeforeJoin);
                    GUILayout.Space(4f);
                }
            }
            GUILayout.EndScrollView();
        }

        private static void DrawLobbyCard(NetworkSessionManager net, SteamLobbyEntry lobby, Action onBeforeJoin)
        {
            GUILayout.BeginVertical(CoopMenuTheme.Card);
            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical();
            GUILayout.Label(lobby.HostName, CoopMenuTheme.SectionHeader);
            GUILayout.Label($"{lobby.Visibility}  |  {lobby.SceneName}  |  Tanks {lobby.MemberCount}/{lobby.MaxMembers}", CoopMenuTheme.Muted);
            GUILayout.EndVertical();

            GUILayout.FlexibleSpace();
            bool isCurrent = net.IsRunning && net.CurrentSteamLobbyId == lobby.LobbyId;
            if (isCurrent)
            {
                GUILayout.Label("Joined", CoopMenuTheme.BadgeOnline, GUILayout.Width(68f));
            }
            else
            {
                GUI.enabled = lobby.MemberCount < lobby.MaxMembers;
                if (GUILayout.Button("Join", CoopMenuTheme.ButtonPrimary, GUILayout.Width(72f), GUILayout.Height(28f)))
                {
                    onBeforeJoin?.Invoke();
                    net.JoinSteamLobby(lobby.LobbyId.ToString());
                }
                GUI.enabled = true;
            }
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
        }

        public static void DrawFriendsTab(
            NetworkSessionManager net,
            SteamDirectoryService dir,
            ref bool onlyPlayingDla,
            ref Vector2 scroll,
            Dictionary<ulong, float> invitedUntil,
            Action onBeforeJoin)
        {
            if (!SteamManager.Initialized)
            {
                GUILayout.BeginVertical(CoopMenuTheme.Card);
                GUILayout.Label("Steam API is inactive. Launch the game via Steam to view and invite Steam friends.", CoopMenuTheme.Muted);
                GUILayout.EndVertical();
                return;
            }

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Refresh Friends", CoopMenuTheme.ButtonSecondary, GUILayout.Width(130f)))
            {
                dir.RefreshFriends();
            }
            string filterLabel = onlyPlayingDla ? "Filter: Playing DLA" : "Filter: All Online";
            if (GUILayout.Button(filterLabel, CoopMenuTheme.ButtonSecondary, GUILayout.Width(145f)))
            {
                onlyPlayingDla = !onlyPlayingDla;
            }
            GUILayout.FlexibleSpace();
            GUILayout.Label($"{dir.Friends.Count} online", CoopMenuTheme.Muted);
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            scroll = GUILayout.BeginScrollView(scroll, GUILayout.ExpandHeight(true));

            int shown = 0;
            ulong myLobby = net.CurrentSteamLobbyId;
            float now = Time.unscaledTime;

            foreach (var f in dir.Friends)
            {
                if (onlyPlayingDla && !f.IsPlayingThisGame) continue;
                shown++;
                DrawFriendCard(net, f, myLobby, now, invitedUntil, onBeforeJoin);
                GUILayout.Space(4f);
            }

            if (shown == 0)
            {
                GUILayout.BeginVertical(CoopMenuTheme.Card);
                GUILayout.Label(onlyPlayingDla ? "No Steam friends currently playing Don't Lose Aggro." : "No online Steam friends found.", CoopMenuTheme.Muted);
                GUILayout.EndVertical();
            }

            GUILayout.EndScrollView();
        }

        private static void DrawFriendCard(
            NetworkSessionManager net,
            SteamFriendEntry f,
            ulong myLobby,
            float now,
            Dictionary<ulong, float> invitedUntil,
            Action onBeforeJoin)
        {
            GUILayout.BeginVertical(CoopMenuTheme.Card);
            GUILayout.BeginHorizontal();

            GUILayout.BeginVertical();
            GUILayout.Label(f.DisplayName, CoopMenuTheme.Body);
            if (f.IsPlayingThisGame)
                GUILayout.Label(f.JoinableLobbyId != 0 ? "In Co-op Lobby (DLA)" : "Playing Don't Lose Aggro", CoopMenuTheme.BadgeInGame);
            else if (f.IsInOtherGame)
                GUILayout.Label("In Another Game", CoopMenuTheme.Muted);
            else
                GUILayout.Label(f.PersonaState.ToString().Replace("k_EPersonaState", ""), CoopMenuTheme.BadgeOnline);
            GUILayout.EndVertical();

            GUILayout.FlexibleSpace();

            if (f.JoinableLobbyId != 0 && f.JoinableLobbyId != myLobby)
            {
                if (GUILayout.Button("Join", CoopMenuTheme.ButtonPrimary, GUILayout.Width(64f), GUILayout.Height(26f)))
                {
                    onBeforeJoin?.Invoke();
                    net.JoinSteamLobby(f.JoinableLobbyId.ToString());
                }
            }

            if (myLobby != 0)
            {
                bool recentlyInvited = invitedUntil.TryGetValue(f.SteamId64, out float until) && now < until;
                GUI.enabled = !recentlyInvited;
                if (GUILayout.Button(recentlyInvited ? "Invited" : "Invite", CoopMenuTheme.ButtonSecondary, GUILayout.Width(68f), GUILayout.Height(26f)))
                {
                    if (net.InviteSteamFriend(f.SteamId64)) invitedUntil[f.SteamId64] = now + 5f;
                }
                GUI.enabled = true;
            }

            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
        }

        public static void DrawUdpTab(
            NetworkSessionManager net,
            ref string portInput,
            ref string joinInput,
            Action onBeforeConnect)
        {
            GUILayout.BeginVertical(CoopMenuTheme.Card);
            GUILayout.Label("Host Direct UDP (Local / LAN Testing)", CoopMenuTheme.SectionHeader);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Port:", CoopMenuTheme.Muted, GUILayout.Width(40f));
            portInput = GUILayout.TextField(portInput, 6, CoopMenuTheme.TextField, GUILayout.Width(90f));
            if (GUILayout.Button("Host UDP", CoopMenuTheme.ButtonPrimary, GUILayout.Height(26f)))
            {
                onBeforeConnect?.Invoke();
                net.HostUdp(int.TryParse(portInput, out int p) ? p : 7777);
            }
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();

            GUILayout.Space(6f);

            GUILayout.BeginVertical(CoopMenuTheme.Card);
            GUILayout.Label("Join Direct UDP", CoopMenuTheme.SectionHeader);
            GUILayout.BeginHorizontal();
            joinInput = GUILayout.TextField(joinInput, 32, CoopMenuTheme.TextField, GUILayout.Width(250f));
            if (GUILayout.Button("Join UDP", CoopMenuTheme.ButtonPrimary, GUILayout.Height(26f)))
            {
                onBeforeConnect?.Invoke();
                net.JoinUdp(joinInput);
            }
            GUILayout.EndHorizontal();
            GUILayout.Space(4f);
            GUILayout.Label("Tip: Launch a 2nd game instance and join 127.0.0.1:7777.", CoopMenuTheme.Muted);
            GUILayout.EndVertical();
        }
    }
}

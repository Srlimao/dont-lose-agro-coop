using System;
using System.Collections.Generic;
using Steamworks;

namespace DLAMultiplayer.Features.Lobby
{
    public struct SteamLobbyEntry
    {
        public ulong LobbyId;
        public string HostName;
        public int MemberCount;
        public int MaxMembers;
        public string Visibility;
        public string SceneName;
    }

    public struct SteamFriendEntry
    {
        public ulong SteamId64;
        public string DisplayName;
        public EPersonaState PersonaState;
        public bool IsPlayingThisGame;
        public bool IsInOtherGame;
        public ulong JoinableLobbyId;
    }

    public sealed class SteamDirectoryService
    {
        public readonly List<SteamLobbyEntry> Lobbies = new List<SteamLobbyEntry>();
        public readonly List<SteamFriendEntry> Friends = new List<SteamFriendEntry>();

        public bool IsSearchingLobbies { get; private set; }
        public string LastLobbyStatus { get; private set; } = "Click Refresh to search";

        private CallResult<LobbyMatchList_t> _crLobbyList;
        private string _pendingNameFilter = string.Empty;

        public void RefreshLobbies(string nameFilter = "")
        {
            if (!SteamManager.Initialized)
            {
                Lobbies.Clear();
                LastLobbyStatus = "Launch via Steam to browse lobbies.";
                return;
            }

            if (_crLobbyList == null)
            {
                _crLobbyList = CallResult<LobbyMatchList_t>.Create(OnLobbyListReceived);
            }

            _pendingNameFilter = nameFilter?.Trim() ?? string.Empty;
            IsSearchingLobbies = true;
            LastLobbyStatus = "Searching Steam lobbies...";

            SteamMatchmaking.AddRequestLobbyListStringFilter("dla_mp_ver", "1", ELobbyComparison.k_ELobbyComparisonEqual);
            SteamMatchmaking.AddRequestLobbyListDistanceFilter(ELobbyDistanceFilter.k_ELobbyDistanceFilterWorldwide);
            SteamMatchmaking.AddRequestLobbyListResultCountFilter(30);
            _crLobbyList.Set(SteamMatchmaking.RequestLobbyList());
        }

        private void OnLobbyListReceived(LobbyMatchList_t data, bool ioFailure)
        {
            IsSearchingLobbies = false;
            Lobbies.Clear();

            if (ioFailure)
            {
                LastLobbyStatus = "Steam lobby search failed (IO error).";
                return;
            }

            for (int i = 0; i < data.m_nLobbiesMatching; i++)
            {
                CSteamID id = SteamMatchmaking.GetLobbyByIndex(i);
                string hostName = SteamMatchmaking.GetLobbyData(id, "dla_host_name");
                if (string.IsNullOrEmpty(hostName))
                {
                    hostName = "Co-op Lobby";
                    SteamMatchmaking.RequestLobbyData(id);
                }

                if (!string.IsNullOrEmpty(_pendingNameFilter) &&
                    hostName.IndexOf(_pendingNameFilter, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                string vis = SteamMatchmaking.GetLobbyData(id, "dla_lobby_vis");
                string scene = SteamMatchmaking.GetLobbyData(id, "dla_scene");
                int members = SteamMatchmaking.GetNumLobbyMembers(id);
                int max = SteamMatchmaking.GetLobbyMemberLimit(id);

                Lobbies.Add(new SteamLobbyEntry
                {
                    LobbyId = (ulong)id,
                    HostName = hostName,
                    MemberCount = members,
                    MaxMembers = max > 0 ? max : 4,
                    Visibility = string.IsNullOrEmpty(vis) ? "Public" : vis,
                    SceneName = string.IsNullOrEmpty(scene) ? "Lobby" : scene
                });
            }

            LastLobbyStatus = Lobbies.Count == 0
                ? "No open lobbies found."
                : $"Found {Lobbies.Count} lobby(s).";
        }

        public void RefreshFriends()
        {
            Friends.Clear();
            if (!SteamManager.Initialized) return;

            AppId_t myApp = SteamUtils.GetAppID();
            int count = SteamFriends.GetFriendCount(EFriendFlags.k_EFriendFlagImmediate);
            for (int i = 0; i < count; i++)
            {
                CSteamID fid = SteamFriends.GetFriendByIndex(i, EFriendFlags.k_EFriendFlagImmediate);
                EPersonaState state = SteamFriends.GetFriendPersonaState(fid);
                if (state == EPersonaState.k_EPersonaStateOffline) continue;

                bool playingThis = false;
                bool inOther = false;
                ulong joinLobby = 0UL;

                if (SteamFriends.GetFriendGamePlayed(fid, out FriendGameInfo_t info) && info.m_gameID.IsValid())
                {
                    playingThis = info.m_gameID.AppID() == myApp;
                    inOther = !playingThis;
                    if (playingThis && info.m_steamIDLobby.IsValid() && info.m_steamIDLobby != CSteamID.Nil)
                    {
                        joinLobby = (ulong)info.m_steamIDLobby;
                    }
                }

                Friends.Add(new SteamFriendEntry
                {
                    SteamId64 = (ulong)fid,
                    DisplayName = SteamFriends.GetFriendPersonaName(fid),
                    PersonaState = state,
                    IsPlayingThisGame = playingThis,
                    IsInOtherGame = inOther,
                    JoinableLobbyId = joinLobby
                });
            }

            Friends.Sort((a, b) =>
            {
                int aj = a.JoinableLobbyId != 0 ? 0 : 1;
                int bj = b.JoinableLobbyId != 0 ? 0 : 1;
                if (aj != bj) return aj.CompareTo(bj);

                int ap = a.IsPlayingThisGame ? 0 : (a.IsInOtherGame ? 1 : 2);
                int bp = b.IsPlayingThisGame ? 0 : (b.IsInOtherGame ? 1 : 2);
                if (ap != bp) return ap.CompareTo(bp);

                return string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
            });
        }
    }
}

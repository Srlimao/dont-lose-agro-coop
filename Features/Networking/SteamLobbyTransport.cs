using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using DLAMultiplayer.PluginBootstrap;
using Steamworks;
using UnityEngine.SceneManagement;

namespace DLAMultiplayer.Features.Networking
{
    public sealed class SteamLobbyTransport : INetworkTransport
    {
        private const int Channel = 0;
        private const int k_nSteamNetworkingSend_Unreliable = 0;
        private const int k_nSteamNetworkingSend_Reliable = 8;

        private readonly IntPtr[] _msgBuffer = new IntPtr[64];
        private readonly HashSet<ulong> _knownMembers = new HashSet<ulong>();
        private readonly Queue<TransportPeerEvent> _pendingEvents = new Queue<TransportPeerEvent>();

        private CallResult<LobbyCreated_t> _crLobbyCreated;
        private CallResult<LobbyEnter_t> _crLobbyEntered;
        private Callback<LobbyEnter_t> _cbEntered;
        private Callback<GameLobbyJoinRequested_t> _cbJoinReq;
        private Callback<LobbyChatUpdate_t> _cbChatUpdate;
        private Callback<SteamNetworkingMessagesSessionRequest_t> _cbSessionReq;

        private CSteamID _lobbyId = CSteamID.Nil;
        private CSteamID _hostSteamId = CSteamID.Nil;
        private ulong _localSteamId;
        private ulong _enteredLobbyHandled;

        public bool IsRunning { get; private set; }
        public bool IsHost { get; private set; }
        public bool NextLobbyIsPublic { get; set; } = true;
        public ulong CurrentLobbyIdRaw => _lobbyId != CSteamID.Nil ? (ulong)_lobbyId : 0UL;
        public string StatusSummary { get; private set; } = "Steam Idle";
        public string InviteCode => _lobbyId != CSteamID.Nil ? ((ulong)_lobbyId).ToString() : string.Empty;
        public bool SupportsSteamInviteOverlay => _lobbyId != CSteamID.Nil && SteamManager.Initialized;

        public bool StartHost(int maxMembers)
        {
            if (!EnsureSteamReady()) return false;
            ResetSession(keepStatus: false);
            EnsureCallbacks();
            _localSteamId = (ulong)SteamUser.GetSteamID();
            IsRunning = true;
            IsHost = true;
            StatusSummary = "Creating Steam Lobby...";
            ELobbyType vis = NextLobbyIsPublic ? ELobbyType.k_ELobbyTypePublic : ELobbyType.k_ELobbyTypeFriendsOnly;
            SteamAPICall_t call = SteamMatchmaking.CreateLobby(vis, Math.Clamp(maxMembers, 2, 4));
            _crLobbyCreated.Set(call);
            DLAMultiplayerPlugin.Log?.LogInfo("Requested SteamMatchmaking.CreateLobby...");
            return true;
        }

        public bool Connect(string lobbyIdText)
        {
            if (!EnsureSteamReady()) return false;
            if (!ulong.TryParse(lobbyIdText?.Trim(), out ulong rawId) || rawId == 0)
            {
                StatusSummary = "Invalid Steam Lobby ID";
                return false;
            }
            ResetSession(keepStatus: false);
            EnsureCallbacks();
            _localSteamId = (ulong)SteamUser.GetSteamID();
            IsRunning = true;
            IsHost = false;
            StatusSummary = $"Joining Steam Lobby {rawId}...";
            SteamAPICall_t call = SteamMatchmaking.JoinLobby(new CSteamID(rawId));
            _crLobbyEntered.Set(call);
            return true;
        }

        public void OpenInviteOverlay()
        {
            if (SupportsSteamInviteOverlay) SteamFriends.ActivateGameOverlayInviteDialog(_lobbyId);
        }

        public bool InviteFriend(ulong friendSteamId64)
        {
            if (_lobbyId == CSteamID.Nil || !SteamManager.Initialized || friendSteamId64 == 0) return false;
            return SteamMatchmaking.InviteUserToLobby(_lobbyId, new CSteamID(friendSteamId64));
        }

        public void UpdateHostLobbyName(string name)
        {
            if (IsRunning && IsHost && _lobbyId != CSteamID.Nil && SteamManager.Initialized && !string.IsNullOrWhiteSpace(name))
                SteamMatchmaking.SetLobbyData(_lobbyId, "dla_host_name", name);
        }

        public void Shutdown() => ResetSession(keepStatus: false);

        private void ResetSession(bool keepStatus)
        {
            if (_lobbyId != CSteamID.Nil && SteamManager.Initialized)
            {
                foreach (ulong member in _knownMembers)
                {
                    var id = new SteamNetworkingIdentity();
                    id.SetSteamID64(member);
                    SteamNetworkingMessages.CloseSessionWithUser(ref id);
                }
                SteamFriends.ClearRichPresence();
                SteamMatchmaking.LeaveLobby(_lobbyId);
            }
            _lobbyId = CSteamID.Nil;
            _hostSteamId = CSteamID.Nil;
            _enteredLobbyHandled = 0;
            _knownMembers.Clear();
            _pendingEvents.Clear();
            IsRunning = false;
            IsHost = false;
            if (!keepStatus) StatusSummary = "Steam Idle";
        }

        public void Send(string peerKey, byte[] data, bool reliable)
        {
            if (!IsRunning || !SteamManager.Initialized || data == null || data.Length == 0) return;
            if (!ulong.TryParse(peerKey, out ulong steamId) || steamId == 0) return;

            var identity = new SteamNetworkingIdentity();
            identity.SetSteamID64(steamId);
            int flags = reliable ? k_nSteamNetworkingSend_Reliable : k_nSteamNetworkingSend_Unreliable;

            GCHandle handle = GCHandle.Alloc(data, GCHandleType.Pinned);
            try
            {
                SteamNetworkingMessages.SendMessageToUser(ref identity, handle.AddrOfPinnedObject(), (uint)data.Length, flags, Channel);
            }
            finally { handle.Free(); }
        }

        public void Broadcast(byte[] data, bool reliable)
        {
            foreach (ulong member in _knownMembers) Send(member.ToString(), data, reliable);
        }

        public void Poll(Queue<TransportPeerEvent> peerEvents, Queue<TransportPacket> packets)
        {
            if (!IsRunning || !SteamManager.Initialized) return;
            while (_pendingEvents.Count > 0) peerEvents.Enqueue(_pendingEvents.Dequeue());

            int received = SteamNetworkingMessages.ReceiveMessagesOnChannel(Channel, _msgBuffer, _msgBuffer.Length);
            for (int i = 0; i < received; i++)
            {
                IntPtr ptr = _msgBuffer[i];
                if (ptr == IntPtr.Zero) continue;
                try
                {
                    var msg = SteamNetworkingMessage_t.FromIntPtr(ptr);
                    if (msg.m_cbSize > 0 && msg.m_pData != IntPtr.Zero)
                    {
                        byte[] payload = new byte[msg.m_cbSize];
                        Marshal.Copy(msg.m_pData, payload, 0, msg.m_cbSize);
                        ulong sender = msg.m_identityPeer.GetSteamID64();
                        bool rel = (msg.m_nFlags & k_nSteamNetworkingSend_Reliable) != 0;
                        packets.Enqueue(new TransportPacket(sender.ToString(), payload, rel));
                    }
                }
                finally { SteamNetworkingMessage_t.Release(ptr); }
            }
        }

        private bool EnsureSteamReady()
        {
            if (SteamManager.Initialized) return true;
            StatusSummary = "Steam API inactive (launch game via Steam)";
            DLAMultiplayerPlugin.Log?.LogWarning("Steam lobby requested while SteamManager.Initialized == false.");
            return false;
        }

        private void EnsureCallbacks()
        {
            if (_crLobbyCreated != null) return;
            _crLobbyCreated = CallResult<LobbyCreated_t>.Create(OnLobbyCreatedCallResult);
            _crLobbyEntered = CallResult<LobbyEnter_t>.Create(OnLobbyEnteredCallResult);
            _cbEntered = Callback<LobbyEnter_t>.Create(OnLobbyEntered);
            _cbJoinReq = Callback<GameLobbyJoinRequested_t>.Create(OnJoinRequested);
            _cbChatUpdate = Callback<LobbyChatUpdate_t>.Create(OnLobbyChatUpdate);
            _cbSessionReq = Callback<SteamNetworkingMessagesSessionRequest_t>.Create(OnSessionRequest);
        }

        private void OnLobbyCreatedCallResult(LobbyCreated_t data, bool ioFailure)
        {
            if (!IsRunning || !IsHost) return;
            if (ioFailure || data.m_eResult != EResult.k_EResultOK)
            {
                string err = ioFailure ? "IO Failure" : data.m_eResult.ToString();
                DLAMultiplayerPlugin.Log?.LogWarning($"Steam CreateLobby failed: {err}");
                StatusSummary = $"Steam Lobby failed: {err}";
                ResetSession(keepStatus: true);
                return;
            }
            _lobbyId = new CSteamID(data.m_ulSteamIDLobby);
            _hostSteamId = SteamUser.GetSteamID();
            string hostName = NetworkSessionManager.Instance?.LocalDisplayName;
            if (string.IsNullOrWhiteSpace(hostName)) hostName = SteamFriends.GetPersonaName();
            SteamMatchmaking.SetLobbyData(_lobbyId, "dla_mp_ver", "1");
            SteamMatchmaking.SetLobbyData(_lobbyId, "dla_host_name", hostName);
            SteamMatchmaking.SetLobbyData(_lobbyId, "dla_lobby_vis", NextLobbyIsPublic ? "Public" : "Friends");
            SteamMatchmaking.SetLobbyData(_lobbyId, "dla_scene", SceneManager.GetActiveScene().name);
            SteamFriends.SetRichPresence("connect", $"+connect_lobby {(ulong)_lobbyId}");
            SteamFriends.SetRichPresence("status", "Hosting Co-op Lobby");
            StatusSummary = $"Steam Lobby Ready ({(ulong)_lobbyId})";
            DLAMultiplayerPlugin.Log?.LogInfo(StatusSummary);
        }

        private void OnLobbyEnteredCallResult(LobbyEnter_t data, bool ioFailure)
        {
            if (!IsRunning) return;
            if (ioFailure)
            {
                StatusSummary = "Steam Join failed (IO Failure)";
                ResetSession(keepStatus: true);
                return;
            }
            OnLobbyEntered(data);
        }

        private void OnLobbyEntered(LobbyEnter_t data)
        {
            if (!IsRunning || _enteredLobbyHandled == data.m_ulSteamIDLobby) return;
            _enteredLobbyHandled = data.m_ulSteamIDLobby;
            _lobbyId = new CSteamID(data.m_ulSteamIDLobby);
            _hostSteamId = SteamMatchmaking.GetLobbyOwner(_lobbyId);
            if (!IsHost)
            {
                ulong hostId = (ulong)_hostSteamId;
                _knownMembers.Add(hostId);
                string name = SteamFriends.GetFriendPersonaName(_hostSteamId);
                SteamFriends.SetRichPresence("connect", $"+connect_lobby {(ulong)_lobbyId}");
                SteamFriends.SetRichPresence("status", "In Co-op Party");
                StatusSummary = $"Joined Steam Lobby ({(ulong)_lobbyId})";
                _pendingEvents.Enqueue(new TransportPeerEvent(TransportPeerEventKind.Connected, hostId.ToString(), name));
            }
        }

        private void OnJoinRequested(GameLobbyJoinRequested_t data)
        {
            DLAMultiplayerPlugin.Log?.LogInfo($"Steam lobby invite accepted: {(ulong)data.m_steamIDLobby}");
            NetworkSessionManager.Instance?.JoinSteamLobby(((ulong)data.m_steamIDLobby).ToString());
        }

        private void OnLobbyChatUpdate(LobbyChatUpdate_t data)
        {
            if (!IsRunning || data.m_ulSteamIDLobby != (ulong)_lobbyId) return;
            ulong userId = data.m_ulSteamIDUserChanged;
            if (userId == _localSteamId) return;

            uint change = data.m_rgfChatMemberStateChange;
            bool entered = (change & (uint)EChatMemberStateChange.k_EChatMemberStateChangeEntered) != 0;
            bool left = (change & (uint)(EChatMemberStateChange.k_EChatMemberStateChangeLeft |
                                         EChatMemberStateChange.k_EChatMemberStateChangeDisconnected |
                                         EChatMemberStateChange.k_EChatMemberStateChangeKicked |
                                         EChatMemberStateChange.k_EChatMemberStateChangeBanned)) != 0;

            if (entered && IsHost && _knownMembers.Add(userId))
            {
                string name = SteamFriends.GetFriendPersonaName(new CSteamID(userId));
                _pendingEvents.Enqueue(new TransportPeerEvent(TransportPeerEventKind.Connected, userId.ToString(), name));
            }
            else if (left && _knownMembers.Remove(userId))
            {
                _pendingEvents.Enqueue(new TransportPeerEvent(TransportPeerEventKind.Disconnected, userId.ToString(), userId.ToString()));
            }
        }

        private void OnSessionRequest(SteamNetworkingMessagesSessionRequest_t req)
        {
            if (!IsRunning) return;
            ulong sender = req.m_identityRemote.GetSteamID64();
            if (IsHost || sender == (ulong)_hostSteamId)
            {
                _knownMembers.Add(sender);
                SteamNetworkingMessages.AcceptSessionWithUser(ref req.m_identityRemote);
            }
        }
    }
}

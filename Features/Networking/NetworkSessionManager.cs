using System;
using System.Collections.Generic;
using System.IO;
using DLAMultiplayer.PluginBootstrap;
using UnityEngine;

namespace DLAMultiplayer.Features.Networking
{
    public sealed class NetworkSessionManager : MonoBehaviour
    {
        public static NetworkSessionManager Instance { get; private set; }
        public static bool IsMultiplayerActive => Instance != null && Instance.IsConnectedSession;
        public static string FormatRoleTag(byte playerId) => NetworkNameFormatter.FormatRoleTag(playerId);

        private readonly Queue<TransportPeerEvent> _peerEvents = new Queue<TransportPeerEvent>();
        private readonly Queue<TransportPacket> _packets = new Queue<TransportPacket>();
        private readonly List<RosterPeerInfo> _roster = new List<RosterPeerInfo>();
        private readonly Dictionary<string, byte> _peerKeyToPlayerId = new Dictionary<string, byte>();

        private INetworkTransport _transport;
        private readonly UdpLoopbackTransport _udpTransport = new UdpLoopbackTransport();
        private readonly SteamLobbyTransport _steamTransport = new SteamLobbyTransport();

        private bool _hasReceivedWelcome;
        private string _lastStatusMessage = "Offline";

        public bool IsRunning => _transport != null && _transport.IsRunning;
        public bool IsHost => _transport != null && _transport.IsHost;
        public bool IsConnectedSession => IsRunning && (IsHost ? _roster.Count > 1 : _hasReceivedWelcome);
        public byte LocalPlayerId { get; private set; }
        public string LocalDisplayName { get; private set; }
        public IReadOnlyList<RosterPeerInfo> Roster => _roster;
        public string StatusSummary => _transport != null ? _transport.StatusSummary : _lastStatusMessage;
        public string InviteCode => _transport?.InviteCode ?? string.Empty;
        public ulong CurrentSteamLobbyId => _transport == _steamTransport ? _steamTransport.CurrentLobbyIdRaw : 0UL;
        public bool SupportsSteamInvite => _transport != null && _transport.SupportsSteamInviteOverlay;

        public event Action OnRosterChanged;
        public event Action<byte> OnPeerDisconnected;
        public event Action<SceneTransitionPacket> OnSceneTransitionReceived;
        public event Action<byte, int> OnSceneLoadedAckReceived;
        public event Action<TankTransformAnimPacket> OnTankTickReceived;
        public event Action<TankCombatActionPacket> OnTankCombatActionReceived;
        public event Action<EnemySpawnPacket> OnEnemySpawnReceived;
        public event Action<List<EnemyStateItem>> OnEnemyBatchReceived;
        public event Action<uint> OnEnemyDeathReceived;
        public event Action<EnemyAttackTankPacket> OnEnemyAttackTankReceived;
        public event Action<List<CompanionStateItem>> OnCompanionBatchReceived;
        public event Action<uint, int> OnGroupLevelUpStartReceived;
        public event Action<uint, byte, string> OnPlayerUpgradeReadyReceived;
        public event Action<uint> OnGroupLevelUpReleaseReceived;
        public event Action<PacketType, string, BinaryReader> OnCustomPacketReceived;

        private void Awake()
        {
            Instance = this;
            string saved = DLAMultiplayerPlugin.PlayerNameConfig?.Value?.Trim();
            if (!string.IsNullOrWhiteSpace(saved)) LocalDisplayName = NetworkNameFormatter.ClampName(saved);
            else LocalDisplayName = NetworkNameFormatter.ResolveDefaultName();
        }

        private void OnDestroy() { Disconnect(); if (Instance == this) Instance = null; }

        public bool HostUdp(int port = 7777) => StartWithTransport(_udpTransport, isHost: true, port.ToString());
        public bool JoinUdp(string address) => StartWithTransport(_udpTransport, isHost: false, address);
        public bool HostSteamLobby(bool isPublic = true) { _steamTransport.NextLobbyIsPublic = isPublic; return StartWithTransport(_steamTransport, isHost: true, "4"); }
        public bool JoinSteamLobby(string lobbyId) => StartWithTransport(_steamTransport, isHost: false, lobbyId);
        public void OpenSteamInvite() => _transport?.OpenInviteOverlay();
        public bool InviteSteamFriend(ulong steamId64) => _transport == _steamTransport && _steamTransport.InviteFriend(steamId64);

        public void SetLocalDisplayName(string newName)
        {
            string clean = NetworkNameFormatter.ClampName(newName);
            if (string.IsNullOrWhiteSpace(clean)) clean = NetworkNameFormatter.ResolveDefaultName();
            LocalDisplayName = clean;
            if (DLAMultiplayerPlugin.PlayerNameConfig != null)
            {
                DLAMultiplayerPlugin.PlayerNameConfig.Value = clean;
                DLAMultiplayerPlugin.Instance?.Config.Save();
            }

            if (!IsRunning) return;
            var shield = GameManager.TryGetObject<GameSettingsProvider>()?.GetChosenShield() ?? ShieldType.Crusader;
            if (IsHost)
            {
                UpdateRosterEntry(0, clean, shield);
                if (_transport == _steamTransport) _steamTransport.UpdateHostLobbyName(clean);
                BroadcastRoster();
            }
            else
            {
                byte[] pkt = PacketBinarySerializer.Build(PacketType.ClientLobbyUpdate, bw => { bw.Write(clean); bw.Write((byte)shield); });
                SendToHost(pkt, reliable: true);
            }
        }

        public void Disconnect()
        {
            _transport?.Shutdown();
            _transport = null;
            _lastStatusMessage = "Offline";
            _roster.Clear();
            _peerKeyToPlayerId.Clear();
            _hasReceivedWelcome = false;
            LocalPlayerId = 0;
            OnRosterChanged?.Invoke();
        }

        public void SendToHost(byte[] data, bool reliable) { if (IsRunning && !IsHost) _transport.Broadcast(data, reliable); }

        public void SendToPeer(byte playerId, byte[] data, bool reliable)
        {
            if (!IsRunning) return;
            foreach (var p in _roster)
            {
                if (p.PlayerId == playerId && !string.IsNullOrEmpty(p.PeerKey)) { _transport.Send(p.PeerKey, data, reliable); return; }
            }
        }

        private void RelayToOtherPeers(string senderPeerKey, byte[] payload, bool reliable)
        {
            if (!IsRunning || !IsHost || payload == null) return;
            foreach (var p in _roster)
                if (!string.IsNullOrEmpty(p.PeerKey) && p.PeerKey != "HOST" && p.PeerKey != senderPeerKey)
                    _transport.Send(p.PeerKey, payload, reliable);
        }

        public void Broadcast(byte[] data, bool reliable) { if (IsRunning) _transport.Broadcast(data, reliable); }

        public void UpdateLocalVitalStats(ShieldType shield, int hp, int maxHp)
        {
            for (int i = 0; i < _roster.Count; i++)
            {
                if (_roster[i].PlayerId != LocalPlayerId) continue;
                var info = _roster[i];
                info.ChosenShield = shield;
                info.CurrentHp = hp;
                info.MaxHp = maxHp;
                _roster[i] = info;
                break;
            }
        }

        private bool StartWithTransport(INetworkTransport transport, bool isHost, string arg)
        {
            Disconnect();
            _transport = transport;
            bool ok = isHost ? _transport.StartHost(int.TryParse(arg, out int n) ? n : 7777) : _transport.Connect(arg);
            if (!ok)
            {
                _lastStatusMessage = transport.StatusSummary;
                _transport = null;
                return false;
            }

            if (isHost)
            {
                LocalPlayerId = 0;
                _roster.Add(new RosterPeerInfo
                {
                    PlayerId = 0, PeerKey = "HOST", DisplayName = LocalDisplayName,
                    ChosenShield = GameManager.TryGetObject<GameSettingsProvider>()?.GetChosenShield() ?? ShieldType.Crusader,
                    CurrentHp = 100, MaxHp = 100
                });
                OnRosterChanged?.Invoke();
            }
            return true;
        }

        private void Update()
        {
            if (_transport == null || !_transport.IsRunning) return;
            _transport.Poll(_peerEvents, _packets);
            if (!_transport.IsRunning)
            {
                _lastStatusMessage = _transport.StatusSummary;
                _transport = null;
                return;
            }
            while (_peerEvents.Count > 0) HandlePeerEvent(_peerEvents.Dequeue());
            while (_packets.Count > 0) HandlePacket(_packets.Dequeue());
        }

        private void HandlePeerEvent(TransportPeerEvent evt)
        {
            if (evt.Kind == TransportPeerEventKind.Connected) { if (!IsHost) SendClientHello(evt.PeerKey); return; }
            if (!IsHost) { Disconnect(); return; }
            if (_peerKeyToPlayerId.TryGetValue(evt.PeerKey, out byte playerId))
            {
                _peerKeyToPlayerId.Remove(evt.PeerKey);
                _roster.RemoveAll(r => r.PlayerId == playerId);
                OnPeerDisconnected?.Invoke(playerId);
                BroadcastRoster();
            }
        }

        private void SendClientHello(string peerKey)
        {
            var shield = GameManager.TryGetObject<GameSettingsProvider>()?.GetChosenShield() ?? ShieldType.Crusader;
            byte[] pkt = PacketBinarySerializer.Build(PacketType.HandshakeHello, bw => { bw.Write(LocalDisplayName); bw.Write((byte)shield); });
            _transport.Send(peerKey, pkt, reliable: true);
        }

        private void HandlePacket(TransportPacket pkt)
        {
            PacketType type = PacketBinarySerializer.ReadType(pkt.Payload, out var br, out var ms);
            using (ms) using (br)
            {
                switch (type)
                {
                    case PacketType.HandshakeHello: HandleHello(pkt.PeerKey, br); break;
                    case PacketType.HandshakeWelcome: LocalPlayerId = br.ReadByte(); _hasReceivedWelcome = true; break;
                    case PacketType.LobbyRosterSync:
                        _roster.Clear();
                        _roster.AddRange(PacketBinarySerializer.ReadRosterSync(br));
                        OnRosterChanged?.Invoke();
                        break;
                    case PacketType.ClientLobbyUpdate: HandleClientLobbyUpdate(pkt.PeerKey, br); break;
                    case PacketType.SceneTransitionCommand: OnSceneTransitionReceived?.Invoke(PacketBinarySerializer.ReadSceneTransition(br)); break;
                    case PacketType.SceneLoadedAck: OnSceneLoadedAckReceived?.Invoke(br.ReadByte(), br.ReadInt32()); break;
                    case PacketType.TankTransformAnimTick:
                        OnTankTickReceived?.Invoke(PacketBinarySerializer.ReadTankTick(br));
                        if (IsHost) RelayToOtherPeers(pkt.PeerKey, pkt.Payload, reliable: false);
                        break;
                    case PacketType.TankCombatAction: OnTankCombatActionReceived?.Invoke(PacketBinarySerializer.ReadCombatAction(br)); break;
                    case PacketType.EnemySpawnSnapshot: OnEnemySpawnReceived?.Invoke(PacketBinarySerializer.ReadEnemySpawn(br)); break;
                    case PacketType.EnemyBatchStateTick: OnEnemyBatchReceived?.Invoke(PacketBinarySerializer.ReadEnemyBatch(br)); break;
                    case PacketType.EnemyDeathNotice: OnEnemyDeathReceived?.Invoke(br.ReadUInt32()); break;
                    case PacketType.EnemyAttackTank: OnEnemyAttackTankReceived?.Invoke(PacketBinarySerializerExtra.ReadEnemyAttack(br)); break;
                    case PacketType.CompanionStateTick:
                        OnCompanionBatchReceived?.Invoke(PacketBinarySerializerExtra.ReadCompanionBatch(br));
                        if (IsHost) RelayToOtherPeers(pkt.PeerKey, pkt.Payload, reliable: false);
                        break;
                    case PacketType.GroupLevelUpStart: OnGroupLevelUpStartReceived?.Invoke(br.ReadUInt32(), br.ReadInt32()); break;
                    case PacketType.PlayerUpgradeReady: OnPlayerUpgradeReadyReceived?.Invoke(br.ReadUInt32(), br.ReadByte(), br.ReadString()); break;
                    case PacketType.GroupLevelUpRelease: OnGroupLevelUpReleaseReceived?.Invoke(br.ReadUInt32()); break;
                    default: OnCustomPacketReceived?.Invoke(type, pkt.PeerKey, br); break;
                }
            }
        }

        private void HandleHello(string peerKey, BinaryReader br)
        {
            if (!IsHost) return;
            string name = NetworkNameFormatter.ClampName(br.ReadString());
            var shield = (ShieldType)br.ReadByte();
            if (!_peerKeyToPlayerId.TryGetValue(peerKey, out byte assignedId))
            {
                assignedId = FindFreePlayerId();
                if (assignedId == 255) return;
                _peerKeyToPlayerId[peerKey] = assignedId;
                _roster.Add(new RosterPeerInfo
                {
                    PlayerId = assignedId, PeerKey = peerKey,
                    DisplayName = string.IsNullOrWhiteSpace(name) ? $"Tank {assignedId + 1}" : name,
                    ChosenShield = shield, CurrentHp = 100, MaxHp = 100
                });
            }
            byte[] welcome = PacketBinarySerializer.Build(PacketType.HandshakeWelcome, w => w.Write(assignedId));
            _transport.Send(peerKey, welcome, reliable: true);
            BroadcastRoster();
        }

        private void HandleClientLobbyUpdate(string peerKey, BinaryReader br)
        {
            if (!IsHost) return;
            string name = NetworkNameFormatter.ClampName(br.ReadString());
            var shield = (ShieldType)br.ReadByte();
            if (_peerKeyToPlayerId.TryGetValue(peerKey, out byte id))
            {
                UpdateRosterEntry(id, string.IsNullOrWhiteSpace(name) ? $"Tank {id + 1}" : name, shield);
                BroadcastRoster();
            }
        }

        private void UpdateRosterEntry(byte playerId, string name, ShieldType shield)
        {
            for (int i = 0; i < _roster.Count; i++)
            {
                if (_roster[i].PlayerId != playerId) continue;
                var info = _roster[i];
                info.DisplayName = name;
                info.ChosenShield = shield;
                _roster[i] = info;
                break;
            }
        }

        private void BroadcastRoster() { _transport?.Broadcast(PacketBinarySerializer.WriteRosterSync(_roster), reliable: true); OnRosterChanged?.Invoke(); }

        private byte FindFreePlayerId()
        {
            for (byte id = 1; id < 4; id++) if (!_roster.Exists(r => r.PlayerId == id)) return id;
            return 255;
        }
    }
}

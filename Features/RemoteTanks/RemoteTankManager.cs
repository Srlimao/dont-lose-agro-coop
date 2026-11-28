using System.Collections.Generic;
using DLAMultiplayer.Features.Networking;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DLAMultiplayer.Features.RemoteTanks
{
    public sealed class RemoteTankManager : MonoBehaviour
    {
        public static RemoteTankManager Instance { get; private set; }

        private readonly Dictionary<byte, RemoteTankAvatar> _avatars = new Dictionary<byte, RemoteTankAvatar>();
        private readonly Dictionary<byte, TankTransformAnimPacket> _latestTicks = new Dictionary<byte, TankTransformAnimPacket>();

        public IReadOnlyDictionary<byte, RemoteTankAvatar> Avatars => _avatars;

        private void Awake()
        {
            Instance = this;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void Start()
        {
            var net = NetworkSessionManager.Instance;
            if (net == null) return;
            net.OnRosterChanged += SyncAvatarsWithRoster;
            net.OnTankTickReceived += HandleTankTick;
            net.OnPeerDisconnected += HandlePeerDisconnected;
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            var net = NetworkSessionManager.Instance;
            if (net != null)
            {
                net.OnRosterChanged -= SyncAvatarsWithRoster;
                net.OnTankTickReceived -= HandleTankTick;
                net.OnPeerDisconnected -= HandlePeerDisconnected;
            }
            if (Instance == this) Instance = null;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            ClearAllAvatars();
        }

        private void Update()
        {
            if (!NetworkSessionManager.IsMultiplayerActive)
            {
                if (_avatars.Count > 0) ClearAllAvatars();
                return;
            }
            if (SceneManager.GetActiveScene().buildIndex == (int)SceneIndices.MainMenu) return;
            if (GameManager.TryGetObject<PlayerTransform>() == null) return;

            SyncAvatarsWithRoster();
        }

        public bool TryGetAvatar(byte playerId, out RemoteTankAvatar avatar) => _avatars.TryGetValue(playerId, out avatar);

        public Transform GetTankTransform(byte playerId)
        {
            var net = NetworkSessionManager.Instance;
            if (net != null && playerId == net.LocalPlayerId)
            {
                return GameManager.TryGetObject<PlayerTransform>()?.Transform;
            }
            return _avatars.TryGetValue(playerId, out var avatar) ? avatar.transform : null;
        }

        public bool IsTankAlive(byte playerId)
        {
            var net = NetworkSessionManager.Instance;
            if (net != null && playerId == net.LocalPlayerId)
            {
                var hp = GameManager.TryGetObject<PlayerHealthManager>();
                return hp != null && hp.CurrentHealth > 0;
            }
            return _avatars.TryGetValue(playerId, out var avatar) && !avatar.IsDead;
        }

        private void SyncAvatarsWithRoster()
        {
            var net = NetworkSessionManager.Instance;
            if (net == null || !net.IsConnectedSession) return;
            if (SceneManager.GetActiveScene().buildIndex == (int)SceneIndices.MainMenu) return;
            if (GameManager.TryGetObject<PlayerTransform>() == null) return;

            var activeIds = new HashSet<byte>();
            foreach (var p in net.Roster)
            {
                if (p.PlayerId == net.LocalPlayerId) continue;
                activeIds.Add(p.PlayerId);

                if (!_avatars.TryGetValue(p.PlayerId, out var avatar) || avatar == null)
                {
                    avatar = RemoteTankAvatarFactory.Create(p.PlayerId, p.DisplayName, p.ChosenShield);
                    if (avatar != null)
                    {
                        _avatars[p.PlayerId] = avatar;
                        if (_latestTicks.TryGetValue(p.PlayerId, out var tick)) avatar.ApplyNetworkTick(tick);
                    }
                }
                else
                {
                    avatar.ApplyRosterInfo(p.DisplayName, p.ChosenShield, p.CurrentHp, p.MaxHp);
                }
            }

            var stale = new List<byte>();
            foreach (var kv in _avatars)
            {
                if (!activeIds.Contains(kv.Key)) stale.Add(kv.Key);
            }
            foreach (byte id in stale) RemoveAvatar(id);
        }

        private void HandleTankTick(TankTransformAnimPacket pkt)
        {
            var net = NetworkSessionManager.Instance;
            if (net == null || pkt.PlayerId == net.LocalPlayerId) return;
            _latestTicks[pkt.PlayerId] = pkt;
            if (_avatars.TryGetValue(pkt.PlayerId, out var avatar) && avatar != null)
            {
                avatar.ApplyNetworkTick(pkt);
            }
        }

        private void HandlePeerDisconnected(byte playerId)
        {
            _latestTicks.Remove(playerId);
            RemoveAvatar(playerId);
        }

        private void RemoveAvatar(byte playerId)
        {
            if (_avatars.TryGetValue(playerId, out var avatar))
            {
                _avatars.Remove(playerId);
                if (avatar != null) Destroy(avatar.gameObject);
            }
        }

        private void ClearAllAvatars()
        {
            foreach (var kv in _avatars)
            {
                if (kv.Value != null) Destroy(kv.Value.gameObject);
            }
            _avatars.Clear();
        }
    }
}

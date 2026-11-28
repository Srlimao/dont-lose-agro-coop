using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using DLAMultiplayer.PluginBootstrap;
using UnityEngine;

namespace DLAMultiplayer.Features.Networking
{
    public sealed class UdpLoopbackTransport : INetworkTransport
    {
        private const byte FlagUnreliable = 0x00, FlagReliable = 0x01, FlagAck = 0x02, FlagHello = 0x03, FlagKeepAlive = 0x04;
        private const float RetransmitIntervalSec = 0.12f, KeepAliveIntervalSec = 1.0f, PeerTimeoutSec = 8.0f;
        private const int MaxRetries = 25;

        private sealed class PendingPacket
        {
            public string PeerKey;
            public uint Sequence;
            public byte[] FramedBytes;
            public float NextResendAt;
            public int Retries;
        }

        private sealed class PeerEndpointState
        {
            public IPEndPoint EndPoint;
            public float LastSeenAt;
            public readonly HashSet<uint> SeenReliableSeqs = new HashSet<uint>();
        }

        private UdpClient _udp;
        private readonly Dictionary<string, PeerEndpointState> _peers = new Dictionary<string, PeerEndpointState>();
        private readonly List<PendingPacket> _pending = new List<PendingPacket>();
        private uint _nextSeq = 1;
        private float _nextKeepAliveAt;
        private string _hostPeerKey;

        public bool IsRunning { get; private set; }
        public bool IsHost { get; private set; }
        public string StatusSummary { get; private set; } = "UDP Idle";
        public string InviteCode { get; private set; } = string.Empty;
        public bool SupportsSteamInviteOverlay => false;

        public bool StartHost(int port)
        {
            Shutdown();
            try
            {
                _udp = new UdpClient(port);
                ConfigureSocket(_udp);
                IsRunning = true;
                IsHost = true;
                InviteCode = $"127.0.0.1:{port}";
                StatusSummary = $"UDP Host listening :{port}";
                return true;
            }
            catch (Exception ex)
            {
                StatusSummary = $"UDP Host failed: {ex.Message}";
                Shutdown();
                return false;
            }
        }

        public bool Connect(string targetAddress)
        {
            Shutdown();
            try
            {
                ParseAddress(targetAddress, out var ip, out var port);
                _udp = new UdpClient(0);
                ConfigureSocket(_udp);
                var ep = new IPEndPoint(ip, port);
                _hostPeerKey = ep.ToString();
                _peers[_hostPeerKey] = new PeerEndpointState { EndPoint = ep, LastSeenAt = Time.realtimeSinceStartup };
                IsRunning = true;
                IsHost = false;
                InviteCode = _hostPeerKey;
                StatusSummary = $"UDP Connecting -> {_hostPeerKey}";
                SendControl(ep, FlagHello, 0);
                return true;
            }
            catch (Exception ex)
            {
                StatusSummary = $"UDP Connect failed: {ex.Message}";
                Shutdown();
                return false;
            }
        }

        public void OpenInviteOverlay() { }

        public void Shutdown()
        {
            IsRunning = false;
            IsHost = false;
            _peers.Clear();
            _pending.Clear();
            _hostPeerKey = null;
            try { _udp?.Close(); } catch { }
            _udp = null;
        }

        public void Send(string peerKey, byte[] data, bool reliable)
        {
            if (!IsRunning || _udp == null || !_peers.TryGetValue(peerKey, out var peer)) return;
            uint seq = reliable ? _nextSeq++ : 0;
            byte[] frame = BuildFrame(reliable ? FlagReliable : FlagUnreliable, seq, data);
            TrySendBytes(peer.EndPoint, frame);
            if (reliable)
            {
                _pending.Add(new PendingPacket
                {
                    PeerKey = peerKey,
                    Sequence = seq,
                    FramedBytes = frame,
                    NextResendAt = Time.realtimeSinceStartup + RetransmitIntervalSec
                });
            }
        }

        public void Broadcast(byte[] data, bool reliable)
        {
            foreach (var key in new List<string>(_peers.Keys))
            {
                Send(key, data, reliable);
            }
        }

        public void Poll(Queue<TransportPeerEvent> peerEvents, Queue<TransportPacket> packets)
        {
            if (!IsRunning || _udp == null) return;
            float now = Time.realtimeSinceStartup;

            while (_udp.Available > 0)
            {
                IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
                byte[] raw;
                try { raw = _udp.Receive(ref remote); }
                catch (SocketException) { break; }
                catch (ObjectDisposedException) { break; }

                if (raw == null || raw.Length < 5) continue;
                HandleIncomingDatagram(remote, raw, now, peerEvents, packets);
            }

            TickRetransmits(now, peerEvents);
            TickKeepAliveAndTimeouts(now, peerEvents);
        }

        private void HandleIncomingDatagram(IPEndPoint remote, byte[] raw, float now,
            Queue<TransportPeerEvent> peerEvents, Queue<TransportPacket> packets)
        {
            string key = remote.ToString();
            byte flags = raw[0];
            uint seq = BitConverter.ToUInt32(raw, 1);

            if (!_peers.TryGetValue(key, out var state))
            {
                if (!IsHost) return;
                state = new PeerEndpointState { EndPoint = remote, LastSeenAt = now };
                _peers[key] = state;
                peerEvents.Enqueue(new TransportPeerEvent(TransportPeerEventKind.Connected, key, $"UDP-{remote.Port}"));
            }
            state.LastSeenAt = now;

            if (flags == FlagHello)
            {
                if (IsHost) SendControl(remote, FlagHello, 0);
                else if (key == _hostPeerKey)
                {
                    StatusSummary = $"UDP Connected -> {key}";
                    peerEvents.Enqueue(new TransportPeerEvent(TransportPeerEventKind.Connected, key, "Host"));
                }
                return;
            }
            if (flags == FlagKeepAlive) return;
            if (flags == FlagAck)
            {
                _pending.RemoveAll(p => p.PeerKey == key && p.Sequence == seq);
                return;
            }

            if (flags == FlagReliable)
            {
                SendControl(remote, FlagAck, seq);
                if (!state.SeenReliableSeqs.Add(seq)) return;
            }

            if (raw.Length <= 5) return;
            var payload = new byte[raw.Length - 5];
            Buffer.BlockCopy(raw, 5, payload, 0, payload.Length);
            packets.Enqueue(new TransportPacket(key, payload, flags == FlagReliable));
        }

        private void TickRetransmits(float now, Queue<TransportPeerEvent> peerEvents)
        {
            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                var p = _pending[i];
                if (!_peers.TryGetValue(p.PeerKey, out var peer)) { _pending.RemoveAt(i); continue; }
                if (now < p.NextResendAt) continue;
                if (p.Retries >= MaxRetries)
                {
                    _pending.RemoveAt(i);
                    DisconnectPeer(p.PeerKey, peerEvents);
                    continue;
                }
                p.Retries++;
                p.NextResendAt = now + RetransmitIntervalSec;
                TrySendBytes(peer.EndPoint, p.FramedBytes);
            }
        }

        private void TickKeepAliveAndTimeouts(float now, Queue<TransportPeerEvent> peerEvents)
        {
            if (now >= _nextKeepAliveAt)
            {
                _nextKeepAliveAt = now + KeepAliveIntervalSec;
                foreach (var peer in _peers.Values) SendControl(peer.EndPoint, FlagKeepAlive, 0);
            }
            var expired = new List<string>();
            foreach (var kv in _peers)
            {
                if (now - kv.Value.LastSeenAt > PeerTimeoutSec) expired.Add(kv.Key);
            }
            foreach (var key in expired) DisconnectPeer(key, peerEvents);
        }

        private void DisconnectPeer(string key, Queue<TransportPeerEvent> peerEvents)
        {
            if (_peers.Remove(key))
            {
                DLAMultiplayerPlugin.Log?.LogWarning($"UDP peer timed out: {key}");
                peerEvents.Enqueue(new TransportPeerEvent(TransportPeerEventKind.Disconnected, key, key));
            }
        }

        private void SendControl(IPEndPoint ep, byte flag, uint seq) => TrySendBytes(ep, BuildFrame(flag, seq, null));

        private void TrySendBytes(IPEndPoint ep, byte[] bytes)
        {
            try { _udp?.Send(bytes, bytes.Length, ep); }
            catch (SocketException) { }
            catch (ObjectDisposedException) { }
        }

        private static byte[] BuildFrame(byte flag, uint seq, byte[] payload)
        {
            int bodyLen = payload?.Length ?? 0;
            var frame = new byte[5 + bodyLen];
            frame[0] = flag;
            Buffer.BlockCopy(BitConverter.GetBytes(seq), 0, frame, 1, 4);
            if (bodyLen > 0) Buffer.BlockCopy(payload, 0, frame, 5, bodyLen);
            return frame;
        }

        private static void ConfigureSocket(UdpClient udp)
        {
            udp.Client.Blocking = false;
            try
            {
                const int SIO_UDP_CONNRESET = -1744830452;
                udp.Client.IOControl((IOControlCode)SIO_UDP_CONNRESET, new byte[] { 0, 0, 0, 0 }, null);
            }
            catch { }
        }

        private static void ParseAddress(string raw, out IPAddress ip, out int port)
        {
            string trimmed = string.IsNullOrWhiteSpace(raw) ? "127.0.0.1:7777" : raw.Trim();
            string[] parts = trimmed.Split(':');
            ip = IPAddress.Parse(parts[0]);
            port = parts.Length > 1 && int.TryParse(parts[1], out int p) ? p : 7777;
        }
    }
}

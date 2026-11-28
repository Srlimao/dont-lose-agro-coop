using System.Collections.Generic;

namespace DLAMultiplayer.Features.Networking
{
    public enum TransportPeerEventKind : byte
    {
        Connected = 1,
        Disconnected = 2
    }

    public readonly struct TransportPeerEvent
    {
        public readonly TransportPeerEventKind Kind;
        public readonly string PeerKey;
        public readonly string SuggestedName;

        public TransportPeerEvent(TransportPeerEventKind kind, string peerKey, string suggestedName)
        {
            Kind = kind;
            PeerKey = peerKey;
            SuggestedName = suggestedName;
        }
    }

    public readonly struct TransportPacket
    {
        public readonly string PeerKey;
        public readonly byte[] Payload;
        public readonly bool Reliable;

        public TransportPacket(string peerKey, byte[] payload, bool reliable)
        {
            PeerKey = peerKey;
            Payload = payload;
            Reliable = reliable;
        }
    }

    public interface INetworkTransport
    {
        bool IsRunning { get; }
        bool IsHost { get; }
        string StatusSummary { get; }
        string InviteCode { get; }
        bool SupportsSteamInviteOverlay { get; }

        bool StartHost(int portOrMaxPlayers);
        bool Connect(string targetAddressOrLobbyId);
        void OpenInviteOverlay();
        void Shutdown();

        void Send(string peerKey, byte[] data, bool reliable);
        void Broadcast(byte[] data, bool reliable);
        void Poll(Queue<TransportPeerEvent> peerEvents, Queue<TransportPacket> packets);
    }
}

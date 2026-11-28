# Networking Feature Slice

Provides a transport-agnostic packet pipeline with two swappable `INetworkTransport` backends:

1. `SteamLobbyTransport` — Steamworks.NET `SteamMatchmaking` lobbies + `SteamNetworkingMessages` SDR relay channels (no port forwarding required).
2. `UdpLoopbackTransport` — Non-blocking `UdpClient` with Windows `SIO_UDP_CONNRESET` suppression, reliable sequence/ACK retransmission, and `127.0.0.1` loopback support for two-instance local testing.

All game-level sync subscribes to `NetworkSessionManager` events rather than calling transport APIs directly.

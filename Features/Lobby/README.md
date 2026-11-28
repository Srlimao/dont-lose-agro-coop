# Lobby Feature Slice

Renders the dark-fantasy game-styled Co-op Menu & Party HUD (`LobbyOverlayHud.cs`, `CoopMenuTheme.cs`), toggled with `F8`, `F9`, or `Insert`. Includes four tabs:
- **Party**: Host Public or Friends-Only Steam lobbies, join by Lobby Code, view party roster HP bars, and copy/invite via Steam.
- **Lobbies** (`LobbyBrowserAndFriendsTabs.cs`, `SteamDirectoryService.cs`): Searches open mod lobbies on the game's original Steam AppID with host name filtering and 1-click Join.
- **Friends**: Lists online Steam friends, highlights those playing *Don't Lose Aggro* or in a joinable lobby, and supports 1-click Join and direct Steam lobby Invites.
- **Direct UDP**: Localhost/LAN UDP Host & Join controls for multi-instance testing.

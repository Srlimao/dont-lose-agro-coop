# Don't Lose Aggro — Multi-Tank Co-op Mod (`DLAMultiplayer`)

[![Build Mod DLL](https://github.com/Srlimao/dont-lose-agro-coop/actions/workflows/build.yml/badge.svg)](https://github.com/Srlimao/dont-lose-agro-coop/actions/workflows/build.yml)

A **BepInEx 5 (x64 Mono)** multiplayer co-op mod for **Don't Lose Aggro** (`Unity 2022.3.62f2`) that lets **2–4 human Tanks** play together alongside the shared AI Party Companions (`Healer`, `Ranger`, `Summoner`).

---

## Key Features

- **2–4 Player Multi-Tank Co-op**: Each connected player brings their own Tank, chosen Shield (`Crusader`, `Disc`, `ViceGrip`, `Tempest`, `Martyr`, `Absolver`), Talent build, and ability loadout.
- **Dual Network Transport**:
  - **Steam P2P (`SteamLobbyTransport`)**: Friends-only Steam lobbies, one-click Steam Overlay invites, and Valve SDR relay via the game's bundled `Steamworks.NET` (`CallResult<T>` + `SteamNetworkingMessages`).
  - **Direct UDP / Loopback (`UdpLoopbackTransport`)**: Non-blocking UDP (`127.0.0.1:7777` loopback & LAN) with sequence/ACK reliability for testing two instances on one PC or playing over LAN.
- **Host-Authoritative Multi-Tank `ThreatTable`**: Tracks per-tank sliding-window threat alongside AI `Companion` threat so Tanks can legitimately peel adds, taunt-swap bosses, and compete for aggro using the game's native `MeleeThreatFactor` / `RangedThreatFactor`.
- **Host-Authoritative Combat & Enemy Sync**: Syncs scene enemies, wave/endless spawns, 20Hz enemy/companion movement & HP, Client-to-Host damage/Taunt/Pull/Knockdown/Interrupt actions, and `DamageInflictor` / `FrontalCleave` targeting back to each Tank.
- **Synchronized Group Upgrade Barrier**: Host-authoritative shared level-ups pause combat (`Time.timeScale = 0f`) until every connected Tank chooses their upgrade cards, while solo Pause/Slow-Motion never freezes teammates.
- **Downed/Revive, Party Wipe & Synced Account Progression**: Going to `0` HP downs a Tank rather than immediately wiping the run; living teammates within `3.2m` for `3s` revive fallen allies at `50%` HP. Full party wipes and Victories sync `GameOverScreen` stats, Medal multipliers, Unlockables, and `OverallLevel` Account XP + Talent Points directly to each player's own local save.
- **Custom Player Names & Role Nameplates**: Persistent `Name:` input field saved to BepInEx config, plus floating **`Host #1`** / **`Client #2..#4`** tags rendered above each player's `{DisplayName} [{Shield}]` and HP/Absorb bar.

---

## Installation (Players)

1. **Install BepInEx 5.4.23.2 (x64 Mono)**
   - Download **`BepInEx_win_x64_5.4.23.2.zip`** from [BepInEx 5.4.23.2](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.2).
   - Extract it directly into your **Don't Lose Aggro** folder (alongside `DLA.exe`), so `winhttp.dll`, `doorstop_config.ini`, and `BepInEx/` sit at the game root.
2. **Enable `HideManagerGameObject` (Required for Unity 2022.3)**
   - Launch the game once (and close it) to generate `BepInEx\config\BepInEx.cfg`, **or** create/edit `BepInEx\config\BepInEx.cfg` and set under `[Chainloader]`:
     ```ini
     [Chainloader]
     HideManagerGameObject = true
     ```
   - *(Without this setting, Unity destroys the plugin manager during `MainMenu` initialization.)*
3. **Install the Mod DLL**
   - Download `DLAMultiplayer-BepInEx5.zip` (extract directly into the game folder) or standalone `DLAMultiplayer.dll` from the auto-built [**Latest GitHub Release**](https://github.com/Srlimao/dont-lose-agro-coop/releases/tag/latest) (or from any [**GitHub Actions**](https://github.com/Srlimao/dont-lose-agro-coop/actions/workflows/build.yml) workflow run artifact), **or** build from source, and ensure the file is placed at:
     ```text
     <Don't Lose Aggro>\BepInEx\plugins\DLAMultiplayer\DLAMultiplayer.dll
     ```

---

## How to Run & Play

### Co-op Panel Controls
- Press **`F8`**, **`F9`**, or **`Insert`** at any time to show or hide the Co-op overlay.
- The panel opens automatically on the **Main Menu**, and collapses to a compact party status strip in the **Academy** and during runs (opening it in-game automatically unlocks the mouse cursor so you can click buttons).
- Enter your **Name** at the top of the panel and click **Apply** (or click Host/Join directly). Your name is saved in `BepInEx\config\com.dla.multiplayer.cfg`.

### Mode A: Online Co-op via Steam P2P
1. Launch **Don't Lose Aggro** **through Steam** so `SteamAPI` initializes (`Steam P2P Co-op (Ready)`).
2. **Host**: Click **Host Steam Friends Lobby**, then click **Invite Steam Friends** (or **Copy** the Lobby Code and send it to friends).
3. **Clients**: Accept the Steam invite, or paste the Lobby Code into the Steam field and click **Join Steam**.
4. **Start**: `Host #1` clicks **Play** and enters any mode/difficulty portal in the Academy — all connected Tanks load into the scene together.

### Mode B: Local 2-Instance Testing on One PC (or LAN UDP)
1. Launch **Instance 1** (`DLA.exe`), set your Name, leave Port as `7777`, and click **Host UDP**.
2. Launch **Instance 2** (`DLA.exe`), set a second Name, enter `127.0.0.1:7777` (or `<Host-LAN-IP>:7777` on another PC), and click **Join UDP**.
3. Both players appear in the roster as `[Host #1]` and `[Client #2]`. When `Host #1` enters the Academy and starts a portal run, both instances transition together.

---

## Building from Source

### Prerequisites
- [.NET SDK](https://dotnet.microsoft.com/download) (supports `netstandard2.1`)
- A copy of **Don't Lose Aggro** with **BepInEx 5.4.23.x** installed

### Option 1: Clone inside the Game Folder (Auto-detected)
```bash
git clone https://github.com/Srlimao/dont-lose-agro-coop.git "D:\SteamLibrary\steamapps\common\Don't Lose Aggro\MultiplayerMod"
cd "D:\SteamLibrary\steamapps\common\Don't Lose Aggro\MultiplayerMod"
dotnet build DLAMultiplayer.csproj -c Release
```
When `..\DLA.exe` exists, MSBuild automatically references `..\DLA_Data\Managed\` and `..\BepInEx\core\` and copies the compiled `DLAMultiplayer.dll` directly into `..\BepInEx\plugins\DLAMultiplayer\`.

### Option 2: Clone Anywhere (NuGet + Reference Stubs or Custom Game Path)
```bash
git clone https://github.com/Srlimao/dont-lose-agro-coop.git
cd dont-lose-agro-coop
dotnet build DLAMultiplayer.csproj -c Release
```
When `DLA.exe` is not present (including on GitHub Actions CI runners), MSBuild automatically restores `BepInEx.Core`, `UnityEngine.Modules`, and `Newtonsoft.Json` via [`NuGet.Config`](NuGet.Config) and compiles against metadata-only stubs in [`ref/`](ref/README.md). To build directly against a custom game folder instead, pass `-p:GameRoot="D:\SteamLibrary\steamapps\common\Don't Lose Aggro"`.

---

## Architecture & Vertical Feature Slices

The codebase follows strict vertical slicing (`Features/<Domain>/`) with every `.cs` file kept **under 300 lines**:

| Slice | Responsibility | Guide |
| :--- | :--- | :--- |
| `PluginBootstrap/` | BepInEx entry, `DontDestroyOnLoad` root lifecycle, config binding, Harmony init | [README](PluginBootstrap/README.md) |
| `Features/Networking/` | `INetworkTransport`, binary packets, `SteamLobbyTransport`, `UdpLoopbackTransport`, `NetworkSessionManager` | [README](Features/Networking/README.md) |
| `Features/Lobby/` | `F8`/`F9`/`Insert` Co-op UI, name input, cursor unlock management, party strip | [README](Features/Lobby/README.md) |
| `Features/SceneSync/` | Host-authoritative `LoadingScreen.LoadScene` sync & `Time.timeScale` pause protection | [README](Features/SceneSync/README.md) |
| `Features/RemoteTanks/` | Inactive-sandbox Tank cloning, 20Hz pose/Animator sync, `Host #1` / `Client #2..#4` overhead tags | [README](Features/RemoteTanks/README.md) |
| `Features/EnemySync/` | Deterministic scene enemy IDs, spawn/batch/companion replication, Client combat forwarding | [README](Features/EnemySync/README.md) |
| `Features/ThreatSync/` | Multi-tank sliding-window `ThreatTable`, aggro swapping, pack body-pulls, `FrontalCleave` routing | [README](Features/ThreatSync/README.md) |
| `Features/GroupUpgrades/` | Shared Host XP level-ups and synchronized `GroupUpgradeBarrier` pause | [README](Features/GroupUpgrades/README.md) |
| `Features/RunLifecycle/` | Downed/3s proximity revive, Host party wipe, and per-player Account XP / Medal / Unlock sync | [README](Features/RunLifecycle/README.md) |

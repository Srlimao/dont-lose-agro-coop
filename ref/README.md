# CI Reference Assembly Stubs

This folder contains **metadata-only reference stubs** used exclusively by GitHub Actions (and standalone builds where `DLA.exe` is absent) to compile `DLAMultiplayer.dll` without committing full game binaries.

## What Is Stripped

`Generate-RefStubs.ps1` uses `Mono.Cecil` to strip the following 5 non-NuGet managed assemblies:
- `Assembly-CSharp.dll`
- `com.rlabrecque.steamworks.net.dll`
- `Unity.InputSystem.dll`
- `UnityEngine.UI.dll`
- `Unity.TextMeshPro.dll`

For every assembly:
1. Every `MethodDefinition` body is replaced with a 2-instruction stub (`ldnull; throw;`) — zero game logic or IL survives.
2. Embedded resources are cleared (`ModuleDefinition.Resources.Clear()`).
3. RVA field initializers (`InitialValue` / `FieldAttributes.HasFieldRVA`) are cleared while preserving type/nested-type headers.

All standard Unity engine modules (`UnityEngine.Modules` `2022.3.62`), `BepInEx.Core` (`5.4.21`), and `Newtonsoft.Json` (`13.0.3`) are restored from NuGet via `NuGet.Config`.

## Regenerating After a Game Update

Run from the `MultiplayerMod` folder when the game updates and adds new API signatures:

```powershell
powershell -ExecutionPolicy Bypass -File ref/Generate-RefStubs.ps1
```

Or pass an explicit game path:

```powershell
powershell -ExecutionPolicy Bypass -File ref/Generate-RefStubs.ps1 -GameRoot "D:\SteamLibrary\steamapps\common\Don't Lose Aggro"
```

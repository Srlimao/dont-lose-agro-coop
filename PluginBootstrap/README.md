# PluginBootstrap Slice

Handles BepInEx plugin entry, config binding (`Player.DisplayName`), Harmony patching, and persistent `DLAMultiplayerRoot` creation across `Awake`, `SceneManager.sceneLoaded`, `GameManager.Awake`, and `MainMenu.Start` so Unity's early scene initialization never wipes the mod root.

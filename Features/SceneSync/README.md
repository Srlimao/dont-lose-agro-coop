# SceneSync Feature Slice

Broadcasts Host `LoadingScreen.LoadScene` transitions (scene index, `GameMode`, `GameDifficulty`, active AI `Party`, and RNG seed) to all connected Clients, unlocks Host-selected difficulties/companions in memory for Clients, and prevents solo `PauseScreen` or `ToggleSlowMotion` from freezing `Time.timeScale` during multiplayer.

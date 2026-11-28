# RemoteTanks Feature Slice

Replicates each connected Tank player in gameplay scenes (`1..5`) by cloning the local player hierarchy beneath an **inactive** parent GameObject (`sandbox.SetActive(false)`), mapping shield visuals (`PlayerShieldManager._shieldConfigs`), stripping all `Assembly-CSharp` `MonoBehaviour`s, `CharacterController`, `Rigidbody`, `PlayerInput`, and `AudioListener`, and driving transforms, Animator parameters (packed `uint` bool bitmask + floats + `AttackIndex`), and floating world-to-screen HP/Absorb bars at 20Hz.

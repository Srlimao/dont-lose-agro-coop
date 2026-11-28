namespace DLAMultiplayer.PluginBootstrap
{
    /// <summary>
    /// Guards GameManager's singleton dictionary against accidental overwrites when
    /// cloning player GameObjects for remote Tank avatars.
    ///
    /// Note: Harmony cannot patch open generic methods such as
    /// GameManager.AddObjectToDatabase&lt;T&gt;(T). Instead, RemoteTankAvatarFactory
    /// clones the local player beneath an inactive sandbox parent so Unity never
    /// invokes Awake/OnEnable, and strips all Assembly-CSharp MonoBehaviours via
    /// DestroyImmediate before activating the remote avatar.
    /// </summary>
    public static class SingletonDatabaseGuardPatch
    {
        public static bool SuppressRegistration { get; set; }
    }
}

#if UNITY_EDITOR
using UnityEditor;

[InitializeOnLoad]
public static class VoiceBackendPlayerSettings
{
    static VoiceBackendPlayerSettings()
    {
        PlayerSettings.insecureHttpOption = InsecureHttpOption.AlwaysAllowed;
    }
}
#endif

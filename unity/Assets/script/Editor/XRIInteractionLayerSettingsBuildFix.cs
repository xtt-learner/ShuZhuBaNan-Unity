using System;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public class XRIInteractionLayerSettingsBuildFix : IPreprocessBuildWithReport, IPostprocessBuildWithReport
{
    private const string SettingsPath = "Assets/XRI/Settings/Resources/InteractionLayerSettings.asset";
    private const string SettingsDirectory = "Assets/XRI/Settings/Resources";
    private const string SettingsTypeName = "UnityEngine.XR.Interaction.Toolkit.InteractionLayerSettings";
    private const int LayerSize = 32;
    private const string DefaultLayerName = "Default";
    private const int TeleportLayerIndex = 31;
    private const string TeleportLayerName = "Teleport";

    public int callbackOrder => int.MinValue;

    [InitializeOnLoadMethod]
    private static void FixOnEditorLoad()
    {
        FixInteractionLayerSettings();
        EditorApplication.delayCall += FixInteractionLayerSettings;
    }

    public void OnPreprocessBuild(BuildReport report)
    {
        FixInteractionLayerSettings();
    }

    public void OnPostprocessBuild(BuildReport report)
    {
        FixInteractionLayerSettings();
    }

    private static void FixInteractionLayerSettings()
    {
        Type settingsType = FindType(SettingsTypeName);
        if (settingsType == null)
            return;

        ScriptableObject settings = AssetDatabase.LoadAssetAtPath(SettingsPath, settingsType) as ScriptableObject;
        if (settings == null)
            settings = CreateInteractionLayerSettingsAsset(settingsType);

        bool changed = false;
        if (settings != null)
            changed |= FixInteractionLayerSettingsObject(settings);

        UnityEngine.Object[] loadedSettings = Resources.FindObjectsOfTypeAll(settingsType);
        foreach (UnityEngine.Object loadedSetting in loadedSettings)
        {
            if (loadedSetting is ScriptableObject loadedSettingsObject)
                changed |= FixInteractionLayerSettingsObject(loadedSettingsObject);
        }

        if (!changed)
            return;

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("Fixed XR Interaction Toolkit InteractionLayerSettings before build.");
    }

    private static ScriptableObject CreateInteractionLayerSettingsAsset(Type settingsType)
    {
        if (!AssetDatabase.IsValidFolder("Assets/XRI"))
            AssetDatabase.CreateFolder("Assets", "XRI");

        if (!AssetDatabase.IsValidFolder("Assets/XRI/Settings"))
            AssetDatabase.CreateFolder("Assets/XRI", "Settings");

        if (!AssetDatabase.IsValidFolder(SettingsDirectory))
            AssetDatabase.CreateFolder("Assets/XRI/Settings", "Resources");

        ScriptableObject settings = ScriptableObject.CreateInstance(settingsType);
        if (settings == null)
            return null;

        settings.name = "InteractionLayerSettings";
        AssetDatabase.CreateAsset(settings, SettingsPath);
        return settings;
    }

    private static bool FixInteractionLayerSettingsObject(ScriptableObject settings)
    {
        FieldInfo layerNamesField = settings.GetType().GetField("m_LayerNames", BindingFlags.Instance | BindingFlags.NonPublic);
        if (layerNamesField == null)
            return false;

        string[] layerNames = layerNamesField.GetValue(settings) as string[];
        bool changed = false;

        if (layerNames == null)
        {
            layerNames = new string[LayerSize];
            changed = true;
        }
        else if (layerNames.Length != LayerSize)
        {
            Array.Resize(ref layerNames, LayerSize);
            changed = true;
        }

        if (!string.Equals(layerNames[0], DefaultLayerName, StringComparison.Ordinal))
        {
            layerNames[0] = DefaultLayerName;
            changed = true;
        }

        if (!string.Equals(layerNames[TeleportLayerIndex], TeleportLayerName, StringComparison.Ordinal))
        {
            layerNames[TeleportLayerIndex] = TeleportLayerName;
            changed = true;
        }

        if (!changed)
            return false;

        layerNamesField.SetValue(settings, layerNames);
        EditorUtility.SetDirty(settings);
        return true;
    }

    private static Type FindType(string typeName)
    {
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type type = assembly.GetType(typeName);
            if (type != null)
                return type;
        }

        return null;
    }
}

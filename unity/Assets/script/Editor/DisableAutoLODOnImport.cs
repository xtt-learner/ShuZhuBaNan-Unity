#if UNITY_EDITOR
using UnityEditor;
using Unity.AutoLOD;

[InitializeOnLoad]
public static class DisableAutoLODOnImport
{
    private const string GenerateOnImportKey = "AutoLOD.GenerateOnImport";
    private const string SaveAssetsKey = "AutoLOD.SaveAssets";

    static DisableAutoLODOnImport()
    {
        // AutoLOD's import-time asset writes trigger Unity warnings and can break newer editors.
        EditorPrefs.SetBool(GenerateOnImportKey, false);
        EditorPrefs.SetBool(SaveAssetsKey, false);
        ModelImporterLODGenerator.enabled = false;
        ModelImporterLODGenerator.saveAssets = false;
    }
}
#endif

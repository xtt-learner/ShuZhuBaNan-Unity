using System.Text.RegularExpressions;
using UnityEngine;

public class SceneSpawnPoint : MonoBehaviour
{
    public string sceneName;
    public string displayName;
    public string[] aliases;
    public string spawnId = "default";

    [Header("XR Spawn Orientation")]
    public bool alignYawToSpawnForward;
    public bool invertForwardOnSpawn;
    public float additionalYawOffsetDegrees;

    public string ResolvedSceneName
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(sceneName))
                return sceneName;

            return gameObject.scene.name;
        }
    }

    public string ResolvedDisplayName
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(displayName))
                return displayName;

            return ResolvedSceneName;
        }
    }

    public bool MatchesSceneQuery(string query)
    {
        string normalizedQuery = Normalize(query);
        if (string.IsNullOrEmpty(normalizedQuery))
            return false;

        if (Normalize(ResolvedSceneName) == normalizedQuery ||
            Normalize(ResolvedDisplayName) == normalizedQuery ||
            Normalize(gameObject.name) == normalizedQuery)
        {
            return true;
        }

        if (aliases == null)
            return false;

        foreach (string alias in aliases)
        {
            if (Normalize(alias) == normalizedQuery)
                return true;
        }

        return false;
    }

    public bool MatchesSpawnId(string query)
    {
        string normalizedQuery = Normalize(query);
        if (string.IsNullOrEmpty(normalizedQuery))
            return false;

        return Normalize(spawnId) == normalizedQuery ||
            Normalize(gameObject.name) == normalizedQuery;
    }

    private static string Normalize(string value)
    {
        value = (value ?? string.Empty).Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        return Regex.Replace(value, @"[^\p{L}\p{Nd}]+", string.Empty);
    }
}

using UnityEngine;

public static class VoiceSceneNavigationState
{
    public struct PendingSceneTarget
    {
        public string sceneName;
        public string spawnPointName;
        public string spawnPointId;
        public string requestedTargetName;
    }

    private static bool hasPendingTarget;
    private static PendingSceneTarget pendingTarget;

    public static void SetPendingSceneTarget(
        string sceneName,
        string spawnPointName,
        string spawnPointId,
        string requestedTargetName)
    {
        pendingTarget = new PendingSceneTarget
        {
            sceneName = sceneName ?? string.Empty,
            spawnPointName = spawnPointName ?? string.Empty,
            spawnPointId = spawnPointId ?? string.Empty,
            requestedTargetName = requestedTargetName ?? string.Empty,
        };
        hasPendingTarget = true;
    }

    public static bool TryGetPendingSceneTarget(string activeSceneName, out PendingSceneTarget target)
    {
        target = pendingTarget;
        return hasPendingTarget &&
            !string.IsNullOrWhiteSpace(activeSceneName) &&
            string.Equals(pendingTarget.sceneName, activeSceneName, System.StringComparison.OrdinalIgnoreCase);
    }

    public static void ClearPendingSceneTarget()
    {
        hasPendingTarget = false;
        pendingTarget = default;
    }

    public static void LogPendingTargetConsumed()
    {
        if (!hasPendingTarget)
            return;

        Debug.Log(
            "Voice pending scene target consumed. scene=" + pendingTarget.sceneName +
            ", spawnPointName=" + pendingTarget.spawnPointName +
            ", spawnPointId=" + pendingTarget.spawnPointId +
            ", requestedTargetName=" + pendingTarget.requestedTargetName);
    }
}

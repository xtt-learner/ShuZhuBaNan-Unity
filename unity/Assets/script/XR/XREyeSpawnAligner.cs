using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

public class XREyeSpawnAligner : MonoBehaviour
{
    public Transform xrOrigin;
    public Transform cameraOffset;
    public Transform mainCamera;
    public Transform eyeSpawnPoint;

    [Header("Upright Alignment")]
    public bool positionOnlyOnStart = true;
    public bool alignYawToSpawnPoint = true;
    public bool forceRigUpright = true;
    public float yawOffsetDegrees = 0f;
    public int forceUprightFramesAfterAlign = 30;
    public int eyePositionAlignmentFrames = 90;

    private CharacterController characterController;
    private LeftStickMoveController moveController;
    private Coroutine alignmentCoroutine;

    private void Awake()
    {
        if (xrOrigin != null)
        {
            characterController = xrOrigin.GetComponent<CharacterController>();
            moveController = xrOrigin.GetComponent<LeftStickMoveController>();
        }

        if (cameraOffset == null && mainCamera != null)
            cameraOffset = mainCamera.parent;
    }

    private IEnumerator Start()
    {
        yield return WaitForSpawnPoint();
        BeginSceneSpawnAlignment();
    }

    public void RefreshSpawnPoint()
    {
        TryResolvePendingSceneSpawn();

        if (eyeSpawnPoint != null)
            return;

        GameObject namedSpawnPoint = GameObject.Find("SpawnPoint");
        if (namedSpawnPoint != null)
            eyeSpawnPoint = namedSpawnPoint.transform;
    }

    private IEnumerator WaitForSpawnPoint()
    {
        const int maxFrames = 180;
        for (int i = 0; i < maxFrames && eyeSpawnPoint == null; i++)
        {
            RefreshSpawnPoint();
            if (eyeSpawnPoint != null)
                yield break;

            yield return null;
        }
    }

    [ContextMenu("Align Eye To Spawn Point")]
    public void AlignEyeToSpawnPoint()
    {
        AlignEyeToSpawnPointInternal(true, true);
    }

    public void BeginSceneSpawnAlignment()
    {
        if (!isActiveAndEnabled)
        {
            AlignEyeToSpawnPoint();
            return;
        }

        if (alignmentCoroutine != null)
            StopCoroutine(alignmentCoroutine);

        alignmentCoroutine = StartCoroutine(AlignOverFramesRoutine());
    }

    private IEnumerator AlignOverFramesRoutine()
    {
        yield return WaitForSpawnPoint();

        if (xrOrigin == null || mainCamera == null || eyeSpawnPoint == null)
        {
            Debug.LogError("XREyeSpawnAligner missing xrOrigin, mainCamera, or eyeSpawnPoint.");
            alignmentCoroutine = null;
            yield break;
        }

        bool controllerWasEnabled = characterController != null && characterController.enabled;
        if (controllerWasEnabled)
            characterController.enabled = false;

        int alignFrames = Mathf.Max(1, eyePositionAlignmentFrames);
        for (int i = 0; i < alignFrames; i++)
        {
            yield return new WaitForEndOfFrame();
            AlignEyeToSpawnPointInternal(i == 0, i == 0 || i == alignFrames - 1);
        }

        if (controllerWasEnabled)
            characterController.enabled = true;

        if (moveController != null)
            moveController.ResetHeightLock();

        alignmentCoroutine = null;
    }

    private void AlignEyeToSpawnPointInternal(bool applyYawAndOffset, bool logResult)
    {
        if (xrOrigin == null || mainCamera == null || eyeSpawnPoint == null)
            return;

        SceneSpawnPoint sceneSpawnPoint = eyeSpawnPoint.GetComponent<SceneSpawnPoint>();

        if (forceRigUpright)
            ForceUpright();

        // By default, the SpawnPoint supplies only position. Its pitch/roll can make
        // a headset view look inverted if those rotations leak into the XR rig.
        bool shouldAlignYawToSpawn = alignYawToSpawnPoint &&
            (!positionOnlyOnStart || (sceneSpawnPoint != null && sceneSpawnPoint.alignYawToSpawnForward));
        if (applyYawAndOffset && shouldAlignYawToSpawn)
        {
            Vector3 camForward = Flatten(mainCamera.forward);
            Vector3 targetForward = Flatten(eyeSpawnPoint.forward);

            if (camForward.sqrMagnitude > 0.0001f && targetForward.sqrMagnitude > 0.0001f)
            {
                float angle = Vector3.SignedAngle(camForward.normalized, targetForward.normalized, Vector3.up);
                float yaw = xrOrigin.eulerAngles.y + angle;
                xrOrigin.rotation = Quaternion.Euler(0f, yaw, 0f);
            }
            else
            {
                Debug.LogWarning("XREyeSpawnAligner: SpawnPoint forward is too vertical, skipped yaw alignment.");
            }
        }

        float resolvedYawOffsetDegrees = ResolveYawOffsetDegrees(sceneSpawnPoint);
        if (applyYawAndOffset && Mathf.Abs(resolvedYawOffsetDegrees) > 0.001f)
            xrOrigin.Rotate(Vector3.up, resolvedYawOffsetDegrees, Space.World);

        Vector3 eyeOffset = mainCamera.position - xrOrigin.position;
        Vector3 targetRigPosition = eyeSpawnPoint.position - eyeOffset;
        if (sceneSpawnPoint != null)
        {
            // Scene spawn points represent the player's floor anchor rather than eye height.
            targetRigPosition = eyeSpawnPoint.position;
            targetRigPosition.x -= eyeOffset.x;
            targetRigPosition.z -= eyeOffset.z;
        }

        xrOrigin.position = targetRigPosition;

        if (forceRigUpright)
            ForceUpright();

        if (logResult)
        {
            Debug.Log(
                "XREyeSpawnAligner aligned eye to spawn. " +
                "xrOriginPos=" + xrOrigin.position +
                ", mainCameraPos=" + mainCamera.position +
                ", spawnPos=" + eyeSpawnPoint.position +
                ", eyeDistanceToSpawn=" + Vector3.Distance(mainCamera.position, eyeSpawnPoint.position) +
                ", alignmentMode=" + (eyeSpawnPoint.GetComponent<SceneSpawnPoint>() != null ? "rig_root" : "eye") +
                ", xrOriginEuler=" + xrOrigin.eulerAngles +
                ", spawnEuler=" + eyeSpawnPoint.eulerAngles +
                ", positionOnlyOnStart=" + positionOnlyOnStart +
                ", alignYawToSpawn=" + shouldAlignYawToSpawn +
                ", resolvedYawOffset=" + resolvedYawOffsetDegrees +
                ", applyYawAndOffset=" + applyYawAndOffset);
        }

        if (VoiceSceneNavigationState.TryGetPendingSceneTarget(SceneManager.GetActiveScene().name, out _))
        {
            VoiceSceneNavigationState.LogPendingTargetConsumed();
            VoiceSceneNavigationState.ClearPendingSceneTarget();
        }
    }

    private float ResolveYawOffsetDegrees(SceneSpawnPoint sceneSpawnPoint)
    {
        float resolvedYawOffsetDegrees = yawOffsetDegrees;
        if (sceneSpawnPoint == null)
            return resolvedYawOffsetDegrees;

        resolvedYawOffsetDegrees += sceneSpawnPoint.additionalYawOffsetDegrees;
        if (sceneSpawnPoint.invertForwardOnSpawn)
            resolvedYawOffsetDegrees += 180f;

        return resolvedYawOffsetDegrees;
    }

    private void ForceUpright()
    {
        xrOrigin.rotation = Quaternion.Euler(0f, xrOrigin.eulerAngles.y, 0f);

        if (cameraOffset != null)
            cameraOffset.localRotation = Quaternion.identity;
    }

    private static Vector3 Flatten(Vector3 value)
    {
        value.y = 0f;
        return value;
    }

    private void TryResolvePendingSceneSpawn()
    {
        if (!VoiceSceneNavigationState.TryGetPendingSceneTarget(SceneManager.GetActiveScene().name, out VoiceSceneNavigationState.PendingSceneTarget pending))
            return;

        Transform resolvedSpawn = FindPendingSpawnTransform(pending);
        if (resolvedSpawn == null)
            return;

        eyeSpawnPoint = resolvedSpawn;
        Debug.Log(
            "XREyeSpawnAligner resolved pending scene spawn. " +
            "scene=" + pending.sceneName +
            ", spawnPointName=" + pending.spawnPointName +
            ", spawnPointId=" + pending.spawnPointId +
            ", resolved=" + resolvedSpawn.name);
    }

    private Transform FindPendingSpawnTransform(VoiceSceneNavigationState.PendingSceneTarget pending)
    {
        if (!string.IsNullOrWhiteSpace(pending.spawnPointId))
        {
            SceneSpawnPoint[] spawnPoints = FindObjectsOfType<SceneSpawnPoint>(true);
            foreach (SceneSpawnPoint spawnPoint in spawnPoints)
            {
                if (spawnPoint == null)
                    continue;

                if (!IsInTargetScene(spawnPoint.gameObject.scene.name, pending.sceneName))
                    continue;

                if (spawnPoint.MatchesSpawnId(pending.spawnPointId))
                    return spawnPoint.transform;
            }
        }

        if (!string.IsNullOrWhiteSpace(pending.spawnPointName))
        {
            Scene scene = SceneManager.GetSceneByName(pending.sceneName);
            if (scene.IsValid() && scene.isLoaded)
            {
                GameObject[] roots = scene.GetRootGameObjects();
                foreach (GameObject root in roots)
                {
                    Transform namedSpawn = FindChildByName(root.transform, pending.spawnPointName);
                    if (namedSpawn != null)
                        return namedSpawn;
                }
            }
        }

        return null;
    }

    private static bool IsInTargetScene(string sceneName, string targetSceneName)
    {
        return !string.IsNullOrWhiteSpace(sceneName) &&
            !string.IsNullOrWhiteSpace(targetSceneName) &&
            string.Equals(sceneName, targetSceneName, System.StringComparison.OrdinalIgnoreCase);
    }

    private static Transform FindChildByName(Transform root, string targetName)
    {
        if (root == null || string.IsNullOrWhiteSpace(targetName))
            return null;

        if (string.Equals(root.name, targetName, System.StringComparison.OrdinalIgnoreCase))
            return root;

        for (int i = 0; i < root.childCount; i++)
        {
            Transform match = FindChildByName(root.GetChild(i), targetName);
            if (match != null)
                return match;
        }

        return null;
    }
}

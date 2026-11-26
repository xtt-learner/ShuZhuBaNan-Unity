using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

[RequireComponent(typeof(Collider))]
[RequireComponent(typeof(UnityEngine.XR.Interaction.Toolkit.Interactables.XRSimpleInteractable))]
public class SceneTeleportProxy : MonoBehaviour
{
    [Header("Target Scene")]
    public string targetSceneName = "Room_Template_Content";
    public string targetSpawnPointName = "SpawnPoint";
    public string targetSpawnPointId = "default";
    public string requestedTargetName = "main";
    public bool useSceneBootstrapLoader = true;

    [Header("Same Scene Fallback")]
    public Transform targetTransform;
    public bool faceTargetForward = true;
    public float arrivalOffsetMeters = 0f;
    public bool keepCurrentEyeHeight = true;

    [Header("Behavior")]
    public bool teleportEnabled = true;
    public bool closeDisplayZoneBeforeTeleport = true;

    private UnityEngine.XR.Interaction.Toolkit.Interactables.XRSimpleInteractable interactable;

    private void Awake()
    {
        interactable = GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRSimpleInteractable>();
        EnsureInteractionManager();
    }

    private void OnEnable()
    {
        EnsureInteractionManager();

        if (interactable != null)
            interactable.selectEntered.AddListener(OnSelected);
    }

    private void OnDisable()
    {
        if (interactable != null)
            interactable.selectEntered.RemoveListener(OnSelected);
    }

    private void OnSelected(SelectEnterEventArgs args)
    {
        TriggerTeleport();
    }

    public void TriggerTeleport()
    {
        if (!teleportEnabled)
        {
            Debug.Log("SceneTeleportProxy ignored teleport because it is disabled. proxy=" + name);
            return;
        }

        if (closeDisplayZoneBeforeTeleport)
        {
            ExhibitDisplayZoneController.HideActive();
            ExhibitInfoPanelController.HideActive();
        }

        if (useSceneBootstrapLoader &&
            SceneBootstrapLoader.Instance != null &&
            !string.IsNullOrWhiteSpace(targetSceneName))
        {
            SceneBootstrapLoader.Instance.LoadContentScene(
                targetSceneName.Trim(),
                string.IsNullOrWhiteSpace(targetSpawnPointName) ? "SpawnPoint" : targetSpawnPointName.Trim(),
                string.IsNullOrWhiteSpace(targetSpawnPointId) ? "default" : targetSpawnPointId.Trim(),
                requestedTargetName);

            Debug.Log(
                "SceneTeleportProxy requested scene switch. proxy=" + name +
                ", targetScene=" + targetSceneName +
                ", spawnPoint=" + targetSpawnPointName +
                ", spawnId=" + targetSpawnPointId);
            return;
        }

        Transform resolvedTarget = ResolveSameSceneTarget();
        if (resolvedTarget == null)
        {
            Debug.LogWarning("SceneTeleportProxy has no valid target. proxy=" + name);
            return;
        }

        TeleportRigToTransform(resolvedTarget);
    }

    private Transform ResolveSameSceneTarget()
    {
        if (targetTransform != null)
            return targetTransform;

        SceneSpawnPoint[] spawnPoints = FindObjectsOfType<SceneSpawnPoint>(true);
        foreach (SceneSpawnPoint spawnPoint in spawnPoints)
        {
            if (spawnPoint == null)
                continue;

            if (!string.IsNullOrWhiteSpace(targetSpawnPointId) &&
                spawnPoint.MatchesSpawnId(targetSpawnPointId))
            {
                return spawnPoint.transform;
            }
        }

        if (!string.IsNullOrWhiteSpace(targetSpawnPointName))
        {
            GameObject namedSpawn = GameObject.Find(targetSpawnPointName);
            if (namedSpawn != null)
                return namedSpawn.transform;
        }

        return null;
    }

    private void TeleportRigToTransform(Transform target)
    {
        Transform xrOrigin = ResolveXrOrigin();
        Transform head = Camera.main != null ? Camera.main.transform : null;
        if (xrOrigin == null)
        {
            Debug.LogWarning("SceneTeleportProxy could not find XR Origin. proxy=" + name);
            return;
        }

        CharacterController controller = xrOrigin.GetComponent<CharacterController>();
        bool controllerWasEnabled = controller != null && controller.enabled;
        if (controllerWasEnabled)
            controller.enabled = false;

        Vector3 approachDirection = target.forward;
        approachDirection.y = 0f;
        if (approachDirection.sqrMagnitude < 0.001f)
            approachDirection = xrOrigin.forward;
        approachDirection.Normalize();

        Vector3 desiredEyePosition = target.position - approachDirection * Mathf.Max(0f, arrivalOffsetMeters);
        if (keepCurrentEyeHeight && head != null)
            desiredEyePosition.y = head.position.y;

        if (faceTargetForward)
        {
            Vector3 lookDirection = target.position - desiredEyePosition;
            lookDirection.y = 0f;
            if (lookDirection.sqrMagnitude > 0.001f)
                xrOrigin.rotation = Quaternion.LookRotation(lookDirection.normalized, Vector3.up);
        }

        if (head != null)
        {
            Vector3 eyeOffset = head.position - xrOrigin.position;
            xrOrigin.position = desiredEyePosition - eyeOffset;
        }
        else
        {
            xrOrigin.position = desiredEyePosition;
        }

        if (controllerWasEnabled)
            controller.enabled = true;

        Debug.Log("SceneTeleportProxy teleported rig. proxy=" + name + ", target=" + target.name);
    }

    private Transform ResolveXrOrigin()
    {
        LeftStickMoveController moveController = FindObjectOfType<LeftStickMoveController>(true);
        if (moveController != null)
            return moveController.transform;

        GameObject xrOrigin = GameObject.Find("XR Origin (XR Rig)");
        if (xrOrigin != null)
            return xrOrigin.transform;

        xrOrigin = GameObject.Find("XR Origin");
        return xrOrigin != null ? xrOrigin.transform : null;
    }

    private void EnsureInteractionManager()
    {
        if (interactable == null || interactable.interactionManager != null)
            return;

        XRInteractionManager manager = FindObjectOfType<XRInteractionManager>(true);
        if (manager != null)
            interactable.interactionManager = manager;
    }
}

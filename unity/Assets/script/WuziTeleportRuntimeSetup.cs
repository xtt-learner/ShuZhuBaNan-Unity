using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;

[DisallowMultipleComponent]
public class WuziTeleportRuntimeSetup : MonoBehaviour
{
    public bool configureThisObjectAsTeleportArea = true;
    public bool createSpawnPoint = true;
    public string spawnPointName = "SpawnPoint";
    public string spawnPointId = "default";
    public string sceneName = "PICOtemplate_wuzi";
    public string displayName = "\u5c4b\u5b50 Mesh \u573a\u666f";
    public Vector3 spawnPointPosition = new Vector3(0f, 0.81f, 1f);
    public Vector3 spawnPointEulerAngles = new Vector3(0f, 180f, 0f);
    public bool snapSpawnPointToGroundSurface = true;
    public float spawnGroundClearance = 0.02f;

    private void Awake()
    {
        if (configureThisObjectAsTeleportArea)
            ConfigureTeleportArea();

        if (createSpawnPoint)
            EnsureSpawnPoint();
    }

    private void ConfigureTeleportArea()
    {
        Collider targetCollider = GetComponent<Collider>();
        if (targetCollider == null)
        {
            Debug.LogWarning("WuziTeleportRuntimeSetup could not create TeleportationArea because no Collider exists on " + name, this);
            return;
        }

        TeleportationArea area = GetComponent<TeleportationArea>();
        if (area == null)
            area = gameObject.AddComponent<TeleportationArea>();

        if (!area.colliders.Contains(targetCollider))
            area.colliders.Add(targetCollider);

        XRInteractionManager interactionManager = FindSameSceneComponent<XRInteractionManager>();
        if (interactionManager != null)
            area.interactionManager = interactionManager;

        TeleportationProvider provider = FindSameSceneComponent<TeleportationProvider>();
        if (provider != null)
            area.teleportationProvider = provider;

        int teleportMask = InteractionLayerMask.GetMask("Teleport");
        area.interactionLayers = teleportMask != 0 ? teleportMask : -1;
        area.matchOrientation = MatchOrientation.WorldSpaceUp;
        area.matchDirectionalInput = true;
        area.teleportTrigger = BaseTeleportationInteractable.TeleportTrigger.OnSelectExited;
        area.filterSelectionByHitNormal = true;
        area.upNormalToleranceDegrees = 45f;

        Debug.Log("WuziTeleportRuntimeSetup configured ground TeleportationArea on " + name, this);
    }

    private void EnsureSpawnPoint()
    {
        GameObject spawn = FindSameSceneSpawnPoint();
        if (spawn == null)
            spawn = new GameObject(spawnPointName);

        Vector3 resolvedSpawnPosition = ResolveSpawnPointPosition();
        spawn.transform.SetPositionAndRotation(
            resolvedSpawnPosition,
            Quaternion.Euler(spawnPointEulerAngles));

        SceneSpawnPoint sceneSpawnPoint = spawn.GetComponent<SceneSpawnPoint>();
        if (sceneSpawnPoint == null)
            sceneSpawnPoint = spawn.AddComponent<SceneSpawnPoint>();

        sceneSpawnPoint.sceneName = sceneName;
        sceneSpawnPoint.displayName = displayName;
        sceneSpawnPoint.spawnId = spawnPointId;
    }

    private Vector3 ResolveSpawnPointPosition()
    {
        Vector3 position = spawnPointPosition;
        if (!snapSpawnPointToGroundSurface)
            return position;

        Collider groundCollider = GetComponent<Collider>();
        if (groundCollider == null || !groundCollider.enabled || groundCollider.isTrigger)
            return position;

        float groundSurfaceY = groundCollider.bounds.max.y + Mathf.Max(0f, spawnGroundClearance);
        if (position.y < groundSurfaceY)
            position.y = groundSurfaceY;

        return position;
    }

    private GameObject FindSameSceneSpawnPoint()
    {
        SceneSpawnPoint[] spawnPoints = FindObjectsOfType<SceneSpawnPoint>(true);
        foreach (SceneSpawnPoint spawnPoint in spawnPoints)
        {
            if (spawnPoint != null &&
                spawnPoint.gameObject.scene == gameObject.scene &&
                spawnPoint.gameObject.name == spawnPointName)
            {
                return spawnPoint.gameObject;
            }
        }

        return null;
    }

    private T FindSameSceneComponent<T>() where T : Component
    {
        T[] components = FindObjectsOfType<T>(true);
        foreach (T component in components)
        {
            if (component != null && component.gameObject.scene == gameObject.scene)
                return component;
        }

        return null;
    }
}

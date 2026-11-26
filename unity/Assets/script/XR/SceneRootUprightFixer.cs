using UnityEngine;

public class SceneRootUprightFixer : MonoBehaviour
{
    public Transform targetRoot;
    public Transform pivotToKeep;
    public bool applyAtStart = true;
    public float minimumUpDot = 0.2f;

    private void Awake()
    {
        if (targetRoot == null)
            targetRoot = transform;
    }

    private void Start()
    {
        if (applyAtStart)
            FixIfUpsideDown();
    }

    [ContextMenu("Fix If Upside Down")]
    public void FixIfUpsideDown()
    {
        if (targetRoot == null)
            return;

        float upDot = Vector3.Dot(targetRoot.up.normalized, Vector3.up);
        if (upDot >= minimumUpDot)
        {
            Debug.Log("SceneRootUprightFixer skipped. targetRoot already upright. upDot=" + upDot);
            return;
        }

        Vector3 pivot = pivotToKeep != null ? pivotToKeep.position : targetRoot.position;
        Vector3 rootOffset = targetRoot.position - pivot;
        Quaternion correction = Quaternion.FromToRotation(targetRoot.up, Vector3.up);

        targetRoot.rotation = correction * targetRoot.rotation;
        targetRoot.position = pivot + correction * rootOffset;

        Debug.Log(
            "SceneRootUprightFixer corrected targetRoot=" + targetRoot.name +
            ", previousUpDot=" + upDot +
            ", newEuler=" + targetRoot.eulerAngles +
            ", newPosition=" + targetRoot.position);
    }
}

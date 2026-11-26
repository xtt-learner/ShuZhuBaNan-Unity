using UnityEngine;

public class ExhibitItem : MonoBehaviour
{
    public enum ExhibitDisplayType
    {
        None,
        Image,
        Model,
        ImageAndModel
    }

    [Header("Info")]
    public string exhibitId;
    public string exhibitName;

    [TextArea]
    public string description;

    [Header("Legacy Viewer")]
    public GameObject viewerPrefab;

    [Header("Display Zone")]
    public ExhibitDisplayType displayType = ExhibitDisplayType.None;
    public Texture displayImage;
    public GameObject displayModelPrefab;
    public Vector3 displayModelLocalPosition = Vector3.zero;
    public Vector3 displayModelLocalEulerAngles = Vector3.zero;
    public Vector3 displayModelLocalScale = Vector3.one;
}

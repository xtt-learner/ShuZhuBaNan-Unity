using UnityEngine;

public class VoiceNavigationTarget : MonoBehaviour
{
    public enum TargetType
    {
        Point,
        Scene,
        Exhibit
    }

    public string targetId;
    public string displayName;
    public string[] aliases;
    public TargetType targetType = TargetType.Point;
    public Transform teleportAnchor;
    public bool faceTargetForward = true;
    public float arrivalOffsetMeters = 1.4f;

    public string ResolvedName
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(displayName))
                return displayName;

            ExhibitItem exhibit = GetComponent<ExhibitItem>();
            if (exhibit != null && !string.IsNullOrWhiteSpace(exhibit.exhibitName))
                return exhibit.exhibitName;

            return gameObject.name;
        }
    }

    public Transform Anchor => teleportAnchor != null ? teleportAnchor : transform;
}

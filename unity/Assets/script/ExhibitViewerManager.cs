using UnityEngine;

public class ExhibitViewerManager : MonoBehaviour
{
    public static ExhibitViewerManager Instance;

    [Header("Legacy Viewer")]
    public Transform viewerAnchor;

    [Header("Display Output")]
    public bool showDisplayZone = true;
    public bool preferDisplayZoneForConfiguredDisplay = true;
    public bool showInfoPanel = false;

    public ExhibitItem CurrentItem { get; private set; }

    private GameObject currentViewer;

    private void Awake()
    {
        Instance = this;
    }

    public void ShowExhibit(ExhibitItem item)
    {
        if (item == null)
        {
            Debug.LogWarning("ShowExhibit called with null item.");
            return;
        }

        CloseCurrent(false);
        CurrentItem = item;

        bool useDisplayZone = showDisplayZone || ShouldUseDisplayZone(item);

        if (!useDisplayZone && item.viewerPrefab != null && viewerAnchor != null)
        {
            currentViewer = Instantiate(
                item.viewerPrefab,
                viewerAnchor.position,
                viewerAnchor.rotation
            );
        }
        else if (!useDisplayZone)
        {
            Debug.LogWarning("viewerPrefab or viewerAnchor is not set");
        }

        if (useDisplayZone)
        {
            ExhibitDisplayZoneController.ShowFor(item);
        }
        else if (showInfoPanel)
        {
            ExhibitInfoPanelController.ShowFor(item);
        }
    }

    public void CloseCurrent()
    {
        CloseCurrent(true);
    }

    private void CloseCurrent(bool hideInfoPanel)
    {
        if (currentViewer != null)
        {
            Destroy(currentViewer);
            currentViewer = null;
        }

        CurrentItem = null;

        if (hideInfoPanel)
        {
            ExhibitInfoPanelController.HideActive();
            ExhibitDisplayZoneController.HideActive();
        }
    }

    private bool ShouldUseDisplayZone(ExhibitItem item)
    {
        if (!preferDisplayZoneForConfiguredDisplay || item == null)
            return false;

        return item.displayType != ExhibitItem.ExhibitDisplayType.None ||
            item.displayImage != null ||
            item.displayModelPrefab != null;
    }
}

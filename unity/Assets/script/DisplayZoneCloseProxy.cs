using UnityEngine;

public class DisplayZoneCloseProxy : MonoBehaviour
{
    public bool closeDisplayZone = true;
    public bool closeInfoPanel = true;

    public void TriggerClose()
    {
        if (closeDisplayZone)
            ExhibitDisplayZoneController.HideActive();

        if (closeInfoPanel)
            ExhibitInfoPanelController.HideActive();

        if (ExhibitViewerManager.Instance != null)
            ExhibitViewerManager.Instance.CloseCurrent();

        Debug.Log("DisplayZoneCloseProxy triggered close. object=" + name);
    }
}

using UnityEngine;

public class VoiceTourNarration : MonoBehaviour
{
    public bool playOnTourStart = true;

    [TextArea(4, 12)]
    public string narrationText = "欢迎来到本展馆。接下来我会带你沿着预设路线参观，请你可以自由转头观察周围展品。";

    public string GetNarrationText()
    {
        return string.IsNullOrWhiteSpace(narrationText) ? string.Empty : narrationText.Trim();
    }
}

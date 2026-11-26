using System.Collections;
using System.Collections.Generic;

using UnityEngine;

public class SnapXROriginToCamera : MonoBehaviour
{
    public Transform xrOrigin;
    public Transform cameraOffset;
    public Transform mainCamera;

    [ContextMenu("Snap XR Origin To Current Camera")]
    public void SnapToCamera()
    {
        if (xrOrigin == null || cameraOffset == null || mainCamera == null)
        {
            Debug.LogWarning("请先绑定 xrOrigin、cameraOffset、mainCamera");
            return;
        }

        // 记录 Main Camera 当前世界位置
        Vector3 cameraWorldPos = mainCamera.position;

        // 让 XR Origin 移到 Main Camera 当前的 XZ 位置
        xrOrigin.position = new Vector3(cameraWorldPos.x, xrOrigin.position.y, cameraWorldPos.z);

        // 重新计算补偿，让 Main Camera 世界位置保持不变
        Vector3 worldDelta = cameraWorldPos - mainCamera.position;
        cameraOffset.position += worldDelta;
    }
}

using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class CourtyardHighlightTourPlayer : MonoBehaviour
{
    [Header("References")]
    public CourtyardHighlightManager highlightManager;
    public Transform proxyParent;

    [Header("Playback")]
    public float secondsPerProxy = 5f;
    public bool useProxyStartSeconds = true;
    public bool autoFindProxies = true;
    public bool clearOnStop = true;
    public float sameTimeTolerance = 0.05f;
    public CourtyardHighlightProxy[] proxies;

    private Coroutine playCoroutine;
    private AudioSource playbackAudioSource;

    private void Awake()
    {
        if (highlightManager == null)
            highlightManager = FindObjectOfType<CourtyardHighlightManager>(true);
    }

    public void StartHighlightTour(AudioSource audioSource = null)
    {
        playbackAudioSource = audioSource;

        if (highlightManager == null)
            highlightManager = FindObjectOfType<CourtyardHighlightManager>(true);

        if (highlightManager == null)
        {
            Debug.LogWarning("CourtyardHighlightTourPlayer could not start because CourtyardHighlightManager is missing.");
            return;
        }

        StopHighlightTour();
        playCoroutine = StartCoroutine(PlayRoutine());
    }

    [ContextMenu("Start Highlight Tour")]
    public void StartHighlightTourFromInspector()
    {
        StartHighlightTour();
    }

    public void StopHighlightTour()
    {
        if (playCoroutine != null)
        {
            StopCoroutine(playCoroutine);
            playCoroutine = null;
        }

        if (clearOnStop && highlightManager != null)
            highlightManager.ClearHighlight();
    }

    [ContextMenu("Stop Highlight Tour")]
    public void StopHighlightTourFromInspector()
    {
        StopHighlightTour();
    }

    private IEnumerator PlayRoutine()
    {
        CourtyardHighlightProxy[] orderedProxies = ResolveOrderedProxies();
        if (orderedProxies == null || orderedProxies.Length == 0)
        {
            Debug.LogWarning("CourtyardHighlightTourPlayer has no CourtyardHighlightProxy objects.");
            yield break;
        }

        Debug.Log("Courtyard highlight sequence started. count=" + orderedProxies.Length);
        float startTime = Time.unscaledTime;
        int i = 0;
        while (i < orderedProxies.Length)
        {
            CourtyardHighlightProxy proxy = orderedProxies[i];
            if (proxy == null)
            {
                i++;
                continue;
            }

            float startSeconds = ResolveStartSeconds(proxy, i);
            while (GetPlaybackSeconds(startTime) < startSeconds)
                yield return null;

            List<CourtyardHighlightProxy> group = new List<CourtyardHighlightProxy>();
            int groupStartIndex = i;
            while (i < orderedProxies.Length)
            {
                CourtyardHighlightProxy groupProxy = orderedProxies[i];
                if (groupProxy != null && Mathf.Abs(ResolveStartSeconds(groupProxy, i) - startSeconds) <= sameTimeTolerance)
                    group.Add(groupProxy);
                else
                    break;

                i++;
            }

            highlightManager.HighlightGroup(group);
            Debug.Log(
                "Courtyard highlight sequence group start_index=" + (groupStartIndex + 1) +
                ", group_count=" + group.Count +
                ", startSeconds=" + startSeconds.ToString("0.00") +
                ", audioTime=" + GetPlaybackSeconds(startTime).ToString("0.00"));

            float nextStartSeconds = i < orderedProxies.Length
                ? ResolveStartSeconds(orderedProxies[i], i)
                : startSeconds + Mathf.Max(0.2f, secondsPerProxy);

            while (GetPlaybackSeconds(startTime) < nextStartSeconds)
                yield return null;
        }

        playCoroutine = null;
        Debug.Log("Courtyard highlight sequence finished.");
    }

    private CourtyardHighlightProxy[] ResolveOrderedProxies()
    {
        CourtyardHighlightProxy[] source = proxies;
        if ((source == null || source.Length == 0) && autoFindProxies)
        {
            source = proxyParent != null
                ? proxyParent.GetComponentsInChildren<CourtyardHighlightProxy>(true)
                : FindObjectsOfType<CourtyardHighlightProxy>(true);
        }

        if (source == null)
            return null;

        return source
            .Where(proxy => proxy != null)
            .OrderBy(proxy => proxy.order)
            .ThenBy(proxy => proxy.transform.GetSiblingIndex())
            .ToArray();
    }

    private float ResolveStartSeconds(CourtyardHighlightProxy proxy, int index)
    {
        if (useProxyStartSeconds && proxy != null && proxy.startSeconds >= 0f)
            return proxy.startSeconds;

        return index * Mathf.Max(0.2f, secondsPerProxy);
    }

    private float GetPlaybackSeconds(float startTime)
    {
        if (playbackAudioSource != null && playbackAudioSource.clip != null && playbackAudioSource.isPlaying)
            return playbackAudioSource.time;

        return Time.unscaledTime - startTime;
    }
}

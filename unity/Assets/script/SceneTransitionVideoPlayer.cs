using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;

public class SceneTransitionVideoPlayer : MonoBehaviour
{
    [System.Serializable]
    public class SceneVideoRoute
    {
        public string sceneName;
        public VideoClip videoClip;
        public string videoUrl;
    }

    public static SceneTransitionVideoPlayer Instance { get; private set; }

    [Header("Video Routes")]
    public SceneVideoRoute[] sceneVideos;
    public bool useResourceFallback = true;
    public string resourceFolder = "SceneTransitionVideos";
    public bool useStreamingAssetsFallback = true;
    public string streamingAssetsFolder = "SceneTransitionVideos";

    [Header("Overlay")]
    public bool useWorldSpaceCanvas = true;
    public float canvasDistanceMeters = 1.2f;
    public float canvasHeightMeters = 2.0f;
    public Color backgroundColor = Color.black;
    public int renderTextureWidth = 1280;
    public int renderTextureHeight = 720;
    public float prepareTimeoutSeconds = 5f;
    public float maxPlaybackStallSeconds = 8f;
    public float endFrameGraceSeconds = 0.35f;
    public float endTimeToleranceSeconds = 0.15f;
    public float postLoadHoldSeconds = 0.25f;
    public bool showBlackWhileLoadingAfterVideo = true;

    [Header("Performance")]
    public bool unloadCurrentContentBeforeVideo = true;
    public bool unloadUnusedAssetsBeforeVideo = true;

    private Canvas canvas;
    private RectTransform canvasRect;
    private RawImage videoImage;
    private Image backgroundImage;
    private VideoPlayer videoPlayer;
    private AudioSource audioSource;
    private RenderTexture renderTexture;
    private Coroutine activeRoutine;
    private bool videoFinished;
    private bool videoError;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        EnsureOverlay();
        HideOverlay();
    }

    public static SceneTransitionVideoPlayer GetOrCreate()
    {
        if (Instance != null)
            return Instance;

        SceneTransitionVideoPlayer existing = FindObjectOfType<SceneTransitionVideoPlayer>(true);
        if (existing != null)
            return existing;

        GameObject playerObject = new GameObject("SceneTransitionVideoPlayer");
        return playerObject.AddComponent<SceneTransitionVideoPlayer>();
    }

    public bool HasVideoForScene(string sceneName, VideoClip overrideClip, string overrideUrl)
    {
        return ResolveVideo(sceneName, overrideClip, overrideUrl, out _, out _);
    }

    public void PlayThenLoadScene(
        string sceneName,
        string spawnPointName,
        string spawnPointId,
        string requestedTargetName,
        VideoClip overrideClip,
        string overrideUrl)
    {
        if (activeRoutine != null)
            StopCoroutine(activeRoutine);

        activeRoutine = StartCoroutine(PlayThenLoadSceneRoutine(
            sceneName,
            spawnPointName,
            spawnPointId,
            requestedTargetName,
            overrideClip,
            overrideUrl));
    }

    public IEnumerator PlayThenLoadSceneAndWait(
        string sceneName,
        string spawnPointName,
        string spawnPointId,
        string requestedTargetName,
        VideoClip overrideClip,
        string overrideUrl)
    {
        if (activeRoutine != null)
        {
            StopCoroutine(activeRoutine);
            activeRoutine = null;
        }

        yield return PlayThenLoadSceneRoutine(
            sceneName,
            spawnPointName,
            spawnPointId,
            requestedTargetName,
            overrideClip,
            overrideUrl);
    }

    private IEnumerator PlayThenLoadSceneRoutine(
        string sceneName,
        string spawnPointName,
        string spawnPointId,
        string requestedTargetName,
        VideoClip overrideClip,
        string overrideUrl)
    {
        EnsureOverlay();
        ShowOverlay();
        yield return null;

        if (ShouldUnloadCurrentContentBeforeVideo())
        {
            yield return SceneBootstrapLoader.Instance.UnloadCurrentContentSceneAndWait(unloadUnusedAssetsBeforeVideo);
            yield return null;
        }

        if (ResolveVideo(sceneName, overrideClip, overrideUrl, out VideoClip clip, out string url))
        {
            yield return PlayVideoRoutine(clip, url);
            if (showBlackWhileLoadingAfterVideo)
                ShowBlackOverlayOnly();
        }

        DetachFromCameraBeforeSceneLoad();

        if (SceneBootstrapLoader.Instance != null)
        {
            yield return SceneBootstrapLoader.Instance.LoadContentSceneAndWait(
                sceneName,
                spawnPointName,
                spawnPointId,
                requestedTargetName);
        }
        else
        {
            AsyncOperation operation = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
            while (operation != null && !operation.isDone)
                yield return null;
        }

        if (postLoadHoldSeconds > 0f)
            yield return new WaitForSeconds(postLoadHoldSeconds);

        HideOverlay();
        activeRoutine = null;
    }

    private bool ShouldUnloadCurrentContentBeforeVideo()
    {
        if (!unloadCurrentContentBeforeVideo || SceneBootstrapLoader.Instance == null)
            return false;

        string currentContentSceneName = SceneBootstrapLoader.Instance.CurrentContentSceneName;
        if (string.IsNullOrWhiteSpace(currentContentSceneName))
            return false;

        Camera mainCamera = Camera.main;
        if (mainCamera != null &&
            string.Equals(mainCamera.gameObject.scene.name, currentContentSceneName, System.StringComparison.OrdinalIgnoreCase))
        {
            Debug.LogWarning(
                "Scene transition video skipped pre-unloading current content because the active camera is inside that content scene: " +
                currentContentSceneName);
            return false;
        }

        return true;
    }

    private void DetachFromCameraBeforeSceneLoad()
    {
        if (transform.parent == null)
            return;

        transform.SetParent(null, true);
        DontDestroyOnLoad(gameObject);
        Debug.Log("Scene transition video player detached from camera before loading content scene.");
    }

    private IEnumerator PlayVideoRoutine(VideoClip clip, string url)
    {
        videoFinished = false;
        videoError = false;
        videoPlayer.Stop();
        videoPlayer.clip = clip;
        videoPlayer.url = clip == null ? url : string.Empty;
        videoPlayer.isLooping = false;

        videoPlayer.Prepare();
        float deadline = Time.realtimeSinceStartup + Mathf.Max(0.1f, prepareTimeoutSeconds);
        while (!videoPlayer.isPrepared && Time.realtimeSinceStartup < deadline)
            yield return null;

        if (!videoPlayer.isPrepared)
        {
            Debug.LogWarning("Scene transition video prepare timed out. url=" + url + ", clip=" + (clip != null ? clip.name : "<none>"));
            yield break;
        }

        videoPlayer.Play();

        float playDeadline = Time.realtimeSinceStartup + 2f;
        while (!videoPlayer.isPlaying && !videoFinished && !videoError && Time.realtimeSinceStartup < playDeadline)
            yield return null;

        double expectedLength = ResolveExpectedLength(clip);
        float lastProgressTime = Time.realtimeSinceStartup;
        long lastFrame = videoPlayer.frame;
        double lastTime = videoPlayer.time;

        while (!videoFinished && !videoError)
        {
            bool reachedExpectedEnd = expectedLength > 0.1d && videoPlayer.time >= expectedLength - Mathf.Max(0.02f, endTimeToleranceSeconds);
            bool reachedFinalFrame = IsAtFinalFrame();
            if (reachedExpectedEnd)
                break;

            bool madeProgress = videoPlayer.frame != lastFrame || videoPlayer.time > lastTime + 0.001d;
            if (madeProgress)
            {
                lastFrame = videoPlayer.frame;
                lastTime = videoPlayer.time;
                lastProgressTime = Time.realtimeSinceStartup;
            }
            else if (reachedFinalFrame && Time.realtimeSinceStartup - lastProgressTime > Mathf.Max(0.05f, endFrameGraceSeconds))
            {
                break;
            }
            else if (Time.realtimeSinceStartup - lastProgressTime > Mathf.Max(1f, maxPlaybackStallSeconds))
            {
                Debug.LogWarning(
                    "Scene transition video stalled. url=" + url +
                    ", clip=" + (clip != null ? clip.name : "<none>") +
                    ", frame=" + videoPlayer.frame +
                    ", time=" + videoPlayer.time);
                break;
            }

            yield return null;
        }

        videoPlayer.Stop();
    }

    private bool IsAtFinalFrame()
    {
        if (videoPlayer == null || videoPlayer.frame < 0)
            return false;

        ulong frameCount = videoPlayer.frameCount;
        if (frameCount <= 1)
            return false;

        return (ulong)videoPlayer.frame >= frameCount - 2;
    }

    private double ResolveExpectedLength(VideoClip clip)
    {
        if (clip != null && clip.length > 0.1d)
            return clip.length;

        return videoPlayer.length > 0.1d ? videoPlayer.length : 0d;
    }

    private bool ResolveVideo(string sceneName, VideoClip overrideClip, string overrideUrl, out VideoClip clip, out string url)
    {
        clip = overrideClip;
        url = overrideUrl;

        if (clip != null || !string.IsNullOrWhiteSpace(url))
            return true;

        SceneVideoRoute route = FindRoute(sceneName);
        if (route != null)
        {
            clip = route.videoClip;
            url = route.videoUrl;
            if (clip != null || !string.IsNullOrWhiteSpace(url))
                return true;
        }

        if (useResourceFallback && !string.IsNullOrWhiteSpace(sceneName))
        {
            clip = Resources.Load<VideoClip>(resourceFolder.TrimEnd('/') + "/" + sceneName);
            if (clip != null)
                return true;
        }

        if (useStreamingAssetsFallback && !string.IsNullOrWhiteSpace(sceneName))
        {
            string path = Path.Combine(Application.streamingAssetsPath, streamingAssetsFolder, sceneName + ".mp4");
            if (File.Exists(path))
            {
                url = path;
                return true;
            }
        }

        return false;
    }

    private SceneVideoRoute FindRoute(string sceneName)
    {
        if (sceneVideos == null || string.IsNullOrWhiteSpace(sceneName))
            return null;

        foreach (SceneVideoRoute route in sceneVideos)
        {
            if (route != null && string.Equals(route.sceneName, sceneName, System.StringComparison.OrdinalIgnoreCase))
                return route;
        }

        return null;
    }

    private void EnsureOverlay()
    {
        if (canvas != null)
            return;

        renderTexture = new RenderTexture(
            Mathf.Max(256, renderTextureWidth),
            Mathf.Max(256, renderTextureHeight),
            0,
            RenderTextureFormat.ARGB32);
        renderTexture.name = "SceneTransitionVideoTexture";
        renderTexture.Create();

        canvas = gameObject.AddComponent<Canvas>();
        canvas.sortingOrder = 32767;
        canvasRect = canvas.GetComponent<RectTransform>();

        if (useWorldSpaceCanvas && Camera.main != null)
        {
            canvas.renderMode = RenderMode.WorldSpace;
            transform.SetParent(Camera.main.transform, false);
            transform.localPosition = Vector3.forward * Mathf.Max(0.1f, canvasDistanceMeters);
            transform.localRotation = Quaternion.identity;

            float height = Mathf.Max(0.2f, canvasHeightMeters);
            float width = height * 16f / 9f;
            canvasRect.sizeDelta = new Vector2(width, height);
            canvasRect.localScale = Vector3.one;
        }
        else
        {
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvasRect.sizeDelta = Vector2.zero;
        }

        GameObject backgroundObject = new GameObject("Background");
        backgroundObject.transform.SetParent(transform, false);
        backgroundImage = backgroundObject.AddComponent<Image>();
        backgroundImage.color = backgroundColor;
        StretchToParent(backgroundImage.rectTransform);

        GameObject videoObject = new GameObject("Video");
        videoObject.transform.SetParent(transform, false);
        videoImage = videoObject.AddComponent<RawImage>();
        videoImage.texture = renderTexture;
        videoImage.color = Color.white;
        StretchToParent(videoImage.rectTransform);

        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;

        videoPlayer = gameObject.AddComponent<VideoPlayer>();
        videoPlayer.playOnAwake = false;
        videoPlayer.waitForFirstFrame = true;
        videoPlayer.skipOnDrop = false;
        videoPlayer.renderMode = VideoRenderMode.RenderTexture;
        videoPlayer.targetTexture = renderTexture;
        videoPlayer.audioOutputMode = VideoAudioOutputMode.AudioSource;
        videoPlayer.SetTargetAudioSource(0, audioSource);
        videoPlayer.loopPointReached += OnVideoLoopPointReached;
        videoPlayer.errorReceived += OnVideoErrorReceived;
    }

    private void ShowOverlay()
    {
        if (canvas == null)
            return;

        if (useWorldSpaceCanvas && Camera.main != null && transform.parent != Camera.main.transform)
        {
            transform.SetParent(Camera.main.transform, false);
            transform.localPosition = Vector3.forward * Mathf.Max(0.1f, canvasDistanceMeters);
            transform.localRotation = Quaternion.identity;
        }

        canvas.enabled = true;
        if (videoImage != null)
            videoImage.enabled = true;
    }

    private void ShowBlackOverlayOnly()
    {
        if (canvas != null)
            canvas.enabled = true;

        if (backgroundImage != null)
            backgroundImage.enabled = true;

        if (videoImage != null)
            videoImage.enabled = false;
    }

    private void HideOverlay()
    {
        if (videoPlayer != null)
            videoPlayer.Stop();

        if (canvas != null)
            canvas.enabled = false;
    }

    private void StretchToParent(RectTransform rectTransform)
    {
        rectTransform.anchorMin = Vector2.zero;
        rectTransform.anchorMax = Vector2.one;
        rectTransform.offsetMin = Vector2.zero;
        rectTransform.offsetMax = Vector2.zero;
    }

    private void OnVideoLoopPointReached(VideoPlayer source)
    {
        videoFinished = true;
    }

    private void OnVideoErrorReceived(VideoPlayer source, string message)
    {
        videoError = true;
        Debug.LogWarning("Scene transition video error: " + message);
    }

    private void OnDestroy()
    {
        if (videoPlayer != null)
        {
            videoPlayer.loopPointReached -= OnVideoLoopPointReached;
            videoPlayer.errorReceived -= OnVideoErrorReceived;
        }

        if (renderTexture != null)
        {
            renderTexture.Release();
            Destroy(renderTexture);
        }
    }
}

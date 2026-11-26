using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

public class VoiceApiClient : MonoBehaviour
{
    [Header("Backend")]
    public string baseUrl = "http://127.0.0.1:8000";
    public int timeoutSeconds = 120;

    public IEnumerator SendClientEvent(
        string eventName,
        string sessionId,
        string detailJson,
        Action<string> onError = null)
    {
        ClientEventPayload payload = new ClientEventPayload
        {
            event_name = eventName,
            session_id = sessionId,
            detail_json = detailJson
        };

        string json = JsonUtility.ToJson(payload);
        byte[] body = Encoding.UTF8.GetBytes(json);

        using (UnityWebRequest request = new UnityWebRequest(BuildUrl("/api/client-event"), "POST"))
        {
            request.uploadHandler = new UploadHandlerRaw(body);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            request.timeout = timeoutSeconds;

            yield return request.SendWebRequest();

            if (request.result != UnityWebRequest.Result.Success)
            {
                string error = $"{request.responseCode}: {request.error}";
                if (onError != null)
                    onError.Invoke(error);
                else
                    Debug.LogWarning("Client event failed: " + error);
            }
            else
            {
                Debug.Log("Client event sent: " + eventName);
            }
        }
    }

    public IEnumerator AskByAudio(
        byte[] audioBytes,
        string sessionId,
        string sceneContextJson,
        bool enableTts,
        Action<AskByAudioResponse> onSuccess,
        Action<string> onError)
    {
        if (audioBytes == null || audioBytes.Length == 0)
        {
            onError?.Invoke("Recorded audio is empty.");
            yield break;
        }

        WWWForm form = new WWWForm();
        form.AddBinaryData("audio", audioBytes, "recording.wav", "audio/wav");
        form.AddField("session_id", sessionId);
        form.AddField("enable_tts", enableTts ? "true" : "false");

        if (!string.IsNullOrWhiteSpace(sceneContextJson))
            form.AddField("scene_context", sceneContextJson);

        using (UnityWebRequest request = UnityWebRequest.Post(BuildUrl("/api/ask-by-audio"), form))
        {
            request.timeout = timeoutSeconds;
            yield return request.SendWebRequest();

            if (request.result != UnityWebRequest.Result.Success)
            {
                onError?.Invoke($"{request.responseCode}: {request.error}\n{request.downloadHandler.text}");
                yield break;
            }

            AskByAudioResponse response = JsonUtility.FromJson<AskByAudioResponse>(request.downloadHandler.text);
            if (response == null || !response.success)
            {
                onError?.Invoke("Backend response format is invalid.");
                yield break;
            }

            onSuccess?.Invoke(response);
        }
    }

    public IEnumerator DownloadAudioClip(
        string audioUrl,
        Action<AudioClip> onSuccess,
        Action<string> onError)
    {
        if (string.IsNullOrWhiteSpace(audioUrl))
        {
            onError?.Invoke("Backend did not return an audio URL.");
            yield break;
        }

        string builtUrl = BuildUrl(audioUrl);
        AudioType audioType = InferAudioType(builtUrl);

        using (UnityWebRequest request = UnityWebRequestMultimedia.GetAudioClip(builtUrl, audioType))
        {
            request.timeout = timeoutSeconds;
            yield return request.SendWebRequest();

            if (request.result != UnityWebRequest.Result.Success)
            {
                onError?.Invoke($"{request.responseCode}: {request.error}");
                yield break;
            }

            onSuccess?.Invoke(DownloadHandlerAudioClip.GetContent(request));
        }
    }

    public IEnumerator SynthesizeTextToSpeech(
        string text,
        string sessionId,
        Action<TtsResponse> onSuccess,
        Action<string> onError)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            onError?.Invoke("TTS text is empty.");
            yield break;
        }

        TtsRequestPayload payload = new TtsRequestPayload
        {
            text = text,
            session_id = sessionId
        };

        string json = JsonUtility.ToJson(payload);
        byte[] body = Encoding.UTF8.GetBytes(json);

        using (UnityWebRequest request = new UnityWebRequest(BuildUrl("/api/tts"), "POST"))
        {
            request.uploadHandler = new UploadHandlerRaw(body);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            request.timeout = timeoutSeconds;

            yield return request.SendWebRequest();

            if (request.result != UnityWebRequest.Result.Success)
            {
                onError?.Invoke($"{request.responseCode}: {request.error}\n{request.downloadHandler.text}");
                yield break;
            }

            TtsResponse response = JsonUtility.FromJson<TtsResponse>(request.downloadHandler.text);
            if (response == null || !response.success || string.IsNullOrWhiteSpace(response.audio_url))
            {
                onError?.Invoke("Backend TTS response format is invalid.");
                yield break;
            }

            onSuccess?.Invoke(response);
        }
    }

    public IEnumerator SynthesizeTourNarration(
        string sceneName,
        string sessionId,
        Action<TtsResponse> onSuccess,
        Action<string> onError)
    {
        if (string.IsNullOrWhiteSpace(sceneName))
        {
            onError?.Invoke("Tour narration scene name is empty.");
            yield break;
        }

        TourNarrationRequestPayload payload = new TourNarrationRequestPayload
        {
            scene_name = sceneName,
            session_id = sessionId
        };

        string json = JsonUtility.ToJson(payload);
        byte[] body = Encoding.UTF8.GetBytes(json);

        using (UnityWebRequest request = new UnityWebRequest(BuildUrl("/api/tour-narration/tts"), "POST"))
        {
            request.uploadHandler = new UploadHandlerRaw(body);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            request.timeout = timeoutSeconds;

            yield return request.SendWebRequest();

            if (request.result != UnityWebRequest.Result.Success)
            {
                onError?.Invoke($"{request.responseCode}: {request.error}\n{request.downloadHandler.text}");
                yield break;
            }

            TtsResponse response = JsonUtility.FromJson<TtsResponse>(request.downloadHandler.text);
            if (response == null || !response.success || string.IsNullOrWhiteSpace(response.audio_url))
            {
                onError?.Invoke("Backend tour narration response format is invalid.");
                yield break;
            }

            onSuccess?.Invoke(response);
        }
    }

    public string BuildUrl(string pathOrUrl)
    {
        pathOrUrl = (pathOrUrl ?? string.Empty).Trim();
        if (pathOrUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            pathOrUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return pathOrUrl;
        }

        string normalizedBaseUrl = NormalizeBaseUrl(baseUrl);
        string builtUrl = $"{normalizedBaseUrl.TrimEnd('/')}/{pathOrUrl.TrimStart('/')}";
        Debug.Log("VoiceApiClient URL: " + builtUrl);
        return builtUrl;
    }

    private string NormalizeBaseUrl(string value)
    {
        string normalized = (value ?? string.Empty)
            .Trim()
            .Replace('：', ':')
            .Replace(" ", "");

        if (string.IsNullOrEmpty(normalized))
            normalized = "http://127.0.0.1:8000";

        if (!normalized.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !normalized.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            normalized = "http://" + normalized;
        }

        if (!Uri.TryCreate(normalized, UriKind.Absolute, out Uri uri))
        {
            Debug.LogError("Invalid VoiceApiClient baseUrl: [" + value + "]. Please use http://127.0.0.1:8000 for USB debugging.");
            return "http://127.0.0.1:8000";
        }

        if (uri.Port < 0 || uri.Port > 65535)
        {
            Debug.LogError("Invalid VoiceApiClient baseUrl port: [" + value + "]. Please use http://127.0.0.1:8000 for USB debugging.");
            return "http://127.0.0.1:8000";
        }

        return uri.GetLeftPart(UriPartial.Authority);
    }

    private AudioType InferAudioType(string url)
    {
        string cleanUrl = (url ?? string.Empty).Split('?')[0].ToLowerInvariant();
        if (cleanUrl.EndsWith(".wav"))
            return AudioType.WAV;
        if (cleanUrl.EndsWith(".ogg"))
            return AudioType.OGGVORBIS;
        if (cleanUrl.EndsWith(".mp3"))
            return AudioType.MPEG;
        return AudioType.MPEG;
    }
}

[Serializable]
public class AskByAudioResponse
{
    public bool success;
    public string user_text;
    public string answer_text;
    public string session_id;
    public string audio_url;
    public string mime_type;
    public VoiceCommand command;
}

[Serializable]
public class VoiceCommand
{
    public string type;
    public VoiceCommandParams @params;
    public float confidence;
}

[Serializable]
public class VoiceCommandParams
{
    public string route_id;
    public string target_name;
    public string target_type;
    public float speed;
    public float radius;
    public float duration_seconds;
}

[Serializable]
public class ClientEventPayload
{
    public string event_name;
    public string session_id;
    public string detail_json;
}

[Serializable]
public class TtsRequestPayload
{
    public string text;
    public string session_id;
}

[Serializable]
public class TourNarrationRequestPayload
{
    public string scene_name;
    public string session_id;
}

[Serializable]
public class TtsResponse
{
    public bool success;
    public string audio_url;
    public string session_id;
    public string mime_type;
}

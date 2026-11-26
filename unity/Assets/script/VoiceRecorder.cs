using System;
using System.IO;
using UnityEngine;

#if UNITY_ANDROID
using UnityEngine.Android;
#endif

public class VoiceRecorder : MonoBehaviour
{
    public int sampleRate = 16000;
    public int maxRecordSeconds = 15;

    private AudioClip recordingClip;
    private string deviceName;
    private bool isRecording;

    public bool IsRecording => isRecording;

    public bool EnsurePermission()
    {
#if UNITY_ANDROID
        if (!Permission.HasUserAuthorizedPermission(Permission.Microphone))
        {
            Permission.RequestUserPermission(Permission.Microphone);
            return false;
        }
#endif
        return true;
    }

    public bool StartRecording()
    {
        if (!EnsurePermission())
        {
            Debug.LogWarning("Waiting for microphone permission.");
            return false;
        }

        if (Microphone.devices.Length == 0)
        {
            Debug.LogWarning("No microphone device is available.");
            return false;
        }

        deviceName = Microphone.devices[0];
        recordingClip = Microphone.Start(deviceName, false, maxRecordSeconds, sampleRate);
        isRecording = recordingClip != null;
        return isRecording;
    }

    public byte[] StopAndGetWav()
    {
        if (!isRecording || recordingClip == null)
            return Array.Empty<byte>();

        int position = Microphone.GetPosition(deviceName);
        Microphone.End(deviceName);
        isRecording = false;

        if (position <= 0)
            position = recordingClip.samples;

        int channels = recordingClip.channels;
        float[] samples = new float[position * channels];
        recordingClip.GetData(samples, 0);
        return EncodeWav(samples, channels, sampleRate);
    }

    private static byte[] EncodeWav(float[] samples, int channels, int frequency)
    {
        using (MemoryStream stream = new MemoryStream())
        using (BinaryWriter writer = new BinaryWriter(stream))
        {
            int sampleCount = samples.Length;
            int byteCount = sampleCount * 2;

            writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
            writer.Write(36 + byteCount);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVE"));
            writer.Write(System.Text.Encoding.ASCII.GetBytes("fmt "));
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)channels);
            writer.Write(frequency);
            writer.Write(frequency * channels * 2);
            writer.Write((short)(channels * 2));
            writer.Write((short)16);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("data"));
            writer.Write(byteCount);

            for (int i = 0; i < sampleCount; i++)
            {
                float clamped = Mathf.Clamp(samples[i], -1f, 1f);
                writer.Write((short)(clamped * short.MaxValue));
            }

            return stream.ToArray();
        }
    }
}

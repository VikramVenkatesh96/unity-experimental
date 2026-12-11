// DevnagriTTSProvider.cs — Devnagri AI Text-to-Speech backend.
// API: https://api.devnagri.com/platform/v2/text-to-speech (Bearer auth, returns raw WAV).
// Attach alongside TTSController on the same GameObject and wire in the Inspector.
// POC only — proxy the API key through your own server before shipping.

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;

public class DevnagriTTSProvider : TTSProvider
{
    [Header("Devnagri API")]
    [Tooltip("Model identifier. Currently: dvn-tts-v1")]
    [SerializeField] private string model = "dvn-tts-v1";

    [Header("Voice")]
    [SerializeField] private TMP_Dropdown emotionDropdown;
[Header("Audio Parameters")]
    [Range(0.5f, 2f)] [SerializeField] private float speed = 1f;
    [SerializeField]  private bool normalize = true;

    [Header("Advanced")]
    [Range(0f, 1f)]   [SerializeField] private float temperature = 0.7f;
    [Range(0f, 1f)]   [SerializeField] private float topP = 0.95f;
    [Range(1, 100)]   [SerializeField] private int   topK = 50;

    [Header("Reference Voice (Voice Cloning)")]
    [Tooltip("ScriptableObject containing developer-configured voice samples. " +
             "Create via Assets > Create > TTS > Devnagri Voice Profile.")]
    [SerializeField] private DevnagriVoiceProfile voiceProfile;
    [Tooltip("Dropdown shown to users. Populated automatically from the Voice Profile asset.")]
    [SerializeField] private TMP_Dropdown voiceProfileDropdown;

    [Header("Test (Editor Only)")]
    [SerializeField] private string testText = "Hello, this is a Devnagri TTS test.";

    // Index 0 = None (no tag). Remaining values map to <|emotion:X|> prefix.
    private static readonly string[] Emotions =
    {
        "None", "affection", "amusement", "anger", "arousal", "awe", "bitterness",
        "confusion", "contemplation", "contentment", "determination", "disgust",
        "elation", "enthusiasm", "fear", "helplessness", "longing", "pride",
        "relief", "sadness", "shame", "surprise"
    };

    private const string ApiUrl = "https://api.devnagri.com/platform/v2/text-to-speech";

    public override int MaxCharacters => 5000;

    // Right-click the component in the Inspector → "Test Speak" to verify the API
    // without needing any UI wired up.
    [ContextMenu("Test Speak")]
    private void TestSpeak() => StartCoroutine(TestSpeakRoutine());

    private IEnumerator TestSpeakRoutine()
    {
        Debug.Log("[DevnagriTTS] Starting test synthesis…");
        yield return Synthesize(
            testText,
            onSuccess: bytes =>
            {
                string path = Path.Combine(Application.temporaryCachePath, "devnagri_test.wav");
                File.WriteAllBytes(path, bytes);
                Debug.Log($"[DevnagriTTS] Test OK — {bytes.Length} bytes saved to: {path}");
            },
            onError: err => Debug.LogError($"[DevnagriTTS] Test failed: {err}")
        );
    }

    private void Awake()
    {
        if (emotionDropdown != null)
        {
            emotionDropdown.ClearOptions();
            emotionDropdown.AddOptions(new List<string>(Emotions));
        }

        PopulateVoiceDropdown();
    }

    private void PopulateVoiceDropdown()
    {
        if (voiceProfileDropdown == null || voiceProfile == null) return;

        voiceProfileDropdown.ClearOptions();
        var options = new List<string>();
        foreach (var v in voiceProfile.voices)
            options.Add(v.voiceName);
        voiceProfileDropdown.AddOptions(options);
    }

    public override IEnumerator Synthesize(string text, Action<byte[]> onSuccess, Action<string> onError)
    {
        string apiKey = ApiKeyStore.Get(ApiKeyStore.KeyDevnagri);
        if (string.IsNullOrEmpty(apiKey))
        {
            onError?.Invoke("Devnagri API key not set. Open Tools > TTS > API Key Setup.");
            yield break;
        }

        if (voiceProfile == null || voiceProfile.voices.Count == 0)
        {
            onError?.Invoke("Voice profile is not assigned or empty. Assign a DevnagriVoiceProfile asset in the Inspector.");
            yield break;
        }

        int voiceIndex = voiceProfileDropdown != null ? voiceProfileDropdown.value : 0;
        var entry = voiceProfile.Get(voiceIndex);

        if (entry == null)
        {
            onError?.Invoke($"Voice profile entry at index {voiceIndex} is missing.");
            yield break;
        }

        byte[] jsonBytes = Encoding.UTF8.GetBytes(BuildRequestJson(text, entry));

        using (var req = new UnityWebRequest(ApiUrl, "POST"))
        {
            req.uploadHandler   = new UploadHandlerRaw(jsonBytes);
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");
            req.SetRequestHeader("Authorization", "Bearer " + apiKey);

            yield return req.SendWebRequest();

            if (req.result != UnityWebRequest.Result.Success)
            {
                onError?.Invoke($"Error {req.responseCode}: {req.downloadHandler.text}");
                yield break;
            }

            onSuccess?.Invoke(req.downloadHandler.data);
        }
    }

    private string BuildRequestJson(string text, DevnagriVoiceProfile.VoiceEntry entry)
    {
        string gender = entry.gender.ToString().ToLower();
        var ic = System.Globalization.CultureInfo.InvariantCulture;

        int emotionIndex = emotionDropdown != null ? emotionDropdown.value : 0;
        string inputText = emotionIndex > 0 ? $"<|emotion:{Emotions[emotionIndex]}|>{text}" : text;

        var sb = new StringBuilder();
        sb.Append("{");
        sb.Append($"\"model\":{JsonStr(model)},");
        sb.Append($"\"input\":{JsonStr(inputText)},");
        sb.Append($"\"response_format\":\"wav\",");
        sb.Append($"\"stream\":false,");
        sb.Append($"\"gender\":{JsonStr(gender)},");
        sb.Append($"\"speed\":{speed.ToString("F2", ic)},");
        sb.Append($"\"normalize\":{(normalize ? "true" : "false")},");
        sb.Append($"\"temperature\":{temperature.ToString("F2", ic)},");
        sb.Append($"\"top_p\":{topP.ToString("F2", ic)},");
        sb.Append($"\"top_k\":{topK}");

        if (!string.IsNullOrEmpty(entry.sampleUrl) && !string.IsNullOrEmpty(entry.transcript))
            sb.Append($",\"references\":[{{\"audio_path\":{JsonStr(entry.sampleUrl)},\"text\":{JsonStr(entry.transcript)}}}]");

        sb.Append("}");
        return sb.ToString();
    }

    private static string JsonStr(string s) =>
        "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"")
                .Replace("\n", "\\n").Replace("\r", "\\r").Replace("\t", "\\t") + "\"";
}

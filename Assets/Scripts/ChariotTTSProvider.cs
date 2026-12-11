using System.Collections;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

public class ChariotTTSProvider : TTSProvider
{
    [Header("Chariot API")]
    [Tooltip("chariot-v0 (max 700 chars, speed 1.0 only) or chariot-multilingual-v1 (max 1000 chars)")]
    [SerializeField] private string modelType = "chariot-v0";
    [Range(0.5f, 2f)] [SerializeField] private float speed = 1f;

    [Header("Voice Selection UI")]
    [SerializeField] private TMP_Dropdown voiceDropdown;
    [Tooltip("Row/panel containing the custom voice ID input. Hidden unless 'Custom' is selected.")]
    [SerializeField] private GameObject customVoiceIdRow;
    [SerializeField] private TMP_InputField customVoiceIdField;

    // Replace placeholder IDs with real ones from https://api.chariot.in/v1/voices
    private static readonly (string label, string id)[] PresetVoices =
    {
        ("Jaskaran (Male)", "13e8ddf1-b764-4d0e-811e-adc98b0ec9f0"),
        ("Nathan (Male)",   "25f73114-316a-4e61-bf8d-93f3c3b2baae"),
        ("Devika (Female)", "8c26e78e-63e4-4111-9d21-a9b948455461"),
        ("Mia (Female)",    "909b5ef9-8388-4da4-ba39-974a545edc91"),
        ("Custom...",       ""),
    };
    private const int CustomVoiceIndex = 4;
    private const string TtsUrl = "https://api.chariot.in/v1/tts";

    public override int MaxCharacters => modelType == "chariot-v0" ? 700 : 1000;

    private void Awake()
    {
        if (voiceDropdown == null) return;

        voiceDropdown.ClearOptions();
        var options = new System.Collections.Generic.List<string>();
        foreach (var v in PresetVoices) options.Add(v.label);
        voiceDropdown.AddOptions(options);
        voiceDropdown.onValueChanged.AddListener(OnVoiceDropdownChanged);
        OnVoiceDropdownChanged(voiceDropdown.value);
    }

    private void OnVoiceDropdownChanged(int index)
    {
        if (customVoiceIdRow != null)
            customVoiceIdRow.SetActive(index == CustomVoiceIndex);
    }

    private string GetSelectedVoiceId()
    {
        if (voiceDropdown == null) return PresetVoices[0].id;
        int index = voiceDropdown.value;
        if (index == CustomVoiceIndex)
            return customVoiceIdField != null ? customVoiceIdField.text.Trim() : "";
        return PresetVoices[index].id;
    }

    public override IEnumerator Synthesize(string text, System.Action<byte[]> onSuccess, System.Action<string> onError)
    {
        string apiKey = ApiKeyStore.Get(ApiKeyStore.KeyChariot);
        if (string.IsNullOrEmpty(apiKey))
        {
            onError?.Invoke("Chariot API key not set. Open Tools > TTS > API Key Setup.");
            yield break;
        }

        string voiceId = GetSelectedVoiceId();
        if (string.IsNullOrEmpty(voiceId))
        {
            onError?.Invoke("Enter a voice ID in the Custom field.");
            yield break;
        }

        var body = new TtsRequest
        {
            voice_id = voiceId,
            text = text,
            model_type = modelType,
            speed = modelType == "chariot-v0" ? 1f : speed,
            optimize_streaming_latency = 0
        };
        byte[] json = Encoding.UTF8.GetBytes(JsonUtility.ToJson(body));

        using (var req = new UnityWebRequest(TtsUrl, "POST"))
        {
            req.uploadHandler = new UploadHandlerRaw(json);
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");
            req.SetRequestHeader("chariotai-api-key", apiKey);

            yield return req.SendWebRequest();

            if (req.result != UnityWebRequest.Result.Success)
            {
                // 401 bad key · 403 no credits · 404 bad voice · 422 validation · 429 concurrency limit
                onError?.Invoke($"Error {req.responseCode}: {req.downloadHandler.text}");
                yield break;
            }

            Debug.Log($"[ChariotTTS] Credits used: {req.GetResponseHeader("Credit-Utilized")}, " +
                      $"Inference-Id: {req.GetResponseHeader("Inference-Id")}");
            onSuccess?.Invoke(req.downloadHandler.data);
        }
    }

    [System.Serializable]
    private class TtsRequest
    {
        public string voice_id;
        public string text;
        public string model_type;
        public float speed;
        public int optimize_streaming_latency;
    }
}

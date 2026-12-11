using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

public class GoogleTTSProvider : TTSProvider
{
    [Header("Google Cloud TTS API")]
    [Tooltip("POC only — proxy through your own server before shipping.")]
    [SerializeField] private string apiKey = "AIzaSyANq0Dm41pKV2BZ-SubzGrCjlkkj9cGU-Y  ";

    [Header("Voice Selection UI")]
    [SerializeField] private TMP_Dropdown voiceDropdown;
    [Tooltip("Row/panel containing the custom voice name input. Hidden unless 'Custom' is selected.")]
    [SerializeField] private GameObject customVoiceRow;
    [SerializeField] private TMP_InputField customVoiceField;
    [Tooltip("BCP-47 language code used when a custom voice name is entered, e.g. en-US.")]
    [SerializeField] private string customLanguageCode = "en-US";

    [Header("Audio Settings")]
    [Range(0.25f, 4f)]  [SerializeField] private float speakingRate = 1f;
    [Range(-20f, 20f)]  [SerializeField] private float pitch = 0f;

    // A handful of Neural2 voices — see https://cloud.google.com/text-to-speech/docs/voices for the full list.
    private static readonly (string label, string languageCode, string name, string gender)[] PresetVoices =
    {
        ("Aria (en-US, F)",     "en-US", "en-US-Neural2-C", "FEMALE"),
        ("Brian (en-US, M)",    "en-US", "en-US-Neural2-D", "MALE"),
        ("Scarlett (en-GB, F)", "en-GB", "en-GB-Neural2-A", "FEMALE"),
        ("Oliver (en-GB, M)",   "en-GB", "en-GB-Neural2-B", "MALE"),
        ("Custom...",           "",      "",                 "NEUTRAL"),
    };
    private const int CustomVoiceIndex = 4;

    private const string ApiUrl = "https://texttospeech.googleapis.com/v1/text:synthesize";

    public override int MaxCharacters => 5000;
    public override AudioType AudioFormat => AudioType.MPEG;
    public override string FileExtension => "mp3";

    private void Awake()
    {
        if (voiceDropdown == null) return;

        voiceDropdown.ClearOptions();
        var options = new List<string>();
        foreach (var v in PresetVoices) options.Add(v.label);
        voiceDropdown.AddOptions(options);
        voiceDropdown.onValueChanged.AddListener(OnVoiceDropdownChanged);
        OnVoiceDropdownChanged(voiceDropdown.value);
    }

    private void OnVoiceDropdownChanged(int index)
    {
        if (customVoiceRow != null)
            customVoiceRow.SetActive(index == CustomVoiceIndex);
    }

    private (string languageCode, string name, string gender) GetSelectedVoice()
    {
        int index = voiceDropdown != null ? voiceDropdown.value : 0;

        if (index == CustomVoiceIndex)
        {
            string name = customVoiceField != null ? customVoiceField.text.Trim() : "";
            return (customLanguageCode, name, "NEUTRAL");
        }

        var v = PresetVoices[index];
        return (v.languageCode, v.name, v.gender);
    }

    public override IEnumerator Synthesize(string text, Action<byte[]> onSuccess, Action<string> onError)
    {
        if (string.IsNullOrEmpty(apiKey))
        {
            onError?.Invoke("Google TTS API key is not set.");
            yield break;
        }

        var (languageCode, voiceName, gender) = GetSelectedVoice();
        if (string.IsNullOrEmpty(voiceName))
        {
            onError?.Invoke("Enter a voice name in the Custom field.");
            yield break;
        }

        byte[] jsonBytes = Encoding.UTF8.GetBytes(BuildRequestJson(text, languageCode, voiceName, gender));
        string url = $"{ApiUrl}?key={UnityWebRequest.EscapeURL(apiKey)}";

        using (var req = new UnityWebRequest(url, "POST"))
        {
            req.uploadHandler   = new UploadHandlerRaw(jsonBytes);
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");

            yield return req.SendWebRequest();

            if (req.result != UnityWebRequest.Result.Success)
            {
                onError?.Invoke($"Error {req.responseCode}: {req.downloadHandler.text}");
                yield break;
            }

            string audioContent = ParseAudioContent(req.downloadHandler.text);
            if (string.IsNullOrEmpty(audioContent))
            {
                onError?.Invoke("Could not parse audioContent from response.");
                yield break;
            }

            onSuccess?.Invoke(Convert.FromBase64String(audioContent));
        }
    }

    private string BuildRequestJson(string text, string languageCode, string voiceName, string gender)
    {
        // Manual JSON — avoids a Newtonsoft dependency for the POC.
        return $@"{{
  ""input"": {{ ""text"": {JsonEscapeString(text)} }},
  ""voice"": {{
    ""languageCode"": ""{languageCode}"",
    ""name"": ""{voiceName}"",
    ""ssmlGender"": ""{gender}""
  }},
  ""audioConfig"": {{
    ""audioEncoding"": ""MP3"",
    ""speakingRate"": {speakingRate.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)},
    ""pitch"": {pitch.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)}
  }}
}}";
    }

    // Extracts "audioContent":"<value>" without pulling in a JSON library.
    private static string ParseAudioContent(string json)
    {
        const string key = "\"audioContent\":\"";
        int start = json.IndexOf(key, StringComparison.Ordinal);
        if (start < 0) return null;
        start += key.Length;
        int end = json.IndexOf('"', start);
        return end < 0 ? null : json.Substring(start, end - start);
    }

    private static string JsonEscapeString(string s) =>
        "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"")
                .Replace("\n", "\\n").Replace("\r", "\\r").Replace("\t", "\\t") + "\"";
}

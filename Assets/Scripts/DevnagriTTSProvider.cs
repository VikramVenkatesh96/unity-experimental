// DevnagriTTSProvider.cs — Devnagri AI Text-to-Speech backend.
// API: https://api.devnagri.com/platform/v2/text-to-speech (Bearer auth, returns raw WAV).
// Attach alongside TTSController on the same GameObject and wire in the Inspector.
// POC only — proxy the API key through your own server before shipping.
//
// Reference Voice (voice cloning):
//   The Devnagri API needs a *publicly accessible* URL for the reference audio — a local
//   file path can't be reached by their servers. This provider handles that by uploading
//   the local file to Firebase Storage first, then using the resulting download URL.
//   The upload is cached by file path so it only re-uploads when the path changes.
//
//   Firebase Storage setup (one-time):
//     1. Create a Firebase project and a Storage bucket.
//     2. For the POC, set Storage rules to allow unauthenticated writes:
//          rules_version = '2';
//          service firebase.storage {
//            match /b/{bucket}/o {
//              match /tts_reference/{file} { allow read, write; }
//            }
//          }
//     3. Paste the bucket name (e.g. "myproject.appspot.com") into the Inspector.

using System;
using System.Collections;
using System.IO;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

public class DevnagriTTSProvider : TTSProvider
{
    [Header("Devnagri API")]
    [Tooltip("POC only — proxy through your own server before shipping.")]
    [SerializeField] private string apiKey = "devnagri_01102b8cf47211f196e942010aa00fc7";
    [Tooltip("Model identifier. Currently: dvm-tts-v1")]
    [SerializeField] private string model = "dvm-tts-v1";

    [Header("Voice")]
    [SerializeField] private TMP_Dropdown genderDropdown;
    [Tooltip("Optional specific voice ID. Leave blank to let gender control selection.")]
    [SerializeField] private string voiceId = "";

    [Header("Audio Parameters")]
    [Range(0.5f, 2f)] [SerializeField] private float speed = 1f;
    [SerializeField]  private bool normalize = true;

    [Header("Advanced")]
    [Range(0f, 1f)]   [SerializeField] private float temperature = 0.7f;
    [Range(0f, 1f)]   [SerializeField] private float topP = 0.95f;
    [Range(1, 100)]   [SerializeField] private int   topK = 50;

    [Header("Reference Voice (Voice Cloning)")]
    [Tooltip("Enable to send a reference audio sample, guiding the model to match that speaker.")]
    [SerializeField] private bool useReferenceVoice = false;
    [Tooltip("Panel shown when reference voice is enabled.")]
    [SerializeField] private GameObject referenceVoicePanel;

    [Tooltip("Absolute path to the local audio file (WAV or MP3) used as the reference voice.")]
    [SerializeField] private TMP_InputField localFilePathField;
    [Tooltip("Button that triggers an upload of the local file to Firebase Storage.")]
    [SerializeField] private Button uploadReferenceButton;
    [Tooltip("Shows upload progress / cached status.")]
    [SerializeField] private TMP_Text uploadStatusText;

    [Tooltip("Exact transcript of the reference audio — accuracy improves cloning quality.")]
    [SerializeField] private TMP_InputField referenceTranscriptField;

    [Header("Firebase Storage (for reference voice upload)")]
    [Tooltip("Your Firebase Storage bucket, e.g. myproject.appspot.com")]
    [SerializeField] private string firebaseBucket = "";

    // ── internals ──────────────────────────────────────────────────────────────

    private static readonly string[] GenderOptions = { "female", "male" };
    private const string ApiUrl = "https://api.devnagri.com/platform/v2/text-to-speech";
    private const string FirebaseStorageBase = "https://firebasestorage.googleapis.com/v0/b";

    // Cache so we don't re-upload the same file on every Synthesize call.
    private string _uploadedLocalPath = "";
    private string _uploadedPublicUrl  = "";

    public override int MaxCharacters => 5000;

    // ── Unity lifecycle ────────────────────────────────────────────────────────

    private void Awake()
    {
        if (genderDropdown != null)
        {
            genderDropdown.ClearOptions();
            genderDropdown.AddOptions(new System.Collections.Generic.List<string> { "Female", "Male" });
        }

        if (referenceVoicePanel != null)
            referenceVoicePanel.SetActive(useReferenceVoice);

        if (uploadReferenceButton != null)
            uploadReferenceButton.onClick.AddListener(() => StartCoroutine(UploadLocalFile(null)));
    }

    // ── Public API ─────────────────────────────────────────────────────────────

    public void SetReferenceVoiceEnabled(bool enabled)
    {
        useReferenceVoice = enabled;
        if (referenceVoicePanel != null)
            referenceVoicePanel.SetActive(enabled);
    }

    public override IEnumerator Synthesize(string text, Action<byte[]> onSuccess, Action<string> onError)
    {
        if (string.IsNullOrEmpty(apiKey))
        {
            onError?.Invoke("Devnagri API key is not set.");
            yield break;
        }

        string resolvedRefUrl = "";

        if (useReferenceVoice)
        {
            string transcript = referenceTranscriptField != null ? referenceTranscriptField.text.Trim() : "";
            if (string.IsNullOrEmpty(transcript))
            {
                onError?.Invoke("Reference voice requires a transcript.");
                yield break;
            }

            // Resolve the public URL — upload if needed.
            string uploadError = null;
            yield return UploadLocalFile(e => uploadError = e);

            if (!string.IsNullOrEmpty(uploadError))
            {
                onError?.Invoke(uploadError);
                yield break;
            }

            if (string.IsNullOrEmpty(_uploadedPublicUrl))
            {
                onError?.Invoke("No reference audio URL available. Upload a file first.");
                yield break;
            }

            resolvedRefUrl = _uploadedPublicUrl;
        }

        byte[] jsonBytes = Encoding.UTF8.GetBytes(BuildRequestJson(text, resolvedRefUrl));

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

    // ── Firebase upload ────────────────────────────────────────────────────────

    /// <summary>
    /// Uploads the local file from localFilePathField to Firebase Storage and caches
    /// the resulting public URL in _uploadedPublicUrl.
    /// Pass a non-null onError to receive upload errors without blocking Synthesize flow.
    /// </summary>
    private IEnumerator UploadLocalFile(Action<string> onError)
    {
        string localPath = localFilePathField != null ? localFilePathField.text.Trim() : "";

        if (string.IsNullOrEmpty(localPath))
        {
            // Nothing to upload — caller decides if that's an error.
            yield break;
        }

        // Return cached URL if the file path hasn't changed.
        if (localPath == _uploadedLocalPath && !string.IsNullOrEmpty(_uploadedPublicUrl))
        {
            SetUploadStatus($"Using cached upload.");
            yield break;
        }

        if (!File.Exists(localPath))
        {
            string msg = $"Reference file not found: {localPath}";
            SetUploadStatus(msg);
            onError?.Invoke(msg);
            yield break;
        }

        if (string.IsNullOrEmpty(firebaseBucket))
        {
            string msg = "Firebase Storage bucket is not set.";
            SetUploadStatus(msg);
            onError?.Invoke(msg);
            yield break;
        }

        SetUploadStatus("Uploading reference voice…");

        byte[] fileBytes;
        try { fileBytes = File.ReadAllBytes(localPath); }
        catch (Exception ex)
        {
            string msg = $"Could not read file: {ex.Message}";
            SetUploadStatus(msg);
            onError?.Invoke(msg);
            yield break;
        }

        string ext          = Path.GetExtension(localPath).TrimStart('.').ToLower();
        string contentType  = ext == "mp3" ? "audio/mpeg" : "audio/wav";
        string storagePath  = $"tts_reference/{Path.GetFileName(localPath)}";
        string encodedPath  = UnityWebRequest.EscapeURL(storagePath);
        string uploadUrl    = $"{FirebaseStorageBase}/{UnityWebRequest.EscapeURL(firebaseBucket)}/o" +
                              $"?name={encodedPath}&uploadType=media";

        using (var req = new UnityWebRequest(uploadUrl, "POST"))
        {
            req.uploadHandler   = new UploadHandlerRaw(fileBytes);
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", contentType);

            yield return req.SendWebRequest();

            if (req.result != UnityWebRequest.Result.Success)
            {
                string msg = $"Upload failed ({req.responseCode}): {req.downloadHandler.text}";
                SetUploadStatus(msg);
                onError?.Invoke(msg);
                yield break;
            }

            string token = ParseJsonStringField(req.downloadHandler.text, "downloadTokens");
            if (string.IsNullOrEmpty(token))
            {
                // File already exists without a token — construct a public URL without one.
                // This works if storage rules allow public reads.
                _uploadedPublicUrl = $"{FirebaseStorageBase}/{UnityWebRequest.EscapeURL(firebaseBucket)}" +
                                     $"/o/{encodedPath}?alt=media";
            }
            else
            {
                _uploadedPublicUrl = $"{FirebaseStorageBase}/{UnityWebRequest.EscapeURL(firebaseBucket)}" +
                                     $"/o/{encodedPath}?alt=media&token={token}";
            }

            _uploadedLocalPath = localPath;
            SetUploadStatus($"Uploaded. Ready to use.");
            Debug.Log($"[DevnagriTTS] Reference voice URL: {_uploadedPublicUrl}");
        }
    }

    // ── Helpers ────────────────────────────────────────────────────────────────

    private string BuildRequestJson(string text, string refUrl)
    {
        string gender = genderDropdown != null ? GenderOptions[genderDropdown.value] : GenderOptions[0];
        var ic = System.Globalization.CultureInfo.InvariantCulture;

        var sb = new StringBuilder();
        sb.Append("{");
        sb.Append($"\"model\":{JsonStr(model)},");
        sb.Append($"\"input\":{JsonStr(text)},");
        sb.Append($"\"response_format\":\"wav\",");
        sb.Append($"\"stream\":false,");
        sb.Append($"\"gender\":{JsonStr(gender)},");
        if (!string.IsNullOrEmpty(voiceId))
            sb.Append($"\"voice\":{JsonStr(voiceId)},");
        sb.Append($"\"speed\":{speed.ToString("F2", ic)},");
        sb.Append($"\"normalize\":{(normalize ? "true" : "false")},");
        sb.Append($"\"temperature\":{temperature.ToString("F2", ic)},");
        sb.Append($"\"top_p\":{topP.ToString("F2", ic)},");
        sb.Append($"\"top_k\":{topK}");

        if (!string.IsNullOrEmpty(refUrl))
        {
            string transcript = referenceTranscriptField != null ? referenceTranscriptField.text.Trim() : "";
            sb.Append($",\"references_voice\":[{{\"audio_path\":{JsonStr(refUrl)},\"text\":{JsonStr(transcript)}}}]");
        }

        sb.Append("}");
        return sb.ToString();
    }

    private void SetUploadStatus(string msg)
    {
        if (uploadStatusText != null) uploadStatusText.text = msg;
        Debug.Log("[DevnagriTTS] " + msg);
    }

    // Minimal field extractor: finds "key":"value" in a JSON string.
    private static string ParseJsonStringField(string json, string key)
    {
        string search = $"\"{key}\":\"";
        int start = json.IndexOf(search, StringComparison.Ordinal);
        if (start < 0) return null;
        start += search.Length;
        int end = json.IndexOf('"', start);
        return end < 0 ? null : json.Substring(start, end - start);
    }

    private static string JsonStr(string s) =>
        "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"")
                .Replace("\n", "\\n").Replace("\r", "\\r").Replace("\t", "\\t") + "\"";
}

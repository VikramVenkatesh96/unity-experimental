using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

[RequireComponent(typeof(AudioSource))]
public class TTSController : MonoBehaviour
{
    [Serializable]
    public class ProviderConfig
    {
        [Tooltip("Label shown in the provider dropdown.")]
        public string displayName;
        [Tooltip("The TTSProvider component for this entry.")]
        public TTSProvider provider;
        [Tooltip("UI GameObjects in the Mid Horizontal Pane that belong to this provider. " +
                 "They are shown when this provider is selected and hidden otherwise.")]
        public GameObject[] uiElements;
    }

    [Header("TTS Providers")]
    [Tooltip("One entry per provider. Order determines dropdown order.")]
    [SerializeField] private List<ProviderConfig> providers = new List<ProviderConfig>();
    [SerializeField] private TMP_Dropdown providerDropdown;

    [Header("UI")]
    [SerializeField] private TMP_InputField inputField;
    [SerializeField] private Button speakButton;
    [SerializeField] private Button playButton;
    [SerializeField] private Button saveButton;
    [SerializeField] private TMP_Text statusText;

    private static readonly WaitForSeconds StatusHideDuration = new WaitForSeconds(5f);

    private TTSProvider ttsProvider;
    private AudioSource audioSource;
    private byte[] lastAudioBytes;
    private string tempAudioPath;

    private void Awake()
    {
        audioSource = GetComponent<AudioSource>();
        tempAudioPath = Path.Combine(Application.temporaryCachePath, "tts_last");

        if (speakButton != null) speakButton.onClick.AddListener(OnSpeak);
        if (playButton  != null) playButton.onClick.AddListener(() => { if (audioSource.clip) audioSource.Play(); });
        if (saveButton  != null) saveButton.onClick.AddListener(OnSave);

        if (playButton != null) playButton.interactable = false;
        if (saveButton != null) saveButton.interactable = false;

        PopulateProviderDropdown();
    }

    private void PopulateProviderDropdown()
    {
        if (providerDropdown == null || providers.Count == 0) return;

        providerDropdown.ClearOptions();
        var options = new List<string>();
        foreach (var p in providers) options.Add(p.displayName);
        providerDropdown.AddOptions(options);

        providerDropdown.onValueChanged.AddListener(OnProviderChanged);
        OnProviderChanged(providerDropdown.value);
    }

    private void OnProviderChanged(int index)
    {
        // Deactivate all provider GameObjects and hide their UI elements.
        foreach (var p in providers)
        {
            if (p.provider != null) p.provider.gameObject.SetActive(false);
            foreach (var obj in p.uiElements)
                if (obj != null) obj.SetActive(false);
        }

        if (index < 0 || index >= providers.Count) return;

        var selected = providers[index];

        // Activate the selected provider's GameObject (triggers Awake on first activation,
        // which populates that provider's own dropdowns).
        if (selected.provider != null) selected.provider.gameObject.SetActive(true);
        ttsProvider = selected.provider;

        // Show only this provider's UI elements.
        foreach (var obj in selected.uiElements)
            if (obj != null) obj.SetActive(true);
    }

    private void OnSpeak()
    {
        string text = inputField != null ? inputField.text.Trim() : "";

        if (ttsProvider == null) { SetStatus("No TTS provider selected."); return; }
        if (string.IsNullOrEmpty(text)) { SetStatus("Type something first."); return; }
        if (text.Length > ttsProvider.MaxCharacters)
        {
            SetStatus($"Too long: {text.Length}/{ttsProvider.MaxCharacters} chars.");
            return;
        }

        StartCoroutine(SpeakRoutine(text));
    }

    private IEnumerator SpeakRoutine(string text)
    {
        if (speakButton != null) speakButton.interactable = false;
        SetStatus("Generating...");

        byte[] audioBytes = null;
        string errorMsg = null;

        yield return ttsProvider.Synthesize(
            text,
            onSuccess: b => audioBytes = b,
            onError:   e => errorMsg = e);

        if (errorMsg != null)
        {
            SetStatus(errorMsg);
            if (speakButton != null) speakButton.interactable = true;
            yield break;
        }

        lastAudioBytes = audioBytes;
        string filePath = tempAudioPath + "." + ttsProvider.FileExtension;
        File.WriteAllBytes(filePath, lastAudioBytes);

        using (var load = UnityWebRequestMultimedia.GetAudioClip("file://" + filePath, ttsProvider.AudioFormat))
        {
            yield return load.SendWebRequest();

            if (load.result != UnityWebRequest.Result.Success)
            {
                SetStatus("Couldn't decode audio: " + load.error);
            }
            else
            {
                audioSource.clip = DownloadHandlerAudioClip.GetContent(load);
                audioSource.Play();
                if (playButton != null) playButton.interactable = true;
                if (saveButton != null) saveButton.interactable = true;
                SetStatus($"Playing ({audioSource.clip.length:0.0}s).");
            }
        }

        if (speakButton != null) speakButton.interactable = true;
    }

    private void OnSave()
    {
        if (lastAudioBytes == null) return;
        string ext = ttsProvider != null ? ttsProvider.FileExtension : "wav";
        string path = Path.Combine(Application.persistentDataPath, $"tts_{DateTime.Now:yyyyMMdd_HHmmss}.{ext}");
        File.WriteAllBytes(path, lastAudioBytes);
        SetStatus("Saved: " + path);
        Debug.Log("[TTSController] Saved to " + path);
    }

    private void SetStatus(string msg)
    {
        if (statusText != null) statusText.text = msg;
        if (statusText != null) statusText.gameObject.SetActive(true);
        Debug.Log("[TTSController] " + msg);
        StartCoroutine(HideStatusAfterDelay());
    }

    private IEnumerator HideStatusAfterDelay()
    {
        yield return StatusHideDuration;
        if (statusText != null) statusText.gameObject.SetActive(false);
    }
}

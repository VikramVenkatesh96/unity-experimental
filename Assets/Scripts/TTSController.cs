using System;
using System.Collections;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

[RequireComponent(typeof(AudioSource))]
public class TTSController : MonoBehaviour
{
    [Header("TTS Provider")]
    [Tooltip("Assign any TTSProvider subclass on this GameObject (e.g. ChariotTTSProvider).")]
    [SerializeField] private TTSProvider ttsProvider;

    [Header("UI")]
    [SerializeField] private TMP_InputField inputField;
    [SerializeField] private Button speakButton;
    [SerializeField] private Button playButton;
    [SerializeField] private Button saveButton;
    [SerializeField] private TMP_Text statusText;

    private static readonly WaitForSeconds StatusHideDuration = new WaitForSeconds(5f);

    private AudioSource audioSource;
    private byte[] lastAudioBytes;
    private string tempAudioPath;

    private void Awake()
    {
        audioSource = GetComponent<AudioSource>();
        tempAudioPath = Path.Combine(Application.temporaryCachePath, "tts_last");

        speakButton.onClick.AddListener(OnSpeak);
        playButton.onClick.AddListener(() => { if (audioSource.clip) audioSource.Play(); });
        saveButton.onClick.AddListener(OnSave);

        playButton.interactable = false;
        saveButton.interactable = false;
    }

    private void OnSpeak()
    {
        string text = inputField.text.Trim();

        if (ttsProvider == null) { SetStatus("No TTS provider assigned."); return; }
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
        speakButton.interactable = false;
        SetStatus("Generating...");

        byte[] wavBytes = null;
        string errorMsg = null;

        yield return ttsProvider.Synthesize(
            text,
            onSuccess: b => wavBytes = b,
            onError:   e => errorMsg = e);

        if (errorMsg != null)
        {
            SetStatus(errorMsg);
            speakButton.interactable = true;
            yield break;
        }

        lastAudioBytes = wavBytes;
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
                playButton.interactable = true;
                saveButton.interactable = true;
                SetStatus($"Playing ({audioSource.clip.length:0.0}s).");
            }
        }

        speakButton.interactable = true;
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
        if (statusText) statusText.text = msg;
        statusText.gameObject.SetActive(true);
        Debug.Log("[TTSController] " + msg);
        StartCoroutine(HideStatusAfterDelay());
    }

    private IEnumerator HideStatusAfterDelay()
    {
        yield return StatusHideDuration;
        statusText.gameObject.SetActive(false);
    }
}

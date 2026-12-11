// DevnagriVoiceProfile.cs — Developer-configured reference voices for Devnagri TTS.
// Create via: Assets > Create > TTS > Devnagri Voice Profile
// Assign to DevnagriTTSProvider. Users only see the voice name; URLs and transcripts
// are baked into the asset and never exposed at runtime.

using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "DevnagriVoiceProfile", menuName = "TTS/Devnagri Voice Profile")]
public class DevnagriVoiceProfile : ScriptableObject
{
    public enum VoiceGender { Male, Female }

    [System.Serializable]
    public class VoiceEntry
    {
        [Tooltip("Display name shown in the voice selector dropdown.")]
        public string voiceName;

        [Tooltip("Gender sent to the Devnagri API for this voice.")]
        public VoiceGender gender = VoiceGender.Male;

        [Tooltip("Publicly accessible URL to the reference audio sample (e.g. GitHub raw URL).")]
        public string sampleUrl;

        [Tooltip("Exact transcript of the reference audio — accuracy improves cloning quality.")]
        [TextArea(2, 4)]
        public string transcript;
    }

    public List<VoiceEntry> voices = new List<VoiceEntry>();

    public VoiceEntry Get(int index)
    {
        if (voices == null || index < 0 || index >= voices.Count) return null;
        return voices[index];
    }
}

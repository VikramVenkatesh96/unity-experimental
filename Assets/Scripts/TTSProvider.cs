using System.Collections;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Swap in any concrete subclass (ChariotTTSProvider, GoogleTTSProvider, …) on the
/// same GameObject and TTSController will use it without any other changes.
/// </summary>
public abstract class TTSProvider : MonoBehaviour
{
    /// <summary>Hard character limit for this provider's current configuration.</summary>
    public abstract int MaxCharacters { get; }

    /// <summary>
    /// Unity AudioType for the bytes returned by Synthesize.
    /// Override in providers that return a format other than WAV (e.g. MPEG for Google TTS).
    /// </summary>
    public virtual AudioType AudioFormat => AudioType.WAV;

    /// <summary>File extension (no dot) matching AudioFormat, used when saving clips.</summary>
    public virtual string FileExtension => "wav";

    /// <summary>
    /// Begin synthesis. Implementations call onSuccess with raw audio bytes, or onError
    /// with a human-readable message. The coroutine must call exactly one of them.
    /// </summary>
    public abstract IEnumerator Synthesize(
        string text,
        System.Action<byte[]> onSuccess,
        System.Action<string> onError);
}

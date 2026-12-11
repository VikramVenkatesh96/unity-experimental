// ApiKeyStore.cs — AES-256 encrypted storage for TTS provider API keys.
// Keys are stored in Application.persistentDataPath (outside the project, never committed).
// Use the editor window at Tools > TTS > API Key Setup to enter keys.

using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

public static class ApiKeyStore
{
    public const string KeyChariot  = "chariot";
    public const string KeyGoogle   = "google";
    public const string KeyDevnagri = "devnagri";

    private static string FilePath =>
        Path.Combine(Application.persistentDataPath, "tts_apikeys.dat");

    // Fixed salt — not secret, just ensures key derivation is app-specific.
    private static readonly byte[] Salt =
    {
        0x4B, 0x6E, 0x92, 0x1A, 0x3F, 0x87, 0xC2, 0x55,
        0xD9, 0x0E, 0x73, 0xAB, 0x61, 0x2C, 0xF4, 0x08
    };

    private const string DerivePassword  = "unity-tts-poc-keystore";
    private const int    PbkdfIterations = 10000;
    private const int    KeyBytes        = 32; // AES-256
    private const int    IvBytes         = 16;

    private static Dictionary<string, string> _cache;

    /// <summary>Returns the plaintext API key for the given provider, or null if not set.</summary>
    public static string Get(string providerKey)
    {
        if (_cache == null) Load();
        _cache.TryGetValue(providerKey, out string value);
        return string.IsNullOrEmpty(value) ? null : value;
    }

    /// <summary>Encrypts and persists a key. Called from the editor window.</summary>
    public static void Set(string providerKey, string plaintext)
    {
        if (_cache == null) Load();

        if (string.IsNullOrEmpty(plaintext))
            _cache.Remove(providerKey);
        else
            _cache[providerKey] = plaintext.Trim();

        Save();
    }

    /// <summary>Forces a reload from disk on the next Get call. Call after saving from the editor.</summary>
    public static void InvalidateCache() => _cache = null;

    // ── private ──────────────────────────────────────────────────────────────

    private static void Load()
    {
        _cache = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!File.Exists(FilePath)) return;

        try
        {
            string json = Decrypt(File.ReadAllBytes(FilePath));
            ParseFlatJson(json, _cache);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[ApiKeyStore] Could not load key store (may be from a different device): {ex.Message}");
        }
    }

    private static void Save()
    {
        try
        {
            string dir = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllBytes(FilePath, Encrypt(BuildFlatJson(_cache)));
        }
        catch (Exception ex)
        {
            Debug.LogError($"[ApiKeyStore] Failed to save key store: {ex.Message}");
        }
    }

    // ── Crypto ───────────────────────────────────────────────────────────────

    private static byte[] DeriveKey()
    {
        // SHA-1 based PBKDF2 — intentionally using the broadly compatible overload.
        using var kdf = new Rfc2898DeriveBytes(DerivePassword, Salt, PbkdfIterations);
        return kdf.GetBytes(KeyBytes);
    }

    private static byte[] Encrypt(string plaintext)
    {
        byte[] key = DeriveKey();
        using var aes = Aes.Create();
        aes.Key = key;
        aes.GenerateIV(); // Random IV per save keeps ciphertext distinct even for identical inputs.

        using var ms = new MemoryStream();
        ms.Write(aes.IV, 0, IvBytes);
        using (var cs = new CryptoStream(ms, aes.CreateEncryptor(), CryptoStreamMode.Write))
        using (var sw = new StreamWriter(cs, Encoding.UTF8))
            sw.Write(plaintext);

        return ms.ToArray();
    }

    private static string Decrypt(byte[] data)
    {
        if (data.Length < IvBytes) throw new InvalidDataException("Key store file is corrupt.");

        byte[] key = DeriveKey();
        byte[] iv  = new byte[IvBytes];
        Array.Copy(data, iv, IvBytes);

        using var aes = Aes.Create();
        aes.Key = key;
        aes.IV  = iv;

        using var ms = new MemoryStream(data, IvBytes, data.Length - IvBytes);
        using var cs = new CryptoStream(ms, aes.CreateDecryptor(), CryptoStreamMode.Read);
        using var sr = new StreamReader(cs, Encoding.UTF8);
        return sr.ReadToEnd();
    }

    // ── Minimal flat JSON serialiser (string→string only) ────────────────────

    private static string BuildFlatJson(Dictionary<string, string> dict)
    {
        var sb = new StringBuilder("{");
        bool first = true;
        foreach (var kv in dict)
        {
            if (!first) sb.Append(',');
            sb.Append('"').Append(EscapeJson(kv.Key)).Append("\":\"").Append(EscapeJson(kv.Value)).Append('"');
            first = false;
        }
        return sb.Append('}').ToString();
    }

    private static void ParseFlatJson(string json, Dictionary<string, string> dict)
    {
        int i = json.IndexOf('{');
        if (i < 0) return;
        i++;
        while (i < json.Length)
        {
            i = SkipWs(json, i);
            if (i >= json.Length || json[i] == '}') break;
            if (json[i] == ',') { i++; continue; }
            if (json[i] != '"') break;

            (string key, int a) = ReadString(json, i);
            i = SkipWs(json, a);
            if (i >= json.Length || json[i] != ':') break;
            i++;
            i = SkipWs(json, i);
            if (i >= json.Length || json[i] != '"') break;

            (string val, int b) = ReadString(json, i);
            dict[key] = val;
            i = b;
        }
    }

    private static (string value, int next) ReadString(string s, int start)
    {
        var sb = new StringBuilder();
        int i = start + 1;
        while (i < s.Length)
        {
            char c = s[i++];
            if (c == '"') return (sb.ToString(), i);
            if (c == '\\' && i < s.Length)
            {
                char e = s[i++];
                sb.Append(e switch { 'n' => '\n', 'r' => '\r', 't' => '\t', _ => e });
            }
            else sb.Append(c);
        }
        return (sb.ToString(), i);
    }

    private static int SkipWs(string s, int i)
    {
        while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        return i;
    }

    private static string EscapeJson(string s) =>
        s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r");
}

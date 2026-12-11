// ApiKeySetupWindow.cs — Editor window for entering TTS provider API keys.
// Open via: Tools > TTS > API Key Setup

using UnityEditor;
using UnityEngine;

public class ApiKeySetupWindow : EditorWindow
{
    private string _chariotKey  = "";
    private string _googleKey   = "";
    private string _devnagriKey = "";

    private bool _showChariot  = false;
    private bool _showGoogle   = false;
    private bool _showDevnagri = false;

    private string      _status     = "";
    private MessageType _statusType = MessageType.None;

    [MenuItem("Tools/TTS/API Key Setup")]
    public static void ShowWindow()
    {
        var win = GetWindow<ApiKeySetupWindow>("TTS API Key Setup");
        win.minSize = new Vector2(460, 230);
        win.LoadFromStore();
    }

    private void LoadFromStore()
    {
        ApiKeyStore.InvalidateCache();
        _chariotKey  = ApiKeyStore.Get(ApiKeyStore.KeyChariot)  ?? "";
        _googleKey   = ApiKeyStore.Get(ApiKeyStore.KeyGoogle)   ?? "";
        _devnagriKey = ApiKeyStore.Get(ApiKeyStore.KeyDevnagri) ?? "";
        _status = "";
    }

    private void OnGUI()
    {
        GUILayout.Label("TTS Provider API Keys", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Keys are AES-256 encrypted and stored outside the project in " +
            "Application.persistentDataPath. They are never written to source files or the Inspector.",
            MessageType.Info);

        GUILayout.Space(8);

        DrawKeyRow("Chariot AI",    ref _chariotKey,  ref _showChariot);
        DrawKeyRow("Google TTS",    ref _googleKey,   ref _showGoogle);
        DrawKeyRow("Devnagri TTS",  ref _devnagriKey, ref _showDevnagri);

        GUILayout.Space(8);
        EditorGUILayout.LabelField("Storage path:", EditorStyles.miniLabel);
        EditorGUI.BeginDisabledGroup(true);
        EditorGUILayout.TextField(System.IO.Path.Combine(Application.persistentDataPath, "tts_apikeys.dat"));
        EditorGUI.EndDisabledGroup();

        GUILayout.Space(10);
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Save Keys", GUILayout.Height(28)))
            SaveKeys();
        if (GUILayout.Button("Reload from Disk", GUILayout.Height(28)))
            LoadFromStore();
        if (GUILayout.Button("Clear All", GUILayout.Height(28), GUILayout.Width(80)))
            ConfirmClearAll();
        EditorGUILayout.EndHorizontal();

        if (!string.IsNullOrEmpty(_status))
        {
            GUILayout.Space(6);
            EditorGUILayout.HelpBox(_status, _statusType);
        }
    }

    private void DrawKeyRow(string label, ref string value, ref bool visible)
    {
        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.LabelField(label, GUILayout.Width(100));
        value = visible
            ? EditorGUILayout.TextField(value)
            : EditorGUILayout.PasswordField(value);
        if (GUILayout.Toggle(visible, visible ? "Hide" : "Show", EditorStyles.miniButton, GUILayout.Width(44)) != visible)
            visible = !visible;
        EditorGUILayout.EndHorizontal();
    }

    private void SaveKeys()
    {
        ApiKeyStore.Set(ApiKeyStore.KeyChariot,  _chariotKey);
        ApiKeyStore.Set(ApiKeyStore.KeyGoogle,   _googleKey);
        ApiKeyStore.Set(ApiKeyStore.KeyDevnagri, _devnagriKey);
        ApiKeyStore.InvalidateCache();

        _status     = "Keys saved and encrypted successfully.";
        _statusType = MessageType.None;
        Repaint();
    }

    private void ConfirmClearAll()
    {
        if (!EditorUtility.DisplayDialog(
            "Clear API Keys",
            "Delete all stored TTS API keys? This cannot be undone.",
            "Clear", "Cancel")) return;

        _chariotKey = _googleKey = _devnagriKey = "";
        ApiKeyStore.Set(ApiKeyStore.KeyChariot,  "");
        ApiKeyStore.Set(ApiKeyStore.KeyGoogle,   "");
        ApiKeyStore.Set(ApiKeyStore.KeyDevnagri, "");
        ApiKeyStore.InvalidateCache();

        _status     = "All keys cleared.";
        _statusType = MessageType.Warning;
        Repaint();
    }
}

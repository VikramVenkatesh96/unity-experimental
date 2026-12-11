using Unity.Netcode;
using UnityEngine;

public class SimpleNetTest : MonoBehaviour
{
    private void Start()
    {
        NetworkManager.Singleton.OnClientConnectedCallback += OnClientConnected;
        NetworkManager.Singleton.OnClientDisconnectCallback += OnClientDisconnected;
        NetworkManager.Singleton.OnServerStarted += () =>
        {
            Debug.Log("Server Started");
        };
    }

    private void OnClientConnected(ulong clientId)
    {
        Debug.Log($"Client Connected: {clientId}");

        if (NetworkManager.Singleton.IsHost)
        {
            Debug.Log("This is HOST");
        }

        if (NetworkManager.Singleton.IsClient && !NetworkManager.Singleton.IsHost)
        {
            Debug.Log("This is CLIENT");
        }
    }

    private void OnClientDisconnected(ulong clientId)
    {
        Debug.Log($"Client Disconnected: {clientId}");
    }

    private void OnGUI()
    {
        if (!NetworkManager.Singleton.IsClient && !NetworkManager.Singleton.IsServer)
        {
            if (GUI.Button(new Rect(10, 10, 150, 40), "Start Host"))
            {
                var transport = NetworkManager.Singleton.GetComponent<Unity.Netcode.Transports.UTP.UnityTransport>();
                transport.SetConnectionData("0.0.0.0", 7777);
                NetworkManager.Singleton.StartHost();
            }

            if (GUI.Button(new Rect(10, 60, 150, 40), "Start Client"))
            {
                var transport = NetworkManager.Singleton.GetComponent<Unity.Netcode.Transports.UTP.UnityTransport>();
                transport.ConnectionData.Address = "192.168.56.1"; // Host machine IP
                transport.ConnectionData.Port = 7777;
                NetworkManager.Singleton.StartClient();
            }
        }
    }
}
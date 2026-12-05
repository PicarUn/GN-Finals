using UnityEngine;
using Unity.Netcode;

public class NetworkHUD : MonoBehaviour
{
    private void OnGUI()
    {
        var nm = NetworkManager.Singleton;
        if (nm == null) return;

        if (!nm.IsClient && !nm.IsServer)
        {
            GUILayout.BeginArea(new Rect(16, 16, 180, 130));
            if (GUILayout.Button("Host (2P Test)", GUILayout.Height(36)))
            {
                nm.StartHost();
            }
            if (GUILayout.Button("Join Client", GUILayout.Height(36)))
            {
                nm.StartClient();
            }
            if (GUILayout.Button("Server Only", GUILayout.Height(36)))
            {
                nm.StartServer();
            }
            GUILayout.EndArea();
        }
    }
}

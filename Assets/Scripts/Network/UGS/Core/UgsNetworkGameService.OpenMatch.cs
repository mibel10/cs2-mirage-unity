using System;
using System.Text;
using Unity.Collections;
using Unity.Netcode;

namespace CS2Prototype.Network.UGS.Core
{
    public partial class UgsNetworkGameService
    {
        private const string OpenMatchChannel = "MIRAGE_OPEN_RELAY_V1";
        private bool _openMatchBridge;
        internal string MatchAllocationId { get; private set; }
        internal void DisconnectOpenMatchPeer(ulong id)
        {
            if (IsOpenMatchBridge && networkManager != null && networkManager.IsServer && id != NetworkManager.ServerClientId)
                networkManager.DisconnectClient(id);
        }
        internal bool IsOpenMatchBridge => _openMatchBridge && !_protectedRelay;
        internal event Action OpenMatchConnected;
        internal event Action<ulong,bool> OpenMatchDisconnected;
        internal event Action<ulong,string> OpenMatchFrame;
        internal static ulong OpenMatchServerId => NetworkManager.ServerClientId;

        internal void SendOpenMatchFrame(ulong target,string message,bool reliable)
        {
            if (!IsOpenMatchBridge || networkManager?.CustomMessagingManager == null ||
                string.IsNullOrEmpty(message) || message.Length > 4096) return;
            if (networkManager.IsServer)
            {
                if (target == NetworkManager.ServerClientId || !networkManager.ConnectedClients.ContainsKey(target)) return;
            }
            else if (!networkManager.IsConnectedClient || target != NetworkManager.ServerClientId) return;

            byte[] bytes = Encoding.UTF8.GetBytes(message);
            if (bytes.Length > 4096) return;
            using (var writer = new FastBufferWriter(bytes.Length + sizeof(int),Allocator.Temp))
            {
                writer.WriteValueSafe(bytes.Length);
                writer.WriteBytesSafe(bytes,bytes.Length);
                networkManager.CustomMessagingManager.SendNamedMessage(OpenMatchChannel,target,writer,
                    bytes.Length > 1000 ? NetworkDelivery.ReliableFragmentedSequenced : reliable ? NetworkDelivery.ReliableSequenced : NetworkDelivery.UnreliableSequenced);
            }
        }

        private bool DispatchOpenMatchFrame(ulong sender, string message)
        {
            if (!IsOpenMatchBridge) return false;
            if (networkManager == null || message == null || message.Length > 4096) return true;
            if (networkManager.IsServer
                ? sender != NetworkManager.ServerClientId && networkManager.ConnectedClients.ContainsKey(sender)
                : networkManager.IsConnectedClient && sender == NetworkManager.ServerClientId)
                SafeInvoke(() => OpenMatchFrame?.Invoke(sender, message), "OpenMatchFrame");
            return true;
        }
    }
}

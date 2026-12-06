using System;
using System.Collections.Generic;

namespace CS2Prototype.Multiplayer
{
    public enum MirageMatchPool { Open, Protected }

    /// <summary>A mode preference, not proof of protection. Admission requires the SDK.</summary>
    public static class MirageMatchPoolSelection
    {
        public static MirageMatchPool Current { get; } = Parse(Environment.GetCommandLineArgs());

        public static MirageMatchPool Parse(IEnumerable<string> args)
        {
            foreach (string arg in args)
                if (string.Equals(arg, "--match-pool=protected", StringComparison.OrdinalIgnoreCase))
                    return MirageMatchPool.Protected;
            return MirageMatchPool.Open;
        }

    }

    internal static class MirageRelayAdmission
    {
        internal static bool CanEnter(bool connectionPresent, bool clientReady, bool nativePeerVerified,
            bool remoteReady, bool mapReady, bool failed)
            => connectionPresent && clientReady && nativePeerVerified && remoteReady && mapReady && !failed;
    }

    public interface IMirageEacProvider
    {
        bool ClientReady { get; }
        string ClientFailureMessage { get; }
        bool ServerReady { get; }
        string ClientProductUserId { get; }
        string ClientIdentityToken { get; }
        event Action<string, byte[]> ServerMessageToPeer;
        event Action<byte[]> ClientMessageToServer;
        event Action<string, bool> PeerProtectionChanged;
        bool StartClient();
        bool StartServer();
        bool RegisterPeer(string connectionId, string productUserId, string identityToken);
        void ReceiveFromPeer(string connectionId, byte[] data);
        void ReceiveFromServer(byte[] data);
        void UnregisterPeer(string connectionId);
        void StopClient();
        void StopServer();
    }

    public static class MirageEacRuntime
    {
        public static IMirageEacProvider Provider { get; set; }
    }

    /// <summary>Ordered, bounded delivery for opaque SDK packets on the legacy datagram channel.</summary>
    internal sealed class MirageEacOrderedMessages
    {
        internal const int MaxMessageBytes = 8192;
        internal const int MaxOutOfOrder = 32;
        private readonly Dictionary<int, byte[]> pending = new Dictionary<int, byte[]>();
        private int next;

        public void Push(int sequence, byte[] message, Action<byte[]> deliver)
        {
            if (message == null || message.Length == 0 || message.Length > MaxMessageBytes ||
                sequence < next || (long)sequence - next >= MaxOutOfOrder || pending.ContainsKey(sequence))
                return;
            pending.Add(sequence, message);
            while (pending.TryGetValue(next, out byte[] bytes))
            {
                pending.Remove(next++);
                deliver(bytes);
            }
        }
    }
}

using System;
using System.Collections.Generic;

namespace CS2Prototype.Multiplayer
{
    public enum MirageMatchPool { Open, Protected }

    internal static class MirageMatchRevision
    {
        // Not a proof of identity: just version negotiation. This revision adds
        // host-authoritative ground C4, smoke feedback and open Relay resume.
        internal const ushort Version = 2;
        internal const string LegacyHello = "MIRAGE2";
    }

    /// <summary>A mode preference, not proof of protection. Admission requires the SDK.</summary>
    public static class MirageMatchPoolSelection
    {
        public static MirageMatchPool Current { get; } = Parse(Environment.GetCommandLineArgs(),
            string.Equals(Environment.GetEnvironmentVariable("MIRAGE_EPIC_LOGIN_ON_LAUNCH"), "1", StringComparison.Ordinal));

        public static MirageMatchPool Parse(IEnumerable<string> args) => Parse(args, false);

        private static MirageMatchPool Parse(IEnumerable<string> args, bool launcherPrefersProtected)
        {
            bool explicitOpen = false;
            foreach (string arg in args)
            {
                if (string.Equals(arg, "--match-pool=protected", StringComparison.OrdinalIgnoreCase))
                    return MirageMatchPool.Protected;
                if (string.Equals(arg, "--match-pool=open", StringComparison.OrdinalIgnoreCase))
                    explicitOpen = true;
            }
            // Fallback for bootstrapper versions that do not forward arguments.
            // This still selects a UI route only; it is not an attestation.
            return !explicitOpen && launcherPrefersProtected ? MirageMatchPool.Protected : MirageMatchPool.Open;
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

    public enum MirageEpicSignIn { NotRequested, Waiting, SignedIn, Failed }

    public static class MirageEacRuntime
    {
        public static IMirageEacProvider Provider { get; set; }
        public static MirageEpicSignIn EpicSignIn { get; internal set; }
        public static string AccountStatusText => EpicSignIn switch
        {
            MirageEpicSignIn.Waiting => "Conectando à Epic. Se o navegador abrir, conclua o login por lá.",
            MirageEpicSignIn.SignedIn => "Conta Epic conectada. A proteção EAC é confirmada na sala.",
            MirageEpicSignIn.Failed => "Login Epic não concluído. Feche o jogo e tente novamente pelo launcher.",
            _ => null
        };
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

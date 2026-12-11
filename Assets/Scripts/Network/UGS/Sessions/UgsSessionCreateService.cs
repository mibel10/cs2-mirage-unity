using System;
using System.Collections.Generic;
using System.Threading.Tasks;

#if UNITY_SERVICES_MULTIPLAYER
using Unity.Services.Multiplayer;
#endif

namespace CS2Prototype.Network.UGS.Sessions
{
    /// <summary>
    /// Request data for creating a Unity Multiplayer Services session.
    /// </summary>
    public sealed class CreateSessionRequest
    {
        public string Name { get; set; }
        public string Mode { get; set; }
        public string Map { get; set; }
        public int MaxPlayers { get; set; } = 10;
        public bool IsPrivate { get; set; }
        public string Password { get; set; }
        public bool UseRelayNetwork { get; set; } = true;

        public CreateSessionRequest()
        {
        }

        public CreateSessionRequest(string name, string mode, string map, int maxPlayers, bool isPrivate, string password, bool useRelayNetwork = true)
        {
            Name = name;
            Mode = mode;
            Map = map;
            MaxPlayers = maxPlayers;
            IsPrivate = isPrivate;
            Password = password;
            UseRelayNetwork = useRelayNetwork;
        }
    }

    /// <summary>
    /// Result of a session creation attempt.
    /// </summary>
    public sealed class UgsSessionCreateResult
    {
        public bool Success { get; set; }
        public string Error { get; set; }
        public string SessionId { get; set; }
        public string SessionCode { get; set; }
        public string SessionName { get; set; }

#if UNITY_SERVICES_MULTIPLAYER
        public ISession Session { get; set; }
#endif

        public static UgsSessionCreateResult Failed(string error)
        {
            return new UgsSessionCreateResult
            {
                Success = false,
                Error = string.IsNullOrWhiteSpace(error) ? "Unknown session creation error." : error
            };
        }
    }

    /// <summary>
    /// Creates Unity Multiplayer Services sessions through MultiplayerService.Instance.
    /// Compile-safe when the Multiplayer Services package/define is unavailable.
    /// </summary>
    public sealed class UgsSessionCreateService
    {
        public const string MultiplayerDefine = "UNITY_SERVICES_MULTIPLAYER";

#if UNITY_SERVICES_MULTIPLAYER
        /// <summary>
        /// Creates a session using Unity Multiplayer Services.
        /// </summary>
        public async Task<UgsSessionCreateResult> CreateSessionAsync(CreateSessionRequest request)
        {
            if (request == null)
            {
                return UgsSessionCreateResult.Failed("CreateSessionRequest is required.");
            }

            string sessionName = string.IsNullOrWhiteSpace(request.Name) ? "Session" : request.Name.Trim();
            int maxPlayers = Math.Max(2, request.MaxPlayers);

            try
            {
                if (MultiplayerService.Instance == null)
                {
                    return UgsSessionCreateResult.Failed("MultiplayerService.Instance is null. Ensure Unity Services are initialized.");
                }

                var options = new SessionOptions
                {
                    Name = sessionName,
                    MaxPlayers = maxPlayers,
                    IsPrivate = request.IsPrivate
                };

                // Whitespace-only counts as "no password" here (same rule as the join
                // modal), otherwise the room could never be entered through it.
                if (!string.IsNullOrWhiteSpace(request.Password))
                {
                    options.Password = request.Password;
                    options.IsPrivate = true;
                }

                Dictionary<string, SessionProperty> sessionProperties = BuildSessionProperties(request);
                if (sessionProperties.Count > 0)
                {
                    options.SessionProperties = sessionProperties;
                }

                if (request.UseRelayNetwork)
                {
                    options.WithRelayNetwork();
                }

                ISession session = await MultiplayerService.Instance.CreateSessionAsync(options).ConfigureAwait(false);
                if (session == null)
                {
                    return UgsSessionCreateResult.Failed("Session creation returned null.");
                }

                return new UgsSessionCreateResult
                {
                    Success = true,
                    Session = session,
                    SessionId = session.Id,
                    SessionCode = session.Code,
                    SessionName = session.Name
                };
            }
            catch (Exception ex)
            {
                return UgsSessionCreateResult.Failed($"Session creation failed: {ex.Message}");
            }
        }

        private static Dictionary<string, SessionProperty> BuildSessionProperties(CreateSessionRequest request)
        {
            var properties = new Dictionary<string, SessionProperty>(StringComparer.Ordinal);

            // These are non-sensitive browser fields, not join credentials or EAC state.
            if (!string.IsNullOrWhiteSpace(request.Mode))
            {
                properties["mode"] = new SessionProperty(request.Mode.Trim(), VisibilityPropertyOptions.Public, PropertyIndex.String1);
            }

            if (!string.IsNullOrWhiteSpace(request.Map))
            {
                properties["map"] = new SessionProperty(request.Map.Trim(), VisibilityPropertyOptions.Public, PropertyIndex.String2);
            }

            return properties;
        }
#else
        /// <summary>
        /// Creates a session using Unity Multiplayer Services.
        /// </summary>
        public Task<UgsSessionCreateResult> CreateSessionAsync(CreateSessionRequest request)
        {
            if (request == null)
            {
                return Task.FromResult(UgsSessionCreateResult.Failed("CreateSessionRequest is required."));
            }

            return Task.FromResult(UgsSessionCreateResult.Failed(
                "Unity Multiplayer Services is unavailable. Install com.unity.services.multiplayer and define UNITY_SERVICES_MULTIPLAYER."));
        }
#endif
    }
}

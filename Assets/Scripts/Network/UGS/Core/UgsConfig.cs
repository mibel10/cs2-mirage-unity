using System;
using UnityEngine;

namespace CS2Prototype.Network.UGS.Core
{
    /// <summary>
    /// Runtime configuration and feature defaults for Unity Gaming Services integration.
    /// </summary>
    [Serializable]
    public class UgsConfig
    {
        public const string DevelopmentEnvironment = "development";
        public const string ProductionEnvironment = "production";
        public const string DefaultEnvironment = ProductionEnvironment;
        public const string DefaultProfile = "default";

        [Header("Environment")]
        [Tooltip("UGS environment name (for example: production, development, staging).")]
        [SerializeField] private string environmentName = DefaultEnvironment;

        [Tooltip("Optional profile name used to isolate local player service state.")]
        [SerializeField] private string profileName = DefaultProfile;

        [Header("Feature Flags")]
        [Tooltip("Enables UGS-backed networking paths when the required services are available.")]
        [SerializeField] private bool useUGSNetworking = false;

        [Header("Initialization")]
        [Tooltip("Automatically initialize UGS when UgsBootstrap starts.")]
        [SerializeField] private bool initializeOnStartup = true;

        [Tooltip("Log verbose UGS bootstrap diagnostics.")]
        [SerializeField] private bool verboseLogging = false;

        public string EnvironmentName
        {
            get => string.IsNullOrWhiteSpace(environmentName) ? DefaultEnvironment : environmentName.Trim();
            set => environmentName = string.IsNullOrWhiteSpace(value) ? DefaultEnvironment : value.Trim();
        }

        public string ProfileName
        {
            get => string.IsNullOrWhiteSpace(profileName) ? DefaultProfile : profileName.Trim();
            set => profileName = string.IsNullOrWhiteSpace(value) ? DefaultProfile : value.Trim();
        }

        public bool UseUGSNetworking
        {
            get => useUGSNetworking;
            set => useUGSNetworking = value;
        }

        public bool InitializeOnStartup
        {
            get => initializeOnStartup;
            set => initializeOnStartup = value;
        }

        public bool VerboseLogging
        {
            get => verboseLogging;
            set => verboseLogging = value;
        }

        public static UgsConfig CreateDefault()
        {
            return new UgsConfig();
        }

        public UgsConfig Clone()
        {
            return new UgsConfig
            {
                environmentName = EnvironmentName,
                profileName = ProfileName,
                useUGSNetworking = useUGSNetworking,
                initializeOnStartup = initializeOnStartup,
                verboseLogging = verboseLogging
            };
        }

        public void ApplyDefaults()
        {
            EnvironmentName = DefaultEnvironment;
            ProfileName = DefaultProfile;
            useUGSNetworking = false;
            initializeOnStartup = true;
            verboseLogging = false;
        }
    }
}

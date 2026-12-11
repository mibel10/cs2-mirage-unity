using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

#if UNITY_SERVICES_QOS
using Unity.Services.Qos;
#endif

namespace CS2Prototype.Network.UGS.Matchmaking
{
    /// <summary>
    /// Represents a measured QoS region and its latency.
    /// </summary>
    public sealed class UgsQosRegionResult
    {
        public string RegionId { get; set; } = string.Empty;
        public int AverageLatencyMs { get; set; } = -1;
        public bool IsWithinMaxPing { get; set; }

        public UgsQosRegionResult()
        {
        }

        public UgsQosRegionResult(string regionId, int averageLatencyMs, bool isWithinMaxPing)
        {
            RegionId = string.IsNullOrWhiteSpace(regionId) ? string.Empty : regionId.Trim();
            AverageLatencyMs = averageLatencyMs;
            IsWithinMaxPing = isWithinMaxPing;
        }
    }

    /// <summary>
    /// Result of a QoS measurement and region selection pass.
    /// </summary>
    public sealed class UgsQosMeasurementResult
    {
        public bool Success { get; set; }
        public string Error { get; set; } = string.Empty;
        public List<UgsQosRegionResult> Regions { get; set; } = new List<UgsQosRegionResult>();
        public string SelectedRegionId { get; set; } = string.Empty;
        public int MaxPingMs { get; set; } = UgsQoSService.NoMaxPing;

        public static UgsQosMeasurementResult Failed(string error, int maxPingMs = UgsQoSService.NoMaxPing)
        {
            return new UgsQosMeasurementResult
            {
                Success = false,
                Error = string.IsNullOrWhiteSpace(error) ? "Unknown QoS measurement error." : error.Trim(),
                MaxPingMs = maxPingMs
            };
        }
    }

    /// <summary>
    /// Measures Unity Gaming Services QoS regions, applies max-ping filtering, and selects the best region.
    /// Compile-safe when the QoS package is unavailable.
    /// </summary>
    public sealed class UgsQoSService
    {
        public const string QosDefine = "UNITY_SERVICES_QOS";
        public const string DefaultService = "relay";
        public const int NoMaxPing = -1;
        public const int DefaultMaxPingMs = 150;

        private readonly List<UgsQosRegionResult> _lastMeasurements = new List<UgsQosRegionResult>();
        private readonly object _measurementsLock = new object();
        private bool _isMeasuring;

        /// <summary>Raised when a measurement completes successfully.</summary>
        public event Action<UgsQosMeasurementResult> MeasurementsUpdated;

        /// <summary>Maximum allowed ping in milliseconds. Use <see cref="NoMaxPing"/> to disable filtering.</summary>
        public int MaxPingMs { get; set; } = DefaultMaxPingMs;

        /// <summary>Latest measured regions, including filter status (snapshot copy).</summary>
        public IReadOnlyList<UgsQosRegionResult> LastMeasurements
        {
            get { lock (_measurementsLock) { return new List<UgsQosRegionResult>(_lastMeasurements); } }
        }

        /// <summary>Best region selected from the latest measurement, or empty when none matched.</summary>
        public string SelectedRegionId { get; private set; } = string.Empty;

        /// <summary>True while a QoS measurement is in progress.</summary>
        public bool IsMeasuring
        {
            get { lock (_measurementsLock) { return _isMeasuring; } }
        }

        /// <summary>
        /// Measures QoS for the requested service/regions, applies the configured max ping filter,
        /// and selects the lowest-latency region within the filter.
        /// </summary>
        public async Task<UgsQosMeasurementResult> MeasureAsync(string service = DefaultService, IList<string> regionIds = null)
        {
            lock (_measurementsLock)
            {
                if (_isMeasuring)
                {
                    return UgsQosMeasurementResult.Failed("QoS measurement is already in progress.", MaxPingMs);
                }

                _isMeasuring = true;
            }

            string normalizedService = string.IsNullOrWhiteSpace(service) ? DefaultService : service.Trim();
            int maxPingMs = NormalizeMaxPing(MaxPingMs);
            try
            {
#if UNITY_SERVICES_QOS
                if (QosService.Instance == null)
                {
                    return FailAndClear("QosService.Instance is null. Ensure Unity Services are initialized.");
                }

                IList<string> normalizedRegions = NormalizeRegionIds(regionIds);
                var qosResults = await QosService.Instance.GetSortedQosResultsAsync(normalizedService, normalizedRegions);
                if (qosResults == null)
                {
                    return FailAndClear("QoS measurement returned null results.");
                }

                lock (_measurementsLock)
                {
                    _lastMeasurements.Clear();
                    for (int i = 0; i < qosResults.Count; i++)
                    {
                        var qosResult = qosResults[i];
                        if (qosResult == null)
                        {
                            continue;
                        }

                        string regionId = qosResult.Region ?? string.Empty;
                        int latencyMs = qosResult.AverageLatencyMs;
                        bool withinMaxPing = IsWithinMaxPing(latencyMs, maxPingMs);
                        _lastMeasurements.Add(new UgsQosRegionResult(regionId, latencyMs, withinMaxPing));
                    }
                }

                SelectedRegionId = SelectBestRegionInternal(maxPingMs);

                var result = new UgsQosMeasurementResult
                {
                    Success = true,
                    Regions = LastMeasurements as List<UgsQosRegionResult> ?? new List<UgsQosRegionResult>(LastMeasurements),
                    SelectedRegionId = SelectedRegionId,
                    MaxPingMs = maxPingMs
                };

                Debug.Log($"[UgsQoSService] QoS measurement complete. service='{normalizedService}', regions={LastMeasurements.Count}, selected='{SelectedRegionId}', maxPing={FormatMaxPing(maxPingMs)}.");
                MeasurementsUpdated?.Invoke(result);
                return result;
#else
                await Task.CompletedTask;
                return FailAndClear("Unity QoS is unavailable. Install com.unity.services.qos and define UNITY_SERVICES_QOS.");
#endif
            }
            catch (Exception ex)
            {
                Debug.LogError($"[UgsQoSService] QoS measurement failed: {ex.Message}");
                return FailAndClear($"QoS measurement failed: {ex.Message}", maxPingMs);
            }
            finally
            {
                lock (_measurementsLock) { _isMeasuring = false; }
            }
        }

        /// <summary>
        /// Returns the latest measured regions that pass the configured max ping filter.
        /// </summary>
        public IReadOnlyList<UgsQosRegionResult> GetRegionsWithinMaxPing()
        {
            return GetRegionsWithinMaxPing(MaxPingMs);
        }

        /// <summary>
        /// Returns the latest measured regions that pass the specified max ping filter.
        /// </summary>
        public IReadOnlyList<UgsQosRegionResult> GetRegionsWithinMaxPing(int maxPingMs)
        {
            int normalizedMaxPing = NormalizeMaxPing(maxPingMs);
            var filtered = new List<UgsQosRegionResult>();
            lock (_measurementsLock)
            {
                for (int i = 0; i < _lastMeasurements.Count; i++)
                {
                    UgsQosRegionResult region = _lastMeasurements[i];
                    if (region == null)
                    {
                        continue;
                    }

                    bool within = IsWithinMaxPing(region.AverageLatencyMs, normalizedMaxPing);
                    if (within)
                    {
                        filtered.Add(new UgsQosRegionResult(region.RegionId, region.AverageLatencyMs, true));
                    }
                }
            }

            return filtered;
        }

        /// <summary>
        /// Selects the lowest-latency region from the latest measurements that satisfies the current max ping filter.
        /// Returns empty string when no region matches.
        /// </summary>
        public string SelectBestRegion()
        {
            return SelectBestRegion(MaxPingMs);
        }

        /// <summary>
        /// Selects the lowest-latency region from the latest measurements that satisfies the specified max ping filter.
        /// Returns empty string when no region matches.
        /// </summary>
        public string SelectBestRegion(int maxPingMs)
        {
            int normalizedMaxPing = NormalizeMaxPing(maxPingMs);
            SelectedRegionId = SelectBestRegionInternal(normalizedMaxPing);
            ApplyMaxPingFilter(normalizedMaxPing);
            return SelectedRegionId;
        }

        /// <summary>
        /// Sets the max ping filter and reapplies it to cached measurements.
        /// </summary>
        public void SetMaxPingFilter(int maxPingMs)
        {
            MaxPingMs = NormalizeMaxPing(maxPingMs);
            ApplyMaxPingFilter(MaxPingMs);
            SelectedRegionId = SelectBestRegionInternal(MaxPingMs);
        }

        /// <summary>
        /// Clears cached QoS measurements and selected region.
        /// </summary>
        public void ClearMeasurements()
        {
            lock (_measurementsLock) { _lastMeasurements.Clear(); }
            SelectedRegionId = string.Empty;
        }

        private string SelectBestRegionInternal(int maxPingMs)
        {
            UgsQosRegionResult best = null;
            lock (_measurementsLock)
            {
                for (int i = 0; i < _lastMeasurements.Count; i++)
                {
                    UgsQosRegionResult region = _lastMeasurements[i];
                    if (region == null || string.IsNullOrWhiteSpace(region.RegionId))
                    {
                        continue;
                    }

                    if (!IsWithinMaxPing(region.AverageLatencyMs, maxPingMs))
                    {
                        continue;
                    }

                    if (best == null || region.AverageLatencyMs < best.AverageLatencyMs)
                    {
                        best = region;
                    }
                }
            }

            return best != null ? best.RegionId : string.Empty;
        }

        private void ApplyMaxPingFilter(int maxPingMs)
        {
            lock (_measurementsLock)
            {
                for (int i = 0; i < _lastMeasurements.Count; i++)
                {
                    UgsQosRegionResult region = _lastMeasurements[i];
                    if (region != null)
                    {
                        region.IsWithinMaxPing = IsWithinMaxPing(region.AverageLatencyMs, maxPingMs);
                    }
                }
            }
        }

        private static bool IsWithinMaxPing(int latencyMs, int maxPingMs)
        {
            if (latencyMs < 0)
            {
                return false;
            }

            return maxPingMs == NoMaxPing || latencyMs <= maxPingMs;
        }

        private static int NormalizeMaxPing(int maxPingMs)
        {
            if (maxPingMs == NoMaxPing) return NoMaxPing;
            // Any other negative value is a configuration error, not "no limit".
            return maxPingMs < 0 ? DefaultMaxPingMs : maxPingMs;
        }

        private static IList<string> NormalizeRegionIds(IList<string> regionIds)
        {
            if (regionIds == null || regionIds.Count == 0)
            {
                return null;
            }

            var normalized = new List<string>(regionIds.Count);
            for (int i = 0; i < regionIds.Count; i++)
            {
                string regionId = regionIds[i];
                if (string.IsNullOrWhiteSpace(regionId))
                {
                    continue;
                }

                string trimmed = regionId.Trim();
                if (!normalized.Contains(trimmed))
                {
                    normalized.Add(trimmed);
                }
            }

            return normalized.Count > 0 ? normalized : null;
        }

        private static string FormatMaxPing(int maxPingMs)
        {
            return maxPingMs == NoMaxPing ? "disabled" : maxPingMs.ToString();
        }

        private UgsQosMeasurementResult FailAndClear(string error, int? maxPingMs = null)
        {
            int effectiveMaxPing = NormalizeMaxPing(maxPingMs ?? MaxPingMs);
            lock (_measurementsLock) { _lastMeasurements.Clear(); }
            SelectedRegionId = string.Empty;
            Debug.LogWarning($"[UgsQoSService] {error}");
            return UgsQosMeasurementResult.Failed(error, effectiveMaxPing);
        }
    }
}

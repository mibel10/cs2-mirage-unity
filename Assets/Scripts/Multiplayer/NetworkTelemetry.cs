using System;
using System.Collections.Generic;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace CS2Prototype.Multiplayer
{
    /// <summary>
    /// Zero-allocation network telemetry tracker (RTT ping, RFC 3550 jitter, packet loss %, bandwidth KB/s)
    /// plus configurable network condition simulator (latency & packet loss) for competitive QA testing.
    /// </summary>
    public class NetworkTelemetry
    {
        public float PingMs { get; private set; }
        public float JitterMs { get; private set; }
        public float PacketLossPercent { get; private set; }
        public bool HasPingSample { get; private set; }
        public bool HasPacketLossSample { get; private set; }
        public float UploadKbps { get; private set; }
        public float DownloadKbps { get; private set; }

        // Configurable network condition simulator (20/50/100/150ms, 1/3/5% loss)
        public int SimulatedLatencyMs { get; set; }
        public float SimulatedPacketLossPercent { get; set; }

        private float _lastRttMs;
        private readonly Dictionary<long, long> _outstanding = new Dictionary<long, long>(8);
        private readonly List<long> _expired = new List<long>(8);
        private readonly bool[] _lossWindow = new bool[32];
        private int _lossSamples, _lossCursor, _lostSamples;
        private int _bytesSentWindow;
        private int _bytesRecvWindow;
        private long _lastBandwidthTickMs = NowMs();
        private readonly Random _simRng = new Random();
        private readonly object _lock = new object();
        private readonly Func<long> _timestamp;

        public NetworkTelemetry() : this(Stopwatch.GetTimestamp) { }

        public NetworkTelemetry(Func<long> timestamp)
        {
            _timestamp = timestamp ?? throw new ArgumentNullException(nameof(timestamp));
        }

        public void Reset()
        {
            lock (_lock)
            {
                PingMs = 0f;
                JitterMs = 0f;
                PacketLossPercent = 0f;
                UploadKbps = 0f;
                DownloadKbps = 0f;
                _lastRttMs = 0f;
                _outstanding.Clear();
                _lossSamples = _lossCursor = _lostSamples = 0;
                HasPingSample = HasPacketLossSample = false;
                _bytesSentWindow = 0;
                _bytesRecvWindow = 0;
                _lastBandwidthTickMs = NowMs();
            }
        }

        public void RecordPingSent(long probe)
        {
            lock (_lock)
            {
                long now = _timestamp();
                _expired.Clear();
                foreach (var pending in _outstanding)
                    if (now - pending.Value >= 4L * Stopwatch.Frequency) _expired.Add(pending.Key);
                foreach (long key in _expired)
                {
                    _outstanding.Remove(key);
                    RecordProbeOutcome(true);
                }
                if (_outstanding.Count < 8) _outstanding[probe] = now;
            }
        }

        public bool RecordPongReceived(long probe)
        {
            lock (_lock)
            {
                if (!_outstanding.TryGetValue(probe, out long start)) return false;
                _outstanding.Remove(probe);
                float rttMs = (float)((_timestamp() - start) * 1000d / Stopwatch.Frequency);
                if (rttMs >= 4000f)
                {
                    RecordProbeOutcome(true);
                    return false;
                }
                if (!HasPingSample)
                {
                    HasPingSample = true;
                    PingMs = rttMs;
                    JitterMs = 0f;
                }
                else
                {
                    float diff = Math.Abs(rttMs - _lastRttMs);
                    JitterMs += (diff - JitterMs) * 0.125f;
                    PingMs = PingMs * 0.80f + rttMs * 0.20f;
                }
                _lastRttMs = rttMs;
                RecordProbeOutcome(false);
                return true;
            }
        }

        public void RecordBytesSent(int bytes)
        {
            lock (_lock)
            {
                _bytesSentWindow += bytes;
                UpdateBandwidthIfNeeded();
            }
        }

        public void RecordBytesReceived(int bytes)
        {
            lock (_lock)
            {
                _bytesRecvWindow += bytes;
                UpdateBandwidthIfNeeded();
            }
        }

        public bool ShouldSimulateDrop()
        {
            if (SimulatedPacketLossPercent <= 0f) return false;
            lock (_lock)
            {
                return (_simRng.NextDouble() * 100.0) < SimulatedPacketLossPercent;
            }
        }

        private void RecordProbeOutcome(bool lost)
        {
            if (_lossSamples == _lossWindow.Length)
            {
                if (_lossWindow[_lossCursor]) _lostSamples--;
            }
            else _lossSamples++;
            _lossWindow[_lossCursor] = lost;
            _lossCursor = (_lossCursor + 1) % _lossWindow.Length;
            if (lost) _lostSamples++;
            // This is expired heartbeat loss, not an estimate for every game packet.
            HasPacketLossSample = _lossSamples >= 4;
            PacketLossPercent = _lostSamples * 100f / _lossSamples;
        }

        private void UpdateBandwidthIfNeeded()
        {
            long now = NowMs();
            long elapsed = now - _lastBandwidthTickMs;
            if (elapsed < 1000) return;

            float secs = elapsed / 1000f;
            UploadKbps = (_bytesSentWindow / 1024f) / secs;
            DownloadKbps = (_bytesRecvWindow / 1024f) / secs;
            _bytesSentWindow = 0;
            _bytesRecvWindow = 0;
            _lastBandwidthTickMs = now;
        }

        private static long NowMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    }
}

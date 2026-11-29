using System;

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
        public float UploadKbps { get; private set; }
        public float DownloadKbps { get; private set; }

        // Configurable network condition simulator (20/50/100/150ms, 1/3/5% loss)
        public int SimulatedLatencyMs { get; set; }
        public float SimulatedPacketLossPercent { get; set; }

        private float _lastRttMs;
        private int _pingsSent;
        private int _pongsReceived;
        private int _bytesSentWindow;
        private int _bytesRecvWindow;
        private long _lastBandwidthTickMs = NowMs();
        private readonly Random _simRng = new Random();
        private readonly object _lock = new object();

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
                _pingsSent = 0;
                _pongsReceived = 0;
                _bytesSentWindow = 0;
                _bytesRecvWindow = 0;
                _lastBandwidthTickMs = NowMs();
            }
        }

        public void RecordPingSent()
        {
            lock (_lock)
            {
                _pingsSent++;
                RecalculateLoss();
            }
        }

        public void RecordPongReceived(float rttMs)
        {
            lock (_lock)
            {
                _pongsReceived++;
                if (rttMs < 0f) rttMs = 0f;

                if (PingMs <= 0.01f)
                {
                    PingMs = rttMs;
                    JitterMs = 0f;
                }
                else
                {
                    float diff = Math.Abs(rttMs - _lastRttMs);
                    JitterMs += (diff - JitterMs) * 0.125f; // RFC 3550 smoothing
                    PingMs = PingMs * 0.80f + rttMs * 0.20f;
                }
                _lastRttMs = rttMs;
                RecalculateLoss();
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

        private void RecalculateLoss()
        {
            if (_pingsSent <= 0)
            {
                PacketLossPercent = 0f;
                return;
            }
            int lost = Math.Max(0, _pingsSent - _pongsReceived - 1);
            PacketLossPercent = Math.Min(100f, (lost * 100f) / _pingsSent);

            // Sliding window reset every 50 pings so old spikes decay
            if (_pingsSent >= 50)
            {
                _pingsSent = 10;
                _pongsReceived = Math.Max(0, 10 - (int)Math.Round(PacketLossPercent * 0.1f));
            }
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

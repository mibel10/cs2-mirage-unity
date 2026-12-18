using System;
using System.Collections.Generic;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace CS2Prototype.Multiplayer
{
    /// <summary>
    /// Zero-allocation-lean network telemetry tracker (RTT ping, RFC 3550 jitter, packet loss %, bandwidth KB/s)
    /// plus reconnect/snapshot state validation counters and configurable network condition simulation for QA.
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

        // Snapshot/reconnect/interpolation telemetry (additive, read by debug/UI/tests).
        public long SnapshotsSent { get; private set; }
        public long SnapshotsReceived { get; private set; }
        public long SnapshotsApplied { get; private set; }
        public long SnapshotApplyFailures { get; private set; }
        public long ReconnectAttempts { get; private set; }
        public long ReconnectSuccesses { get; private set; }
        public long ReconnectFailures { get; private set; }
        public long StateValidationFailures { get; private set; }
        public long ReconciliationCorrections { get; private set; }
        public long InterpolationSamples { get; private set; }
        public int LastSnapshotSequence { get; private set; }
        public float LastSnapshotAgeMs { get; private set; }
        public long LastSnapshotAppliedTicks { get; private set; }

        private long _dispatchFrames, _dispatchPackets, _dispatchBusyFrames;
        private int _dispatchPeak;
        private double _dispatchPeakMs;
        public DispatchSnapshot Dispatch
        {
            get { lock (_lock) return new DispatchSnapshot(_dispatchFrames, _dispatchPackets, _dispatchBusyFrames, _dispatchPeak, _dispatchPeakMs); }
        }

        public readonly struct DispatchSnapshot
        {
            public readonly long Frames, Packets, FramesWithBacklog;
            public readonly int PeakPacketsPerFrame;
            public readonly double PeakDispatchMs;

            internal DispatchSnapshot(long frames, long packets, long backlog, int peak, double peakMs)
            {
                Frames = frames; Packets = packets; FramesWithBacklog = backlog;
                PeakPacketsPerFrame = peak; PeakDispatchMs = peakMs;
            }
        }

        public readonly struct NetcodeSnapshot
        {
            public readonly long SnapshotsSent, SnapshotsReceived, SnapshotsApplied, SnapshotApplyFailures;
            public readonly long ReconnectAttempts, ReconnectSuccesses, ReconnectFailures;
            public readonly long StateValidationFailures, ReconciliationCorrections, InterpolationSamples;
            public readonly int LastSnapshotSequence;
            public readonly float LastSnapshotAgeMs;

            internal NetcodeSnapshot(long sent, long received, long applied, long applyFailures,
                long reconnectAttempts, long reconnectSuccesses, long reconnectFailures,
                long validationFailures, long reconciliationCorrections, long interpolationSamples,
                int lastSnapshotSequence, float lastSnapshotAgeMs)
            {
                SnapshotsSent = sent; SnapshotsReceived = received; SnapshotsApplied = applied; SnapshotApplyFailures = applyFailures;
                ReconnectAttempts = reconnectAttempts; ReconnectSuccesses = reconnectSuccesses; ReconnectFailures = reconnectFailures;
                StateValidationFailures = validationFailures; ReconciliationCorrections = reconciliationCorrections; InterpolationSamples = interpolationSamples;
                LastSnapshotSequence = lastSnapshotSequence; LastSnapshotAgeMs = lastSnapshotAgeMs;
            }
        }

        public NetcodeSnapshot Netcode
        {
            get
            {
                lock (_lock)
                {
                    float ageMs = LastSnapshotAppliedTicks <= 0 ? -1f
                        : (float)Math.Max(0d, (_timestamp() - LastSnapshotAppliedTicks) * 1000d / Stopwatch.Frequency);
                    return new NetcodeSnapshot(SnapshotsSent, SnapshotsReceived, SnapshotsApplied, SnapshotApplyFailures,
                        ReconnectAttempts, ReconnectSuccesses, ReconnectFailures,
                        StateValidationFailures, ReconciliationCorrections, InterpolationSamples,
                        LastSnapshotSequence, ageMs);
                }
            }
        }

        internal long BeginDispatch() => _timestamp();

        internal void RecordDispatch(long started, int handled, bool backlog)
        {
            double ms = Math.Max(0, (_timestamp() - started) * 1000d / Stopwatch.Frequency);
            lock (_lock)
            {
                _dispatchFrames++;
                _dispatchPackets += handled;
                if (backlog) _dispatchBusyFrames++;
                _dispatchPeak = Math.Max(_dispatchPeak, handled);
                _dispatchPeakMs = Math.Max(_dispatchPeakMs, ms);
            }
        }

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
        private long _lastBandwidthTick;
        private readonly Random _simRng = new Random();
        private readonly object _lock = new object();
        private readonly Func<long> _timestamp;

        public NetworkTelemetry() : this(Stopwatch.GetTimestamp) { }

        public NetworkTelemetry(Func<long> timestamp)
        {
            _timestamp = timestamp ?? throw new ArgumentNullException(nameof(timestamp));
            _lastBandwidthTick = _timestamp();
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
                _lastBandwidthTick = _timestamp();
                _dispatchFrames = _dispatchPackets = _dispatchBusyFrames = 0;
                _dispatchPeak = 0;
                _dispatchPeakMs = 0;
                SnapshotsSent = SnapshotsReceived = SnapshotsApplied = SnapshotApplyFailures = 0;
                ReconnectAttempts = ReconnectSuccesses = ReconnectFailures = 0;
                StateValidationFailures = ReconciliationCorrections = InterpolationSamples = 0;
                LastSnapshotSequence = 0;
                LastSnapshotAgeMs = 0f;
                LastSnapshotAppliedTicks = 0;
            }
        }

        public void RecordSnapshotSent(int sequence = 0)
        {
            lock (_lock)
            {
                SnapshotsSent++;
                if (sequence > 0) LastSnapshotSequence = sequence;
            }
        }

        public void RecordSnapshotReceived(int sequence = 0)
        {
            lock (_lock)
            {
                SnapshotsReceived++;
                if (sequence > 0) LastSnapshotSequence = sequence;
            }
        }

        public bool RecordSnapshotApplied(int sequence = 0, bool accepted = true)
        {
            lock (_lock)
            {
                if (!accepted)
                {
                    SnapshotApplyFailures++;
                    StateValidationFailures++;
                    return false;
                }
                SnapshotsApplied++;
                if (sequence > 0) LastSnapshotSequence = sequence;
                LastSnapshotAppliedTicks = _timestamp();
                LastSnapshotAgeMs = 0f;
                return true;
            }
        }

        public void RecordSnapshotRejected(string reason = null)
        {
            lock (_lock)
            {
                SnapshotApplyFailures++;
                StateValidationFailures++;
            }
        }

        public void RecordReconnectAttempt() { lock (_lock) ReconnectAttempts++; }
        public void RecordReconnectSuccess() { lock (_lock) ReconnectSuccesses++; }
        public void RecordReconnectFailure(string reason = null) { lock (_lock) ReconnectFailures++; }

        public void RecordStateValidationFailure(string context = null)
        {
            lock (_lock) StateValidationFailures++;
        }

        // Interpolation/reconciliation hooks: callers can record when they smooth or correct authoritative state.
        public void RecordInterpolationSample(int samplesBuffered = 0)
        {
            lock (_lock) InterpolationSamples++;
        }

        public void RecordReconciliationCorrection(float positionError = 0f, float yawError = 0f)
        {
            lock (_lock) ReconciliationCorrections++;
        }

        /// <summary>Returns false for duplicate/stale sequence numbers (0 means unknown/legacy).</summary>
        public bool IsSnapshotSequenceFresh(int sequence, int lastAcceptedSequence)
        {
            if (sequence <= 0 || lastAcceptedSequence <= 0) return true;
            return sequence > lastAcceptedSequence;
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
            long now = _timestamp();
            long elapsed = now - _lastBandwidthTick;
            if (elapsed < Stopwatch.Frequency) return;

            float secs = (float)(elapsed / (double)Stopwatch.Frequency);
            UploadKbps = (_bytesSentWindow / 1024f) / secs;
            DownloadKbps = (_bytesRecvWindow / 1024f) / secs;
            _bytesSentWindow = 0;
            _bytesRecvWindow = 0;
            _lastBandwidthTick = now;
        }

    }
}

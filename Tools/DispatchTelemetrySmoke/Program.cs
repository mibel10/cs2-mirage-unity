using System;
using System.Diagnostics;
using CS2Prototype.Multiplayer;

int checks = 0;
void Check(bool value, string id) { if (!value) throw new InvalidOperationException(id); checks++; }
long second = Stopwatch.Frequency, clock = 2 * Stopwatch.Frequency;
var t = new NetworkTelemetry(() => clock);
t.RecordBytesSent(1024);
Check(t.UploadKbps == 0, "Primeira amostra não fecha antes de um segundo.");
clock += second;
t.RecordBytesReceived(1024);
Check(t.UploadKbps == 1 && t.DownloadKbps == 1, "A janela usa o relógio injetado nas duas direções.");
long tick = t.BeginDispatch();
clock += second / 4;
t.RecordDispatch(tick, 256, true);
tick = t.BeginDispatch();
clock += second / 10;
t.RecordDispatch(tick, 54, false);
var actual = t.Dispatch;
Check(actual.Frames == 2 && actual.Packets == 310, "Acumula somente os despachos observados.");
Check(actual.FramesWithBacklog == 1 && actual.PeakPacketsPerFrame == 256, "Registra trabalho retido e pico.");
Check(Math.Abs(actual.PeakDispatchMs - 250) < .01, "Duração em milissegundos.");
Check(!t.HasPacketLossSample, "Fila ocupada não é perda de pacotes.");
t.Reset();
actual = t.Dispatch;
Check(actual.Frames == 0 && actual.Packets == 0 && actual.PeakDispatchMs == 0, "Reset não carrega medição para outra sessão.");
Console.WriteLine($"{checks} verificações do relógio e despacho, sem rede externa.");

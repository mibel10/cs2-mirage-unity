using CS2Prototype.Multiplayer;

if (args.Length > 1)
    throw new InvalidOperationException("Uso: PolicyTests [caminho-do-certificado-tls] (no máximo um argumento).");

var checks = 0;
void Check(bool condition, string description)
{
    if (!condition) throw new InvalidOperationException(description);
    Console.WriteLine($"PASS  {description}");
    checks++;
}

Check(MirageMatchPoolSelection.Parse(Array.Empty<string>()) == MirageMatchPool.Open, "default mantém crossplay aberto");
Check(MirageMatchPoolSelection.Parse(new[] { "CS2Tactical.exe", "--match-pool=open" }) == MirageMatchPool.Open, "contrato CLI do launcher aberto");
Check(MirageMatchPoolSelection.Parse(new[] { "CS2Tactical.exe", "--match-pool=protected" }) == MirageMatchPool.Protected, "contrato CLI do launcher protegido");
Check(MirageMatchPoolSelection.Parse(new[] { "--match-pool=invalid" }) == MirageMatchPool.Open, "argumento inválido não cria sessão protegida");
Check(MirageEacRuntime.Provider == null, "modo não implica provedor nem autenticação");
var delivery = new MirageEacOrderedMessages();
List<byte> received = new();
Action<byte[]> sink = payload => received.Add(payload[0]);
delivery.Push(1, new byte[] { 11 }, sink);
delivery.Push(1, new byte[] { 99 }, sink);
Check(received.Count == 0, "aguarda a sequência anterior");
delivery.Push(0, new byte[] { 10 }, sink);
delivery.Push(0, new byte[] { 77 }, sink);
Check(received.SequenceEqual(new byte[] { 10, 11 }), "entrega uma vez e em ordem");
delivery.Push(2, new byte[MirageEacOrderedMessages.MaxMessageBytes + 1], sink);
delivery.Push(2 + MirageEacOrderedMessages.MaxOutOfOrder, new byte[] { 99 }, sink);
Check(received.Count == 2, "rejeita entrada acima dos limites");
delivery.Push(2, new byte[] { 12 }, sink);
Check(received.SequenceEqual(new byte[] { 10, 11, 12 }), "entrada inválida não bloqueia mensagem posterior");
Check(MirageRelayAdmission.CanEnter(true, true, true, true, true, false), "Relay aceita depois de ambas confirmações");
Check(!MirageRelayAdmission.CanEnter(true, true, false, true, true, false), "READY remoto não substitui confirmação nativa");
Check(!MirageRelayAdmission.CanEnter(true, false, true, true, true, false), "perda de proteção local impede admissão");
Check(!MirageRelayAdmission.CanEnter(true, true, true, false, true, false), "espera o outro jogador");
Check(!MirageRelayAdmission.CanEnter(true, true, true, true, false, false), "convidado espera o mapa oficial da sala");
Check(!MirageRelayAdmission.CanEnter(true, true, true, true, true, true), "uma falha impede a admissão");
Console.WriteLine($"{checks} testes de política passaram (sem SDK ou Unity).");

var tlsCertificate = args.Length == 1 ? args[0] : Environment.GetEnvironmentVariable("MIRAGE_TLS_TEST_CERT");
if (!string.IsNullOrWhiteSpace(tlsCertificate))
{
    await TlsTests.RoundTrip(tlsCertificate);
    Console.WriteLine("PASS  TLS: conexão com certificado confiável e tráfego bidirecional");
    await TlsTests.RejectWrongHost(tlsCertificate);
    Console.WriteLine("PASS  TLS: cliente rejeita nome ausente do certificado");
}
else if (string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase))
{
    throw new InvalidOperationException("Testes TLS exigidos neste ambiente (CI), mas nenhum certificado foi passado (argumento ou MIRAGE_TLS_TEST_CERT).");
}
else
{
    Console.WriteLine("SKIP  TLS: nenhum certificado passado; testes TLS não executados.");
}

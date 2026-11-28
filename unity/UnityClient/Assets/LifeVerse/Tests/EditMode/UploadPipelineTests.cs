using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LifeVerse.Unity.World;
using NUnit.Framework;

namespace LifeVerse.Unity.Tests.EditMode
{
    public sealed class UploadPipelineTests
    {
        /// <summary>A platform of one request at a time, which can take its time: it reads the body in pieces, waits where it is told to and answers.</summary>
        private sealed class SlowServer : IDisposable
        {
            private readonly TcpListener _listener; private volatile bool _closed;
            public readonly string Url; public long Received; public int ReadDelayMs, AnswerDelayMs, Status = 201; public string Answer = "{\"assetId\":\"6a1d3c7e-0000-0000-0000-000000000001\"}"; public string Headers = "";
            /// <summary>The quote route: a platform without it answers 404. The upload route can answer a list of statuses and bodies first.</summary>
            public int QuoteStatus = 404; public string Quote = ""; public readonly Queue<(int Status, string Body)> First = new Queue<(int, string)>(); public readonly List<string> Requests = new List<string>(); public readonly List<string> Bodies = new List<string>();

            public SlowServer()
            {
                _listener = new TcpListener(IPAddress.Loopback, 0); _listener.Server.ReceiveBufferSize = 64 * 1024; _listener.Start(); Url = "http://127.0.0.1:" + ((IPEndPoint)_listener.LocalEndpoint).Port;
                _ = Task.Run(async () => { try { while (!_closed) { var client = await _listener.AcceptTcpClientAsync(); _ = Task.Run(() => Serve(client)); } } catch (Exception) when (_closed) { } });
            }

            private async Task Serve(TcpClient client)
            {
                using (client)
                {
                    try
                    {
                        var stream = client.GetStream(); var head = new StringBuilder(); var one = new byte[1];
                        while (!head.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal)) { if (await stream.ReadAsync(one, 0, 1) <= 0) return; head.Append((char)one[0]); }
                        Headers = head.ToString(); long length = 0;
                        foreach (var line in Headers.Split('\n')) if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) length = long.Parse(line.Substring(15).Trim());
                        if (Headers.IndexOf("Expect: 100-continue", StringComparison.OrdinalIgnoreCase) >= 0) { var go = Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n"); await stream.WriteAsync(go, 0, go.Length); }
                        var buffer = new byte[256 * 1024]; long read = 0; var small = new MemoryStream(); var quoting = Headers.StartsWith("POST /api/v1/uploads/quotes ", StringComparison.Ordinal);
                        while (read < length) { var n = await stream.ReadAsync(buffer, 0, (int)Math.Min(buffer.Length, length - read)); if (n <= 0) return; read += n; if (!quoting) Interlocked.Exchange(ref Received, read); if (length < 100_000) small.Write(buffer, 0, n); if (ReadDelayMs > 0 && !quoting) await Task.Delay(ReadDelayMs); }
                        int status; string answer;
                        lock (Requests)
                        {
                            Requests.Add(Headers.Substring(0, Headers.IndexOf(" HTTP/", StringComparison.Ordinal))); Bodies.Add(Encoding.UTF8.GetString(small.ToArray()));
                            (status, answer) = quoting ? (QuoteStatus, Quote) : First.Count > 0 ? First.Dequeue() : (Status, Answer);
                        }
                        if (AnswerDelayMs > 0 && !quoting) await Task.Delay(AnswerDelayMs);
                        var body = Encoding.UTF8.GetBytes(answer); var top = Encoding.ASCII.GetBytes($"HTTP/1.1 {status} X\r\nContent-Type: application/json\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n");
                        await stream.WriteAsync(top, 0, top.Length); await stream.WriteAsync(body, 0, body.Length); await stream.FlushAsync();
                    }
                    catch (IOException) { }
                    catch (ObjectDisposedException) { }
                }
            }

            public void Dispose() { _closed = true; _listener.Stop(); }
        }

        private sealed class Counting : IUploadPlatform
        {
            public int Calls;
            private Task<(int, string)> Called() { Calls++; return Task.FromResult((201, "{}")); }
            public Task<(int Status, string Body)> QuoteAsync(string json, CancellationToken ct) => Called();
            public Task<(int Status, string Body)> SendAsync(string fileName, byte[] bytes, string category, IReadOnlyDictionary<string, string> fields, IReadOnlyList<UploadFile> others, Action<long> sent, CancellationToken ct) => Called();
            public Task<(int Status, string Body)> SendDirectAsync(string fileName, byte[] bytes, string category, Action<long> sent, CancellationToken ct) => Called();
        }

        private static string QuoteOf(long price, string token, bool authorized = true) => "{\"price\":" + price + ",\"balance\":50,\"quoteId\":\"" + token + "\",\"expiresAt\":\"2030-01-01T00:00:00Z\",\"authorized\":" + (authorized ? "true" : "false") + ",\"reason\":" + (authorized ? "null" : "\"insufficient_balance\"") + ",\"warnings\":[]}";

        [Test]
        public void APriceIsAskedConfirmedAndSentWithTheQuoteAndTheSameKey()
        {
            using var server = new SlowServer { QuoteStatus = 200, Quote = QuoteOf(10, "cotacao-1"), Answer = "{\"assetId\":\"6a1d3c7e-0000-0000-0000-000000000003\",\"charged\":10,\"result\":{}}" }; using var api = new IslandEntryClient(server.Url);
            var job = new UploadJob("foto.png", "textures", "chave-do-teste") { Name = "Praia", Description = "de manhã" }; var asked = new List<long>(); var png = Png(5000); png[16] = 0; png[17] = 0; png[18] = 4; png[19] = 0; png[20] = 0; png[21] = 0; png[22] = 2; png[23] = 0;
            Assert.IsTrue(Wait(() => job.RunAsync(Of(png), UploadJob.Through(api), (q, c) => { asked.Add(q.Price); Assert.AreEqual(1, server.Requests.Count, "nothing is sent before the yes"); return Task.FromResult(true); })), job.Problem);
            CollectionAssert.AreEqual(new long[] { 10 }, asked); Assert.AreEqual(10, job.Charged); Assert.AreEqual(UploadState.Done, job[UploadStage.Charge]); Assert.AreEqual(UploadState.Done, job[UploadStage.Confirmation]);
            CollectionAssert.AreEqual(new[] { "POST /api/v1/uploads/quotes", "POST /api/v1/uploads" }, server.Requests);
            StringAssert.Contains("\"width\":1024", server.Bodies[0]); StringAssert.Contains("\"height\":512", server.Bodies[0]); StringAssert.Contains(job.Hash, server.Bodies[0]);
            foreach (var field in new[] { "chave-do-teste", "cotacao-1", "name=clientKey", "name=quoteId", "name=name", "Praia" }) StringAssert.Contains(field, server.Bodies[1].Replace("\"", ""));
        }

        [Test]
        public void WithoutAYesOrWithoutMoneyNothingIsSent()
        {
            foreach (var (quote, answer, stage) in new[] { (QuoteOf(10, "c"), false, UploadStage.Confirmation), (QuoteOf(10, "c", false), true, UploadStage.Quote) })
            {
                using var server = new SlowServer { QuoteStatus = 200, Quote = quote }; using var api = new IslandEntryClient(server.Url); var job = new UploadJob("a.png", "textures");
                Assert.IsFalse(Wait(() => job.RunAsync(Of(Png(2000)), UploadJob.Through(api), (q, c) => Task.FromResult(answer)))); Assert.AreEqual(stage, job.StoppedAt); Assert.AreEqual(1, server.Requests.Count); Assert.AreEqual(UploadState.Waiting, job[UploadStage.Sending]);
                if (stage == UploadStage.Quote) StringAssert.Contains("Saldo insuficiente", job.Problem);
            }
            using var priced = new SlowServer { QuoteStatus = 200, Quote = QuoteOf(10, "c") }; using var client = new IslandEntryClient(priced.Url); var silent = new UploadJob("a.png", "textures");
            Assert.IsFalse(Wait(() => silent.RunAsync(Of(Png(2000)), UploadJob.Through(client))), "without anybody to ask, nothing that costs money goes"); Assert.AreEqual(1, priced.Requests.Count);
        }

        [Test]
        public void APriceThatChangedIsAskedAgainOnceAndAFreeOneIsNotAskedAtAll()
        {
            var dearer = "{\"error\":\"quote_changed\",\"price\":25,\"quoteId\":\"cotacao-2\",\"expiresAt\":\"2030-01-01T00:00:00Z\"}";
            using (var server = new SlowServer { QuoteStatus = 200, Quote = QuoteOf(10, "cotacao-1"), Answer = "{\"assetId\":\"6a1d3c7e-0000-0000-0000-000000000004\",\"charged\":25}" })
            {
                server.First.Enqueue((402, dearer)); using var api = new IslandEntryClient(server.Url); var job = new UploadJob("a.png", "textures"); var asked = new List<long>();
                Assert.IsTrue(Wait(() => job.RunAsync(Of(Png(2000)), UploadJob.Through(api), (q, c) => { asked.Add(q.Price); return Task.FromResult(true); })), job.Problem);
                CollectionAssert.AreEqual(new long[] { 10, 25 }, asked); Assert.AreEqual(25, job.Charged); StringAssert.Contains("cotacao-2", server.Bodies[2]); StringAssert.Contains(job.ClientKey, server.Bodies[1]); StringAssert.Contains(job.ClientKey, server.Bodies[2]);
            }
            using (var server = new SlowServer { QuoteStatus = 200, Quote = QuoteOf(10, "c"), Status = 402, Answer = dearer })
            {
                using var api = new IslandEntryClient(server.Url); var job = new UploadJob("a.png", "textures");
                Assert.IsFalse(Wait(() => job.RunAsync(Of(Png(2000)), UploadJob.Through(api), (q, c) => Task.FromResult(true)))); Assert.AreEqual(3, server.Requests.Count); StringAssert.Contains("preço mudou", job.Problem);
            }
            using (var server = new SlowServer { QuoteStatus = 200, Quote = QuoteOf(0, "c") })
            {
                using var api = new IslandEntryClient(server.Url); var job = new UploadJob("a.png", "textures");
                Assert.IsTrue(Wait(() => job.RunAsync(Of(Png(2000)), UploadJob.Through(api), (q, c) => { Assert.Fail("nothing to confirm"); return Task.FromResult(false); })), job.Problem);
                Assert.AreEqual(UploadState.Skipped, job[UploadStage.Confirmation]); Assert.AreEqual(UploadState.Skipped, job[UploadStage.Charge]); Assert.AreEqual(0, job.Charged);
            }
        }

        /// <summary>Runs on a pool thread: waiting on the editor's own thread would deadlock on its synchronisation context.</summary>
        private static T Wait<T>(Func<Task<T>> start) => Task.Run(start).GetAwaiter().GetResult();

        private static byte[] Png(int length) { var bytes = new byte[length]; new Random(7).NextBytes(bytes); bytes[0] = 0x89; bytes[1] = (byte)'P'; bytes[2] = (byte)'N'; bytes[3] = (byte)'G'; return bytes; }

        private static Func<Stream> Of(byte[] bytes) => () => new MemoryStream(bytes);

        [Test]
        public void AFileMayTakeLongerThanTheOtherCalls()
        {
            using var server = new SlowServer { AnswerDelayMs = 2500 }; using var api = new IslandEntryClient(server.Url, TimeSpan.FromSeconds(1)); api.UseToken("segredo-de-teste");
            var sent = Wait(() => api.UploadAsync("a.png", Png(1000), "textures"));
            Assert.AreEqual(201, sent.Status); StringAssert.Contains("Authorization: Bearer segredo-de-teste", server.Headers); StringAssert.Contains("X-LifeVerse-Engine: unity", server.Headers);
            var other = Wait(() => api.ApiAsync("GET", "/api/v1/anything")); Assert.AreEqual(0, other.Status, "the ordinary calls still give up in their own time");
        }

        [Test]
        public void TheBytesToldAsSentFollowWhatThePlatformReceives()
        {
            const int length = 24 * 1024 * 1024, slack = 10 * 1024 * 1024;   // what the buffers of the two ends of a connection on this computer may hold
            using var server = new SlowServer { ReadDelayMs = 15 }; using var api = new IslandEntryClient(server.Url);
            long worst = 0; var steps = 0; var job = new UploadJob("grande.glb.png", "textures");
            var bytes = Png(UploadRules.MaxImage < length ? (int)UploadRules.MaxImage : length);
            job.Changed += () => { if (job[UploadStage.Sending] != UploadState.Running) return; steps++; var ahead = job.Sent - Interlocked.Read(ref server.Received); if (ahead > worst) worst = ahead; };
            var ok = Wait(() => job.RunAsync(Of(bytes), UploadJob.Through(api)));
            Assert.IsTrue(ok, job.Problem); Assert.Greater(steps, 20, "the progress moved in many steps"); Assert.Less(worst, slack, "bytes told as sent but not yet received: " + worst);
            Assert.AreEqual(bytes.Length, job.Sent);
        }

        [Test]
        public void AGoodFileGoesThroughEveryStepAndMoneyIsSkipped()
        {
            using var server = new SlowServer { Answer = "{\"assetId\":\"6a1d3c7e-0000-0000-0000-000000000002\",\"reused\":true}", Status = 200 }; using var api = new IslandEntryClient(server.Url);
            var bytes = Png(300000); var job = new UploadJob("foto.png", "textures"); var seen = new List<UploadStage>();
            job.Changed += () => { foreach (UploadStage s in Enum.GetValues(typeof(UploadStage))) if (job[s] == UploadState.Running && !seen.Contains(s)) seen.Add(s); };
            Assert.IsTrue(Wait(() => job.RunAsync(Of(bytes), UploadJob.Through(api))), job.Problem);
            CollectionAssert.AreEqual(new[] { UploadStage.Inspection, UploadStage.Validation, UploadStage.Quote, UploadStage.Sending, UploadStage.ServerValidation }, seen);
            CollectionAssert.AreEqual(new[] { "POST /api/v1/uploads/quotes", "POST /api/v1/assets/upload" }, server.Requests, "a platform without quotes is sent to by the old route");
            foreach (UploadStage s in Enum.GetValues(typeof(UploadStage)))
                Assert.AreEqual(s is UploadStage.Preview or UploadStage.Configuration or UploadStage.Processing or UploadStage.Quote or UploadStage.Confirmation or UploadStage.Charge ? UploadState.Skipped : UploadState.Done, job[s], s.ToString());
            Assert.AreEqual(Guid.Parse("6a1d3c7e-0000-0000-0000-000000000002"), job.AssetId); Assert.IsTrue(job.Reused); Assert.AreEqual(64, job.Hash.Length); Assert.IsNull(job.Fraction); Assert.IsNull(job.StoppedAt);
            using var sha = System.Security.Cryptography.SHA256.Create(); Assert.AreEqual(BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(), job.Hash);
            Assert.Throws<InvalidOperationException>(() => Wait(() => job.RunAsync(Of(bytes), UploadJob.Through(api))));
        }

        [Test]
        public void ABadFileNeverLeavesTheComputer()
        {
            var count = new Counting();
            foreach (var (name, category, bytes) in new[] { ("a.exe", "textures", Png(10)), ("a.png", "scripts", Png(10)), ("a.png", "textures", Encoding.ASCII.GetBytes("nada disso")), ("a.glb", "models", Png(10)), ("a.png", "textures", new byte[0]), ("a.png", "textures", Png((int)UploadRules.MaxImage + 1)) })
            {
                var job = new UploadJob(name, category); Assert.IsFalse(Wait(() => job.RunAsync(Of(bytes), count)), name);
                Assert.AreEqual(UploadStage.Validation, job.StoppedAt, name); Assert.AreEqual(UploadState.Failed, job[UploadStage.Validation]); Assert.AreEqual(UploadState.Waiting, job[UploadStage.Sending]); Assert.IsNotEmpty(job.Problem);
            }
            Assert.AreEqual(0, count.Calls);
            var gone = new UploadJob("sumiu.png", "textures"); Assert.IsFalse(Wait(() => gone.RunAsync(() => throw new FileNotFoundException(), count))); Assert.AreEqual(UploadStage.Inspection, gone.StoppedAt);
            Assert.IsNull(UploadRules.Problem("a.gltf", "models", Encoding.ASCII.GetBytes("\r\n {\"asset\":{}}"))); Assert.IsNull(UploadRules.Problem("a.mp3", "sounds", Encoding.ASCII.GetBytes("ID3xxxx"))); Assert.IsNull(UploadRules.Problem("a.WAV", "sounds", Encoding.ASCII.GetBytes("RIFF0000WAVEfmt ")));
        }

        [Test]
        public void WhatThePlatformRefusesIsToldAtTheRightStep()
        {
            foreach (var (status, body, stage, words) in new[]
            {
                (400, "{\"errors\":{\"file\":[\"Image resolution exceeds 8192x8192.\"]}}", UploadStage.ServerValidation, "8192"), (409, "{\"error\":\"storage_full\"}", UploadStage.ServerValidation, "cheio"),
                (429, "", UploadStage.ServerValidation, "Muitos envios"), (500, "oops", UploadStage.ServerValidation, "500"), (201, "{}", UploadStage.ServerValidation, "inventário"),
            })
            {
                using var server = new SlowServer { Status = status, Answer = body }; using var api = new IslandEntryClient(server.Url); var job = new UploadJob("a.png", "textures");
                Assert.IsFalse(Wait(() => job.RunAsync(Of(Png(2000)), UploadJob.Through(api))), status.ToString());
                Assert.AreEqual(stage, job.StoppedAt, status.ToString()); StringAssert.Contains(words, job.Problem); Assert.AreEqual(UploadState.Done, job[UploadStage.Sending]); Assert.AreEqual(UploadState.Waiting, job[UploadStage.Item]);
            }
            var nobody = new SlowServer(); var url = nobody.Url; nobody.Dispose();
            using var closed = new IslandEntryClient(url); var lost = new UploadJob("a.png", "textures"); Assert.IsFalse(Wait(() => lost.RunAsync(Of(Png(2000)), UploadJob.Through(closed))));
            Assert.AreEqual(UploadStage.Quote, lost.StoppedAt); StringAssert.Contains("Nada foi enviado", lost.Problem);
        }

        [Test]
        public void CancellingStopsTheSendingAndAfterItWarnsThatTheItemMayExist()
        {
            using (var server = new SlowServer { ReadDelayMs = 40 })
            {
                using var api = new IslandEntryClient(server.Url); using var cancel = new CancellationTokenSource(); var job = new UploadJob("a.png", "textures");
                job.Changed += () => { if (job[UploadStage.Sending] == UploadState.Running && job.Sent > 1024 * 1024) cancel.Cancel(); };
                Assert.IsFalse(Wait(() => job.RunAsync(Of(Png((int)UploadRules.MaxImage)), UploadJob.Through(api), null, cancel.Token)));
                Assert.AreEqual(UploadStage.Sending, job.StoppedAt); Assert.AreEqual(UploadState.Cancelled, job[UploadStage.Sending]); Assert.AreEqual("Envio cancelado.", job.Problem); Assert.Less(Interlocked.Read(ref server.Received), UploadRules.MaxImage);
            }
            using (var server = new SlowServer { AnswerDelayMs = 4000 })
            {
                using var api = new IslandEntryClient(server.Url); using var cancel = new CancellationTokenSource(); var job = new UploadJob("a.png", "textures");
                job.Changed += () => { if (job[UploadStage.ServerValidation] == UploadState.Running) cancel.CancelAfter(300); };
                Assert.IsFalse(Wait(() => job.RunAsync(Of(Png(2000)), UploadJob.Through(api), null, cancel.Token)));
                Assert.AreEqual(UploadStage.ServerValidation, job.StoppedAt); Assert.AreEqual(UploadState.Cancelled, job[UploadStage.ServerValidation]); StringAssert.Contains("pode ter sido criado", job.Problem);
            }
        }
    }
}

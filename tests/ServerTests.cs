using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace OrderPrintClient.Tests
{
    /// <summary>本機的真 HTTP 伺服器，依序回覆準備好的內容並記下請求。</summary>
    internal sealed class StubHttp : IDisposable
    {
        private readonly HttpListener listener = new HttpListener();
        private readonly Action<HttpListenerContext> reply;
        public readonly string Url;
        public readonly List<string> Seen = new List<string>();

        public StubHttp(int status, string body, params string[] headers)
        {
            reply = context =>
            {
                context.Response.StatusCode = status;
                for (int i = 0; i < headers.Length; i += 2) context.Response.AddHeader(headers[i], headers[i + 1]);
                byte[] bytes = Encoding.UTF8.GetBytes(body);
                context.Response.OutputStream.Write(bytes, 0, bytes.Length);
            };
            Url = "http://localhost:" + FreePort() + "/";
            listener.Prefixes.Add(Url);
            listener.Start();
            ThreadPool.QueueUserWorkItem(state => Serve());
        }

        public HttpPrintServer Client() { return new HttpPrintServer(ServerAddress.Parse(Url), ServerTests.Key); }

        private void Serve()
        {
            try
            {
                while (true)
                {
                    var context = listener.GetContext();
                    var request = context.Request;
                    string body = new StreamReader(request.InputStream, Encoding.UTF8).ReadToEnd();
                    Seen.Add(string.Join(" ", request.HttpMethod, request.Url.AbsolutePath, request.Headers["Authorization"],
                        request.Headers["ngrok-skip-browser-warning"], request.ContentType, body));
                    reply(context);
                    context.Response.Close();
                }
            }
            catch (HttpListenerException) { }
            catch (ObjectDisposedException) { }
        }

        public static int FreePort()
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            try { return ((IPEndPoint)probe.LocalEndpoint).Port; }
            finally { probe.Stop(); }
        }

        public void Dispose() { listener.Close(); }
    }

    public static class ServerTests
    {
        internal const string Key = "test-key-0123456789abcdef";
        private static readonly string Id = new string('c', 32);

        [Test]
        public static void 只接受加密的網址或本機()
        {
            Check.Equal("https://shop.example.com/", ServerAddress.Parse(" https://shop.example.com ").ToString());
            Check.Equal("https://shop.example.com/", ServerAddress.Parse("https://shop.example.com/menu?debug=1").ToString());
            Check.Equal("http://localhost:8766/", ServerAddress.Parse("http://localhost:8766").ToString());
            Check.Equal("http://127.0.0.1:8766/", ServerAddress.Parse("http://127.0.0.1:8766/").ToString());
            foreach (var bad in new[] { "", "shop.example.com", "http://shop.example.com", "http://localhost.example.com",
                "ftp://localhost", "https://user:pass@shop.example.com", "file:///c:/x" })
                Check.Throws<FormatException>(() => ServerAddress.Parse(bad));
        }

        [Test]
        public static void 金鑰要符合伺服器的規則()
        {
            Check.Equal(Key, AccessKey.Parse(" " + Key + "\r\n"));
            foreach (var bad in new[] { "", "short", "has space 0123456789abcdef", new string('字', 20), new string('a', 201) })
                Check.Throws<FormatException>(() => AccessKey.Parse(bad));
        }

        [Test]
        public static void 帶著金鑰取得工作()
        {
            using (var http = new StubHttp(200, "{\"job\":{\"id\":\"" + Id + "\",\"data\":\"G0AA/w==\"}}"))
            {
                var job = http.Client().Next();
                Check.Equal(Id, job.Id);
                Check.Equal("1B-40-00-FF", BitConverter.ToString(job.Data));
                Check.Contains("GET /api/print-client/next Bearer " + Key + " true", http.Seen[0]);
            }
        }

        [Test]
        public static void 沒有工作時回傳空的()
        {
            using (var http = new StubHttp(200, "{\"job\":null}")) Check.Equal<PrintJob>(null, http.Client().Next());
        }

        [Test]
        public static void 回報結果()
        {
            using (var http = new StubHttp(200, "{\"recorded\":true}"))
            {
                http.Client().Report(Id, JobOutcome.Failed(new string('長', 300)));
                Check.Contains("POST /api/print-client/jobs/" + Id + "/result", http.Seen[0]);
                Check.Contains("application/json", http.Seen[0]);
                Check.Contains("\"ok\":false", http.Seen[0]);
                Check.Contains(new string('長', 200) + "\"", http.Seen[0]);
            }
        }

        [Test]
        public static void 伺服器不認得的工作不用再回報()
        {
            using (var http = new StubHttp(404, "{\"code\":\"job_not_found\",\"message\":\"\"}")) http.Client().Report(Id, JobOutcome.Sent);
        }

        [Test]
        public static void 看不懂的回應不列印()
        {
            foreach (var body in new[] { "<html>", "[]", "{}", "{\"job\":1}", "{\"job\":{\"id\":\"../x\",\"data\":\"AA==\"}}",
                "{\"job\":{\"id\":\"" + Id + "\",\"data\":\"***\"}}", "{\"job\":{\"id\":\"" + Id + "\",\"data\":\"\"}}" })
                using (var http = new StubHttp(200, body)) Check.Throws<ServerException>(() => http.Client().Next());
        }

        [Test]
        public static void 錯誤說明看得懂()
        {
            Check.Contains("金鑰", ErrorOf(401, "{\"code\":\"invalid_key\"}"));
            Check.Contains("沒有啟用", ErrorOf(404, "{\"code\":\"not_found\"}"));
            Check.Contains("ngrok", ErrorOf(404, "", "ngrok-error-code", "ERR_NGROK_3200"));
            Check.Contains("ORDERING_WEB_ALLOWED_HOSTS", ErrorOf(400, "Invalid host header"));
            Check.Contains("500", ErrorOf(500, ""));
            Check.Contains("轉址", ErrorOf(302, "", "Location", "http://localhost:1/"));
        }

        [Test]
        public static void ngrok離線時保留回報等下次再送()
        {
            using (var http = new StubHttp(404, "", "ngrok-error-code", "ERR_NGROK_3200"))
                Check.Throws<ServerException>(() => http.Client().Report(Id, JobOutcome.Sent));
        }

        [Test]
        public static void 連不上時說明原因()
        {
            var client = new HttpPrintServer(ServerAddress.Parse("http://localhost:" + StubHttp.FreePort()), Key);
            Check.Contains("連不上", Check.Throws<ServerException>(() => client.Next()));
        }

        private static string ErrorOf(int status, string body, params string[] headers)
        {
            using (var http = new StubHttp(status, body, headers)) return Check.Throws<ServerException>(() => http.Client().Next());
        }
    }

    public static class SettingsTests
    {
        [Test]
        public static void 設定存檔後讀得回來而且金鑰有加密()
        {
            using (var folder = new TempFolder())
            {
                string path = folder.File("settings.json");
                Check.Equal("", ClientSettings.Load(path).Address);
                Check.Equal("", ClientSettings.Load(path).Notice);
                new ClientSettings("https://shop.example.com/", ServerTests.Key, "出單機 (複件 1)").Save(path);
                var loaded = ClientSettings.Load(path);
                Check.Equal("https://shop.example.com/", loaded.Address);
                Check.Equal(ServerTests.Key, loaded.Key);
                Check.Equal("出單機 (複件 1)", loaded.Printer);
                Check.Equal(false, File.ReadAllText(path).Contains(ServerTests.Key));
            }
        }

        [Test]
        public static void 金鑰解不開或檔案損壞時請使用者重填()
        {
            using (var folder = new TempFolder())
            {
                string path = folder.File("settings.json");
                File.WriteAllText(path, "{\"address\":\"https://shop.example.com/\",\"key\":\"AAAA\",\"printer\":\"P\"}");
                var loaded = ClientSettings.Load(path);
                Check.Equal("https://shop.example.com/", loaded.Address);
                Check.Equal("", loaded.Key);
                Check.Contains("重新輸入金鑰", loaded.Notice);
                File.WriteAllText(path, "壞掉");
                Check.Equal("", ClientSettings.Load(path).Address);
                Check.Contains("讀不到之前的設定", ClientSettings.Load(path).Notice);
            }
        }

        [Test]
        public static void 測試單是純文字並在最後裁切()
        {
            byte[] page = TestPage.Build(new DateTime(2026, 1, 2, 3, 4, 5));
            Check.Equal("1B-40", BitConverter.ToString(page, 0, 2));
            Check.Equal("1D-56-42-00", BitConverter.ToString(page, page.Length - 4));
            Check.Contains("2026-01-02 03:04:05", Encoding.ASCII.GetString(page));
        }

        [Test]
        public static void 找不到印表機時說明原因()
        {
            string message = Check.Throws<PrinterException>(() => new RawPrinter("沒有這台-" + Guid.NewGuid()).Print(new byte[] { 27, 64 }));
            Check.Contains("找不到印表機", message);
        }
    }

    /// <summary>假的列印佇列：可以只收下一部分資料，並記下呼叫順序。</summary>
    internal sealed class FakeSpooler : ISpooler
    {
        public readonly List<string> Calls = new List<string>();
        public bool PageFails;
        public int Accepts = int.MaxValue;

        public bool Open(string queue, out IntPtr handle) { handle = new IntPtr(1); return true; }
        public bool StartDocument(IntPtr handle) { Calls.Add("start"); return true; }
        public bool StartPage(IntPtr handle) { return !PageFails; }
        public bool Write(IntPtr handle, byte[] data, out int written)
        {
            written = Math.Min(Accepts, data.Length);
            Calls.Add("write");
            return true;
        }
        public void EndPage(IntPtr handle) { }
        public void EndDocument(IntPtr handle) { Calls.Add("end"); }
        public void Abort(IntPtr handle) { Calls.Add("abort"); }
        public void Close(IntPtr handle) { Calls.Add("close"); }
    }

    public static class RawPrinterTests
    {
        [Test]
        public static void 完整送出時正常結束()
        {
            var spooler = new FakeSpooler();
            new RawPrinter("P", spooler).Print(new byte[] { 1, 2, 3 });
            Check.Equal("start write end close", string.Join(" ", spooler.Calls));
        }

        [Test]
        public static void 只送出一部分時整張作廢()
        {
            var spooler = new FakeSpooler { Accepts = 2 };
            string message = Check.Throws<PrinterException>(() => new RawPrinter("P", spooler).Print(new byte[] { 1, 2, 3 }));
            Check.Equal("送進列印佇列的資料不完整（2/3 bytes），這張已作廢", message);
            Check.Equal("start write abort close", string.Join(" ", spooler.Calls));
        }

        [Test]
        public static void 無法開始頁面時也作廢()
        {
            var spooler = new FakeSpooler { PageFails = true };
            Check.Throws<PrinterException>(() => new RawPrinter("P", spooler).Print(new byte[] { 1 }));
            Check.Equal("start abort close", string.Join(" ", spooler.Calls));
        }
    }
}

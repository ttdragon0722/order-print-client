using System;
using System.IO;
using System.Net;
using System.Text;

namespace OrderPrintClient
{
    /// <summary>用 HTTP 和點餐伺服器溝通。所有失敗都轉成 ServerException。</summary>
    public sealed class HttpPrintServer : IPrintServer
    {
        private const int TimeoutMs = 10000;
        private const int MaxResponseBytes = 16 * 1024 * 1024;
        private const SecurityProtocolType Tls12 = (SecurityProtocolType)3072;
        private readonly Uri address;
        private readonly string key;

        public HttpPrintServer(Uri address, string key)
        {
            ServicePointManager.SecurityProtocol = Tls12;
            this.address = address;
            this.key = key;
        }

        public PrintJob Next()
        {
            var reply = Send("GET", "api/print-client/next", null);
            if (reply.Status != 200) throw Refused(reply);
            return Protocol.ParseNext(reply.Body);
        }

        public void Report(string jobId, JobOutcome outcome)
        {
            var reply = Send("POST", "api/print-client/jobs/" + jobId + "/result", Protocol.ResultBody(outcome));
            // 伺服器換過資料庫，已經沒有這個工作，再回報也沒有用
            if (reply.Status == 404 && Protocol.ErrorCode(reply.Body) == "job_not_found") return;
            if (reply.Status != 200) throw Refused(reply);
        }

        private Reply Send(string method, string path, string json)
        {
            try
            {
                var request = CreateRequest(method, path);
                if (json != null) WriteBody(request, json);
                using (var response = GetResponse(request)) return Read(response);
            }
            catch (WebException error)
            {
                throw new ServerException("連不上伺服器，會自動重試：" + error.Message, error);
            }
            catch (IOException error)
            {
                throw new ServerException("連線中斷，會自動重試：" + error.Message, error);
            }
        }

        private HttpWebRequest CreateRequest(string method, string path)
        {
            var request = (HttpWebRequest)WebRequest.Create(new Uri(address, path));
            request.Method = method;
            request.Timeout = TimeoutMs;
            request.ReadWriteTimeout = TimeoutMs;
            request.AllowAutoRedirect = false; // 不把金鑰帶到別的網址
            request.ServicePoint.Expect100Continue = false;
            request.UserAgent = "order-print-client";
            request.Headers["Authorization"] = "Bearer " + key;
            request.Headers["ngrok-skip-browser-warning"] = "true";
            return request;
        }

        private static void WriteBody(HttpWebRequest request, string json)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(json);
            request.ContentType = "application/json";
            request.ContentLength = bytes.Length;
            using (var stream = request.GetRequestStream()) stream.Write(bytes, 0, bytes.Length);
        }

        /// <summary>4xx 與 5xx 也有內容可以看，只有完全沒有回應才算連線失敗。</summary>
        private static HttpWebResponse GetResponse(HttpWebRequest request)
        {
            try { return (HttpWebResponse)request.GetResponse(); }
            catch (WebException error)
            {
                var response = error.Response as HttpWebResponse;
                if (response == null) throw;
                return response;
            }
        }

        private static Reply Read(HttpWebResponse response)
        {
            using (var stream = response.GetResponseStream())
            using (var content = new MemoryStream())
            {
                var buffer = new byte[81920];
                int count;
                while ((count = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    content.Write(buffer, 0, count);
                    if (content.Length > MaxResponseBytes) throw new ServerException("伺服器的回應太大，沒有列印。");
                }
                return new Reply((int)response.StatusCode, Encoding.UTF8.GetString(content.ToArray()), response.Headers["ngrok-error-code"]);
            }
        }

        private static ServerException Refused(Reply reply)
        {
            if (!string.IsNullOrEmpty(reply.NgrokError))
                return new ServerException("ngrok 連不到點餐伺服器（" + reply.NgrokError + "），請確認網址正確，而且伺服器與 ngrok 都已啟動。");
            if (reply.Status == 401) return new ServerException("金鑰不正確，請按「停止」後重新輸入。");
            if (reply.Status == 404) return new ServerException("伺服器沒有啟用 POS 出單，或網址不是點餐伺服器。請檢查 ORDERING_PRINT_CLIENT_KEY。");
            if (reply.Status == 400) return new ServerException("伺服器不接受這個網址，請把網域加進 ORDERING_WEB_ALLOWED_HOSTS。");
            if (reply.Status >= 300 && reply.Status < 400) return new ServerException("伺服器把請求轉址到別處，請檢查網址。");
            return new ServerException("伺服器發生錯誤（HTTP " + reply.Status + "），會自動重試。");
        }

        private sealed class Reply
        {
            public readonly int Status;
            public readonly string Body;
            public readonly string NgrokError;

            public Reply(int status, string body, string ngrokError)
            {
                Status = status;
                Body = body;
                NgrokError = ngrokError;
            }
        }
    }
}

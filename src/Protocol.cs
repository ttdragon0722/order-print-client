using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace OrderPrintClient
{
    /// <summary>伺服器給的一個列印工作；Data 是可以直接送進出單機的 ESC/POS 資料。</summary>
    public sealed class PrintJob
    {
        public readonly string Id;
        public readonly byte[] Data;

        public PrintJob(string id, byte[] data)
        {
            Id = id;
            Data = data;
        }
    }

    public sealed class JobOutcome
    {
        public static readonly JobOutcome Sent = new JobOutcome(true, "");
        public readonly bool Ok;
        public readonly string Message;

        private JobOutcome(bool ok, string message)
        {
            Ok = ok;
            Message = message;
        }

        public static JobOutcome Failed(string message) { return new JobOutcome(false, message); }
    }

    /// <summary>連不上伺服器，或伺服器的回應不能用。Message 直接顯示給店員看。</summary>
    public sealed class ServerException : Exception
    {
        public ServerException(string message, Exception inner = null) : base(message, inner) { }
    }

    public interface IPrintServer
    {
        /// <summary>沒有工作時回傳 null。</summary>
        PrintJob Next();
        void Report(string jobId, JobOutcome outcome);
    }

    /// <summary>伺服器回應的解析；格式不對就丟 ServerException，不拿去列印。</summary>
    internal static class Protocol
    {
        private const int MaxMessageLength = 200;
        private static readonly Regex JobId = new Regex(@"\A[0-9a-f]{32}\z");

        public static PrintJob ParseNext(string body)
        {
            var root = ParseObject(body);
            object value;
            if (root == null || !root.TryGetValue("job", out value)) throw Unreadable(null);
            if (value == null) return null;
            var job = value as IDictionary<string, object>;
            string id = Text(job, "id"), data = Text(job, "data");
            if (id == null || !JobId.IsMatch(id) || string.IsNullOrEmpty(data)) throw Unreadable(null);
            try { return new PrintJob(id, Convert.FromBase64String(data)); }
            catch (FormatException error) { throw Unreadable(error); }
        }

        public static string ErrorCode(string body) { return Text(ParseObject(body), "code"); }

        public static string ResultBody(JobOutcome outcome)
        {
            string message = outcome.Message.Length <= MaxMessageLength ? outcome.Message : outcome.Message.Substring(0, MaxMessageLength);
            return new JavaScriptSerializer().Serialize(new Dictionary<string, object> { { "ok", outcome.Ok }, { "message", message } });
        }

        private static IDictionary<string, object> ParseObject(string body)
        {
            try
            {
                return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(body) as IDictionary<string, object>;
            }
            catch (ArgumentException) { return null; } // 不是 JSON，由呼叫端決定怎麼說明
            catch (InvalidOperationException) { return null; }
        }

        private static string Text(IDictionary<string, object> source, string name)
        {
            object value;
            return source != null && source.TryGetValue(name, out value) ? value as string : null;
        }

        private static ServerException Unreadable(Exception inner)
        {
            return new ServerException("伺服器的回應看不懂，請檢查網址是不是點餐伺服器。", inner);
        }
    }
}

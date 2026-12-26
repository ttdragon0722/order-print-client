using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace OrderPrintClient
{
    /// <summary>一個工作做到哪裡。Outcome 是 null 表示正要送進印表機，還沒有結果。</summary>
    public sealed class JournalEntry
    {
        public readonly string JobId;
        public readonly JobOutcome Outcome;
        public readonly bool Reported;

        public JournalEntry(string jobId, JobOutcome outcome, bool reported)
        {
            JobId = jobId;
            Outcome = outcome;
            Reported = reported;
        }
    }

    public sealed class JournalException : Exception
    {
        public JournalException(Exception inner) : base("無法寫入列印紀錄：" + inner.Message, inner) { }
    }

    /// <summary>印過哪些工作，存在檔案裡，重開程式也不會重印。</summary>
    public sealed class JobJournal
    {
        private const int MaxEntries = 500;
        private readonly string path;
        private IList<JournalEntry> entries;
        /// <summary>開啟時需要告訴使用者的事；沒有就是空字串。</summary>
        public readonly string Notice;

        private JobJournal(string path, IList<JournalEntry> entries, string notice = "")
        {
            Notice = notice;
            this.path = path;
            this.entries = entries;
        }

        public static JobJournal Open(string path)
        {
            if (!File.Exists(path)) return new JobJournal(path, new JournalEntry[0]);
            string text = File.ReadAllText(path);
            try { return new JobJournal(path, Parse(text)); }
            catch (Exception error)
            {
                if (!(error is ArgumentException || error is InvalidOperationException)) throw;
                string kept = path + ".bad-" + DateTime.Now.ToString("yyyyMMddHHmmssfff");
                File.Move(path, kept);
                return new JobJournal(path, new JournalEntry[0], "列印紀錄損壞，已重新開始，剛印過的單可能重印。原檔留在 " + kept);
            }
        }

        public JournalEntry Find(string jobId) { return entries.FirstOrDefault(entry => entry.JobId == jobId); }

        public IList<JournalEntry> Unreported() { return entries.Where(entry => !entry.Reported).ToArray(); }

        /// <summary>先記在記憶體再寫檔；寫檔失敗丟 JournalException，記憶體裡的仍然有效。</summary>
        public void Put(JournalEntry entry)
        {
            Remember(entry);
            try { SafeFile.Write(path, Serialize(entries)); }
            catch (Exception error)
            {
                if (!SafeFile.IsFileError(error)) throw;
                throw new JournalException(error);
            }
        }

        public void Remember(JournalEntry entry)
        {
            var others = entries.Where(other => other.JobId != entry.JobId).ToArray();
            entries = others.Skip(Math.Max(0, others.Length + 1 - MaxEntries)).Concat(new[] { entry }).ToArray();
        }

        private static string Serialize(IEnumerable<JournalEntry> entries)
        {
            return new JavaScriptSerializer().Serialize(entries.Select(entry => new StoredEntry
            {
                id = entry.JobId,
                state = entry.Outcome == null ? "printing" : entry.Outcome.Ok ? "sent" : "failed",
                message = entry.Outcome == null ? "" : entry.Outcome.Message,
                reported = entry.Reported,
            }).ToArray());
        }

        private static IList<JournalEntry> Parse(string text)
        {
            var stored = new JavaScriptSerializer().Deserialize<StoredEntry[]>(text);
            if (stored == null || stored.Any(entry => entry == null || entry.id == null)) throw new ArgumentException("列印紀錄格式不正確");
            return stored.Select(entry => new JournalEntry(entry.id, OutcomeOf(entry), entry.reported)).ToArray();
        }

        private static JobOutcome OutcomeOf(StoredEntry entry)
        {
            if (entry.state == "printing") return null;
            if (entry.state == "sent") return JobOutcome.Sent;
            if (entry.state == "failed") return JobOutcome.Failed(entry.message ?? "");
            throw new ArgumentException("列印紀錄的狀態不正確");
        }

        /// <summary>檔案裡的欄位，給 JavaScriptSerializer 用。</summary>
        public sealed class StoredEntry
        {
            public string id { get; set; }
            public string state { get; set; }
            public string message { get; set; }
            public bool reported { get; set; }
        }
    }
}

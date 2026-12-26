namespace OrderPrintClient
{
    public enum StepStatus { Waiting, Printed, PrintFailed, Problem }

    public sealed class StepResult
    {
        public readonly StepStatus Status;
        public readonly string Message;

        public StepResult(StepStatus status, string message)
        {
            Status = status;
            Message = message;
        }
    }

    /// <summary>
    /// 問一次伺服器，有工作就印並回報。送進印表機之前先記下工作 id，所以同一個工作最多印一次：
    /// 回報失敗只重送回報；印到一半程式中斷時無法確定有沒有印出，回報失敗請店員確認。
    /// </summary>
    public sealed class PrintWorker
    {
        private const string Unsure = "列印時程式中斷，無法確定有沒有印出，請看出單機。";
        private readonly IPrintServer server;
        private readonly IRawPrinter printer;
        private readonly JobJournal journal;

        public PrintWorker(IPrintServer server, IRawPrinter printer, JobJournal journal)
        {
            this.server = server;
            this.printer = printer;
            this.journal = journal;
        }

        public StepResult Step()
        {
            try
            {
                foreach (var entry in journal.Unreported()) Report(entry.JobId, entry.Outcome ?? JobOutcome.Failed(Unsure));
                var job = server.Next();
                if (job == null) return new StepResult(StepStatus.Waiting, "已連線，等待工作。");
                var known = journal.Find(job.Id);
                var outcome = known == null ? Print(job) : known.Outcome ?? JobOutcome.Failed(Unsure);
                Report(job.Id, outcome);
                return outcome.Ok
                    ? new StepResult(StepStatus.Printed, "已送進列印佇列。")
                    : new StepResult(StepStatus.PrintFailed, "列印失敗：" + outcome.Message);
            }
            catch (ServerException error) { return new StepResult(StepStatus.Problem, error.Message); }
            catch (JournalException error) { return new StepResult(StepStatus.Problem, error.Message); }
        }

        private JobOutcome Print(PrintJob job)
        {
            try { journal.Put(new JournalEntry(job.Id, null, false)); }
            catch (JournalException error)
            {
                // 記不下來就不印，否則重開程式後可能重印
                var refused = JobOutcome.Failed(error.Message + "（沒有列印）");
                journal.Remember(new JournalEntry(job.Id, refused, false));
                return refused;
            }
            var outcome = Send(job.Data);
            journal.Put(new JournalEntry(job.Id, outcome, false));
            return outcome;
        }

        private JobOutcome Send(byte[] data)
        {
            try
            {
                printer.Print(data);
                return JobOutcome.Sent;
            }
            catch (PrinterException error) { return JobOutcome.Failed(error.Message); }
        }

        private void Report(string jobId, JobOutcome outcome)
        {
            server.Report(jobId, outcome);
            var reported = new JournalEntry(jobId, outcome, true);
            try { journal.Put(reported); }
            catch (JournalException) { journal.Remember(reported); } // 已經回報成功；檔案沒更新只會在重開後多回報一次
        }
    }
}

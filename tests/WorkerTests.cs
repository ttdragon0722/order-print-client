using System;
using System.Collections.Generic;
using System.IO;

namespace OrderPrintClient.Tests
{
    /// <summary>假的伺服器：和真的一樣，回報之前一直給同一個工作。</summary>
    internal sealed class FakeServer : IPrintServer
    {
        public readonly Queue<PrintJob> Jobs = new Queue<PrintJob>();
        public readonly List<string> Reports = new List<string>();
        public bool Offline;
        public bool ReportFails;

        public PrintJob Next()
        {
            if (Offline) throw new ServerException("連不上");
            return Jobs.Count == 0 ? null : Jobs.Peek();
        }

        public void Report(string jobId, JobOutcome outcome)
        {
            if (Offline || ReportFails) throw new ServerException("連不上");
            Reports.Add(jobId.Substring(0, 1) + ":" + outcome.Ok + ":" + outcome.Message);
            if (Jobs.Count > 0 && Jobs.Peek().Id == jobId) Jobs.Dequeue();
        }
    }

    internal sealed class FakePrinter : IRawPrinter
    {
        public readonly List<byte[]> Printed = new List<byte[]>();
        public Action BeforePrint = () => { };

        public void Print(byte[] data)
        {
            BeforePrint();
            Printed.Add(data);
        }
    }

    internal sealed class TempFolder : IDisposable
    {
        public readonly string Root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "opc-" + Guid.NewGuid().ToString("N"));
        public TempFolder() { Directory.CreateDirectory(Root); }
        public string File(string name) { return System.IO.Path.Combine(Root, name); }
        public void Dispose() { Directory.Delete(Root, true); }
    }

    public static class LoopTests
    {
        [Test]
        public static void 未預期的錯誤不會讓迴圈停止而且停止後才通知()
        {
            using (var folder = new TempFolder())
            {
                var server = new FakeServer();
                var printer = new FakePrinter { BeforePrint = () => { throw new InvalidOperationException("意外"); } };
                server.Jobs.Enqueue(new PrintJob(new string('a', 32), new byte[] { 1 }));
                var steps = new List<StepResult>();
                int stepsWhenStopped = -1;
                PrintLoop loop = null;
                loop = new PrintLoop(new PrintWorker(server, printer, JobJournal.Open(folder.File("jobs.json"))), 1,
                    step => { steps.Add(step); if (steps.Count == 3) loop.Stop(); }, () => stepsWhenStopped = steps.Count);
                loop.Start();
                Check.Equal(true, loop.WaitForExit(5000));
                Check.Equal(3, stepsWhenStopped);
                Check.Contains("意外", steps[0].Message);
                Check.Equal(StepStatus.Waiting, steps[2].Status);
            }
        }
    }

    public static class WorkerTests
    {
        private static readonly string A = new string('a', 32);
        private static readonly string B = new string('b', 32);

        private static void Run(Action<FakeServer, FakePrinter, Func<PrintWorker>> test)
        {
            using (var folder = new TempFolder())
            {
                var server = new FakeServer();
                var printer = new FakePrinter();
                // 每次呼叫都重新讀紀錄檔，等於重開程式
                test(server, printer, () => new PrintWorker(server, printer, JobJournal.Open(folder.File("jobs.json"))));
            }
        }

        [Test]
        public static void 工作原樣送進印表機並回報一次()
        {
            Run((server, printer, open) =>
            {
                var worker = open();
                Check.Equal(StepStatus.Waiting, worker.Step().Status);
                server.Jobs.Enqueue(new PrintJob(A, new byte[] { 27, 64, 0, 255 }));
                Check.Equal(StepStatus.Printed, worker.Step().Status);
                Check.Equal(StepStatus.Waiting, worker.Step().Status);
                Check.Equal(1, printer.Printed.Count);
                Check.Equal("1B-40-00-FF", BitConverter.ToString(printer.Printed[0]));
                Check.Equal("a:True:", string.Join("|", server.Reports));
            });
        }

        [Test]
        public static void 回報失敗時只重送回報不重印()
        {
            Run((server, printer, open) =>
            {
                var worker = open();
                server.Jobs.Enqueue(new PrintJob(A, new byte[] { 1 }));
                server.ReportFails = true;
                Check.Equal(StepStatus.Problem, worker.Step().Status);
                Check.Equal(StepStatus.Problem, worker.Step().Status);
                server.ReportFails = false;
                Check.Equal(StepStatus.Waiting, worker.Step().Status);
                Check.Equal(1, printer.Printed.Count);
                Check.Equal("a:True:", string.Join("|", server.Reports));
            });
        }

        [Test]
        public static void 重開程式不會重印()
        {
            Run((server, printer, open) =>
            {
                server.Jobs.Enqueue(new PrintJob(A, new byte[] { 1 }));
                server.ReportFails = true;
                open().Step();
                server.ReportFails = false;
                open().Step();
                Check.Equal(1, printer.Printed.Count);
                Check.Equal("a:True:", string.Join("|", server.Reports));
            });
        }

        [Test]
        public static void 伺服器再給一次已經回報過的工作也不重印()
        {
            Run((server, printer, open) =>
            {
                server.Jobs.Enqueue(new PrintJob(A, new byte[] { 1 }));
                open().Step();
                server.Jobs.Enqueue(new PrintJob(A, new byte[] { 1 }));
                open().Step();
                Check.Equal(1, printer.Printed.Count);
                Check.Equal("a:True:|a:True:", string.Join("|", server.Reports));
            });
        }

        [Test]
        public static void 列印途中程式中斷時不重印並請店員確認()
        {
            Run((server, printer, open) =>
            {
                server.Jobs.Enqueue(new PrintJob(A, new byte[] { 1 }));
                printer.BeforePrint = () => { throw new OperationCanceledException("模擬當機"); };
                Check.Throws<OperationCanceledException>(() => open().Step());
                printer.BeforePrint = () => { };
                open().Step();
                Check.Equal(0, printer.Printed.Count);
                Check.Contains("a:False:", server.Reports[0]);
                Check.Contains("無法確定", server.Reports[0]);
            });
        }

        [Test]
        public static void 列印失敗會回報原因並繼續下一張()
        {
            Run((server, printer, open) =>
            {
                var worker = open();
                server.Jobs.Enqueue(new PrintJob(A, new byte[] { 1 }));
                server.Jobs.Enqueue(new PrintJob(B, new byte[] { 2 }));
                printer.BeforePrint = () => { throw new PrinterException("找不到印表機"); };
                var failed = worker.Step();
                Check.Equal(StepStatus.PrintFailed, failed.Status);
                Check.Contains("找不到印表機", failed.Message);
                printer.BeforePrint = () => { };
                Check.Equal(StepStatus.Printed, worker.Step().Status);
                Check.Equal("a:False:找不到印表機|b:True:", string.Join("|", server.Reports));
            });
        }

        [Test]
        public static void 斷線後恢復會繼續列印()
        {
            Run((server, printer, open) =>
            {
                var worker = open();
                server.Jobs.Enqueue(new PrintJob(A, new byte[] { 1 }));
                server.Offline = true;
                var problem = worker.Step();
                Check.Equal(StepStatus.Problem, problem.Status);
                Check.Contains("連不上", problem.Message);
                server.Offline = false;
                Check.Equal(StepStatus.Printed, worker.Step().Status);
            });
        }

        [Test]
        public static void 記不下工作編號時不列印()
        {
            using (var folder = new TempFolder())
            {
                var server = new FakeServer();
                var printer = new FakePrinter();
                var journal = JobJournal.Open(folder.File("jobs.json"));
                Directory.CreateDirectory(folder.File("jobs.json")); // 同名資料夾讓寫入失敗
                server.Jobs.Enqueue(new PrintJob(A, new byte[] { 1 }));
                Check.Equal(StepStatus.PrintFailed, new PrintWorker(server, printer, journal).Step().Status);
                Check.Equal(0, printer.Printed.Count);
                Check.Contains("a:False:", server.Reports[0]);
            }
        }

        [Test]
        public static void 損壞的紀錄檔會保留並說明可能重印()
        {
            foreach (var broken in new[] { "{壞掉", "null", "[{\"id\":\"" + A + "\",\"state\":\"?\"}]" })
                using (var folder = new TempFolder())
                {
                    File.WriteAllText(folder.File("jobs.json"), broken);
                    Check.Contains("可能重印", JobJournal.Open(folder.File("jobs.json")).Notice);
                    Check.Equal(1, Directory.GetFiles(folder.Root, "jobs.json.bad-*").Length);
                    Check.Equal("", JobJournal.Open(folder.File("jobs.json")).Notice);
                }
        }
    }
}

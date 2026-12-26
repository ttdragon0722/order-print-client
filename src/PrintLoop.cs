using System;
using System.Threading;

namespace OrderPrintClient
{
    /// <summary>在背景定時執行 PrintWorker，直到 Stop。事件在背景執行緒發出。</summary>
    public sealed class PrintLoop
    {
        public const int DefaultIntervalMs = 3000;
        private readonly int intervalMs;
        private readonly PrintWorker worker;
        private readonly Action<StepResult> onStep;
        private readonly Action onStopped;
        private readonly ManualResetEvent stopping = new ManualResetEvent(false);
        private readonly Thread thread;

        public PrintLoop(PrintWorker worker, int intervalMs, Action<StepResult> onStep, Action onStopped)
        {
            this.worker = worker;
            this.intervalMs = intervalMs;
            this.onStep = onStep;
            this.onStopped = onStopped;
            thread = new Thread(Run) { IsBackground = true, Name = "print-loop" };
        }

        public void Start() { thread.Start(); }

        /// <summary>要求停止；進行中的那一張會做完，全部結束後才發出 onStopped。</summary>
        public void Stop() { stopping.Set(); }

        public bool WaitForExit(int milliseconds) { return thread.Join(milliseconds); }

        private void Run()
        {
            StepResult result;
            do
            {
                result = SafeStep();
                onStep(result);
            }
            // 剛印完一張就馬上問下一張，其他情況隔一段時間再問
            while (!stopping.WaitOne(result.Status == StepStatus.Printed ? 0 : intervalMs));
            onStopped();
        }

        private StepResult SafeStep()
        {
            try { return worker.Step(); }
            catch (Exception error)
            {
                // 沒有預料到的錯誤也不能讓出單停下來；顯示出來，下一輪再試
                return new StepResult(StepStatus.Problem, "發生未預期的錯誤（" + error.GetType().Name + "）：" + error.Message);
            }
        }
    }
}

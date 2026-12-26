using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace OrderPrintClient
{
    /// <summary>印表機不存在或送出失敗。Message 直接顯示，也會回報給伺服器。</summary>
    public sealed class PrinterException : Exception
    {
        public PrinterException(string message) : base(message) { }
    }

    public interface IRawPrinter
    {
        void Print(byte[] data);
    }

    /// <summary>把資料原樣送進 Windows 列印佇列。不直接開 USB 或 COM，才能和其他軟體共用出單機。</summary>
    public sealed class RawPrinter : IRawPrinter
    {
        private readonly string queue;
        private readonly ISpooler spooler;

        public RawPrinter(string queue) : this(queue, new WindowsSpooler()) { }

        internal RawPrinter(string queue, ISpooler spooler)
        {
            this.queue = queue;
            this.spooler = spooler;
        }

        public void Print(byte[] data)
        {
            IntPtr handle;
            if (!spooler.Open(queue, out handle)) throw Failure("找不到印表機「" + queue + "」");
            try { WriteDocument(handle, data); }
            finally { spooler.Close(handle); }
        }

        /// <summary>沒有完整送出就整張作廢：半張圖片會讓出單機把下一張單的內容當成圖片。</summary>
        private void WriteDocument(IntPtr handle, byte[] data)
        {
            if (!spooler.StartDocument(handle)) throw Failure("印表機無法開始列印");
            bool complete = false;
            try
            {
                if (!spooler.StartPage(handle)) throw Failure("印表機無法開始列印頁面");
                int written;
                if (!spooler.Write(handle, data, out written)) throw Failure("無法送進列印佇列，這張已作廢");
                if (written != data.Length)
                    throw new PrinterException("送進列印佇列的資料不完整（" + written + "/" + data.Length + " bytes），這張已作廢");
                complete = true;
            }
            finally
            {
                if (complete)
                {
                    spooler.EndPage(handle);
                    spooler.EndDocument(handle);
                }
                else spooler.Abort(handle);
            }
        }

        private static PrinterException Failure(string message)
        {
            int code = Marshal.GetLastWin32Error();
            return new PrinterException(message + "：" + new Win32Exception(code).Message + "（錯誤碼 " + code + "）");
        }
    }
}

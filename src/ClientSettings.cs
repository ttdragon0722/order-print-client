using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace OrderPrintClient
{
    /// <summary>這台電腦的設定；金鑰用 Windows 帳號加密（DPAPI），複製到別台電腦也解不開。</summary>
    public sealed class ClientSettings
    {
        private static readonly ClientSettings Empty = new ClientSettings("", "", "");
        private static readonly ClientSettings Unreadable = new ClientSettings("", "", "", "讀不到之前的設定，請重新輸入。");
        public readonly string Address;
        public readonly string Key;
        public readonly string Printer;
        /// <summary>讀取時需要告訴使用者的事；沒有就是空字串。</summary>
        public readonly string Notice;

        public ClientSettings(string address, string key, string printer, string notice = "")
        {
            Address = address;
            Key = key;
            Printer = printer;
            Notice = notice;
        }

        /// <summary>讀不到或內容損壞的欄位當作空白，並在 Notice 請使用者重新輸入。</summary>
        public static ClientSettings Load(string path)
        {
            try
            {
                if (!File.Exists(path)) return Empty;
                var stored = new JavaScriptSerializer().Deserialize<Dictionary<string, string>>(File.ReadAllText(path));
                if (stored == null) return Unreadable;
                string key = Decrypt(Value(stored, "key"));
                return new ClientSettings(Value(stored, "address"), key, Value(stored, "printer"), key == "" ? "解不開之前的金鑰，請重新輸入金鑰。" : "");
            }
            catch (Exception error)
            {
                if (SafeFile.IsFileError(error) || error is ArgumentException || error is InvalidOperationException) return Unreadable;
                throw;
            }
        }

        public void Save(string path)
        {
            byte[] secret = ProtectedData.Protect(Encoding.UTF8.GetBytes(Key), null, DataProtectionScope.CurrentUser);
            SafeFile.Write(path, new JavaScriptSerializer().Serialize(new Dictionary<string, string>
            {
                { "address", Address }, { "key", Convert.ToBase64String(secret) }, { "printer", Printer },
            }));
        }

        private static string Decrypt(string stored)
        {
            try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(stored), null, DataProtectionScope.CurrentUser)); }
            catch (CryptographicException) { return ""; }
            catch (FormatException) { return ""; }
        }

        private static string Value(IDictionary<string, string> stored, string name)
        {
            string value;
            return stored.TryGetValue(name, out value) ? value ?? "" : "";
        }
    }
}

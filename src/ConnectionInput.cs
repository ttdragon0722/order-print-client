using System;
using System.Text.RegularExpressions;

namespace OrderPrintClient
{
    /// <summary>檢查使用者輸入的網址；不合格時丟 FormatException，Message 直接顯示。</summary>
    public static class ServerAddress
    {
        public static Uri Parse(string text)
        {
            Uri uri;
            string trimmed = (text ?? "").Trim();
            if (trimmed == "") throw new FormatException("請輸入伺服器網址。");
            if (!Uri.TryCreate(trimmed, UriKind.Absolute, out uri) || uri.Host == "")
                throw new FormatException("網址不正確，要像 https://shop.example.com 這樣。");
            if (uri.UserInfo != "") throw new FormatException("網址裡不要放帳號或密碼。");
            bool local = uri.Host == "localhost" || uri.Host == "127.0.0.1";
            // 金鑰會跟著每個請求送出，除了本機以外一定要加密
            if (uri.Scheme != Uri.UriSchemeHttps && !(uri.Scheme == Uri.UriSchemeHttp && local))
                throw new FormatException("網址要以 https:// 開頭。");
            return new Uri(uri.GetLeftPart(UriPartial.Authority) + "/");
        }
    }

    public static class AccessKey
    {
        // 與點餐伺服器的 ORDERING_PRINT_CLIENT_KEY 規則相同
        private static readonly Regex Pattern = new Regex(@"\A[!-~]{20,200}\z");

        public static string Parse(string text)
        {
            string key = (text ?? "").Trim();
            if (!Pattern.IsMatch(key)) throw new FormatException("金鑰要 20 到 200 個英數字或符號，不含空白，請和伺服器設定的一樣。");
            return key;
        }
    }
}

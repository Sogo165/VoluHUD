// One-time, notify-only update check against GitHub Releases (no download, no self-update).
// Reads https://api.github.com/repos/Sogo165/VoluHUD/releases/latest with a short timeout and a proper User-Agent.
using System;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace VoluHUD
{
    public static class UpdateChecker
    {
        public const string RepoUrl = "https://github.com/Sogo165/VoluHUD";
        public const string ReleasesApi = "https://api.github.com/repos/Sogo165/VoluHUD/releases/latest";
        const string ReleasesPrefix = "https://github.com/Sogo165/VoluHUD/releases/";

        // Returns true when the latest GitHub release is newer than currentVersion.
        // err is null on success (up to date OR update available), non-null when the check could not be completed.
        public static bool Check(string currentVersion, out string tag, out string url, out string err)
        {
            tag = ""; url = ""; err = null;
            string body;
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(ReleasesApi);
                req.Method = "GET";
                req.UserAgent = "VoluHUD/" + currentVersion;
                req.Accept = "application/vnd.github+json";
                req.Timeout = 8000;
                req.ReadWriteTimeout = 8000;
                req.AllowAutoRedirect = true;
                req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream s = resp.GetResponseStream())
                using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
                {
                    StringBuilder sb = new StringBuilder();
                    char[] buf = new char[4096];
                    int n, total = 0;
                    while ((n = sr.Read(buf, 0, buf.Length)) > 0 && total < 262144)
                    {
                        sb.Append(buf, 0, n);
                        total += n;
                    }
                    body = sb.ToString();
                }
            }
            catch (Exception ex)
            {
                err = ex.Message;
                return false;
            }

            tag = MatchJson(body, "tag_name");
            string html = MatchJson(body, "html_url");
            if (tag.Length == 0) { err = "no tag_name in response"; return false; }
            if (html.Length > 0 && html.StartsWith(ReleasesPrefix, StringComparison.OrdinalIgnoreCase)) url = html;
            else url = ReleasesPrefix + "tag/" + Uri.EscapeDataString(tag);

            Version remote, cur;
            if (!Version.TryParse(CleanVersion(tag), out remote)) { err = "unparsable remote tag " + tag; return false; }
            if (!Version.TryParse(CleanVersion(currentVersion), out cur)) { err = "unparsable current version " + currentVersion; return false; }
            if (remote > cur) return true;
            tag = ""; url = "";
            return false;
        }

        static string CleanVersion(string v)
        {
            if (v == null) return "";
            v = v.Trim();
            if (v.StartsWith("v", StringComparison.OrdinalIgnoreCase)) v = v.Substring(1);
            int dash = v.IndexOf('-'); if (dash >= 0) v = v.Substring(0, dash);
            int plus = v.IndexOf('+'); if (plus >= 0) v = v.Substring(0, plus);
            return v;
        }

        static string MatchJson(string body, string key)
        {
            Match m = Regex.Match(body, "\"" + key + "\"\\s*:\\s*\"([^\"]*)\"");
            return m.Success ? m.Groups[1].Value : "";
        }
    }
}

using System;
using System.Globalization;
using System.Text;

namespace AlAmad.Miqyas
{
    /// <summary>
    /// Minimal JSON helpers. xAPI statements use full-IRI extension keys and mixed value
    /// types that Unity's <c>JsonUtility</c> cannot emit, so statements are assembled as
    /// strings with these helpers. Parsing of (fixed-key) responses still uses JsonUtility.
    /// </summary>
    public static class MiqyasJson
    {
        /// <summary>Escapes a string for embedding inside a JSON string literal (no surrounding quotes).</summary>
        public static string Esc(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length + 8);
            foreach (char c in s)
            {
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }

        /// <summary>Invariant-culture number (never a comma decimal separator).</summary>
        public static string Num(double d) => d.ToString("R", CultureInfo.InvariantCulture);

        public static string Bool(bool b) => b ? "true" : "false";

        /// <summary>UTC ISO-8601 with milliseconds and a 'Z' zone, e.g. 2026-10-12T09:41:22.000Z.</summary>
        public static string NowIso() => Iso(DateTime.UtcNow);

        public static string Iso(DateTime t) =>
            t.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

        public static string NewUuid() => Guid.NewGuid().ToString();

        /// <summary>ISO-8601 duration at second precision, e.g. 540 -> "PT540S".</summary>
        public static string Duration(double seconds)
        {
            if (seconds < 0) seconds = 0;
            return "PT" + ((long)Math.Round(seconds)).ToString(CultureInfo.InvariantCulture) + "S";
        }
    }
}

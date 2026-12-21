using System.Text;
using System.Text.RegularExpressions;

namespace CommsPanel;

// TeamSpeak Query uses space-separated fields, | separated records and backslash escapes.
internal static class QueryProtocol
{
    public static string Escape(string value)
    {
        var b = new StringBuilder();
        foreach (char c in value) b.Append(c switch {
            '\\' => "\\\\", ' ' => "\\s", '|' => "\\p", '/' => "\\/",
            '\n' => "\\n", '\r' => "\\r", '\t' => "\\t", '\a' => "\\a",
            '\b' => "\\b", '\f' => "\\f", '\v' => "\\v", _ => c.ToString()
        });
        return b.ToString();
    }

    public static string Unescape(string value)
    {
        var b = new StringBuilder();
        for (int i = 0; i < value.Length; i++) {
            if (value[i] != '\\' || i + 1 == value.Length) { b.Append(value[i]); continue; }
            char c = value[++i];
            b.Append(c switch { '\\' => '\\', 's' => ' ', 'p' => '|', '/' => '/',
                'n' => '\n', 'r' => '\r', 't' => '\t', 'a' => '\a', 'b' => '\b',
                'f' => '\f', 'v' => '\v', _ => c });
        }
        return b.ToString();
    }

    public static Dictionary<string, string> Fields(string record)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string field in record.Split(' ', StringSplitOptions.RemoveEmptyEntries)) {
            int p = field.IndexOf('=');
            if (p > 0) result[field[..p]] = Unescape(field[(p + 1)..]);
        }
        return result;
    }

    public static IEnumerable<Dictionary<string, string>> Records(string line) =>
        line.Split('|', StringSplitOptions.RemoveEmptyEntries).Select(Fields);

    public static string Get(this Dictionary<string, string> fields, string key) =>
        fields.TryGetValue(key, out var value) ? value : "";

    public static bool ValidKey(string key) => Regex.IsMatch(key, @"\A[A-Za-z0-9_-]{8,128}\z");
}

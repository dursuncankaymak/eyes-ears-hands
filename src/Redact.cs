using System.Text;
using System.Text.RegularExpressions;
namespace Eeh;

/// Hides payment card numbers, IBANs and Turkish national ID numbers in everything that is printed.
/// Works on text only: a picture saved by 'look' is not changed.
static class Redact
{
    static readonly Dictionary<string, int> IbanLength = new()
    {
        ["AD"] = 24, ["AE"] = 23, ["AL"] = 28, ["AT"] = 20, ["AZ"] = 28, ["BA"] = 20, ["BE"] = 16, ["BG"] = 22, ["BH"] = 22, ["BR"] = 29, ["CH"] = 21, ["CR"] = 22, ["CY"] = 28, ["CZ"] = 24,
        ["DE"] = 22, ["DK"] = 18, ["DO"] = 28, ["EE"] = 20, ["EG"] = 29, ["ES"] = 24, ["FI"] = 18, ["FO"] = 18, ["FR"] = 27, ["GB"] = 22, ["GE"] = 22, ["GI"] = 23, ["GL"] = 18, ["GR"] = 27,
        ["GT"] = 28, ["HR"] = 21, ["HU"] = 28, ["IE"] = 22, ["IL"] = 23, ["IQ"] = 23, ["IS"] = 26, ["IT"] = 27, ["JO"] = 30, ["KW"] = 30, ["KZ"] = 20, ["LB"] = 28, ["LI"] = 21, ["LT"] = 20,
        ["LU"] = 20, ["LV"] = 21, ["MC"] = 27, ["MD"] = 24, ["ME"] = 22, ["MK"] = 19, ["MR"] = 27, ["MT"] = 31, ["MU"] = 30, ["NL"] = 18, ["NO"] = 15, ["PK"] = 24, ["PL"] = 28, ["PS"] = 29,
        ["PT"] = 25, ["QA"] = 29, ["RO"] = 24, ["RS"] = 22, ["SA"] = 24, ["SE"] = 24, ["SI"] = 19, ["SK"] = 24, ["SM"] = 27, ["TN"] = 24, ["TR"] = 26, ["UA"] = 29, ["VA"] = 22, ["XK"] = 20,
    };

    public static string Clean(string s)
    {
        s = Ibans(s);
        s = Regex.Replace(s, @"(?<!\d)\d(?:[ -]?\d){12,18}(?!\d)", m => Card(m.Value) ? L.T("[card hidden]") : m.Value);
        return Regex.Replace(s, @"(?<!\d)[1-9]\d{10}(?!\d)", m => TurkishId(m.Value) ? L.T("[ID hidden]") : m.Value);
    }

    static string Ibans(string s)
    {
        var o = new StringBuilder(); int at = 0;
        foreach (Match m in Regex.Matches(s, @"(?<![A-Za-z0-9])([A-Za-z]{2})\d{2}"))
        {
            if (m.Index < at || !IbanLength.TryGetValue(m.Groups[1].Value.ToUpperInvariant(), out int need)) continue;
            // Take as many letters and digits as that country uses, stepping over single spaces
            var c = new StringBuilder(); int i = m.Index;
            for (; i < s.Length && c.Length < need; i++)
            {
                if (char.IsAsciiLetterOrDigit(s[i])) c.Append(char.ToUpperInvariant(s[i])); else if (s[i] != ' ' || s[i - 1] == ' ') break;
            }
            // Turkish IBANs hold digits only: hide those even if the reading got a digit wrong
            bool digits = c.Length == need && c.ToString(0, 2) == "TR" && c.ToString(2, need - 2).All(char.IsAsciiDigit);
            if (c.Length != need || (i < s.Length && char.IsAsciiLetterOrDigit(s[i])) || !(digits || Mod97(c.ToString()))) continue;
            o.Append(s, at, m.Index - at).Append(L.T("[IBAN hidden]")); at = i;
        }
        return o.Append(s, at, s.Length - at).ToString();
    }
    static bool Mod97(string s)
    {
        int r = 0; foreach (var c in s[4..] + s[..4]) { int v = char.IsAsciiDigit(c) ? c - '0' : c - 'A' + 10; r = (v > 9 ? r * 100 + v : r * 10 + v) % 97; }
        return r == 1;
    }
    public static bool TurkishId(string s)
    {
        var d = s.Select(c => c - '0').ToArray();
        int odd = d[0] + d[2] + d[4] + d[6] + d[8], even = d[1] + d[3] + d[5] + d[7];
        return ((odd * 7 - even) % 10 + 10) % 10 == d[9] && d.Take(10).Sum() % 10 == d[10];
    }
    static bool Card(string s)
    {
        var d = s.Where(char.IsDigit).Select(c => c - '0').Reverse().ToArray(); int t = 0;
        // 16 digits: any brand. Other lengths only with a known start (Amex, Diners, Maestro, 19 digit Visa), or long order numbers would vanish
        if (d.Length != 16 && !Regex.IsMatch(string.Concat(d.Reverse()), @"^(3[47]\d{13}|3[068]\d{12}|(4|5[06-9]|6)\d{17,18})$")) return false;
        if (d.All(v => v == 0)) return false;
        for (int i = 0; i < d.Length; i++) { int v = i % 2 == 1 ? d[i] * 2 : d[i]; t += v > 9 ? v - 9 : v; }
        return t % 10 == 0;
    }
}

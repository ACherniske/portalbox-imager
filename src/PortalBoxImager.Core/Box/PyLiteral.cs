using System.Globalization;
using System.Text;

namespace PortalBoxImager.Core.Box;

/// <summary>
/// Python source literals for values sent to the box. Every value that goes into box
/// Python source goes through here, so no value can end a string early or inject code.
/// </summary>
public static class PyLiteral
{
    /// <summary>
    /// A double-quoted Python string: <c>\\ \" \n \r \t</c> escaped, every other C0 control
    /// and DEL as <c>\xNN</c>, everything else raw (the REPL link sends UTF-8).
    /// </summary>
    /// <exception cref="ArgumentException">A lone surrogate, which has no UTF-8 form.</exception>
    public static string Str(string s)
    {
        ArgumentNullException.ThrowIfNull(s);
        var sb = new StringBuilder(s.Length + 2).Append('"');
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            switch (c)
            {
                case '\\': sb.Append(@"\\"); break;
                case '"': sb.Append("\\\""); break;
                case '\n': sb.Append(@"\n"); break;
                case '\r': sb.Append(@"\r"); break;
                case '\t': sb.Append(@"\t"); break;
                case < ' ' or '\x7f': sb.Append(CultureInfo.InvariantCulture, $"\\x{(int)c:x2}"); break;
                default:
                    if (char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
                        sb.Append(c).Append(s[++i]);
                    else if (char.IsSurrogate(c))
                        throw new ArgumentException($"Lone surrogate at index {i}: the text is not valid Unicode.", nameof(s));
                    else
                        sb.Append(c);
                    break;
            }
        }

        return sb.Append('"').ToString();
    }

    public static string Bool(bool b) => b ? "True" : "False";

    /// <summary>A Python int in invariant digits, whatever the PC's culture.</summary>
    public static string Int(long n) => n.ToString(CultureInfo.InvariantCulture);

    public static string StrOrNone(string? s) => s is null ? "None" : Str(s);

    public static string StrList(IEnumerable<string> items) => "[" + string.Join(", ", items.Select(Str)) + "]";
}

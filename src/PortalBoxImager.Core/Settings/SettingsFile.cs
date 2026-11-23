using System.Globalization;
using System.Text;

namespace PortalBoxImager.Core.Settings;

/// <summary>
/// The top-level <c>NAME = value</c> settings of a firmware <c>pins.py</c> or <c>settings.py</c>,
/// and a rewriter that changes only the value spans it is asked to change.
/// </summary>
/// <remarks>
/// A hand-written scanner, not a Python parser: it tracks strings, comments, brackets and
/// backslash continuations only far enough to know which lines start at the top level.
/// Values it does not understand are <see cref="SettingKind.ReadOnly"/> and never rewritten.
/// </remarks>
public sealed class SettingsFile
{
    private readonly Dictionary<string, Entry> _byName;

    private SettingsFile(string text, IReadOnlyList<Setting> settings, Dictionary<string, Entry> byName)
    {
        Text = text;
        Settings = settings;
        _byName = byName;
    }

    /// <summary>The text that was parsed.</summary>
    public string Text { get; }

    /// <summary>Each setting once, in order of first assignment; a repeated name takes its last assignment, as Python does.</summary>
    public IReadOnlyList<Setting> Settings { get; }

    public static SettingsFile Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var order = new List<string>();
        var byName = new Dictionary<string, Entry>(StringComparer.Ordinal);
        int i = 0;
        int depth = 0;
        bool lineStart = true;
        while (i < text.Length)
        {
            if (lineStart && depth == 0 && TryReadAssignment(text, i, out var entry, out int valueStart))
            {
                if (!byName.ContainsKey(entry.Setting.Name))
                {
                    order.Add(entry.Setting.Name);
                }

                byName[entry.Setting.Name] = entry;
                i = valueStart; // keep scanning the value itself so brackets and strings are tracked
                lineStart = false;
                continue;
            }

            lineStart = false;
            char c = text[i];
            switch (c)
            {
                case '\n':
                    lineStart = true;
                    i++;
                    break;
                case '#':
                    i = LineEnd(text, i);
                    break;
                case '"' or '\'':
                    i = SkipString(text, i);
                    break;
                case '(' or '[' or '{':
                    depth++;
                    i++;
                    break;
                case ')' or ']' or '}':
                    depth = Math.Max(0, depth - 1);
                    i++;
                    break;
                case '\\':
                    // A backslash continuation joins the next line to this one.
                    i++;
                    if (i < text.Length && text[i] == '\r')
                    {
                        i++;
                    }

                    if (i < text.Length && text[i] == '\n')
                    {
                        i++;
                    }

                    break;
                default:
                    i++;
                    break;
            }
        }

        var settings = order.Select(name => byName[name].Setting).ToList();
        return new SettingsFile(text, settings, byName);
    }

    /// <summary>
    /// Writes each override into its setting's value span. Everything else in the file is
    /// byte-identical. A multi-line <c>const(...)</c> becomes one line.
    /// </summary>
    public ApplyResult Apply(IReadOnlyDictionary<string, SettingValue> overrides)
    {
        ArgumentNullException.ThrowIfNull(overrides);

        var skipped = new List<string>();
        var edits = new List<(int Start, int End, string Replacement)>();
        foreach (var (name, value) in overrides)
        {
            if (!_byName.TryGetValue(name, out var entry) || !Fits(entry.Setting.Kind, value))
            {
                skipped.Add(name);
                continue;
            }

            edits.Add((entry.ValueStart, entry.ValueEnd, Render(value, entry.Setting.IsConst)));
        }

        var sb = new StringBuilder(Text);
        foreach (var (start, end, replacement) in edits.OrderByDescending(e => e.Start))
        {
            sb.Remove(start, end - start).Insert(start, replacement);
        }

        skipped.Sort(StringComparer.Ordinal);
        return new ApplyResult(sb.ToString(), skipped);
    }

    private static bool Fits(SettingKind kind, SettingValue? value) => (kind, value) switch
    {
        (SettingKind.Int, SettingValue.Int) => true,
        (SettingKind.Str, SettingValue.Str) => true,
        _ => false,
    };

    private static string Render(SettingValue value, bool isConst) => value switch
    {
        SettingValue.Int i when isConst => $"const({i.Value.ToString(CultureInfo.InvariantCulture)})",
        SettingValue.Int i => i.Value.ToString(CultureInfo.InvariantCulture),
        SettingValue.Str s => WriteStr(s.Value),
        _ => throw new ArgumentOutOfRangeException(nameof(value)),
    };

    // Replaced by PyLiteral.Str in Task 5.
    private static string WriteStr(string value)
    {
        var sb = new StringBuilder(value.Length + 2).Append('"');
        foreach (char c in value)
        {
            switch (c)
            {
                case '\\': sb.Append(@"\\"); break;
                case '"': sb.Append("\\\""); break;
                case '\n': sb.Append(@"\n"); break;
                case '\r': sb.Append(@"\r"); break;
                case '\t': sb.Append(@"\t"); break;
                case < ' ' or '\x7f': sb.Append(CultureInfo.InvariantCulture, $"\\x{(int)c:x2}"); break;
                default: sb.Append(c); break;
            }
        }

        return sb.Append('"').ToString();
    }

    /// <summary>Matches <c>NAME = </c> at <paramref name="i"/>; on success reads the value that follows.</summary>
    private static bool TryReadAssignment(string text, int i, out Entry entry, out int valueStart)
    {
        entry = null!;
        valueStart = 0;

        int j = i;
        if (j >= text.Length || text[j] is < 'A' or > 'Z')
        {
            return false;
        }

        while (j < text.Length && (char.IsAsciiLetterUpper(text[j]) || char.IsAsciiDigit(text[j]) || text[j] == '_'))
        {
            j++;
        }

        string name = text[i..j];
        j = SkipBlanks(text, j);
        if (j >= text.Length || text[j] != '=' || (j + 1 < text.Length && text[j + 1] == '='))
        {
            return false;
        }

        j = SkipBlanks(text, j + 1);
        if (j >= text.Length || text[j] is '\r' or '\n' or '#')
        {
            return false;
        }

        valueStart = j;
        entry = ReadValue(text, name, j);
        return true;
    }

    private static Entry ReadValue(string text, string name, int start)
    {
        int lineEnd = LineEnd(text, start);

        if (string.CompareOrdinal(text, start, "const(", 0, 6) == 0)
        {
            int close = text.IndexOf(')', start + 6);
            if (close >= 0
                && TryIntExpr(text[(start + 6)..close], out long n)
                && TryTail(text, close + 1, out string? comment))
            {
                return new Entry(new Setting(name, SettingKind.Int, new SettingValue.Int(n), true, comment), start, close + 1);
            }

            return ReadOnly(name, start);
        }

        if (text[start] is '"' or '\'')
        {
            if (TryReadStr(text, start, lineEnd, out string value, out int end) && TryTail(text, end, out string? comment))
            {
                return new Entry(new Setting(name, SettingKind.Str, new SettingValue.Str(value), false, comment), start, end);
            }

            return ReadOnly(name, start);
        }

        int hash = text.IndexOf('#', start, lineEnd - start);
        int segEnd = hash >= 0 ? hash : lineEnd;
        while (segEnd > start && char.IsWhiteSpace(text[segEnd - 1]))
        {
            segEnd--;
        }

        string seg = text[start..segEnd];
        TryTail(text, segEnd, out string? tail);
        if (seg == "None")
        {
            return new Entry(new Setting(name, SettingKind.None, null, false, tail), start, segEnd);
        }

        if (TryIntExpr(seg, out long plain))
        {
            return new Entry(new Setting(name, SettingKind.Int, new SettingValue.Int(plain), false, tail), start, segEnd);
        }

        return ReadOnly(name, start);
    }

    private static Entry ReadOnly(string name, int start) =>
        new(new Setting(name, SettingKind.ReadOnly, null, false, null), start, start);

    /// <summary>After a value: only blanks, then an optional comment, then the end of the line.</summary>
    private static bool TryTail(string text, int i, out string? comment)
    {
        comment = null;
        int lineEnd = LineEnd(text, i);
        int j = SkipBlanks(text, i);
        if (j < lineEnd && text[j] == '#')
        {
            string c = text[(j + 1)..lineEnd].Trim();
            comment = c.Length > 0 ? c : null;
            return true;
        }

        return text.AsSpan(j, lineEnd - j).IsWhiteSpace();
    }

    /// <summary>Integer literals joined by <c>*</c> or <c>+</c>, <c>*</c> first; whitespace and newlines allowed.</summary>
    private static bool TryIntExpr(string expr, out long value)
    {
        value = 0;
        long sum = 0;
        foreach (string term in expr.Split('+'))
        {
            long product = 1;
            foreach (string factor in term.Split('*'))
            {
                if (!TryIntLiteral(factor.Trim(), out long n))
                {
                    return false;
                }

                try
                {
                    product = checked(product * n);
                }
                catch (OverflowException)
                {
                    return false;
                }
            }

            try
            {
                sum = checked(sum + product);
            }
            catch (OverflowException)
            {
                return false;
            }
        }

        value = sum;
        return true;
    }

    /// <summary>Decimal digits with single underscores between them, optionally negated.</summary>
    private static bool TryIntLiteral(string s, out long value)
    {
        value = 0;
        bool negative = s.StartsWith('-');
        string digits = negative ? s[1..] : s;
        if (digits.Length == 0 || !char.IsAsciiDigit(digits[0]) || !char.IsAsciiDigit(digits[^1]) || digits.Contains("__"))
        {
            return false;
        }

        if (digits.Length > 1 && digits[0] == '0' && digits.Replace("_", "").TrimStart('0').Length > 0)
        {
            return false; // Python rejects leading zeros
        }

        foreach (char c in digits)
        {
            if (!char.IsAsciiDigit(c) && c != '_')
            {
                return false;
            }
        }

        if (!long.TryParse(digits.Replace("_", ""), NumberStyles.None, CultureInfo.InvariantCulture, out long n))
        {
            return false;
        }

        value = negative ? -n : n;
        return true;
    }

    /// <summary>Reads a single-line quoted string, decoding the escapes the writer produces and the common Python ones.</summary>
    private static bool TryReadStr(string text, int start, int lineEnd, out string value, out int end)
    {
        value = string.Empty;
        end = start;
        char quote = text[start];
        var sb = new StringBuilder();
        int i = start + 1;
        while (i < lineEnd)
        {
            char c = text[i];
            if (c == quote)
            {
                value = sb.ToString();
                end = i + 1;
                return true;
            }

            if (c != '\\')
            {
                sb.Append(c);
                i++;
                continue;
            }

            if (i + 1 >= lineEnd)
            {
                return false;
            }

            char e = text[i + 1];
            i += 2;
            switch (e)
            {
                case '\\': sb.Append('\\'); break;
                case '\'': sb.Append('\''); break;
                case '"': sb.Append('"'); break;
                case 'n': sb.Append('\n'); break;
                case 'r': sb.Append('\r'); break;
                case 't': sb.Append('\t'); break;
                case 'x':
                    if (i + 2 > lineEnd || !int.TryParse(text.AsSpan(i, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int code))
                    {
                        return false;
                    }

                    sb.Append((char)code);
                    i += 2;
                    break;
                default:
                    sb.Append('\\').Append(e); // Python keeps unknown escapes as written
                    break;
            }
        }

        return false;
    }

    /// <summary>Skips a string (single- or triple-quoted) starting at <paramref name="i"/>; returns the index after it.</summary>
    private static int SkipString(string text, int i)
    {
        char q = text[i];
        bool triple = i + 2 < text.Length && text[i + 1] == q && text[i + 2] == q;
        int j = i + (triple ? 3 : 1);
        while (j < text.Length)
        {
            char c = text[j];
            if (c == '\\')
            {
                j += 2;
                continue;
            }

            if (!triple && c == '\n')
            {
                return j; // unterminated: stop at the line end
            }

            if (c == q && (!triple || (j + 2 < text.Length && text[j + 1] == q && text[j + 2] == q)))
            {
                return j + (triple ? 3 : 1);
            }

            j++;
        }

        return text.Length;
    }

    /// <summary>The index of the line's <c>\n</c>, or the end of the text. A <c>\r</c> before it stays in the line; callers trim it.</summary>
    private static int LineEnd(string text, int i)
    {
        int nl = text.IndexOf('\n', i);
        return nl < 0 ? text.Length : nl;
    }

    private static int SkipBlanks(string text, int i)
    {
        while (i < text.Length && text[i] is ' ' or '\t')
        {
            i++;
        }

        return i;
    }

    private sealed record Entry(Setting Setting, int ValueStart, int ValueEnd);
}

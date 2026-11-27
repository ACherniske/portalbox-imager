using System.Globalization;
using System.Text;
using PortalBoxImager.Core.Box;

namespace PortalBoxImager.Tests.Box;

public class PyLiteralTests
{
    [Theory]
    [InlineData("plain"), InlineData("quo\"te"), InlineData("back\\slash"), InlineData("new\nline"),
     InlineData("cr\r"), InlineData("tab\t"), InlineData("nul\0"), InlineData("bell\a\x1f"), InlineData("del\x7f"),
     InlineData("'\"\"\"'"), InlineData("pässwörd"), InlineData("😀"), InlineData("\u0085\u2028\u2029"),
     InlineData("trailing\\"), InlineData("")]
    public void Str_RoundTripsThroughPython(string s)
    {
        Python.SkipIfMissing();
        const string eval = "import ast, sys; v = ast.literal_eval(sys.stdin.buffer.read().decode('utf-8')); "
                            + "print(type(v).__name__, v.encode('utf-8').hex())";
        var run = Python.Run(["-c", eval], Encoding.UTF8.GetBytes(PyLiteral.Str(s)));
        Assert.Equal(0, run.ExitCode);
        Assert.Equal($"str {Convert.ToHexStringLower(Encoding.UTF8.GetBytes(s))}".Trim(), run.Stdout.Trim());
    }

    [Fact]
    public void Str_EscapesExactly() => Assert.Equal("\"a\\\"b\\\\c\\nd\\x00\"", PyLiteral.Str("a\"b\\c\nd\0"));

    [Fact]
    public void Str_EscapesEveryControlAsHex_KeepsOtherCharactersRaw() =>
        Assert.Equal("\"\\r\\t\\x01\\x1f\\x7f ~é😀\"", PyLiteral.Str("\r\t\x01\x1f\x7f ~é😀"));

    [Fact]
    public void Str_SingleQuoteIsNotEscaped() => Assert.Equal("\"it's\"", PyLiteral.Str("it's"));

    // Not [InlineData]: attribute strings are stored as UTF-8, which turns a lone surrogate into U+FFFD.
    [Fact]
    public void Str_LoneSurrogate_Throws()
    {
        foreach (var s in (string[])["a\ud800b", "\udc00", "end\ud83d", "\udc00\ud800"])
            Assert.Throws<ArgumentException>(() => PyLiteral.Str(s));
    }

    [Fact]
    public void Bool_IsPythonSpelling()
    {
        Assert.Equal("True", PyLiteral.Bool(true));
        Assert.Equal("False", PyLiteral.Bool(false));
    }

    // Invariant digits whatever the PC's culture: a minus sign or group separator would be a syntax error.
    [Fact]
    public void Int_IsInvariantDigits()
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("sv-SE") { NumberFormat = { NegativeSign = "−" } };
            Assert.Equal("20000", PyLiteral.Int(20_000));
            Assert.Equal("-5", PyLiteral.Int(-5));
            Assert.Equal("9223372036854775807", PyLiteral.Int(long.MaxValue));
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Fact]
    public void StrOrNone_NullIsNone_ElseStr()
    {
        Assert.Equal("None", PyLiteral.StrOrNone(null));
        Assert.Equal("\"a\\\"\"", PyLiteral.StrOrNone("a\""));
    }

    [Fact]
    public void StrList_EachItemIsAStr()
    {
        Assert.Equal("[]", PyLiteral.StrList([]));
        Assert.Equal("[\"a\", \"b\\\\\"]", PyLiteral.StrList(["a", "b\\"]));
    }
}

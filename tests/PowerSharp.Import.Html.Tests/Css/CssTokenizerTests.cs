// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Import.Html.Tests.Css;

/// <summary>
/// Tests of <see cref="CssTokenizer"/> (T31.24.05, FR-IMP-351): the tokens of CSS Syntax Module Level 3 section 4 and their error recovery. Each expected token
/// list was worked out by hand from the algorithms of the specification, not from the code under test.
/// </summary>
/// <remarks>
/// Tokens are written as <c>ident(x)</c>, <c>fn(x)</c>, <c>@(x)</c>, <c>#(x,id)</c> or <c>#(x,unrestricted)</c>, <c>str(x)</c>, <c>bad-str(x)</c>,
/// <c>url(x)</c>, <c>bad-url</c>, <c>'c'</c> for a delimiter, <c>num(v,int|number)</c>, <c>pct(v)</c>, <c>dim(v,unit)</c> (<c>+</c> after the type for a signed
/// number), <c>ws</c>, <c>cdo</c>, <c>cdc</c>, and the punctuation itself, joined by <c>|</c>.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-351")]
public sealed class CssTokenizerTests
{
    private static string Tokenize(string input, HtmlImportLimits? limits = null)
    {
        var guard = new LimitGuard(new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        var tokenizer = new CssTokenizer(input, limits ?? HtmlImportLimits.Default, guard);
        var tokens = new List<string>();
        for (CssToken token = tokenizer.Next(); token.Kind != CssTokenKind.EndOfFile; token = tokenizer.Next())
        {
            tokens.Add(Format(token));
        }

        // The end of the input is final.
        Assert.AreEqual(CssTokenKind.EndOfFile, tokenizer.Next().Kind);
        Assert.AreEqual(CssTokenKind.EndOfFile, tokenizer.Next().Kind);
        return string.Join("|", tokens);
    }

    private static string Number(CssToken token)
    {
        string text = token.Number.ToString("R", CultureInfo.InvariantCulture);
        return text + "," + (token.IsInteger ? "int" : "number") + (token.HasSign ? "+" : string.Empty);
    }

    private static string Format(CssToken token)
    {
        switch (token.Kind)
        {
            case CssTokenKind.Ident:
                return "ident(" + token.Value + ")";
            case CssTokenKind.Function:
                return "fn(" + token.Value + ")";
            case CssTokenKind.AtKeyword:
                return "@(" + token.Value + ")";
            case CssTokenKind.Hash:
                return "#(" + token.Value + "," + (token.IsIdHash ? "id" : "unrestricted") + ")";
            case CssTokenKind.String:
                return "str(" + token.Value + ")";
            case CssTokenKind.BadString:
                return "bad-str(" + token.Value + ")";
            case CssTokenKind.Url:
                return "url(" + token.Value + ")";
            case CssTokenKind.BadUrl:
                return "bad-url";
            case CssTokenKind.Delim:
                return "'" + token.Delimiter + "'";
            case CssTokenKind.Number:
                return "num(" + Number(token) + ")";
            case CssTokenKind.Percentage:
                return "pct(" + token.Number.ToString("R", CultureInfo.InvariantCulture) + ")";
            case CssTokenKind.Dimension:
                return "dim(" + Number(token) + "," + token.Value + ")";
            case CssTokenKind.Whitespace:
                return "ws";
            case CssTokenKind.Cdo:
                return "cdo";
            case CssTokenKind.Cdc:
                return "cdc";
            case CssTokenKind.Colon:
                return ":";
            case CssTokenKind.Semicolon:
                return ";";
            case CssTokenKind.Comma:
                return ",";
            case CssTokenKind.LeftBracket:
                return "[";
            case CssTokenKind.RightBracket:
                return "]";
            case CssTokenKind.LeftParenthesis:
                return "(";
            case CssTokenKind.RightParenthesis:
                return ")";
            case CssTokenKind.LeftBrace:
                return "{";
            case CssTokenKind.RightBrace:
                return "}";
            default:
                throw new AssertFailedException("Unexpected token kind " + token.Kind);
        }
    }

    // ------------------------------------------------------------------ punctuation, white space and comments

    [TestMethod]
    public void Tokenize_PunctuationAndIdents_GivesOneTokenEach()
    {
        Assert.AreEqual("ident(a)|:|ident(b)|;", Tokenize("a:b;"));
        Assert.AreEqual("[|(|)|{|}|]|,|;|:", Tokenize("[(){}],;:"));
        Assert.AreEqual(string.Empty, Tokenize(string.Empty));
    }

    [TestMethod]
    public void Tokenize_WhiteSpace_IsOneTokenPerRun()
    {
        Assert.AreEqual("ident(a)|ws|ident(b)", Tokenize("a \t\n b"));
        Assert.AreEqual("ws", Tokenize("   "));
    }

    [TestMethod]
    public void Tokenize_NewlineForms_AreWhiteSpace()
    {
        // CR, CR LF and FF are newlines (3.3); a lone CR ends a string as a newline does.
        Assert.AreEqual("ident(a)|ws|ident(b)|ws|ident(c)|ws|ident(d)", Tokenize("a\r\nb\rc\fd"));
        Assert.AreEqual("bad-str(a)|ws|ident(b)|str()", Tokenize("'a\rb'"));
    }

    [TestMethod]
    public void Tokenize_Comments_ProduceNoToken()
    {
        Assert.AreEqual("ident(a)|ident(b)", Tokenize("a/* x */b"));
        Assert.AreEqual("ident(a)|ws|ident(b)", Tokenize("a/**/ /**/b"));
        Assert.AreEqual("ident(a)|ws|ws|ident(b)", Tokenize("a /**/ b"));
        Assert.AreEqual("ident(a)", Tokenize("a/* unterminated"));
        Assert.AreEqual(string.Empty, Tokenize("/* x */"));
        Assert.AreEqual("ident(a)|ident(b)", Tokenize("a/***/b"));
        Assert.AreEqual("'/'|ws|'*'", Tokenize("/ *"));
        Assert.AreEqual("str(/* not a comment */)", Tokenize("'/* not a comment */'"));
    }

    [TestMethod]
    public void Tokenize_Nul_BecomesTheReplacementCharacter()
    {
        Assert.AreEqual("ident(a\uFFFDb)", Tokenize("a\0b"));
    }

    [TestMethod]
    public void Tokenize_LoneSurrogate_BecomesTheReplacementCharacter()
    {
        Assert.AreEqual("ident(\uFFFD)", Tokenize("\uD800"));
        Assert.AreEqual("ident(a\uFFFDb)", Tokenize("a\uDC00b"));
        Assert.AreEqual("ident(\uD83D\uDE00)", Tokenize("\uD83D\uDE00"));
    }

    // ------------------------------------------------------------------ identifiers and escapes

    [TestMethod]
    public void Tokenize_Idents_FollowTheNameRules()
    {
        Assert.AreEqual("ident(-a)", Tokenize("-a"));
        Assert.AreEqual("ident(--)", Tokenize("--"));
        Assert.AreEqual("ident(--x)", Tokenize("--x"));
        Assert.AreEqual("ident(_a)", Tokenize("_a"));
        Assert.AreEqual("ident(a-b_c9)", Tokenize("a-b_c9"));
        Assert.AreEqual("'-'", Tokenize("-"));
        Assert.AreEqual("num(-1,int+)", Tokenize("-1"));
        Assert.AreEqual("'-'|ws|num(1,int)", Tokenize("- 1"));
        Assert.AreEqual("ident(\u00E9)", Tokenize("\u00E9"));
        Assert.AreEqual("ident(\u65E5\u672C)", Tokenize("\u65E5\u672C"));
    }

    [TestMethod]
    public void Tokenize_Escapes_ResolveToCodePoints()
    {
        Assert.AreEqual("ident(color)", Tokenize("\\63 olor"));
        Assert.AreEqual("ident(color)", Tokenize("\\63\nolor"));
        Assert.AreEqual("ident(Ag)", Tokenize("\\41g"));
        Assert.AreEqual("ident(\u041A)", Tokenize("\\41a"));
        Assert.AreEqual("ident(\uD83D\uDE00x)", Tokenize("\\1F600 x"));
        Assert.AreEqual("ident(g)", Tokenize("\\g"));
        Assert.AreEqual("ident(-)", Tokenize("\\-"));
        Assert.AreEqual("ident(a b)", Tokenize("a\\ b"));
        Assert.AreEqual("ident(\uD83D\uDE00)", Tokenize("\\\uD83D\uDE00"));
    }

    [TestMethod]
    public void Tokenize_EscapesOfNoCodePoint_BecomeTheReplacementCharacter()
    {
        Assert.AreEqual("ident(\uFFFD)", Tokenize("\\0"));
        Assert.AreEqual("ident(\uFFFD)", Tokenize("\\D800"));
        Assert.AreEqual("ident(\uFFFD)", Tokenize("\\110000"));
        Assert.AreEqual("ident(\uFFFD)", Tokenize("\\ABCDEF"));
        Assert.AreEqual("ident(\uFFFD)", Tokenize("\\"));
        Assert.AreEqual("ident(a\uFFFD)", Tokenize("a\\"));

        // At most six digits belong to the escape; the seventh starts the rest of the name.
        Assert.AreEqual("ident(\uFFFD1)", Tokenize("\\0000001"));
        Assert.AreEqual("ident(\u00E9a)", Tokenize("\\0000e9a"));
    }

    [TestMethod]
    public void Tokenize_BackslashBeforeNewline_IsADelimiter()
    {
        Assert.AreEqual("ident(a)|'\\'|ws|ident(b)", Tokenize("a\\\nb"));
        Assert.AreEqual("'\\'|ws", Tokenize("\\\n"));
    }

    // ------------------------------------------------------------------ strings

    [TestMethod]
    public void Tokenize_Strings_ResolveEscapesAndLineContinuations()
    {
        Assert.AreEqual("str(a'b)", Tokenize("\"a'b\""));
        Assert.AreEqual("str(a'b)", Tokenize("'a\\'b'"));
        Assert.AreEqual("str(ab)", Tokenize("'a\\\nb'"));
        Assert.AreEqual("str(AB)", Tokenize("'\\41 B'"));
        Assert.AreEqual("str()", Tokenize("''"));
        Assert.AreEqual("str(a\\b)", Tokenize("'a\\\\b'"));
    }

    [TestMethod]
    public void Tokenize_UnterminatedStrings_RecoverAtTheEndOrTheNewline()
    {
        Assert.AreEqual("str(abc)", Tokenize("\"abc"));
        Assert.AreEqual("str(ab)", Tokenize("'ab\\"));
        Assert.AreEqual("bad-str(a)|ws|ident(b)|str()", Tokenize("'a\nb'"));
        Assert.AreEqual("bad-str()|ws", Tokenize("'\n"));
    }

    // ------------------------------------------------------------------ hash and at-keywords

    [TestMethod]
    public void Tokenize_Hash_HasAnIdTypeWhenItStartsAnIdent()
    {
        Assert.AreEqual("#(fff,id)", Tokenize("#fff"));
        Assert.AreEqual("#(123,unrestricted)", Tokenize("#123"));
        Assert.AreEqual("#(-a,id)", Tokenize("#-a"));
        Assert.AreEqual("#(-1,unrestricted)", Tokenize("#-1"));
        Assert.AreEqual("#(123,id)", Tokenize("#\\31 23"));
        Assert.AreEqual("'#'", Tokenize("#"));
        Assert.AreEqual("'#'|ws|ident(a)", Tokenize("# a"));
        Assert.AreEqual("'#'|'#'", Tokenize("##"));
    }

    [TestMethod]
    public void Tokenize_AtKeywords_NeedAnIdentAfterTheAt()
    {
        Assert.AreEqual("@(media)", Tokenize("@media"));
        Assert.AreEqual("@(-x)", Tokenize("@-x"));
        Assert.AreEqual("@(--x)", Tokenize("@--x"));
        Assert.AreEqual("'@'|num(1,int)", Tokenize("@1"));
        Assert.AreEqual("'@'", Tokenize("@"));
        Assert.AreEqual("'@'|ws|ident(a)", Tokenize("@ a"));
        Assert.AreEqual("@(media)|ws|ident(screen)", Tokenize("@media screen"));
    }

    // ------------------------------------------------------------------ numbers

    [TestMethod]
    public void Tokenize_Numbers_HaveTheirValueAndType()
    {
        Assert.AreEqual("num(12,int)", Tokenize("12"));
        Assert.AreEqual("num(12,int+)", Tokenize("+12"));
        Assert.AreEqual("num(-12,int+)", Tokenize("-12"));
        Assert.AreEqual("num(1.5,number)", Tokenize("1.5"));
        Assert.AreEqual("num(0.5,number)", Tokenize(".5"));
        Assert.AreEqual("num(0.5,number+)", Tokenize("+.5"));
        Assert.AreEqual("num(-5,number+)", Tokenize("-.5e1"));
        Assert.AreEqual("num(1000,number)", Tokenize("1e3"));
        Assert.AreEqual("num(1000,number)", Tokenize("1E+3"));
        Assert.AreEqual("num(0.01,number)", Tokenize("1e-2"));
        Assert.AreEqual("num(0,int)", Tokenize("0"));
        Assert.AreEqual("num(1.5,number)", Tokenize("001.50"));
    }

    [TestMethod]
    public void Tokenize_NumberEdges_FollowTheStartRules()
    {
        // A dot without a digit after it, and an exponent without digits, do not belong to the number.
        Assert.AreEqual("num(1,int)|'.'", Tokenize("1."));
        Assert.AreEqual("num(1,int)|'.'|ident(e3)", Tokenize("1.e3"));
        Assert.AreEqual("dim(1,int,e)", Tokenize("1e"));
        Assert.AreEqual("dim(1,int,e)|'+'", Tokenize("1e+"));
        Assert.AreEqual("dim(1,int,ex)", Tokenize("1ex"));
        Assert.AreEqual("'+'", Tokenize("+"));
        Assert.AreEqual("'+'|ws|num(1,int)", Tokenize("+ 1"));
        Assert.AreEqual("'.'", Tokenize("."));
        Assert.AreEqual("'.'|ident(a)", Tokenize(".a"));
        Assert.AreEqual("'+'|'.'", Tokenize("+."));
    }

    [TestMethod]
    public void Tokenize_NumbersOutOfRange_AreClampedToTheDoubleRange()
    {
        var guard = new LimitGuard(new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        var tokenizer = new CssTokenizer("1e999 -1e999 1e-999 " + new string('9', 400), HtmlImportLimits.Default, guard);
        double[] values = new double[4];
        for (int i = 0; i < 4; i++)
        {
            CssToken token = tokenizer.Next();
            Assert.AreEqual(CssTokenKind.Number, token.Kind);
            values[i] = token.Number;
            _ = tokenizer.Next();
        }

        Assert.AreEqual(double.MaxValue, values[0]);
        Assert.AreEqual(-double.MaxValue, values[1]);
        Assert.AreEqual(0d, values[2]);
        Assert.AreEqual(double.MaxValue, values[3]);
    }

    [TestMethod]
    public void Tokenize_PercentagesAndDimensions_TakeTheUnitAfterTheNumber()
    {
        Assert.AreEqual("pct(50)", Tokenize("50%"));
        Assert.AreEqual("pct(1.5)", Tokenize("1.5%"));
        Assert.AreEqual("pct(-5)", Tokenize("-5%"));
        Assert.AreEqual("dim(12,int,px)", Tokenize("12px"));
        Assert.AreEqual("'%'", Tokenize("%"));
        Assert.AreEqual("'%'|num(5,int)", Tokenize("%5"));
    }

    [TestMethod]
    public void Tokenize_Dimensions_KeepTheUnitAsWritten()
    {
        Assert.AreEqual("dim(12,int,PX)", Tokenize("12PX"));
        Assert.AreEqual("dim(1000,number,px)", Tokenize("1e3px"));
        Assert.AreEqual("dim(-5,int+,em)", Tokenize("-5em"));
        Assert.AreEqual("dim(5,int,_x)", Tokenize("5_x"));
        Assert.AreEqual("dim(12,int,-a)", Tokenize("12-a"));
        Assert.AreEqual("dim(12,int,A)", Tokenize("12\\41"));
    }

    [TestMethod]
    public void Tokenize_NumberFollowedByASignedDigit_IsTwoNumbers()
    {
        // "-3" does not start an identifier, so it is not a unit.
        Assert.AreEqual("num(12,int)|num(-3,int+)", Tokenize("12-3"));
        Assert.AreEqual("num(12,int)|num(3,int+)", Tokenize("12+3"));
    }

    // ------------------------------------------------------------------ functions and URLs

    [TestMethod]
    public void Tokenize_Functions_IncludeTheirParenthesis()
    {
        Assert.AreEqual("fn(foo)|ident(x)|)", Tokenize("foo(x)"));
        Assert.AreEqual("ident(url)|ws|(|ident(a)|)", Tokenize("url (a)"));
        Assert.AreEqual("fn(rgb)|num(0,int)|)", Tokenize("rgb(0)"));
        Assert.AreEqual("fn(-x)|)", Tokenize("-x()"));
        Assert.AreEqual("(|ident(a)|)", Tokenize("(a)"));
    }

    [TestMethod]
    public void Tokenize_UnquotedUrls_ReadTheirAddress()
    {
        Assert.AreEqual("url(a.png)", Tokenize("url(a.png)"));
        Assert.AreEqual("url(a.png)", Tokenize("url( a.png )"));
        Assert.AreEqual("url(a)", Tokenize("URL(a)"));
        Assert.AreEqual("url()", Tokenize("url()"));
        Assert.AreEqual("url()", Tokenize("url( )"));
        Assert.AreEqual("url(abc)", Tokenize("url(abc"));
        Assert.AreEqual("url()", Tokenize("url("));
        Assert.AreEqual("url(a:b/c?d#e)", Tokenize("url(a:b/c?d#e)"));
    }

    [TestMethod]
    public void Tokenize_UrlWithEscapes_ResolvesThem()
    {
        // "a", the escape "\41 " (A, with its white space), then "b".
        Assert.AreEqual("url(aAb)", Tokenize("url(a\\41 b)"));
        Assert.AreEqual("url(a)", Tokenize("url(\\61 )"));
    }

    [TestMethod]
    public void Tokenize_QuotedUrls_AreFunctions()
    {
        Assert.AreEqual("fn(url)|str(a)|)", Tokenize("url('a')"));
        Assert.AreEqual("fn(url)|ws|str(a)|)", Tokenize("url( 'a')"));
        Assert.AreEqual("fn(url)|ws|str(a)|)", Tokenize("url(  'a')"));
        Assert.AreEqual("fn(url)|str(a)", Tokenize("url(\"a\""));
    }

    [TestMethod]
    public void Tokenize_InvalidUrls_AreBadUrlsThatEndAtTheParenthesis()
    {
        Assert.AreEqual("bad-url", Tokenize("url(a b)"));
        Assert.AreEqual("bad-url|ident(c)", Tokenize("url(a b)c"));
        Assert.AreEqual("bad-url", Tokenize("url(a'b)"));
        Assert.AreEqual("bad-url", Tokenize("url(a\"b)"));
        Assert.AreEqual("bad-url", Tokenize("url(a(b)"));
        Assert.AreEqual("bad-url", Tokenize("url(a\\\nb)"));
        Assert.AreEqual("bad-url", Tokenize("url(a\u0001b)"));
        Assert.AreEqual("bad-url", Tokenize("url(a\u007Fb)"));

        // An escaped parenthesis does not end the remnants of a bad URL.
        Assert.AreEqual("bad-url|ident(x)", Tokenize("url(a b\\)c)x"));
    }

    // ------------------------------------------------------------------ CDO, CDC and delimiters

    [TestMethod]
    public void Tokenize_CdoAndCdc_AreTokens()
    {
        Assert.AreEqual("cdo", Tokenize("<!--"));
        Assert.AreEqual("cdc", Tokenize("-->"));
        Assert.AreEqual("'<'|'!'|'-'", Tokenize("<!-"));
        Assert.AreEqual("'-'|'>'", Tokenize("->"));
        Assert.AreEqual("cdo|ws|cdc", Tokenize("<!-- -->"));
    }

    [TestMethod]
    public void Tokenize_NamesTakeDashesBeforeACdc()
    {
        Assert.AreEqual("ident(a--)|'>'|ident(b)", Tokenize("a-->b"));
        Assert.AreEqual("ident(--x)|'>'", Tokenize("--x>"));
    }

    [TestMethod]
    public void Tokenize_OtherCharacters_AreDelimiters()
    {
        Assert.AreEqual("'!'", Tokenize("!"));
        Assert.AreEqual("'/'", Tokenize("/"));
        Assert.AreEqual("'*'", Tokenize("*"));
        Assert.AreEqual("'~'|'='|'|'|'>'|'^'|'$'|'&'", Tokenize("~=|>^$&"));
        Assert.AreEqual("'<'", Tokenize("<"));
        Assert.AreEqual("'<'|'!'", Tokenize("<!"));
    }

    // ------------------------------------------------------------------ the whole grammar and the limits

    [TestMethod]
    public void Tokenize_ADeclaration_GivesItsTokens()
    {
        Assert.AreEqual("ident(font-size)|:|ws|dim(12,int,px)|ws|'!'|ident(important)|;", Tokenize("font-size: 12px !important;"));
        Assert.AreEqual("ident(color)|:|#(ff0000,id)|;", Tokenize("color:#ff0000;"));
        Assert.AreEqual(
            "ident(background)|:|fn(rgb)|num(1,int)|,|num(2,int)|,|num(3,int)|)",
            Tokenize("background:rgb(1,2,3)"));
    }

    [TestMethod]
    public void Constructor_InputLongerThanTheLimit_Throws()
    {
        var guard = new LimitGuard(new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        var limits = new HtmlImportLimits { MaxInputChars = 5 };

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() =>
        {
            _ = new CssTokenizer("abcdef", limits, guard);
        });

        Assert.AreEqual("HtmlImportLimits.MaxInputChars", exception.LimitId.Name);
        Assert.AreEqual(5, exception.ConfiguredValue);
        Assert.AreEqual(6, exception.ObservedValue);
        Assert.AreEqual("ident(abcde)", Tokenize("abcde", limits));
    }

    [TestMethod]
    public void Constructor_NullArguments_Throw()
    {
        var guard = new LimitGuard(new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);

        Assert.ThrowsExactly<ArgumentNullException>(() =>
        {
            _ = new CssTokenizer("a", null!, guard);
        });
        Assert.ThrowsExactly<ArgumentNullException>(() =>
        {
            _ = new CssTokenizer("a", HtmlImportLimits.Default, null!);
        });
    }

    [TestMethod]
    public void Next_CancelledToken_Throws()
    {
        using var source = new CancellationTokenSource();
        var guard = new LimitGuard(new DiagnosticsReporter(new CollectingDiagnosticsSink()), 1, source.Token);
        source.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() =>
        {
            _ = new CssTokenizer("a b c", HtmlImportLimits.Default, guard);
        });
    }

    [TestMethod]
    public void Tokenize_LongHostileInputs_FinishWithoutRecursion()
    {
        // Nothing recurses: a very long run of every opening or quoting form reads in linear time.
        foreach (string unit in new[] { "(", "[", "{", "\\", "'", "url(", "/*", "<!--", "#", "@", "1e", "a(" })
        {
            string input = string.Concat(Enumerable.Repeat(unit, 20_000));
            Assert.IsNotNull(Tokenize(input), unit);
        }
    }

    [TestMethod]
    public void Format_Tokens_RoundTripTheirKinds()
    {
        var guard = new LimitGuard(new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        var tokenizer = new CssTokenizer("a(1px) 'x' ! #h", HtmlImportLimits.Default, guard);
        var text = new StringBuilder();
        for (CssToken token = tokenizer.Next(); token.Kind != CssTokenKind.EndOfFile; token = tokenizer.Next())
        {
            text.Append(token.ToString()).Append(' ');
        }

        Assert.AreEqual("Function(a) Dimension(1px) RightParenthesis Whitespace String(x) Whitespace Delim(!) Whitespace Hash(h) ", text.ToString());
    }
}

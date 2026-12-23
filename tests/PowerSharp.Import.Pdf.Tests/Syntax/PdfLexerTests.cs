// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Syntax;

/// <summary>
/// Tests of <see cref="PdfLexer"/> (T31.02.01, FR-IMP-020, FR-IMP-021): every form of ISO 32000-2 section 7.2 and 7.3.3, and each tolerated malformed
/// number with its PS3104. The expected values are written out from the standard, not computed by the lexer.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-020")]
[Requirement("FR-IMP-021")]
public sealed class PdfLexerTests
{
    private sealed record Tok(PdfTokenKind Kind, string Lexeme, string Content, bool Recovered, long Integer, double Real, int Start)
    {
        public bool IsNumber => Kind is PdfTokenKind.Integer or PdfTokenKind.Real;
    }

    private static byte[] Bytes(string text)
    {
        return Encoding.Latin1.GetBytes(text);
    }

    private static List<Tok> LexAll(string text, bool comments = false, ImportDiagnosticAggregator? diagnostics = null)
    {
        return LexAll(Bytes(text), comments, diagnostics);
    }

    private static List<Tok> LexAll(byte[] data, bool comments = false, ImportDiagnosticAggregator? diagnostics = null)
    {
        var lexer = new PdfLexer(data, diagnostics, comments);
        var tokens = new List<Tok>();
        while (true)
        {
            PdfToken token = lexer.Next();
            if (token.Kind == PdfTokenKind.EndOfInput)
            {
                return tokens;
            }

            tokens.Add(new Tok(
                token.Kind,
                Encoding.Latin1.GetString(lexer.GetLexeme(token)),
                Encoding.Latin1.GetString(lexer.GetContent(token)),
                token.IsRecovered,
                token.IntegerValue,
                token.RealValue,
                token.Start));
        }
    }

    private static ImportDiagnosticAggregator NewAggregator(out CollectingDiagnosticsSink sink)
    {
        sink = new CollectingDiagnosticsSink();
        return new ImportDiagnosticAggregator(new DiagnosticsReporter(sink), "test");
    }

    private static readonly DiagnosticCode s_ps3104 = DiagnosticCode.Parse("PS3104", CultureInfo.InvariantCulture);

    // ------------------------------------------------------------------ character classes (section 7.2.3)

    [TestMethod]
    public void CharacterClasses_AllByteValues_FollowTable1Of7_2_3()
    {
        // Table 1: NUL, HT, LF, FF, CR, SP are white space; ( ) < > [ ] { } / % are delimiters; everything else is regular.
        byte[] white = [0, 9, 10, 12, 13, 32];
        byte[] delimiters = [(byte)'(', (byte)')', (byte)'<', (byte)'>', (byte)'[', (byte)']', (byte)'{', (byte)'}', (byte)'/', (byte)'%'];

        for (int value = 0; value <= 255; value++)
        {
            byte b = (byte)value;
            bool isWhite = System.Array.IndexOf(white, b) >= 0;
            bool isDelimiter = System.Array.IndexOf(delimiters, b) >= 0;
            Assert.AreEqual(isWhite, PdfLexer.IsWhiteSpace(b), "white space " + value);
            Assert.AreEqual(isDelimiter, PdfLexer.IsDelimiter(b), "delimiter " + value);
            Assert.AreEqual(!isWhite && !isDelimiter, PdfLexer.IsRegular(b), "regular " + value);
        }

        Assert.AreEqual(6, white.Length);
        Assert.AreEqual(10, delimiters.Length);
    }

    [TestMethod]
    public void WhiteSpace_EachOfTheSixCharacters_SeparatesTokens()
    {
        List<Tok> tokens = LexAll("1\02\t3\n4\f5\r6 7");

        CollectionAssert.AreEqual(new long[] { 1, 2, 3, 4, 5, 6, 7 }, tokens.ConvertAll(static t => t.Integer));
        Assert.IsTrue(tokens.TrueForAll(static t => t.Kind == PdfTokenKind.Integer && !t.Recovered));
    }

    [TestMethod]
    public void Input_EmptyOrOnlyWhiteSpace_IsEndOfInputAgainAndAgain()
    {
        var empty = new PdfLexer(ReadOnlySpan<byte>.Empty);
        Assert.AreEqual(PdfTokenKind.EndOfInput, empty.Next().Kind);
        Assert.AreEqual(PdfTokenKind.EndOfInput, empty.Next().Kind);
        Assert.IsTrue(empty.IsAtEnd);

        byte[] blank = Bytes(" \t\r\n\f\0 ");
        var lexer = new PdfLexer(blank);
        PdfToken end = lexer.Next();
        Assert.AreEqual(PdfTokenKind.EndOfInput, end.Kind);
        Assert.AreEqual(blank.Length, end.Start);
        Assert.AreEqual(0, end.Length);
        Assert.AreEqual(PdfTokenKind.EndOfInput, lexer.Next().Kind);
        Assert.AreEqual(PdfTokenKind.EndOfInput, default(PdfToken).Kind);
    }

    // ------------------------------------------------------------------ delimiters

    [TestMethod]
    public void Delimiters_StructuralOnes_AreOneTokenEach()
    {
        List<Tok> tokens = LexAll("[]<<>>{}");

        PdfTokenKind[] expected =
        [
            PdfTokenKind.ArrayStart, PdfTokenKind.ArrayEnd, PdfTokenKind.DictionaryStart, PdfTokenKind.DictionaryEnd, PdfTokenKind.BraceOpen, PdfTokenKind.BraceClose,
        ];
        CollectionAssert.AreEqual(expected, tokens.ConvertAll(static t => t.Kind));
        string[] lexemes = ["[", "]", "<<", ">>", "{", "}"];
        CollectionAssert.AreEqual(lexemes, tokens.ConvertAll(static t => t.Lexeme));
        int[] starts = [0, 1, 2, 4, 6, 7];
        CollectionAssert.AreEqual(starts, tokens.ConvertAll(static t => t.Start));
    }

    [TestMethod]
    public void Delimiters_EndARegularRun_WithoutWhiteSpace()
    {
        List<Tok> tokens = LexAll("abc[def]ghi<</k/v>>jkl{mno}pqr(s)tuv");

        string[] expected = ["abc", "[", "def", "]", "ghi", "<<", "/k", "/v", ">>", "jkl", "{", "mno", "}", "pqr", "(s)", "tuv"];
        CollectionAssert.AreEqual(expected, tokens.ConvertAll(static t => t.Lexeme));
    }

    [TestMethod]
    public void Delimiters_DictionaryAroundNames_TokenizeAsInSection7_3_7()
    {
        List<Tok> tokens = LexAll("<</Type /Catalog/Pages 2 0 R>>");

        PdfTokenKind[] expected =
        [
            PdfTokenKind.DictionaryStart, PdfTokenKind.Name, PdfTokenKind.Name, PdfTokenKind.Name, PdfTokenKind.Integer, PdfTokenKind.Integer, PdfTokenKind.Keyword, PdfTokenKind.DictionaryEnd,
        ];
        CollectionAssert.AreEqual(expected, tokens.ConvertAll(static t => t.Kind));
        Assert.AreEqual("Type", tokens[1].Content);
        Assert.AreEqual("Catalog", tokens[2].Content);
        Assert.AreEqual("R", tokens[6].Lexeme);
        Assert.AreEqual(28, tokens[7].Start);
    }

    [TestMethod]
    public void Delimiters_StrayCloseParenthesisAndSingleGreaterThan_AreInvalidAndReported()
    {
        ImportDiagnosticAggregator diagnostics = NewAggregator(out _);

        List<Tok> tokens = LexAll("1 ) 2 > 3", diagnostics: diagnostics);

        CollectionAssert.AreEqual(
            new[] { PdfTokenKind.Integer, PdfTokenKind.Invalid, PdfTokenKind.Integer, PdfTokenKind.Invalid, PdfTokenKind.Integer },
            tokens.ConvertAll(static t => t.Kind));
        Assert.IsTrue(tokens[1].Recovered);
        Assert.AreEqual(")", tokens[1].Lexeme);
        Assert.AreEqual(">", tokens[3].Lexeme);
        Assert.AreEqual(2, diagnostics.GetCount(s_ps3104));
    }

    // ------------------------------------------------------------------ comments and end-of-line

    [TestMethod]
    public void Comments_EndAtCrLfOrCrLf_AreSkippedByDefault()
    {
        List<Tok> tokens = LexAll("1 % one\r2 % two\n3 % three\r\n4 %PDF-1.7\r\n5 % last, no end of line");

        CollectionAssert.AreEqual(new long[] { 1, 2, 3, 4, 5 }, tokens.ConvertAll(static t => t.Integer));
    }

    [TestMethod]
    public void Comments_AskedFor_AreTokensWithTheTextAfterThePercentSign()
    {
        List<Tok> tokens = LexAll("%PDF-1.7\r\n1 %x ( [ <<\r%%EOF", comments: true);

        CollectionAssert.AreEqual(
            new[] { PdfTokenKind.Comment, PdfTokenKind.Integer, PdfTokenKind.Comment, PdfTokenKind.Comment },
            tokens.ConvertAll(static t => t.Kind));
        Assert.AreEqual("%PDF-1.7", tokens[0].Lexeme);
        Assert.AreEqual("PDF-1.7", tokens[0].Content);
        Assert.AreEqual("x ( [ <<", tokens[2].Content);
        Assert.AreEqual("%EOF", tokens[3].Content);
    }

    [TestMethod]
    public void Comments_PercentInsideAStringOrAfterARegularRun_IsHandledByThatToken()
    {
        List<Tok> tokens = LexAll("(a%b) <25> abc%comment\n/N%c\n1");

        CollectionAssert.AreEqual(
            new[] { PdfTokenKind.LiteralString, PdfTokenKind.HexString, PdfTokenKind.Keyword, PdfTokenKind.Name, PdfTokenKind.Integer },
            tokens.ConvertAll(static t => t.Kind));
        Assert.AreEqual("a%b", tokens[0].Content);
        Assert.AreEqual("abc", tokens[2].Lexeme);
        Assert.AreEqual("N", tokens[3].Content);
    }

    [TestMethod]
    public void TrySkipEndOfLine_CrLfCrLfOrNone_SkipsOneMarker()
    {
        var crlf = new PdfLexer(Bytes("\r\n\nx"));
        Assert.IsTrue(crlf.TrySkipEndOfLine());
        Assert.AreEqual(2, crlf.Position);
        Assert.IsTrue(crlf.TrySkipEndOfLine());
        Assert.AreEqual(3, crlf.Position);
        Assert.IsFalse(crlf.TrySkipEndOfLine());
        Assert.AreEqual(3, crlf.Position);

        var cr = new PdfLexer(Bytes("\rx"));
        Assert.IsTrue(cr.TrySkipEndOfLine());
        Assert.AreEqual(1, cr.Position);

        var crAtEnd = new PdfLexer(Bytes("\r"));
        Assert.IsTrue(crAtEnd.TrySkipEndOfLine());
        Assert.AreEqual(1, crAtEnd.Position);
        Assert.IsFalse(crAtEnd.TrySkipEndOfLine());

        var space = new PdfLexer(Bytes(" \n"));
        Assert.IsFalse(space.TrySkipEndOfLine());
        Assert.AreEqual(0, space.Position);
    }

    // ------------------------------------------------------------------ numbers (section 7.3.3)

    [TestMethod]
    [DataRow("123", 123L)]
    [DataRow("43445", 43445L)]
    [DataRow("+17", 17L)]
    [DataRow("-98", -98L)]
    [DataRow("0", 0L)]
    [DataRow("-0", 0L)]
    [DataRow("007", 7L)]
    [DataRow("9223372036854775807", long.MaxValue)]
    [DataRow("-9223372036854775808", long.MinValue)]
    public void Integers_ConformingForms_ParseToLongWithoutRecovery(string text, long expected)
    {
        ImportDiagnosticAggregator diagnostics = NewAggregator(out _);

        List<Tok> tokens = LexAll(text, diagnostics: diagnostics);

        Assert.HasCount(1, tokens);
        Assert.AreEqual(PdfTokenKind.Integer, tokens[0].Kind);
        Assert.AreEqual(expected, tokens[0].Integer);
        Assert.AreEqual(text, tokens[0].Lexeme);
        Assert.IsFalse(tokens[0].Recovered);
        Assert.AreEqual(0, diagnostics.GetCount(s_ps3104));
    }

    [TestMethod]
    [DataRow("34.5", 34.5)]
    [DataRow("-3.62", -3.62)]
    [DataRow("+123.6", 123.6)]
    [DataRow("4.", 4.0)]
    [DataRow("-.002", -0.002)]
    [DataRow("0.0", 0.0)]
    [DataRow(".5", 0.5)]
    [DataRow("+.5", 0.5)]
    [DataRow("-5.", -5.0)]
    [DataRow("00012.50", 12.5)]
    [DataRow("0.1234567890123456789", 0.1234567890123456789)]
    public void Reals_ConformingForms_ParseToDoubleWithoutRecovery(string text, double expected)
    {
        ImportDiagnosticAggregator diagnostics = NewAggregator(out _);

        List<Tok> tokens = LexAll(text, diagnostics: diagnostics);

        Assert.HasCount(1, tokens);
        Assert.AreEqual(PdfTokenKind.Real, tokens[0].Kind);
        Assert.AreEqual(expected, tokens[0].Real);
        Assert.IsFalse(tokens[0].Recovered);
        Assert.AreEqual(0, diagnostics.GetCount(s_ps3104));
    }

    [TestMethod]
    public void Numbers_Token_CarriesAsDoubleAndIsNumber()
    {
        var lexer = new PdfLexer(Bytes("7 2.5 name"));

        PdfToken integer = lexer.Next();
        PdfToken real = lexer.Next();
        PdfToken keyword = lexer.Next();

        Assert.IsTrue(integer.IsNumber);
        Assert.AreEqual(7.0, integer.AsDouble);
        Assert.AreEqual(2.5, real.AsDouble);
        Assert.IsFalse(keyword.IsNumber);
        Assert.AreEqual(0.0, keyword.AsDouble);
    }

    [TestMethod]
    [DataRow("--5", true, -5L, 0.0)]
    [DataRow("---5", true, -5L, 0.0)]
    [DataRow("++5", true, 5L, 0.0)]
    [DataRow("+-5", true, 5L, 0.0)]
    [DataRow("-+5", true, -5L, 0.0)]
    [DataRow("--5.25", false, 0L, -5.25)]
    [DataRow("1e3", false, 0L, 1000.0)]
    [DataRow("1.5E-3", false, 0L, 0.0015)]
    [DataRow("2e+2", false, 0L, 200.0)]
    [DataRow("-4.5e1", false, 0L, -45.0)]
    [DataRow(".5e1", false, 0L, 5.0)]
    [DataRow("1E0", false, 0L, 1.0)]
    [DataRow("-", true, 0L, 0.0)]
    [DataRow("+", true, 0L, 0.0)]
    [DataRow(".", true, 0L, 0.0)]
    [DataRow("-.", true, 0L, 0.0)]
    [DataRow("--", true, 0L, 0.0)]
    [DataRow("9223372036854775808", false, 0L, 9223372036854775808.0)]
    [DataRow("-9223372036854775809", false, 0L, -9223372036854775808.0)]
    [DataRow("99999999999999999999", false, 0L, 1e20)]
    [DataRow("-1000000000000000000000000000000", false, 0L, -1e30)]
    [DataRow("1e999", false, 0L, double.MaxValue)]
    [DataRow("-1e999", false, 0L, -double.MaxValue)]
    public void Numbers_MalformedButTolerated_ReadAsOneTokenAndReportPs3104(string text, bool isInteger, long expectedInteger, double expectedReal)
    {
        ImportDiagnosticAggregator diagnostics = NewAggregator(out _);

        List<Tok> tokens = LexAll(text, diagnostics: diagnostics);

        Assert.HasCount(1, tokens);
        Assert.AreEqual(isInteger ? PdfTokenKind.Integer : PdfTokenKind.Real, tokens[0].Kind);
        Assert.AreEqual(expectedInteger, tokens[0].Integer);
        Assert.AreEqual(expectedReal, tokens[0].Real);
        Assert.IsTrue(tokens[0].Recovered);
        Assert.AreEqual(text, tokens[0].Lexeme);
        Assert.AreEqual(1, diagnostics.GetCount(s_ps3104));
    }

    [TestMethod]
    [DataRow("5-3", "5", "-3")]
    [DataRow("1.2.3", "1.2", ".3")]
    [DataRow("0.5Tf", "0.5", "Tf")]
    [DataRow("12abc", "12", "abc")]
    [DataRow("1e", "1", "e")]
    [DataRow("1e+", "1", "e+")]
    [DataRow("3x", "3", "x")]
    public void Numbers_FollowedByRegularCharacters_EndAtTheNumberAndReportOnce(string text, string first, string second)
    {
        ImportDiagnosticAggregator diagnostics = NewAggregator(out _);

        List<Tok> tokens = LexAll(text, diagnostics: diagnostics);

        Assert.HasCount(2, tokens);
        Assert.AreEqual(first, tokens[0].Lexeme);
        Assert.IsTrue(tokens[0].IsNumber);
        Assert.IsTrue(tokens[0].Recovered);
        Assert.AreEqual(second, tokens[1].Lexeme);
        Assert.AreEqual(first.Length, tokens[1].Start);
        Assert.IsFalse(tokens[1].Recovered);
        Assert.AreEqual(1, diagnostics.GetCount(s_ps3104));
    }

    [TestMethod]
    public void Numbers_TrailingGarbage_ExactValuesOfTheSplitTokens()
    {
        List<Tok> tokens = LexAll("5-3 1.2.3 0.5Tf");

        Assert.AreEqual(5L, tokens[0].Integer);
        Assert.AreEqual(-3L, tokens[1].Integer);
        Assert.IsFalse(tokens[1].Recovered);
        Assert.AreEqual(1.2, tokens[2].Real);
        Assert.AreEqual(0.3, tokens[3].Real, 1e-15);
        Assert.IsFalse(tokens[3].Recovered);
        Assert.AreEqual(0.5, tokens[4].Real);
        Assert.AreEqual(PdfTokenKind.Keyword, tokens[5].Kind);
        Assert.AreEqual("Tf", tokens[5].Lexeme);
        Assert.HasCount(6, tokens);
    }

    [TestMethod]
    public void Numbers_EachRecoveredToken_CountsOnceInAggregatorAndLexer()
    {
        ImportDiagnosticAggregator diagnostics = NewAggregator(out CollectingDiagnosticsSink sink);
        byte[] data = Bytes("--1 2 +3 1e2 .4 5. -7 9999999999999999999999 .");
        var lexer = new PdfLexer(data, diagnostics);

        while (lexer.Next().Kind != PdfTokenKind.EndOfInput)
        {
        }

        // Recovered: --1, 1e2, the 22-digit integer, the lone period.
        Assert.AreEqual(4, lexer.RecoveredCount);
        Assert.AreEqual(4, diagnostics.GetCount(s_ps3104));

        diagnostics.Complete();
        Assert.AreEqual(1, sink.Count);
        Diagnostic diagnostic = sink.Diagnostics[0];
        Assert.AreEqual("PS3104", diagnostic.Code.Value);
        Assert.AreEqual(4, diagnostic.Occurrences);
    }

    [TestMethod]
    public void Numbers_WithoutAnAggregator_AreStillCounted()
    {
        var lexer = new PdfLexer(Bytes("--1 2"));

        lexer.Next();
        lexer.Next();

        Assert.AreEqual(1, lexer.RecoveredCount);
    }

    [TestMethod]
    public void Numbers_UnderACommaCulture_StillUseThePeriod()
    {
        var comma = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        comma.NumberFormat.NumberDecimalSeparator = ",";
        comma.NumberFormat.NegativeSign = "~";
        CultureInfo saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = comma;

            List<Tok> tokens = LexAll("-1.5 2e2");

            Assert.AreEqual(-1.5, tokens[0].Real);
            Assert.AreEqual(200.0, tokens[1].Real);
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    // ------------------------------------------------------------------ keywords

    [TestMethod]
    public void Keywords_RunsOfRegularCharacters_AreKeywordsWithTheirBytes()
    {
        List<Tok> tokens = LexAll("obj endobj R true false null stream f* T* B* d0 ' \" BT ET Tj TJ q Q");

        string[] expected = ["obj", "endobj", "R", "true", "false", "null", "stream", "f*", "T*", "B*", "d0", "'", "\"", "BT", "ET", "Tj", "TJ", "q", "Q"];
        CollectionAssert.AreEqual(expected, tokens.ConvertAll(static t => t.Lexeme));
        Assert.IsTrue(tokens.TrueForAll(static t => t.Kind == PdfTokenKind.Keyword && !t.Recovered && t.Content == t.Lexeme));
    }

    [TestMethod]
    public void Keywords_NonAsciiBytes_AreRegularCharacters()
    {
        byte[] data = [0xE9, 0xFF, (byte)'x', (byte)' ', 0x80];

        var lexer = new PdfLexer(data);
        PdfToken first = lexer.Next();
        PdfToken second = lexer.Next();

        Assert.AreEqual(PdfTokenKind.Keyword, first.Kind);
        Assert.AreEqual(3, first.Length);
        Assert.AreEqual(PdfTokenKind.Keyword, second.Kind);
        Assert.AreEqual(1, second.Length);
    }

    [TestMethod]
    public void Keywords_PdfStreamHeader_IsRecognisedAtTheEolAfterIt()
    {
        byte[] data = Bytes("<</Length 5>>\r\nstream\r\nHello\r\nendstream");
        var lexer = new PdfLexer(data);
        PdfToken token;
        do
        {
            token = lexer.Next();
        }
        while (token.Kind != PdfTokenKind.Keyword);

        Assert.AreEqual("stream", Encoding.Latin1.GetString(lexer.GetLexeme(token)));
        Assert.IsTrue(lexer.TrySkipEndOfLine());
        Assert.AreEqual("Hello", Encoding.Latin1.GetString(data, lexer.Position, 5));
    }

    // ------------------------------------------------------------------ names, strings (extent only)

    [TestMethod]
    public void Names_Section7_3_5Examples_HaveTheirRawContent()
    {
        List<Tok> tokens = LexAll("/Name1 /ASomewhatLongerName /A;Name_With-Various***Characters? /1.2 /$$ /@pattern /.notdef /Lime#20Green /");

        string[] expected = ["Name1", "ASomewhatLongerName", "A;Name_With-Various***Characters?", "1.2", "$$", "@pattern", ".notdef", "Lime#20Green", string.Empty];
        CollectionAssert.AreEqual(expected, tokens.ConvertAll(static t => t.Content));
        Assert.IsTrue(tokens.TrueForAll(static t => t.Kind == PdfTokenKind.Name && !t.Recovered));
        Assert.AreEqual("/", tokens[8].Lexeme);
    }

    [TestMethod]
    public void Names_AdjacentOrBeforeDelimiters_EndAtTheNextSolidusOrDelimiter()
    {
        List<Tok> tokens = LexAll("/a/b/c[/d]/e<</f>>/g(x)/h<41>/i%x\n/j");

        string[] contents = ["a", "b", "c", "[", "d", "]", "e", "<<", "f", ">>", "g", "(x)", "h", "<41>", "i", "j"];
        CollectionAssert.AreEqual(contents, tokens.ConvertAll(static t => t.Kind is PdfTokenKind.Name ? t.Content : t.Lexeme));
        Assert.AreEqual(PdfTokenKind.LiteralString, tokens[11].Kind);
        Assert.AreEqual(PdfTokenKind.HexString, tokens[13].Kind);
    }

    [TestMethod]
    public void LiteralStrings_Section7_3_4_2Examples_HaveTheirRawContent()
    {
        List<Tok> tokens = LexAll("(This is a string) (Strings may contain newlines\nand such.) (Strings may contain balanced parentheses ( ) and special characters (*!&}^% and so on).) () (It has zero (0) length)");

        string[] expected =
        [
            "This is a string",
            "Strings may contain newlines\nand such.",
            "Strings may contain balanced parentheses ( ) and special characters (*!&}^% and so on).",
            string.Empty,
            "It has zero (0) length",
        ];
        CollectionAssert.AreEqual(expected, tokens.ConvertAll(static t => t.Content));
        Assert.IsTrue(tokens.TrueForAll(static t => t.Kind == PdfTokenKind.LiteralString && !t.Recovered));
        Assert.AreEqual("()", tokens[3].Lexeme);
    }

    [TestMethod]
    public void LiteralStrings_EscapedParenthesesAndBackslashes_DoNotChangeTheNesting()
    {
        List<Tok> tokens = LexAll("(a\\)b) (c\\(d) (e\\\\) (f\\\\\\)g) (h\\\ni)");

        string[] expected = [@"a\)b", @"c\(d", @"e\\", @"f\\\)g", "h\\\ni"];
        CollectionAssert.AreEqual(expected, tokens.ConvertAll(static t => t.Content));
        Assert.HasCount(5, tokens);
    }

    [TestMethod]
    public void LiteralStrings_NotClosed_RunToTheEndAndReportPs3104()
    {
        ImportDiagnosticAggregator diagnostics = NewAggregator(out _);

        List<Tok> tokens = LexAll("1 (abc (nested) def", diagnostics: diagnostics);

        Assert.HasCount(2, tokens);
        Assert.AreEqual(PdfTokenKind.LiteralString, tokens[1].Kind);
        Assert.IsTrue(tokens[1].Recovered);
        Assert.AreEqual("abc (nested) def", tokens[1].Content);
        Assert.AreEqual(1, diagnostics.GetCount(s_ps3104));
    }

    [TestMethod]
    [DataRow("(")]
    [DataRow("(\\")]
    [DataRow("(abc\\")]
    [DataRow("((")]
    [DataRow("(a)(")]
    public void LiteralStrings_TruncatedInput_NeverReadsPastTheEnd(string text)
    {
        byte[] data = Bytes(text);
        var lexer = new PdfLexer(data);

        PdfToken last = default;
        for (PdfToken token = lexer.Next(); token.Kind != PdfTokenKind.EndOfInput; token = lexer.Next())
        {
            Assert.IsTrue(token.Start + token.Length <= data.Length);
            Assert.IsTrue(token.ContentStart >= token.Start && token.ContentStart + token.ContentLength <= token.End);
            last = token;
        }

        Assert.IsTrue(last.IsRecovered);
        Assert.AreEqual(data.Length, last.End);
    }

    [TestMethod]
    public void HexStrings_WithWhiteSpaceAndOddDigits_KeepTheirRawContent()
    {
        List<Tok> tokens = LexAll("<4E6F 76 20> <> <  1 2 3 > <901FA>");

        CollectionAssert.AreEqual(new[] { "4E6F 76 20", string.Empty, "  1 2 3 ", "901FA" }, tokens.ConvertAll(static t => t.Content));
        Assert.IsTrue(tokens.TrueForAll(static t => t.Kind == PdfTokenKind.HexString && !t.Recovered));
        Assert.AreEqual("<>", tokens[1].Lexeme);
    }

    [TestMethod]
    public void HexStrings_NotClosed_RunToTheEndAndReportPs3104()
    {
        ImportDiagnosticAggregator diagnostics = NewAggregator(out _);

        List<Tok> tokens = LexAll("<4142 43", diagnostics: diagnostics);

        Assert.HasCount(1, tokens);
        Assert.AreEqual(PdfTokenKind.HexString, tokens[0].Kind);
        Assert.AreEqual("4142 43", tokens[0].Content);
        Assert.IsTrue(tokens[0].Recovered);
        Assert.AreEqual(1, diagnostics.GetCount(s_ps3104));

        List<Tok> lone = LexAll("<");
        Assert.HasCount(1, lone);
        Assert.AreEqual(string.Empty, lone[0].Content);
        Assert.IsTrue(lone[0].Recovered);
    }

    // ------------------------------------------------------------------ positions, peeking and seeking

    [TestMethod]
    public void Tokens_OfAnIndirectObject_HaveExactOffsets()
    {
        //                     0         1         2
        //                     0123456789012345678901234567
        List<Tok> tokens = LexAll("12 0 obj\n<< /K [1 2.5] >>\nendobj");

        (PdfTokenKind Kind, int Start, string Lexeme)[] expected =
        [
            (PdfTokenKind.Integer, 0, "12"),
            (PdfTokenKind.Integer, 3, "0"),
            (PdfTokenKind.Keyword, 5, "obj"),
            (PdfTokenKind.DictionaryStart, 9, "<<"),
            (PdfTokenKind.Name, 12, "/K"),
            (PdfTokenKind.ArrayStart, 15, "["),
            (PdfTokenKind.Integer, 16, "1"),
            (PdfTokenKind.Real, 18, "2.5"),
            (PdfTokenKind.ArrayEnd, 21, "]"),
            (PdfTokenKind.DictionaryEnd, 23, ">>"),
            (PdfTokenKind.Keyword, 26, "endobj"),
        ];
        Assert.HasCount(expected.Length, tokens);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i].Kind, tokens[i].Kind, "kind " + i);
            Assert.AreEqual(expected[i].Start, tokens[i].Start, "start " + i);
            Assert.AreEqual(expected[i].Lexeme, tokens[i].Lexeme, "lexeme " + i);
        }
    }

    [TestMethod]
    public void Peek_ReturnsTheNextTokenWithoutMovingOrReporting()
    {
        ImportDiagnosticAggregator diagnostics = NewAggregator(out _);
        var lexer = new PdfLexer(Bytes("  --8 x"), diagnostics);

        PdfToken peeked = lexer.Peek();
        PdfToken peekedAgain = lexer.Peek();

        Assert.AreEqual(0, lexer.Position);
        Assert.AreEqual(0, lexer.RecoveredCount);
        Assert.AreEqual(0, diagnostics.GetCount(s_ps3104));
        Assert.AreEqual(-8L, peeked.IntegerValue);
        Assert.AreEqual(peeked.Start, peekedAgain.Start);

        PdfToken read = lexer.Next();

        Assert.AreEqual(peeked.Start, read.Start);
        Assert.AreEqual(5, lexer.Position);
        Assert.AreEqual(1, diagnostics.GetCount(s_ps3104));
        Assert.AreEqual("x", Encoding.Latin1.GetString(lexer.GetLexeme(lexer.Next())));
    }

    [TestMethod]
    public void Seek_ToAnOffset_ContinuesThereAndRejectsOffsetsOutsideTheInput()
    {
        byte[] data = Bytes("1 2 3");
        var lexer = new PdfLexer(data);

        lexer.Seek(4);
        Assert.AreEqual(3L, lexer.Next().IntegerValue);
        lexer.Seek(data.Length);
        Assert.AreEqual(PdfTokenKind.EndOfInput, lexer.Next().Kind);
        lexer.Seek(0);
        Assert.AreEqual(1L, lexer.Next().IntegerValue);
        Assert.AreEqual(data.Length, lexer.Length);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PdfLexer(data).Seek(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PdfLexer(data).Seek(data.Length + 1));
    }

    // ------------------------------------------------------------------ robustness

    [TestMethod]
    public void Allocation_LexingEveryKindOfToken_AllocatesNothing()
    {
        byte[] data = Bytes("<</Type/Page/Contents 5 0 R/MediaBox[0 0 612.0 -792.5]/S(str(ing)\\))/H<4142>>> 1e3 --4 BT /F1 12 Tf (x) Tj ET % comment\n{ } ) 99999999999999999999 ");
        LexUntilEnd(data);

        // The runtime itself may allocate once on this thread while it replaces the code of the loop; what the lexer allocates is there in every attempt.
        int count = 0;
        long allocated = long.MaxValue;
        for (int attempt = 0; attempt < 5 && allocated != 0; attempt++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int round = 0; round < 200; round++)
            {
                count += LexUntilEnd(data);
            }

            allocated = Math.Min(allocated, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.IsTrue(count > 0);
        Assert.AreEqual(0, allocated, "The lexer must not allocate per token.");
    }

    private static int LexUntilEnd(byte[] data)
    {
        var lexer = new PdfLexer(data);
        int count = 0;
        while (lexer.Next().Kind != PdfTokenKind.EndOfInput)
        {
            count++;
        }

        return count;
    }

    [TestMethod]
    public void DamagedInput_RandomBytes_AlwaysTerminateInsideTheInput()
    {
        var random = new Random(31_02_01);
        byte[] alphabet = Bytes("()<>[]{}/%\\+-.0123456789eE abcRfT*\r\n\0\f#'\"");
        for (int round = 0; round < 300; round++)
        {
            byte[] data = new byte[random.Next(0, 200)];
            for (int i = 0; i < data.Length; i++)
            {
                data[i] = round % 3 == 0 ? (byte)random.Next(256) : alphabet[random.Next(alphabet.Length)];
            }

            AssertWellFormed(data, comments: round % 2 == 0);
        }
    }

    [TestMethod]
    public void DamagedInput_EveryPrefixOfADocument_Terminates()
    {
        byte[] data = Bytes("%PDF-1.7\n1 0 obj\n<</Type/Catalog/K[1 -2.5e1 (a(b)\\)c) <4a4B>]/N/A#20B>>\nendobj\nxref\n0 1\n0000000000 65535 f \ntrailer\n<</Size 1>>\nstartxref\n9\n%%EOF");
        for (int length = 0; length <= data.Length; length++)
        {
            AssertWellFormed(data.AsSpan(0, length).ToArray(), comments: true);
        }
    }

    private static void AssertWellFormed(byte[] data, bool comments)
    {
        var lexer = new PdfLexer(data, emitComments: comments);
        int previousEnd = 0;
        int steps = 0;
        while (true)
        {
            PdfToken token = lexer.Next();
            if (token.Kind == PdfTokenKind.EndOfInput)
            {
                Assert.AreEqual(data.Length, lexer.Position);
                return;
            }

            Assert.IsTrue(token.Length > 0, "A token consumes at least one byte.");
            Assert.IsTrue(token.Start >= previousEnd, "Tokens do not overlap.");
            Assert.IsTrue(token.End <= data.Length, "A token ends inside the input.");
            Assert.IsTrue(token.ContentStart >= token.Start && token.ContentStart + token.ContentLength <= token.End, "The content lies inside the token.");
            Assert.AreEqual(token.End, lexer.Position);
            previousEnd = token.End;
            Assert.IsTrue(++steps <= data.Length, "More tokens than bytes.");
        }
    }
}

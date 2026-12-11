// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Text;
using PowerSharp.Equations;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Equations.Latex;

/// <summary>
/// Tests of the LaTeX parser core (T19.06.01, FR-MTH-110, FR-MTH-231): the grammar of chapter 19 section 6.3 with groups, commands with
/// optional and required arguments, scripts, environments, delimited groups and text, source positions, the error model and the limits.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-110")]
[Requirement("FR-MTH-231")]
public sealed class LatexParserCoreTests
{
    private static readonly string[] s_coveredItems = ["x", "+", @"\frac{a}{bc}_1", @"\sqrt[3]{y}"];

    private static string Parse(string latex)
    {
        return LatexParser.Parse(latex).ToString();
    }

    private static MathParseException Fails(string latex, bool allowUnknown = false)
    {
        return Assert.Throws<MathParseException>(() => LatexParser.Parse(latex, allowUnknown));
    }

    // ---- Groups, characters and symbols ----

    [TestMethod]
    [DataRow("", "")]
    [DataRow("a+b", "a + b")]
    [DataRow("  a   %comment\n b ", "a b")]
    [DataRow("{a{b}}", "{a {b}}")]
    [DataRow("{}", "{}")]
    [DataRow("[a,b)", "[ a , b )")]
    [DataRow(@"\alpha\leq\beta", @"\alpha \leq \beta")]
    [DataRow(@"\{x\}", @"\{ x \}")]
    [DataRow("x~y", "x ~ y")]
    [DataRow("é∑𝑥", "é ∑ 𝑥")]
    public void Formulas_ParseToTheirCanonicalForm(string latex, string expected)
    {
        Assert.AreEqual(expected, Parse(latex));
    }

    [TestMethod]
    public void Symbol_IsResolvedFromTheSymbolTable()
    {
        var alpha = (LatexCommand)LatexParser.Parse(@"\alpha").Items[0];

        Assert.AreEqual(LatexCommandKind.Symbol, alpha.Kind);
        Assert.AreEqual(0x03B1, alpha.CodePoint);
        Assert.AreEqual("alpha", alpha.Name);
        Assert.IsEmpty(alpha.Arguments);
    }

    [TestMethod]
    public void SurrogatePair_IsOneCharacterOfLengthTwo()
    {
        var character = (LatexCharacter)LatexParser.Parse("a𝑥").Items[1];

        Assert.AreEqual(0x1D465, character.CodePoint);
        Assert.AreEqual(1, character.Start);
        Assert.AreEqual(2, character.Length);
    }

    [TestMethod]
    public void ControlSpace_IsAKnownCommand()
    {
        var space = (LatexCommand)LatexParser.Parse(@"a\ b").Items[1];

        Assert.AreEqual(" ", space.Name);
        Assert.AreEqual(LatexCommandKind.Command, space.Kind);
    }

    // ---- Commands and arguments ----

    [TestMethod]
    [DataRow(@"\frac{a}{b}", @"\frac{a}{b}")]
    [DataRow(@"\frac12", @"\frac{1}{2}")]
    [DataRow(@"\frac 1 2", @"\frac{1}{2}")]
    [DataRow(@"\frac\alpha\beta", @"\frac{\alpha}{\beta}")]
    [DataRow(@"\frac{\frac{a}{b}}{c}", @"\frac{\frac{a}{b}}{c}")]
    [DataRow(@"\sqrt{x}", @"\sqrt{x}")]
    [DataRow(@"\sqrt[n]{x}", @"\sqrt[n]{x}")]
    [DataRow(@"\sqrt [3] x", @"\sqrt[3]{x}")]
    [DataRow(@"\sqrt[{]}]{x}", @"\sqrt[{]}]{x}")]
    [DataRow(@"\sqrt[\sqrt[a]{b}]{c}", @"\sqrt[\sqrt[a]{b}]{c}")]
    [DataRow(@"\xrightarrow[below]{above}", @"\xrightarrow[b e l o w]{a b o v e}")]
    [DataRow(@"\cfrac[l]{1}{2}", "\\cfrac\"l\"{1}{2}")]
    [DataRow(@"\genfrac{}{}{0pt}{}{a}{b}", "\\genfrac{}{}\"0pt\"\"\"{a}{b}")]
    [DataRow(@"\color{red}x", "\\color\"red\" x")]
    [DataRow(@"\textcolor[HTML]{FF0000}{x}", "\\textcolor\"HTML\"\"FF0000\"{x}")]
    [DataRow(@"\mathbb R", @"\mathbb{R}")]
    [DataRow(@"\sin x", @"\sin x")]
    [DataRow(@"\left(\big(\right)", @"(\left( {\big(} \right))")]
    [DataRow(@"a\not=b", @"a \not= b")]
    [DataRow(@"a\not\in B", @"a \not\in B")]
    [DataRow(@"\hat{a}\overbrace{x}^{n}", @"\hat{a} (script \overbrace{x} ^{n})")]
    public void Commands_ReadTheArgumentsOfTheirSignature(string latex, string expected)
    {
        Assert.AreEqual(expected, Parse(latex));
    }

    [TestMethod]
    public void BracedAndSingleTokenArguments_AreDistinguished()
    {
        var frac = (LatexCommand)LatexParser.Parse(@"\frac{a}b").Items[0];

        Assert.AreEqual(LatexGroupKind.Braced, ((LatexGroup)frac.Arguments[0]!).Kind);
        Assert.AreEqual(LatexGroupKind.Implicit, ((LatexGroup)frac.Arguments[1]!).Kind);
    }

    [TestMethod]
    public void AbsentOptionalArgument_IsNull()
    {
        var sqrt = (LatexCommand)LatexParser.Parse(@"\sqrt{x}").Items[0];

        Assert.HasCount(2, sqrt.Arguments);
        Assert.IsNull(sqrt.Arguments[0]);
        Assert.IsNotNull(sqrt.Arguments[1]);
    }

    [TestMethod]
    public void Star_BelongsOnlyToCommandsThatTakeIt()
    {
        var operatorName = (LatexCommand)LatexParser.Parse(@"\operatorname*{argmax}").Items[0];
        Assert.IsTrue(operatorName.IsStarred);
        Assert.AreEqual(@"\operatorname*{a r g m a x}", operatorName.ToString());

        Assert.AreEqual(@"\alpha *", Parse(@"\alpha*"));
    }

    [TestMethod]
    public void BracketAfterACommandWithoutOptionalArgument_IsAnOrdinaryCharacter()
    {
        Assert.AreEqual(@"\frac{a}{b} [ c ]", Parse(@"\frac{a}{b}[c]"));
    }

    [TestMethod]
    [DataRow(@"\frac{a}", @"an argument of \frac", "end of input")]
    [DataRow(@"\frac{a}}", @"an argument of \frac", "'}'")]
    [DataRow(@"\sqrt[n{x}", "']'", "end of input")]
    [DataRow(@"\color red", @"'{' after \color", "'r'")]
    [DataRow(@"\left\frac", @"a delimiter or symbol after \left", @"\frac")]
    [DataRow(@"\left{", @"a delimiter or symbol after \left", "'{'")]
    public void MissingArgument_FailsWithWhatWasExpected(string latex, string expected, string found)
    {
        MathParseException error = Fails(latex);

        Assert.AreEqual(LatexErrorCodes.Syntax, error.Code);
        Assert.AreEqual(expected, error.Expected);
        Assert.AreEqual(found, error.Found);
    }

    // ---- Scripts and primes ----

    [TestMethod]
    [DataRow("x_i^2", "(script x _{i} ^{2})")]
    [DataRow("x^2_i", "(script x _{i} ^{2})")]
    [DataRow("x^{a+b}", "(script x ^{a + b})")]
    [DataRow("x^12", "(script x ^{1}) 2")]
    [DataRow(@"x^\alpha", @"(script x ^{\alpha})")]
    [DataRow(@"x^\frac12", @"(script x ^{\frac{1}{2}})")]
    [DataRow("f'", "(script f ')")]
    [DataRow("f'''(x)", "(script f ''') ( x )")]
    [DataRow("f'^2", "(script f ' ^{2})")]
    [DataRow("x_1'", "(script x ' _{1})")]
    [DataRow("^2", "(script () ^{2})")]
    [DataRow("{}_a^b x", "(script {} _{a} ^{b}) x")]
    [DataRow(@"\sum\limits_{i=1}^{n} i", @"(script \sum \limits _{i = 1} ^{n}) i")]
    [DataRow(@"\int\nolimits_0^1", @"(script \int \nolimits _{0} ^{1})")]
    [DataRow(@"\sum\displaylimits", @"(script \sum \displaylimits)")]
    [DataRow("x^{y^{z}}", "(script x ^{(script y ^{z})})")]
    public void Scripts_AttachToTheirBase(string latex, string expected)
    {
        Assert.AreEqual(expected, Parse(latex));
    }

    [TestMethod]
    [DataRow("x^a^b", "double superscript")]
    [DataRow("x_a_b", "double subscript")]
    [DataRow("x^2'", "double superscript")]
    [DataRow("x'_1'", "double superscript")]
    [DataRow(@"\limits_a", "must follow an operator")]
    public void ScriptMisuse_FailsAtTheOffendingToken(string latex, string reason)
    {
        MathParseException error = Fails(latex);

        Assert.AreEqual(LatexErrorCodes.Syntax, error.Code);
        Assert.Contains(reason, error.Message);
    }

    [TestMethod]
    [DataRow("x^")]
    [DataRow("x^}")]
    [DataRow("x_&")]
    [DataRow(@"x^\\")]
    [DataRow(@"x^\end{matrix}")]
    public void ScriptWithoutArgument_Fails(string latex)
    {
        MathParseException error = Fails(latex);

        Assert.AreEqual(LatexErrorCodes.Syntax, error.Code);
        Assert.IsNotNull(error.Expected);
        Assert.Contains("script", error.Expected);
    }

    // ---- \left … \middle … \right ----

    [TestMethod]
    [DataRow(@"\left( a \right)", @"(\left( {a} \right))")]
    [DataRow(@"\left. a \middle| b \right\}", @"(\left. {a} \middle| {b} \right\})")]
    [DataRow(@"\left\langle\right\rangle", @"(\left\langle {} \right\rangle)")]
    [DataRow(@"\left[ \left( x \right) \right]", @"(\left[ {(\left( {x} \right))} \right])")]
    public void Delimited_CollectsPartsAndMiddles(string latex, string expected)
    {
        Assert.AreEqual(expected, Parse(latex));
    }

    [TestMethod]
    [DataRow(@"\left( a", @"\right", "end of input")]
    [DataRow(@"\left( a }", @"\right", "'}'")]
    [DataRow(@"{\left( a }", @"\right", "'}'")]
    public void UnclosedLeft_Fails(string latex, string expected, string found)
    {
        MathParseException error = Fails(latex);

        Assert.AreEqual(expected, error.Expected);
        Assert.AreEqual(found, error.Found);
    }

    [TestMethod]
    [DataRow(@"a \right)", @"no \left")]
    [DataRow(@"a \middle|", @"between \left and \right")]
    [DataRow(@"a \end{matrix}", @"no \begin")]
    [DataRow("a } b", "no '{'")]
    [DataRow("a & b", "only allowed in an environment")]
    [DataRow(@"a \\ b", "only allowed in an environment")]
    [DataRow("$x$", "inside text")]
    [DataRow("#1", "macro parameter")]
    public void StrayToken_FailsWithItsReason(string latex, string reason)
    {
        MathParseException error = Fails(latex);

        Assert.AreEqual(LatexErrorCodes.Syntax, error.Code);
        Assert.Contains(reason, error.Message);
    }

    // ---- Environments ----

    [TestMethod]
    [DataRow(@"\begin{matrix}a&b\\c&d\end{matrix}", @"(\begin{matrix} (row {a} {b}) (row {c} {d}))")]
    [DataRow(@"\begin{pmatrix} a & b \\ c & d \\ \end{pmatrix}", @"(\begin{pmatrix} (row {a} {b}) (row {c} {d}))")]
    [DataRow(@"\begin{matrix}\end{matrix}", @"(\begin{matrix} (row {}))")]
    [DataRow(@"\begin{matrix}&\end{matrix}", @"(\begin{matrix} (row {} {}))")]
    [DataRow(@"\begin{array}{c|l} 1 & 2 \end{array}", "(\\begin{array}{\"c|l\"} (row {1} {2}))")]
    [DataRow(@"\begin{aligned}[t] x &= 1 \end{aligned}", "(\\begin{aligned}[\"t\"] (row {x} {= 1}))")]
    [DataRow(@"\begin{align*} a \\[2pt] b \end{align*}", @"(\begin{align*} (row {a}) (row {b}))")]
    [DataRow(@"\begin{matrix} a \\ [b] \end{matrix}", @"(\begin{matrix} (row {a}) (row {[ b ]}))")]
    [DataRow(@"\begin{cases} 1 & x>0 \\ 0 & \text{else} \end{cases}", @"(\begin{cases} (row {1} {x > 0}) (row {0} {\text(""else"")}))")]
    [DataRow(@"\left( \begin{matrix} a \end{matrix} \right)", @"(\left( {(\begin{matrix} (row {a}))} \right))")]
    public void Environments_ParseRowsAndCells(string latex, string expected)
    {
        Assert.AreEqual(expected, Parse(latex));
    }

    [TestMethod]
    public void Environment_RecordsNameAndPositions()
    {
        string latex = @"x=\begin{bmatrix}1&2\end{bmatrix}";
        var environment = (LatexEnvironment)LatexParser.Parse(latex).Items[2];

        Assert.AreEqual("bmatrix", environment.Name);
        Assert.AreEqual(2, environment.Start);
        Assert.AreEqual(latex.Length - 2, environment.Length);
        Assert.HasCount(1, environment.Rows);
        Assert.AreEqual(latex.IndexOf('2', StringComparison.Ordinal), environment.Rows[0][1].Start);
    }

    [TestMethod]
    public void MismatchedEnd_FailsNamingBothEnvironments()
    {
        MathParseException error = Fails(@"\begin{pmatrix} a \end{bmatrix}");

        Assert.AreEqual(LatexErrorCodes.Syntax, error.Code);
        Assert.AreEqual(@"\end{pmatrix}", error.Expected);
        Assert.AreEqual(@"\end{bmatrix}", error.Found);
        Assert.AreEqual(18, error.Position);
        Assert.AreEqual(13, error.Length);
    }

    [TestMethod]
    [DataRow(@"\begin{matrix} a", @"\end{matrix}", "end of input")]
    [DataRow(@"\begin{matrix} a }", @"\end{matrix}", "'}'")]
    [DataRow(@"\begin{matrix} \left( a & b \right) \end{matrix}", @"\right", "'&'")]
    [DataRow(@"\begin{matrix} {a & b} \end{matrix}", "'}'", "'&'")]
    [DataRow(@"\begin{array} a \end{array}", @"'{' after \begin{array}", "'a'")]
    [DataRow(@"\begin a", @"'{' after \begin", "'a'")]
    public void BrokenEnvironment_Fails(string latex, string expected, string found)
    {
        MathParseException error = Fails(latex);

        Assert.AreEqual(LatexErrorCodes.Syntax, error.Code);
        Assert.AreEqual(expected, error.Expected);
        Assert.AreEqual(found, error.Found);
    }

    [TestMethod]
    [DataRow(@"\begin{tabular}{c} a \end{tabular}", "tabular")]
    [DataRow(@"\begin{gather*} a \end{gather*}", "gather*")]
    public void UnknownEnvironment_FailsWithPsa1902AtItsName(string latex, string name)
    {
        MathParseException error = Fails(latex);

        Assert.AreEqual(LatexErrorCodes.Unsupported, error.Code);
        Assert.AreEqual(7, error.Position);
        Assert.AreEqual(name.Length, error.Length);
    }

    [TestMethod]
    [DataRow(@"\begin{} a \end{}")]
    [DataRow(@"\begin{mat rix} a \end{mat rix}")]
    [DataRow(@"\begin{*} a \end{*}")]
    public void InvalidEnvironmentName_Fails(string latex)
    {
        Assert.AreEqual(LatexErrorCodes.Syntax, Fails(latex).Code);
    }

    // ---- Text ----

    [TestMethod]
    [DataRow(@"\text{if }x", "\\text(\"if \") x")]
    [DataRow(@"\text{a   b\quad}", null)]
    [DataRow(@"\text{a   b}", "\\text(\"a b\")")]
    [DataRow(@"\text{a%c" + "\n" + "   b}", "\\text(\"ab\")")]
    [DataRow(@"\text{if $x>0$, so}", "\\text(\"if \" {x > 0} \", so\")")]
    [DataRow(@"\text{\{\}\$\&\#\_\%}", "\\text(\"{}$&#_%\")")]
    [DataRow(@"\text{\textbackslash{} \textasciicircum{}\^{}\~{}}", "\\text(\"\\ ^^~\")")]
    [DataRow(@"\text{a~b}", "\\text(\"a\u00A0b\")")]
    [DataRow(@"\text{a {b} c}", "\\text(\"a \" \"b\" \" c\")")]
    [DataRow(@"\text{a \textbf{b} c}", "\\text(\"a \" \\textbf(\"b\") \" c\")")]
    [DataRow(@"\text x", "\\text(\"x\")")]
    [DataRow(@"\mbox{}", @"\mbox()")]
    [DataRow(@"\fbox{box}", "\\fbox(\"box\")")]
    public void Text_IsReadInTextMode(string latex, string? expected)
    {
        if (expected is null)
        {
            // \quad is not a text command: it is unknown in text.
            Assert.AreEqual(LatexErrorCodes.Unsupported, Fails(latex).Code);
            return;
        }

        Assert.AreEqual(expected, Parse(latex));
    }

    [TestMethod]
    public void TextSpan_KnowsItsSource()
    {
        var text = (LatexCommand)LatexParser.Parse(@"\text{ab}").Items[0];
        var argument = (LatexText)text.Arguments[0]!;
        var span = (LatexTextSpan)argument.Parts[0];

        Assert.AreEqual(5, argument.Start);
        Assert.AreEqual(4, argument.Length);
        Assert.AreEqual(6, span.Start);
        Assert.AreEqual(2, span.Length);
        Assert.AreEqual(9, text.Length);
    }

    [TestMethod]
    [DataRow(@"\text{a^b}")]
    [DataRow(@"\text{a_b}")]
    [DataRow(@"\text{a&b}")]
    [DataRow(@"\text{a#b}")]
    public void MathCharacterInText_Fails(string latex)
    {
        MathParseException error = Fails(latex);

        Assert.AreEqual(LatexErrorCodes.Syntax, error.Code, latex);
        Assert.AreEqual(7, error.Position);
        Assert.AreEqual(1, error.Length);
    }

    [TestMethod]
    [DataRow(@"\text{abc", "'}'")]
    [DataRow(@"\text{a $x}", "'$'")]
    [DataRow(@"\text{a \textbf b}", @"'{' after \textbf")]
    public void UnclosedText_Fails(string latex, string expected)
    {
        MathParseException error = Fails(latex);

        Assert.AreEqual(LatexErrorCodes.Syntax, error.Code);
        Assert.AreEqual(expected, error.Expected);
    }

    // ---- Unknown commands and macro definitions (FR-MTH-112, FR-MTH-231) ----

    [TestMethod]
    public void UnknownCommand_FailsWithPsa1902AtItsPosition()
    {
        MathParseException error = Fails(@"a + \fraq{1}{2}");

        Assert.AreEqual(LatexErrorCodes.Unsupported, error.Code);
        Assert.AreEqual(4, error.Position);
        Assert.AreEqual(5, error.Length);
        Assert.AreEqual(@"\fraq", error.Found);
        Assert.IsNull(error.Expected);

        // The suggestions are tested in LatexErrorTests; the nearest supported command of \fraq is \frac.
        Assert.AreEqual(@"\frac", error.Suggestions[0]);
    }

    [TestMethod]
    public void UnknownCommand_WithTheOption_IsKeptWithoutArguments()
    {
        LatexGroup formula = LatexParser.Parse(@"\fraq{1}{2}", allowUnknownCommandsAsText: true);

        Assert.AreEqual(@"\fraq? {1} {2}", formula.ToString());
        var command = (LatexCommand)formula.Items[0];
        Assert.AreEqual(LatexCommandKind.Unknown, command.Kind);
        Assert.AreEqual("fraq", command.Name);
        Assert.AreEqual(5, command.Length);
    }

    [TestMethod]
    public void UnknownCommandInText_WithTheOption_BecomesItsSource()
    {
        Assert.AreEqual(LatexErrorCodes.Unsupported, Fails(@"\text{a \foo b}").Code);
        Assert.AreEqual("\\text(\"a \\foo b\")", LatexParser.Parse(@"\text{a \foo b}", allowUnknownCommandsAsText: true).ToString());
    }

    [TestMethod]
    [DataRow(@"\def\x{1}")]
    [DataRow(@"\newcommand{\x}{1}")]
    [DataRow(@"\renewcommand\x{1}")]
    [DataRow(@"\let\x=\y")]
    [DataRow(@"\gdef\x{1}")]
    [DataRow(@"\DeclareMathOperator{\x}{x}")]
    [DataRow(@"a^{\providecommand\x{1}}")]
    public void MacroDefinition_IsAlwaysRefusedWithPsa1902(string latex)
    {
        foreach (bool allowUnknown in (bool[])[false, true])
        {
            MathParseException error = Fails(latex, allowUnknown);

            Assert.AreEqual(LatexErrorCodes.Unsupported, error.Code, latex);
            Assert.Contains("macro definitions are not supported", error.Message);
            Assert.AreEqual(latex.IndexOf('\\', StringComparison.Ordinal), error.Position);
        }
    }

    // ---- Positions ----

    [TestMethod]
    public void Nodes_CoverTheirSource()
    {
        string latex = @"x + \frac{a}{bc}_1 \sqrt[3]{y}";
        LatexGroup formula = LatexParser.Parse(latex);

        Assert.AreEqual(0, formula.Start);
        Assert.AreEqual(latex.Length, formula.Length);
        string[] covered = [.. formula.Items.Select(item => latex.Substring(item.Start, item.Length))];
        CollectionAssert.AreEqual(s_coveredItems, covered);

        var scripts = (LatexScripts)formula.Items[2];
        var frac = (LatexCommand)scripts.Base!;
        Assert.AreEqual(@"\frac{a}{bc}", latex.Substring(frac.Start, frac.Length));
        var denominator = (LatexGroup)frac.Arguments[1]!;
        Assert.AreEqual("{bc}", latex.Substring(denominator.Start, denominator.Length));
        Assert.AreEqual("1", latex.Substring(scripts.Subscript!.Start, scripts.Subscript.Length));

        var sqrt = (LatexCommand)formula.Items[3];
        var degree = (LatexGroup)sqrt.Arguments[0]!;
        Assert.AreEqual("[3]", latex.Substring(degree.Start, degree.Length));
    }

    [TestMethod]
    public void Delimited_CoversItsSource()
    {
        string latex = @"a\left( b \middle/ c \right]d";
        var delimited = (LatexDelimited)LatexParser.Parse(latex).Items[1];

        Assert.AreEqual(@"\left( b \middle/ c \right]", latex.Substring(delimited.Start, delimited.Length));
        Assert.AreEqual("b", latex.Substring(delimited.Parts[0].Start, delimited.Parts[0].Length));
    }

    [TestMethod]
    public void Error_CarriesLineAndColumn()
    {
        MathParseException error = Fails("a\r\nb\n  c }");

        Assert.AreEqual(9, error.Position);
        Assert.IsNotNull(error.Location);
        Assert.AreEqual(3, error.Location.Line);
        Assert.AreEqual(5, error.Location.Column);
        Assert.Contains("offset 9 (line 3, column 5)", error.Message);
    }

    [TestMethod]
    public void UnclosedGroup_FailsAtTheEndOfTheInput()
    {
        MathParseException error = Fails("{a");

        Assert.AreEqual(2, error.Position);
        Assert.AreEqual(0, error.Length);
        Assert.AreEqual("'}'", error.Expected);
        Assert.AreEqual("end of input", error.Found);
        Assert.Contains("offset 0", error.Message);
    }

    [TestMethod]
    public void ErrorMessage_IsOneLineAndSanitizesTheInput()
    {
        string name = new('q', 200);
        MathParseException error = Fails("\\" + name);

        Assert.DoesNotContain("\n", error.Message);
        Assert.IsLessThanOrEqualTo(MessageText.MaxValueLength + 1, error.Found.Length);
        Assert.EndsWith(MessageText.Ellipsis, error.Found);
        Assert.AreEqual(201, error.Length);
    }

    [TestMethod]
    public void Failure_IsReportedBeforeItIsThrown()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);

        MathParseException error = Assert.Throws<MathParseException>(() => LatexParser.Parse("x^a^b", reporter: reporter));

        Diagnostic diagnostic = sink.Diagnostics.Single();
        Assert.AreEqual(error.Code, diagnostic.Code);
        Assert.AreEqual(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.AreEqual(error.Message, diagnostic.Message);
        Assert.AreEqual(error.Location, diagnostic.Location);
    }

    // ---- Limits (FR-MTH-231) ----

    [TestMethod]
    public void NestingAtTheLimit_Parses()
    {
        string latex = new string('{', 64) + "x" + new string('}', 64);

        Assert.AreEqual(latex, Parse(latex));
    }

    [TestMethod]
    [DataRow("{", "}")]
    [DataRow(@"\sqrt{", "}")]
    [DataRow("x^{", "}")]
    [DataRow(@"\left(", @"\right)")]
    [DataRow(@"\begin{matrix}", @"\end{matrix}")]
    [DataRow(@"\text{", "}")]
    [DataRow(@"\text{$", "$}")]
    [DataRow(@"\sqrt[", "]{x}")]
    public void NestingBeyondTheLimit_FailsWithPsa1906(string open, string close)
    {
        var builder = new StringBuilder();
        for (int i = 0; i < 65; i++)
        {
            builder.Append(open);
        }

        builder.Append('x');
        for (int i = 0; i < 65; i++)
        {
            builder.Append(close);
        }

        MathParseException error = Fails(builder.ToString());

        Assert.AreEqual(LatexErrorCodes.Limit, error.Code);
        Assert.Contains("Math.MaxNestingDepth", error.Message);
    }

    [TestMethod]
    [DataRow("{")]
    [DataRow(@"\sqrt")]
    [DataRow("x^{")]
    [DataRow(@"\left(")]
    [DataRow(@"\text{\text{")]
    [DataRow(@"\frac{")]
    public void HostileNesting_FailsCleanlyWithoutExhaustingTheStack(string open)
    {
        var builder = new StringBuilder();
        while (builder.Length + open.Length < LatexParser.DefaultMaxLength)
        {
            builder.Append(open);
        }

        builder.Append('x');
        MathParseException error = Fails(builder.ToString());

        Assert.AreEqual(LatexErrorCodes.Limit, error.Code);
    }

    [TestMethod]
    public void HundredThousandNestedBraces_FailAtTheNestingLimit()
    {
        string latex = new string('{', 100_000) + new string('}', 100_000);

        MathParseException error = Assert.Throws<MathParseException>(() => LatexParser.Parse(latex, maxLength: latex.Length));

        Assert.AreEqual(LatexErrorCodes.Limit, error.Code);
        Assert.AreEqual(64, error.Position);
    }

    [TestMethod]
    public void InputLongerThanTheLimit_FailsWithPsa1906BeforeItIsRead()
    {
        string latex = new string('}', LatexParser.DefaultMaxLength + 1);

        MathParseException error = Fails(latex);

        Assert.AreEqual(LatexErrorCodes.Limit, error.Code);
        Assert.AreEqual(LatexParser.DefaultMaxLength, error.Position);
        Assert.Contains("Math.MaxLatexLength", error.Message);
        Assert.AreEqual(LatexErrorCodes.Limit, Assert.Throws<MathParseException>(() => LatexParser.Parse("abcd", maxLength: 3)).Code);
    }

    [TestMethod]
    public void InputAtTheLimit_ParsesInLinearTime()
    {
        // A maximal formula of every construct; a quadratic parser would take minutes on it.
        string unit = @"\frac{a_{i}^{2}}{\sqrt[3]{\left( x \middle| y \right)}} + \text{ab $c$} \begin{matrix} 1 & 2 \\ 3 & 4 \end{matrix} % c" + "\n";
        var builder = new StringBuilder();
        while (builder.Length + unit.Length <= LatexParser.DefaultMaxLength)
        {
            builder.Append(unit);
        }

        string latex = builder.ToString();
        var watch = Stopwatch.StartNew();
        LatexGroup formula = LatexParser.Parse(latex);
        watch.Stop();

        Assert.AreEqual(latex.Length / unit.Length * 4, formula.Items.Count);
        Assert.IsLessThan(5_000L, watch.ElapsedMilliseconds, "The parse took " + watch.ElapsedMilliseconds + " ms.");
    }

    [TestMethod]
    public void LongRunsOfSpaceCommentsAndScripts_ParseInLinearTime()
    {
        string spaces = new string(' ', 30_000) + "x" + string.Concat(Enumerable.Repeat("%\n", 15_000)) + "y";
        Assert.AreEqual("x y", Parse(spaces));

        string primes = "f" + new string('\'', 60_000);
        var scripts = (LatexScripts)LatexParser.Parse(primes).Items[0];
        Assert.AreEqual(60_000, scripts.Primes);

        string flat = string.Concat(Enumerable.Repeat("{}", 30_000));
        Assert.HasCount(30_000, LatexParser.Parse(flat).Items);
    }

    [TestMethod]
    public void Parse_IsDeterministic()
    {
        string latex = @"\sum\limits_{k=0}^{n} \binom{n}{k} x^k \text{ for } \left| x \right| < 1";

        Assert.AreEqual(Parse(latex), Parse(latex));
        Assert.AreEqual(@"(script \sum \limits _{k = 0} ^{n}) \binom{n}{k} (script x ^{k}) \text("" for "") (\left| {x} \right|) < 1", Parse(latex));
    }

    [TestMethod]
    public void Arguments_AreChecked()
    {
        Assert.Throws<ArgumentNullException>(() => LatexParser.Parse(null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => LatexParser.Parse("x", maxLength: 0));
    }
}

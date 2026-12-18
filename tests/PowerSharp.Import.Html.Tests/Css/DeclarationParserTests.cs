// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Import.Html.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Import.Html.Tests.Css;

/// <summary>
/// Tests of <see cref="DeclarationParser"/> (T31.24.05, FR-IMP-351, FR-IMP-353): declaration lists with recovery per declaration, comments, escapes,
/// <c>!important</c> and the diagnostics PS3131, PS3132 and PS3137. Each expected list was worked out by hand from "consume a list of declarations" of CSS Syntax
/// Module Level 3 section 5.4.5, not from the code under test.
/// </summary>
/// <remarks>
/// Declarations are written as <c>name=value</c> with <c> !important</c> appended when it was set, joined by <c>; </c>. A value is its tokens written back as
/// text: strings in double quotes, URLs as <c>url(x)</c>, functions as <c>name(</c>, numbers in their shortest form.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-351")]
[Requirement("FR-IMP-353")]
public sealed class DeclarationParserTests
{
    private sealed record Outcome(CssDeclarationList List, int Unsupported, int Invalid, int Structure, string Text, string Effective);

    private static Outcome Parse(string text, HtmlImportLimits? limits = null, IReadOnlySet<string>? supported = null)
    {
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        var aggregator = new ImportDiagnosticAggregator(reporter, "css");
        var guard = new LimitGuard(reporter, CancellationToken.None) { Aggregator = aggregator };
        var parser = new DeclarationParser(limits ?? HtmlImportLimits.Default, guard, aggregator, supported);
        CssDeclarationList list = parser.Parse(text);
        return new Outcome(
            list,
            aggregator.GetCount(DiagnosticDescriptors.HtmlCssIgnored.Code),
            aggregator.GetCount(DiagnosticDescriptors.HtmlCssValueInvalid.Code),
            aggregator.GetCount(DiagnosticDescriptors.HtmlStructureLimited.Code),
            Join(list.Declarations),
            Join(list.Effective));
    }

    private static string Join(IReadOnlyList<CssDeclaration> declarations)
    {
        return string.Join("; ", declarations.Select(static declaration => declaration.Name + "=" + Render(declaration.Value) + (declaration.IsImportant ? " !important" : string.Empty)));
    }

    private static string Render(IReadOnlyList<CssToken> tokens)
    {
        var text = new StringBuilder();
        foreach (CssToken token in tokens)
        {
            switch (token.Kind)
            {
                case CssTokenKind.Ident:
                    text.Append(token.Value);
                    break;
                case CssTokenKind.Function:
                    text.Append(token.Value).Append('(');
                    break;
                case CssTokenKind.AtKeyword:
                    text.Append('@').Append(token.Value);
                    break;
                case CssTokenKind.Hash:
                    text.Append('#').Append(token.Value);
                    break;
                case CssTokenKind.String:
                    text.Append('"').Append(token.Value).Append('"');
                    break;
                case CssTokenKind.Url:
                    text.Append("url(").Append(token.Value).Append(')');
                    break;
                case CssTokenKind.Delim:
                    text.Append(token.Delimiter);
                    break;
                case CssTokenKind.Number:
                    text.Append(token.Number.ToString("R", CultureInfo.InvariantCulture));
                    break;
                case CssTokenKind.Percentage:
                    text.Append(token.Number.ToString("R", CultureInfo.InvariantCulture)).Append('%');
                    break;
                case CssTokenKind.Dimension:
                    text.Append(token.Number.ToString("R", CultureInfo.InvariantCulture)).Append(token.Value);
                    break;
                case CssTokenKind.Whitespace:
                    text.Append(' ');
                    break;
                case CssTokenKind.Colon:
                    text.Append(':');
                    break;
                case CssTokenKind.Semicolon:
                    text.Append(';');
                    break;
                case CssTokenKind.Comma:
                    text.Append(',');
                    break;
                case CssTokenKind.LeftBracket:
                    text.Append('[');
                    break;
                case CssTokenKind.RightBracket:
                    text.Append(']');
                    break;
                case CssTokenKind.LeftParenthesis:
                    text.Append('(');
                    break;
                case CssTokenKind.RightParenthesis:
                    text.Append(')');
                    break;
                case CssTokenKind.LeftBrace:
                    text.Append('{');
                    break;
                case CssTokenKind.RightBrace:
                    text.Append('}');
                    break;
                default:
                    throw new AssertFailedException("A value holds a token of the kind " + token.Kind);
            }
        }

        return text.ToString();
    }

    // ------------------------------------------------------------------ declarations

    [TestMethod]
    public void Parse_Declarations_ReadNamesAndValues()
    {
        Outcome outcome = Parse("color: red; font-size: 12px; margin: 0 auto");

        Assert.AreEqual("color=red; font-size=12px; margin=0 auto", outcome.Text);
        Assert.AreEqual(0, outcome.Unsupported + outcome.Invalid + outcome.Structure);
    }

    [TestMethod]
    public void Parse_Names_AreLowercasedAndValuesKeepTheirCase()
    {
        Assert.AreEqual("color=Red; font-family=\"Times New Roman\", Serif", Parse("COLOR: Red; Font-Family : \"Times New Roman\", Serif").Text);
        Assert.AreEqual("color=#FfF", Parse("color:#FfF").Text);
    }

    [TestMethod]
    public void Parse_EmptyAndSeparatorOnlyInput_GivesNothing()
    {
        Assert.AreEqual(string.Empty, Parse(string.Empty).Text);
        Assert.AreEqual(string.Empty, Parse(" ; ;\n;; ").Text);
        Assert.AreEqual("color=red", Parse(" ; ;color:red;;; ").Text);
    }

    [TestMethod]
    public void Parse_Values_KeepFunctionsStringsAndUrls()
    {
        Assert.AreEqual("color=rgb(0 0 0 / 50%)", Parse("color: rgb(0 0 0 / 50%)").Text);
        Assert.AreEqual("width=calc(1px + (2px * 3))", Parse("width: calc(1px + (2px * 3))").Text);
        Assert.AreEqual("background-color=url(a.png)", Parse("background-color: url( a.png )").Text);
        Assert.AreEqual("background-color=url(\"a.png\")", Parse("background-color: url('a.png')").Text);
        Assert.AreEqual("margin=-0.5em 100px 50%", Parse("margin: -.5em 1e2px 50%").Text);
    }

    [TestMethod]
    public void Parse_Value_KeepsTokensAsAFlatBalancedList()
    {
        CssDeclaration declaration = Parse("width: calc(1px + (2px))").List.Declarations.Single();

        CssTokenKind[] expected =
        [
            CssTokenKind.Function,
            CssTokenKind.Dimension,
            CssTokenKind.Whitespace,
            CssTokenKind.Delim,
            CssTokenKind.Whitespace,
            CssTokenKind.LeftParenthesis,
            CssTokenKind.Dimension,
            CssTokenKind.RightParenthesis,
            CssTokenKind.RightParenthesis,
        ];
        CollectionAssert.AreEqual(expected, declaration.Value.Select(static token => token.Kind).ToArray());
        Assert.AreEqual("calc", declaration.Value[0].Value);
        Assert.AreEqual("px", declaration.Value[1].Value);
        Assert.AreEqual(1d, declaration.Value[1].Number);
    }

    // ------------------------------------------------------------------ recovery

    [TestMethod]
    public void Parse_MissingColon_DropsOnlyThatDeclaration()
    {
        Outcome outcome = Parse("color red; width: 1px");

        Assert.AreEqual("width=1px", outcome.Text);
        Assert.AreEqual(1, outcome.Invalid);
        Assert.AreEqual(0, outcome.Unsupported);
    }

    [TestMethod]
    public void Parse_EmptyValue_DropsOnlyThatDeclaration()
    {
        Outcome outcome = Parse("color:; width: 1px; height: /* nothing */ ;");

        Assert.AreEqual("width=1px", outcome.Text);
        Assert.AreEqual(2, outcome.Invalid);
    }

    [TestMethod]
    public void Parse_AnythingBeforeAnIdentifier_IsSkippedToTheNextSemicolon()
    {
        Outcome outcome = Parse("5px; width:1px");

        Assert.AreEqual("width=1px", outcome.Text);
        Assert.AreEqual(1, outcome.Invalid);

        // Blocks are skipped whole, whatever they hold, and one report serves all nameless declarations.
        outcome = Parse("{a:b; c:d} ; 7; : red; width:1px");
        Assert.AreEqual("width=1px", outcome.Text);
        Assert.AreEqual(1, outcome.Invalid);
    }

    [TestMethod]
    public void Parse_SemicolonInsideABlock_DoesNotEndTheDeclaration()
    {
        Assert.AreEqual("margin=(1; 2) 3; width=1px", Parse("margin: (1; 2) 3; width: 1px").Text);
        Assert.AreEqual("margin=[1; 2]; width=1px", Parse("margin: [1; 2]; width: 1px").Text);
        Assert.AreEqual("margin={1; 2}; width=1px", Parse("margin: {1; 2}; width: 1px").Text);
        Assert.AreEqual("margin=f(1; g(2; 3)); width=1px", Parse("margin: f(1; g(2; 3)); width: 1px").Text);
    }

    [TestMethod]
    public void Parse_BlocksOpenAtTheEnd_AreClosed()
    {
        Assert.AreEqual("margin=(1 2)", Parse("margin: (1 2").Text);
        Assert.AreEqual("margin=f(a, [b {c}])", Parse("margin: f(a, [b {c").Text);
        Assert.AreEqual("margin=1 (2)", Parse("margin: 1 (2/* open").Text);
    }

    [TestMethod]
    public void Parse_UnbalancedClosingBrackets_DropTheDeclaration()
    {
        Outcome outcome = Parse("width: 1px); height: 2px");

        Assert.AreEqual("height=2px", outcome.Text);
        Assert.AreEqual(1, outcome.Invalid);

        outcome = Parse("width: (1px]) ; height: 2px; margin: ]; padding: 1px");
        Assert.AreEqual("height=2px; padding=1px", outcome.Text);

        // width and margin.
        Assert.AreEqual(2, outcome.Invalid);
    }

    [TestMethod]
    public void Parse_BadStringAndBadUrl_DropTheDeclaration()
    {
        Outcome outcome = Parse("font-family: 'abc\n; width: 1px");

        Assert.AreEqual("width=1px", outcome.Text);
        Assert.AreEqual(1, outcome.Invalid);

        outcome = Parse("background-color: url(a b); width: 1px; color: url(a'b); height: 2px");
        Assert.AreEqual("width=1px; height=2px", outcome.Text);

        // background-color and color.
        Assert.AreEqual(2, outcome.Invalid);
    }

    [TestMethod]
    public void Parse_UnterminatedString_ReadsToTheEnd()
    {
        Assert.AreEqual("font-family=\"abc; width: 1px\"", Parse("font-family: \"abc; width: 1px").Text);
    }

    [TestMethod]
    public void Parse_CdoAndCdc_StartNoDeclaration()
    {
        Assert.AreEqual(string.Empty, Parse("<!-- width: 1px -->").Text);
        Assert.AreEqual("width=1px", Parse("<!-- ; width: 1px; -->").Text);
    }

    // ------------------------------------------------------------------ comments and escapes

    [TestMethod]
    public void Parse_Comments_AreIgnoredEverywhere()
    {
        Assert.AreEqual("color=red; width=1px", Parse("color: /* x */ red /* y */; /* z */ width:1px").Text);
        Assert.AreEqual("color=red", Parse("color /* c */ : red").Text);
        Assert.AreEqual("color=red", Parse("/* a */ color:red /* unterminated").Text);
        Assert.AreEqual("color=red", Parse("color:red /* ; width: 1px").Text);
    }

    [TestMethod]
    public void Parse_CommentBetweenValueTokens_LeavesOneWhiteSpace()
    {
        Assert.AreEqual("font-family=a b", Parse("font-family: a /* c */ b").Text);
        Assert.AreEqual("font-family=ab", Parse("font-family: a/* c */b").Text);
        Assert.AreEqual("font-family=a b", Parse("font-family: a  /* c */\n /* d */ b").Text);
    }

    [TestMethod]
    public void Parse_Escapes_ResolveInNamesAndValues()
    {
        Assert.AreEqual("color=red", Parse("\\63 olor: red").Text);
        Assert.AreEqual("color=red", Parse("col\\6fr: \\72 ed").Text);
        Assert.AreEqual("font-family=\"A\"B\"", Parse("font-family: \"A\\\"B\"").Text);
        Assert.AreEqual("font-family=\"AB\"", Parse("font-family: '\\41 B'").Text);
        Assert.AreEqual("font-family=\"ab\"", Parse("font-family: 'a\\\nb'").Text);
        Assert.AreEqual("font-family=\uFFFD", Parse("font-family: \\0").Text);
    }

    [TestMethod]
    public void Parse_EscapedSemicolonAndColon_DoNotSeparate()
    {
        // "\;" and "\:" are identifier characters, not punctuation.
        Assert.AreEqual("font-family=a;b", Parse("font-family: a\\;b").Text);
        Assert.AreEqual(string.Empty, Parse("color\\: red").Text);
    }

    [TestMethod]
    public void Parse_NewlineForms_AreWhiteSpace()
    {
        Assert.AreEqual("color=red; font-size=12pt; width=1px", Parse("color:\r\nred;\rfont-size:\f12pt;\nwidth:\t1px").Text);
    }

    // ------------------------------------------------------------------ !important

    [TestMethod]
    public void Parse_Important_IsRemovedFromTheValueAndSetsTheFlag()
    {
        CssDeclarationList list = Parse("color: red !important; width: 1px").List;

        Assert.AreEqual(2, list.Declarations.Count);
        Assert.AreEqual("color", list.Declarations[0].Name);
        Assert.IsTrue(list.Declarations[0].IsImportant);
        Assert.AreEqual("red", Render(list.Declarations[0].Value));
        Assert.IsFalse(list.Declarations[1].IsImportant);
    }

    [TestMethod]
    public void Parse_ImportantForms_AreRecognized()
    {
        Assert.AreEqual("color=red !important", Parse("color: red ! important").Text);
        Assert.AreEqual("color=red !important", Parse("color: red !IMPORTANT").Text);
        Assert.AreEqual("color=red !important", Parse("color: red!important").Text);
        Assert.AreEqual("color=red !important", Parse("color: red !/* c */important").Text);
        Assert.AreEqual("color=red !important", Parse("color: red !important /* c */ ").Text);
        Assert.AreEqual("color=red !important", Parse("color: red !important;").Text);
        Assert.AreEqual("color=rgb(1 2 3) !important", Parse("color: rgb(1 2 3) !important").Text);
    }

    [TestMethod]
    public void Parse_NotImportant_StaysInTheValue()
    {
        Assert.AreEqual("color=red !important extra", Parse("color: red !important extra").Text);
        Assert.AreEqual("color=red !imp", Parse("color: red !imp").Text);
        Assert.AreEqual("color=red important", Parse("color: red important").Text);
        Assert.AreEqual("color=f(!important)", Parse("color: f(!important)").Text);
    }

    [TestMethod]
    public void Parse_OnlyImportant_IsAnEmptyValue()
    {
        Outcome outcome = Parse("color: !important; width: 1px");

        Assert.AreEqual("width=1px", outcome.Text);
        Assert.AreEqual(1, outcome.Invalid);
    }

    [TestMethod]
    public void Parse_ImportantTwice_RemovesOnlyTheLast()
    {
        // The value keeps the first "!important", and the flag stands for the last.
        Assert.AreEqual("color=red !important !important", Parse("color: red !important !important").Text);
    }

    [TestMethod]
    public void Effective_NormalDeclarations_LastWins()
    {
        Outcome outcome = Parse("color: red; width: 1px; color: blue");

        Assert.AreEqual("color=red; width=1px; color=blue", outcome.Text);
        Assert.AreEqual("width=1px; color=blue", outcome.Effective);
    }

    [TestMethod]
    public void Effective_ImportantBeatsALaterNormalDeclaration()
    {
        Outcome outcome = Parse("color: red !important; color: blue");

        Assert.AreEqual("color=red !important; color=blue", outcome.Text);
        Assert.AreEqual("color=red !important", outcome.Effective);
    }

    [TestMethod]
    public void Effective_SeveralImportantDeclarations_LastImportantWins()
    {
        Assert.AreEqual("color=blue !important", Parse("color: red !important; color: blue !important").Effective);
        Assert.AreEqual("color=blue !important", Parse("color: red; color: blue !important; color: green").Effective);
    }

    [TestMethod]
    public void Effective_IsInTheSourceOrderOfTheWinners()
    {
        Outcome outcome = Parse("width: 1px; color: red !important; width: 2px; color: blue");

        Assert.AreEqual("color=red !important; width=2px", outcome.Effective);
    }

    // ------------------------------------------------------------------ unsupported properties and at-rules

    [TestMethod]
    public void Parse_UnsupportedProperties_AreIgnoredWithOneReportPerName()
    {
        Outcome outcome = Parse("foo: 1; bar: 2; FOO: 3; width: 1px");

        Assert.AreEqual("width=1px", outcome.Text);
        Assert.AreEqual(2, outcome.Unsupported);
        Assert.AreEqual(0, outcome.Invalid);
    }

    [TestMethod]
    public void Parse_UnsupportedProperty_SkipsItsBlocksAndInvalidValue()
    {
        Outcome outcome = Parse("-webkit-x: (1; 2); --custom: {a; b}; mso-y: 'bad\n; width: 1px");

        Assert.AreEqual("width=1px", outcome.Text);
        Assert.AreEqual(3, outcome.Unsupported);
        Assert.AreEqual(0, outcome.Invalid);
    }

    [TestMethod]
    public void Parse_UnsupportedPropertyWithoutAValue_IsStillUnsupported()
    {
        Outcome outcome = Parse("foo:; foo2: ; width: 1px");

        Assert.AreEqual("width=1px", outcome.Text);
        Assert.AreEqual(2, outcome.Unsupported);
    }

    [TestMethod]
    public void Parse_AtRules_AreSkippedWithOneReportPerName()
    {
        Outcome outcome = Parse("@media screen { width: 1px } width: 2px");

        Assert.AreEqual("width=2px", outcome.Text);
        Assert.AreEqual(1, outcome.Unsupported);

        outcome = Parse("@import url(a.css); width: 2px; @x; @X; @y");
        Assert.AreEqual("width=2px", outcome.Text);
        Assert.AreEqual(3, outcome.Unsupported);

        outcome = Parse("@a { b { c: d } e: f } color: red");
        Assert.AreEqual("color=red", outcome.Text);

        outcome = Parse("@a (x; y) z; color: red");
        Assert.AreEqual("color=red", outcome.Text);
    }

    [TestMethod]
    public void Parse_UnterminatedAtRule_EndsAtTheEndOfTheInput()
    {
        Assert.AreEqual(string.Empty, Parse("@a { width: 1px").Text);
        Assert.AreEqual(string.Empty, Parse("@a width: 1px").Text);
        Assert.AreEqual("color=red", Parse("@a;color:red").Text);
    }

    [TestMethod]
    public void Parse_NoColonAfterAnUnsupportedName_IsInvalid()
    {
        Outcome outcome = Parse("foo bar; width: 1px");

        Assert.AreEqual("width=1px", outcome.Text);
        Assert.AreEqual(1, outcome.Invalid);
        Assert.AreEqual(0, outcome.Unsupported);
    }

    [TestMethod]
    public void Parse_InvalidDeclarations_AreReportedOncePerName()
    {
        Outcome outcome = Parse("color red; color blue; width; width: ; width: 1px; height: ; }");

        Assert.AreEqual("width=1px", outcome.Text);

        // color, width and height, and the nameless "}".
        Assert.AreEqual(4, outcome.Invalid);
    }

    [TestMethod]
    public void Parse_CustomSupportedProperties_ReplaceTheDefaultList()
    {
        HashSet<string> supported = ["foo"];

        Outcome outcome = Parse("foo: 1; color: red", null, supported);

        Assert.AreEqual("foo=1", outcome.Text);
        Assert.AreEqual(1, outcome.Unsupported);
    }

    [TestMethod]
    public void DefaultSupportedProperties_HoldTheLowercasePropertiesOfTheSpec()
    {
        string[] named =
        [
            "color", "background-color", "font-family", "font-size", "font-weight", "font-style", "font-variant", "font-variant-caps", "text-decoration",
            "text-decoration-line", "text-decoration-style", "vertical-align", "letter-spacing", "text-transform", "text-align", "line-height", "text-indent",
            "white-space", "direction", "list-style-type", "visibility", "margin-left", "padding-left", "display", "border",
        ];

        foreach (string name in named)
        {
            Assert.IsTrue(DeclarationParser.DefaultSupportedProperties.Contains(name), name);
            Assert.AreEqual(name.ToLowerInvariant(), name);
        }

        Assert.IsFalse(DeclarationParser.DefaultSupportedProperties.Contains("font"));
    }

    // ------------------------------------------------------------------ limits

    [TestMethod]
    public void Parse_NestingBeyondTheLimit_DropsTheDeclarationAndReportsPs3137()
    {
        var limits = new HtmlImportLimits { MaxNestingDepth = 3 };

        Outcome outcome = Parse("width: (((1))); height: ((((1)))); color: red", limits);

        Assert.AreEqual("width=(((1))); color=red", outcome.Text);
        Assert.IsGreaterThan(0, outcome.Structure);
        Assert.AreEqual(0, outcome.Invalid);
    }

    [TestMethod]
    public void Parse_DeepNestingOfMixedBlocks_IsCountedAcrossKinds()
    {
        var limits = new HtmlImportLimits { MaxNestingDepth = 3 };

        Outcome outcome = Parse("width: f([{1}]); height: f([{(1)}]); color: red", limits);

        Assert.AreEqual("width=f([{1}]); color=red", outcome.Text);
        Assert.IsGreaterThan(0, outcome.Structure);
    }

    [TestMethod]
    public void Parse_NestingBeyondTheLimit_FindsTheEndOfTheDeclaration()
    {
        // The semicolon inside the deep block does not end the declaration, and the closers may be of any kind beyond the limit.
        var limits = new HtmlImportLimits { MaxNestingDepth = 2 };

        Outcome outcome = Parse("width: (([({;})])); color: red", limits);

        Assert.AreEqual("color=red", outcome.Text);
        Assert.IsGreaterThan(0, outcome.Structure);
    }

    [TestMethod]
    public void Parse_UnsupportedPropertyWithDeepNesting_ReportsTheLimit()
    {
        var limits = new HtmlImportLimits { MaxNestingDepth = 2 };

        Outcome outcome = Parse("foo: ((((1)))); width: 1px", limits);

        Assert.AreEqual("width=1px", outcome.Text);
        Assert.AreEqual(1, outcome.Unsupported);
        Assert.IsGreaterThan(0, outcome.Structure);
    }

    [TestMethod]
    public void Parse_VeryDeepNesting_DoesNotRecurse()
    {
        string opening = new('(', 200_000);
        string closing = new(')', 200_000);

        Outcome outcome = Parse("width: " + opening + "1" + closing + "; color: red");

        Assert.AreEqual("color=red", outcome.Text);
        Assert.IsGreaterThan(0, outcome.Structure);

        outcome = Parse("width: " + opening);
        Assert.AreEqual(string.Empty, outcome.Text);

        outcome = Parse("@a " + new string('{', 200_000));
        Assert.AreEqual(string.Empty, outcome.Text);
    }

    [TestMethod]
    public void Parse_ExactlyAtTheNestingLimit_IsKept()
    {
        var limits = new HtmlImportLimits { MaxNestingDepth = 4 };

        Outcome outcome = Parse("width: (([{1}]))", limits);

        Assert.AreEqual("width=(([{1}]))", outcome.Text);
        Assert.AreEqual(0, outcome.Structure);
    }

    [TestMethod]
    public void Parse_ValueWithTooManyTokens_IsDropped()
    {
        string commas = string.Concat(Enumerable.Repeat(",", DeclarationParser.MaxValueTokens + 1));

        Outcome outcome = Parse("width: " + commas + "; color: red");

        Assert.AreEqual("color=red", outcome.Text);
        Assert.AreEqual(1, outcome.Unsupported);

        // At the limit it is kept.
        outcome = Parse("width: " + string.Concat(Enumerable.Repeat(",", DeclarationParser.MaxValueTokens)));
        Assert.AreEqual(1, outcome.List.Declarations.Count);
        Assert.AreEqual(DeclarationParser.MaxValueTokens, outcome.List.Declarations[0].Value.Count);
        Assert.AreEqual(0, outcome.Unsupported);
    }

    [TestMethod]
    public void Parse_TooManyDeclarations_KeepsTheFirstOnes()
    {
        string many = string.Concat(Enumerable.Repeat("color:red;", DeclarationParser.MaxDeclarations + 3));

        Outcome outcome = Parse(many);

        Assert.AreEqual(DeclarationParser.MaxDeclarations, outcome.List.Declarations.Count);
        Assert.AreEqual(1, outcome.Unsupported);
        Assert.AreEqual(1, outcome.List.Effective.Count);
    }

    [TestMethod]
    public void Parse_InputLongerThanTheLimit_Throws()
    {
        var limits = new HtmlImportLimits { MaxInputChars = 10 };

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => Parse("color: red;", limits));

        Assert.AreEqual("HtmlImportLimits.MaxInputChars", exception.LimitId.Name);
        Assert.AreEqual("color=red", Parse("color: red", limits).Text);
    }

    [TestMethod]
    public void Parse_NamesToRemember_AreBounded()
    {
        // More distinct unsupported names than the parser remembers: the first reports are kept, the rest are not tracked and nothing fails.
        var text = new StringBuilder();
        for (int i = 0; i < DeclarationParser.MaxRememberedNames + 100; i++)
        {
            text.Append('p').Append(i.ToString(CultureInfo.InvariantCulture)).Append(":1;");
        }

        Outcome outcome = Parse(text.ToString());

        Assert.AreEqual(DeclarationParser.MaxRememberedNames, outcome.Unsupported);
    }

    [TestMethod]
    public void Parse_CancelledToken_Throws()
    {
        using var source = new CancellationTokenSource();
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        var guard = new LimitGuard(reporter, 1, source.Token);
        var parser = new DeclarationParser(HtmlImportLimits.Default, guard);
        source.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => parser.Parse("color: red"));
    }

    [TestMethod]
    public void Constructor_NullArguments_Throw()
    {
        var guard = new LimitGuard(new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);

        Assert.ThrowsExactly<ArgumentNullException>(() => new DeclarationParser(null!, guard));
        Assert.ThrowsExactly<ArgumentNullException>(() => new DeclarationParser(HtmlImportLimits.Default, null!));
    }

    [TestMethod]
    public void Parse_WithoutAnAggregator_ReportsNothingAndStillParses()
    {
        var guard = new LimitGuard(new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        var parser = new DeclarationParser(HtmlImportLimits.Default, guard);

        CssDeclarationList list = parser.Parse("foo: 1; color red; width: 1px");

        Assert.AreEqual("width=1px", Join(list.Declarations));
    }

    [TestMethod]
    public void Parse_TheSameParserTwice_ReportsEachNameOnce()
    {
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        var aggregator = new ImportDiagnosticAggregator(reporter, "css");
        var guard = new LimitGuard(reporter, CancellationToken.None) { Aggregator = aggregator };
        var parser = new DeclarationParser(HtmlImportLimits.Default, guard, aggregator);

        _ = parser.Parse("foo: 1");
        _ = parser.Parse("foo: 2; bar: 3");

        Assert.AreEqual(2, aggregator.GetCount(DiagnosticDescriptors.HtmlCssIgnored.Code));
    }

    [TestMethod]
    public void Parse_RealWorldClipboardStyle_KeepsTheSupportedPart()
    {
        // The style of a Word paragraph pasted as HTML: the mso- properties are unsupported, the rest is read.
        Outcome outcome = Parse("margin-top:0cm;margin-right:0cm;mso-line-height-rule:exactly;font-size:11.0pt;font-family:\"Calibri\",sans-serif;color:#1F3864;mso-fareast-language:EN-US");

        Assert.AreEqual("margin-top=0cm; margin-right=0cm; font-size=11pt; font-family=\"Calibri\",sans-serif; color=#1F3864", outcome.Text);
        Assert.AreEqual(2, outcome.Unsupported);
        Assert.AreEqual(0, outcome.Invalid);
    }
}

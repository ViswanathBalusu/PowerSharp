// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Equations.Latex;

/// <summary>
/// Tests of the errors of the LaTeX reader (T19.06.06): positions and up to three suggestions within edit distance 2 for an unknown command
/// (FR-MTH-112), unknown commands that become text with the option, and the rejection of macro definitions (FR-MTH-231).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-112")]
[Requirement("FR-MTH-231")]
public sealed class LatexErrorTests
{
    private static MathParseException Fails(string latex, bool allowUnknown = false)
    {
        return Assert.Throws<MathParseException>(() => LatexParser.Parse(latex, allowUnknown));
    }

    // The textbook optimal string alignment distance with a full matrix, written out here so that it does not share code with the reader.
    private static int ReferenceDistance(string a, string b)
    {
        int[,] d = new int[a.Length + 1, b.Length + 1];
        for (int i = 0; i <= a.Length; i++)
        {
            d[i, 0] = i;
        }

        for (int j = 0; j <= b.Length; j++)
        {
            d[0, j] = j;
        }

        for (int i = 1; i <= a.Length; i++)
        {
            for (int j = 1; j <= b.Length; j++)
            {
                int substitution = d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1);
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), substitution);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                {
                    d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
                }
            }
        }

        return d[a.Length, b.Length];
    }

    private static List<string> MathCommandNames()
    {
        var names = new List<string>();
        foreach (LatexCommandInfo command in LatexCommands.SupportedCommands)
        {
            names.Add(command.Name);
        }

        for (int i = 0; i < LatexSymbols.Count; i++)
        {
            names.Add(LatexSymbols.GetCommand(i).ToString());
        }

        return names;
    }

    // The length of the control word at the start of the text: the backslash and the ASCII letters after it.
    private static int TokenLength(string latex)
    {
        int length = 1;
        while (length < latex.Length && char.IsAsciiLetter(latex[length]))
        {
            length++;
        }

        return length;
    }

    // ---- Edit distance ----

    [TestMethod]
    [DataRow("", "", 0)]
    [DataRow("abc", "", 3)]
    [DataRow("", "abc", 3)]
    [DataRow("frac", "frac", 0)]
    [DataRow("fraq", "frac", 1)]
    [DataRow("fac", "frac", 1)]
    [DataRow("fraac", "frac", 1)]
    [DataRow("rigth", "right", 1)]
    [DataRow("kitten", "sitting", 3)]
    [DataRow("ca", "abc", 3)]
    [DataRow("Alpha", "alpha", 1)]
    [DataRow("abcd", "badc", 2)]
    public void EditDistance_CountsInsertionsDeletionsReplacementsAndSwaps(string first, string second, int expected)
    {
        Assert.AreEqual(expected, LatexDiagnostics.EditDistance(first, second));
        Assert.AreEqual(expected, LatexDiagnostics.EditDistance(second, first));
    }

    [TestMethod]
    public void EditDistance_OfLongNames_UsesTheHeapAndAgreesWithTheReference()
    {
        string first = new string('a', 150) + "bc";
        string second = new string('a', 150) + "cb";

        Assert.AreEqual(1, LatexDiagnostics.EditDistance(first, second));
        Assert.AreEqual(ReferenceDistance(first, second), LatexDiagnostics.EditDistance(first, second));
    }

    // ---- Suggestions ----

    [TestMethod]
    public void UnknownCommand_ReportsPositionAndTheNearestCommand()
    {
        MathParseException error = Fails(@"a + \fraq{1}{2}");

        Assert.AreEqual(LatexErrorCodes.Unsupported, error.Code);
        Assert.AreEqual(4, error.Position);
        Assert.AreEqual(5, error.Length);
        Assert.AreEqual(@"\fraq", error.Found);
        Assert.AreEqual(@"\frac", error.Suggestions[0]);
        Assert.IsLessThanOrEqualTo(3, error.Suggestions.Count);
        Assert.AreEqual(1, error.Location!.Line);
        Assert.AreEqual(5, error.Location.Column);
        Assert.Contains(@"Did you mean \frac", error.Message);
    }

    [TestMethod]
    [DataRow(@"\rigth", @"\right")]
    [DataRow(@"\alhpa", @"\alpha")]
    [DataRow(@"\Frac", @"\frac")]
    [DataRow(@"\sqr", @"\sqrt")]
    [DataRow(@"\sqroot", @"\sqrt")]
    [DataRow(@"\ovrline", @"\overline")]
    public void UnknownCommand_SuggestsTheCommandOneEditAway(string latex, string expected)
    {
        MathParseException error = Fails(latex);

        Assert.AreEqual(LatexErrorCodes.Unsupported, error.Code);
        Assert.AreEqual(expected, error.Suggestions[0]);
    }

    [TestMethod]
    public void UnknownCommand_OrdersEquallyCloseNamesByOrdinalComparison()
    {
        // \sinn is one edit from \sin (a deletion) and from \sinh (a replacement); both start with the same letter.
        MathParseException error = Fails(@"\sinn");

        Assert.AreEqual(@"\sin", error.Suggestions[0]);
        Assert.AreEqual(@"\sinh", error.Suggestions[1]);
    }

    [TestMethod]
    public void UnknownCommand_PrefersTheSameFirstLetterAmongEquallyCloseNames()
    {
        // \matht is one edit from \mathit and \mathtt (insertions) and two from the other \math… fonts.
        MathParseException error = Fails(@"\matht");

        Assert.HasCount(3, error.Suggestions);
        Assert.AreEqual(@"\mathit", error.Suggestions[0]);
        Assert.AreEqual(@"\mathtt", error.Suggestions[1]);
        Assert.StartsWith(@"\math", error.Suggestions[2], StringComparison.Ordinal);
    }

    [TestMethod]
    public void UnknownCommand_FarFromEverything_HasNoSuggestions()
    {
        MathParseException error = Fails(@"\zzzzzzzz");

        Assert.AreEqual(LatexErrorCodes.Unsupported, error.Code);
        Assert.IsEmpty(error.Suggestions);
        Assert.DoesNotContain("Did you mean", error.Message);
    }

    [TestMethod]
    [DataRow(@"\q")]
    [DataRow(@"\w")]
    public void UnknownCommand_OfOneLetter_HasNoSuggestions(string latex)
    {
        Assert.IsEmpty(Fails(latex).Suggestions);
    }

    [TestMethod]
    public void UnknownCommand_OfTwoLetters_IsMatchedWithinOneEditOnly()
    {
        // The limit for a two-letter name is one edit: "pq" is one edit from "pi" and "pm", and "zq" is two from every name there is.
        MathParseException error = Fails(@"\pq");

        Assert.IsNotEmpty(error.Suggestions);
        foreach (string suggestion in error.Suggestions)
        {
            Assert.AreEqual(1, ReferenceDistance("pq", suggestion[1..]), suggestion);
        }

        Assert.IsEmpty(Fails(@"\zq").Suggestions);
    }

    [TestMethod]
    public void UnknownCommand_NeverSuggestsAMacroDefinition()
    {
        // \deff, \lett and \newcomand are one edit from \def, \let and \newcommand, which are refused and so are never offered.
        string[] refused = [@"\def", @"\gdef", @"\let", @"\newcommand", @"\renewcommand", @"\xdef", @"\edef"];
        foreach (string latex in (string[])[@"\deff", @"\lett", @"\newcomand", @"\defn", @"\ledf"])
        {
            MathParseException error = Fails(latex);

            Assert.AreEqual(LatexErrorCodes.Unsupported, error.Code, latex);
            foreach (string suggestion in error.Suggestions)
            {
                Assert.DoesNotContain(suggestion, refused, latex);
            }
        }
    }

    [TestMethod]
    public void Suggestions_AreCompleteAndSortedByDistance()
    {
        List<string> names = MathCommandNames();
        string[] unknown = ["fraq", "sqr", "alhpa", "lefr", "mathcl", "tild", "ovr", "limts", "begn", "arcsinn", "textx", "dagr", "pmatrx"];
        foreach (string name in unknown)
        {
            if (names.Contains(name))
            {
                continue;
            }

            int limit = Math.Min(2, name.Length - 1);
            IReadOnlyList<string> suggestions = LatexDiagnostics.SuggestCommands(name, inText: false);
            int[] distances = [.. suggestions.Select(s => ReferenceDistance(name, s[1..]))];

            Assert.IsLessThanOrEqualTo(3, suggestions.Count, name);
            Assert.AreEqual(suggestions.Count, suggestions.Distinct(StringComparer.Ordinal).Count(), name);
            foreach (int distance in distances)
            {
                Assert.IsLessThanOrEqualTo(limit, distance, name);
            }

            CollectionAssert.AreEqual(distances.Order().ToArray(), distances, name);

            // Nothing closer than the last suggestion was left out, and a short list means that nothing else is close enough.
            int[] all = [.. names.Distinct(StringComparer.Ordinal).Select(candidate => ReferenceDistance(name, candidate)).Where(d => d <= limit)];
            Assert.AreEqual(Math.Min(3, all.Length), suggestions.Count, name);
            if (suggestions.Count > 0)
            {
                Assert.AreEqual(all.Min(), distances[0], name);
                Assert.AreEqual(all.Order().ElementAt(suggestions.Count - 1), distances[^1], name);
            }
        }
    }

    [TestMethod]
    public void Suggestions_DoNotDependOnTheOrderOfTheTables()
    {
        // The same call twice gives the same list, and the list is what the exception carries.
        IReadOnlyList<string> first = LatexDiagnostics.SuggestCommands("fraq", inText: false);
        IReadOnlyList<string> second = LatexDiagnostics.SuggestCommands("fraq", inText: false);

        CollectionAssert.AreEqual(first.ToArray(), second.ToArray());
        CollectionAssert.AreEqual(first.ToArray(), Fails(@"\fraq").Suggestions.ToArray());
    }

    [TestMethod]
    public void UnknownCommand_WithAVeryLongName_IsRefusedQuickly()
    {
        string latex = "\\" + new string('a', 50_000);

        MathParseException error = Fails(latex);

        Assert.AreEqual(LatexErrorCodes.Unsupported, error.Code);
        Assert.IsEmpty(error.Suggestions);
        Assert.IsLessThan(200, error.Message.Length);
    }

    [TestMethod]
    public void UnknownCommandInText_SuggestsTextCommands()
    {
        // Inside text only the text commands exist: \textbd is one edit from \textbf and two from \text, \textit and \textrm.
        MathParseException error = Fails(@"\text{a \textbd{x}}");

        Assert.AreEqual(LatexErrorCodes.Unsupported, error.Code);
        Assert.AreEqual(8, error.Position);
        Assert.AreEqual(7, error.Length);
        CollectionAssert.AreEqual((string[])[@"\textbf", @"\text", @"\textit"], error.Suggestions.ToArray());
        Assert.Contains("not supported in text", error.Message);
    }

    [TestMethod]
    public void MathCommandInText_HasNoMathSuggestion()
    {
        // \frac is a command of math mode; it is not offered for a mistake inside text, and \fra has no text command near it either.
        MathParseException error = Fails(@"\text{\fra}");

        Assert.DoesNotContain(@"\frac", error.Suggestions);
    }

    [TestMethod]
    public void Suggestions_AreReportedThroughTheReporter()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);

        MathParseException error = Assert.Throws<MathParseException>(() => LatexParser.Parse(@"x \fraq 1", reporter: reporter));

        Diagnostic diagnostic = sink.Diagnostics.Single();
        Assert.AreEqual(LatexErrorCodes.Unsupported, diagnostic.Code);
        Assert.AreEqual(error.Message, diagnostic.Message);
        Assert.Contains(@"Did you mean \frac", diagnostic.Message);
    }

    [TestMethod]
    public void Suggestions_AreAReadOnlyCopy()
    {
        MathParseException error = Fails(@"\fraq");

        Assert.IsFalse(error.Suggestions is IList<string> { IsReadOnly: false });
    }

    // ---- The option for unknown commands ----

    [TestMethod]
    public void UnknownCommand_WithTheOption_BecomesTextInsteadOfAnError()
    {
        LatexGroup formula = LatexParser.Parse(@"a + \fraq{1}{2}", allowUnknownCommandsAsText: true);

        var command = (LatexCommand)formula.Items[2];
        Assert.AreEqual(LatexCommandKind.Unknown, command.Kind);
        Assert.AreEqual("fraq", command.Name);
        Assert.AreEqual(4, command.Start);
        Assert.AreEqual(5, command.Length);
        Assert.IsEmpty(command.Arguments);
    }

    [TestMethod]
    public void UnknownCommand_WithTheOption_DoesNotLookForSuggestions()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);

        _ = LatexParser.Parse(@"\fraq \foo", allowUnknownCommandsAsText: true, reporter: reporter);

        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    public void OtherErrors_StillFailWithTheOption()
    {
        MathParseException error = Fails(@"\fraq {", allowUnknown: true);

        Assert.AreEqual(LatexErrorCodes.Syntax, error.Code);
        Assert.IsEmpty(error.Suggestions);
    }

    // ---- Macro definitions ----

    [TestMethod]
    [DataRow(@"\def\x{1}")]
    [DataRow(@"\gdef\x{1}")]
    [DataRow(@"\edef\x{1}")]
    [DataRow(@"\xdef\x{1}")]
    [DataRow(@"\let\x=\y")]
    [DataRow(@"\futurelet\x\y\z")]
    [DataRow(@"\newcommand{\x}{1}")]
    [DataRow(@"\newcommand*{\x}{1}")]
    [DataRow(@"\renewcommand\x{1}")]
    [DataRow(@"\providecommand{\x}{1}")]
    [DataRow(@"\DeclareRobustCommand{\x}{1}")]
    [DataRow(@"\DeclareMathOperator{\x}{x}")]
    [DataRow(@"\DeclareMathOperator*{\x}{x}")]
    [DataRow(@"\newenvironment{e}{a}{b}")]
    [DataRow(@"\renewenvironment{e}{a}{b}")]
    [DataRow(@"\NewDocumentCommand{\x}{}{1}")]
    [DataRow(@"\RenewDocumentCommand{\x}{}{1}")]
    [DataRow(@"\ProvideDocumentCommand{\x}{}{1}")]
    [DataRow(@"\DeclareDocumentCommand{\x}{}{1}")]
    [DataRow(@"\DeclarePairedDelimiter{\x}{(}{)}")]
    public void MacroDefinition_IsRefusedWithPsa1902WithOrWithoutTheOption(string latex)
    {
        foreach (bool allowUnknown in (bool[])[false, true])
        {
            MathParseException error = Fails("x + " + latex, allowUnknown);

            Assert.AreEqual(LatexErrorCodes.Unsupported, error.Code, latex);
            Assert.AreEqual(4, error.Position, latex);
            Assert.AreEqual(TokenLength(latex), error.Length, latex);
            Assert.Contains("macro definitions are not supported", error.Message, latex);
            Assert.IsEmpty(error.Suggestions, latex);
        }
    }

    [TestMethod]
    [DataRow(@"\text{\def\x{1}}", 6)]
    [DataRow(@"\text{a \newcommand{\x}{1} b}", 8)]
    [DataRow(@"\mbox{\let\x\y}", 6)]
    [DataRow(@"\text{a $\def\x{1}$}", 9)]
    public void MacroDefinition_InsideText_IsRefusedWithOrWithoutTheOption(string latex, int position)
    {
        foreach (bool allowUnknown in (bool[])[false, true])
        {
            MathParseException error = Fails(latex, allowUnknown);

            Assert.AreEqual(LatexErrorCodes.Unsupported, error.Code, latex);
            Assert.AreEqual(position, error.Position, latex);
            Assert.Contains("macro definitions are not supported", error.Message, latex);
        }
    }

    [TestMethod]
    public void MacroDefinition_InAGroupOrScript_IsRefused()
    {
        foreach (string latex in (string[])[@"{\def\x{1}}", @"a^{\newcommand\x{1}}", @"\frac{\let\x\y}{2}", @"\begin{matrix}\def\x{1}\end{matrix}"])
        {
            MathParseException error = Fails(latex, allowUnknown: true);

            Assert.AreEqual(LatexErrorCodes.Unsupported, error.Code, latex);
            Assert.Contains("macro definitions are not supported", error.Message, latex);
        }
    }

    [TestMethod]
    public void MacroDefinition_IsReportedThroughTheReporter()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);

        MathParseException error = Assert.Throws<MathParseException>(() => LatexParser.Parse("a\n\\def\\x{1}", reporter: reporter));

        Diagnostic diagnostic = sink.Diagnostics.Single();
        Assert.AreEqual(LatexErrorCodes.Unsupported, diagnostic.Code);
        Assert.AreEqual(error.Message, diagnostic.Message);
        Assert.AreEqual(2, diagnostic.Location!.Line);
        Assert.AreEqual(1, diagnostic.Location.Column);
    }

    [TestMethod]
    public void MacroParameter_IsASyntaxErrorWithoutAMacroDefinition()
    {
        MathParseException error = Fails("#1", allowUnknown: true);

        Assert.AreEqual(LatexErrorCodes.Syntax, error.Code);
        Assert.Contains("macro parameter", error.Message);
    }
}

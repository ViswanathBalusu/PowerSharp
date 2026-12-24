// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Equations;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Omml;

namespace PowerSharp.Tests.Equations.Latex;

/// <summary>
/// The LaTeX corpus (T19.20.04, TR-MTH-004): formulas written by the team for every construct of chapter 19 section 6.3, each with the OMML that it has to give.
/// </summary>
/// <remarks>
/// <para>
/// <c>Corpus/formulas.tsv</c> has one formula in a line: the group, the LaTeX and the golden OMML inside <c>m:oMath</c>, separated by tabs. Lines that begin with <c>#</c> are comments.
/// </para>
/// <para>
/// The goldens are not a recording of the library. They were made by a separate translator that was written from the tables of the chapter, with characters looked up by their Unicode names, and each
/// formula on which it and the library disagreed was decided by hand from the chapter. A new line needs the same care: write down the OMML that the chapter asks for, then run the test.
/// </para>
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-MTH-004")]
[Requirement("FR-MTH-110")]
public sealed class LatexCorpusTests
{
    private const int LeastFormulas = 1000;

    // What every run that the library makes declares (FR-MTH-054); the goldens leave it out.
    private const string MathFont = "<a:rPr><a:latin typeface=\"Cambria Math\"/></a:rPr>";
    private const string MathFontAfterFill = "<a:latin typeface=\"Cambria Math\"/></a:rPr>";

    private static readonly string[] s_structures =
    [
        "acc", "bar", "borderBox", "d", "eqArr", "f", "func", "groupChr", "limLow", "limUpp", "m", "nary", "phant", "rad", "sPre", "sSub", "sSubSup", "sSup",
    ];

    private static readonly string[] s_environments =
    [
        "matrix", "pmatrix", "bmatrix", "Bmatrix", "vmatrix", "Vmatrix", "smallmatrix", "array", "cases", "dcases", "aligned", "align", "align*", "gathered", "gather", "split",
        "equation", "equation*",
    ];

    private static readonly string[] s_commands =
    [
        "prescript", "frac", "dfrac", "tfrac", "cfrac", "sfrac", "binom", "dbinom", "tbinom", "genfrac", "sqrt",
        "sum", "prod", "coprod", "bigcap", "bigcup", "bigwedge", "bigvee", "bigodot", "bigoplus", "bigotimes", "biguplus", "bigsqcup", "int", "iint", "iiint", "oint", "oiint", "oiiint",
        "limits", "nolimits", "operatorname", "operatorname*", "lim", "limsup", "liminf", "max", "min", "sup", "inf", "left", "middle", "right", "overline", "underline",
        "hat", "widehat", "check", "widecheck", "tilde", "widetilde", "acute", "grave", "dot", "ddot", "dddot", "ddddot", "breve", "bar", "vec", "mathring",
        "overleftarrow", "overrightarrow", "overleftrightarrow", "overbrace", "underbrace", "overbracket", "underbracket", "overparen", "underparen",
        "overset", "stackrel", "underset", "xrightarrow", "xleftarrow", "boxed", "fbox", "cancel", "bcancel", "xcancel", "phantom", "hphantom", "vphantom", "smash",
        "text", "textrm", "textbf", "textit", "mbox", "mathrm", "mathbf", "mathit", "boldsymbol", "bm", "mathsf", "mathtt", "mathcal", "mathscr", "mathfrak", "mathbb",
        "color", "textcolor", "displaystyle", "not", "quad", "qquad", ",", ":", ">", ";", "!",
    ];

    private static readonly Lazy<(string Group, string Latex, string Omml)[]> s_formulas = new(Read);

    private static (string Group, string Latex, string Omml)[] Read()
    {
        var formulas = new List<(string, string, string)>();
        foreach (string line in File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Latex", "formulas.tsv"), Encoding.UTF8))
        {
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            string[] fields = line.Split('\t');
            Assert.HasCount(3, fields, line);
            formulas.Add((fields[0], fields[1], fields[2]));
        }

        return [.. formulas];
    }

    // Whether a formula uses a command: its name is not followed by another letter, or by the star of the starred form.
    private static bool Uses(string latex, string command)
    {
        string name = "\\" + command;
        for (int i = latex.IndexOf(name, StringComparison.Ordinal); i >= 0; i = latex.IndexOf(name, i + 1, StringComparison.Ordinal))
        {
            int end = i + name.Length;
            if (end == latex.Length || !char.IsAsciiLetter(command[^1]) || (!char.IsAsciiLetter(latex[end]) && latex[end] != '*'))
            {
                return true;
            }
        }

        return false;
    }

    private static string WithoutMathFont(string omml)
    {
        string text = omml.Replace(MathFont, string.Empty, StringComparison.Ordinal).Replace(MathFontAfterFill, "</a:rPr>", StringComparison.Ordinal);
        Assert.AreEqual(Count(omml, "<m:r>"), Count(omml, MathFontAfterFill), "A run does not declare the math font.");
        return text;
    }

    // An italic letter of the Mathematical Alphanumeric Symbols, U+1D434 to U+1D467, is written as the letter, which is italic in math anyway (section 6.4, rule 2).
    private static string WithPlainItalics(string omml)
    {
        var text = new StringBuilder(omml.Length);
        foreach (Rune rune in omml.EnumerateRunes())
        {
            int letter = rune.Value - 0x1D434;
            _ = letter is >= 0 and < 52 ? text.Append((char)(letter < 26 ? 'A' + letter : 'a' + letter - 26)) : text.Append(rune.ToString());
        }

        return text.ToString();
    }

    private static int Count(string text, string part)
    {
        return (text.Length - text.Replace(part, string.Empty, StringComparison.Ordinal).Length) / part.Length;
    }

    [TestMethod]
    public void Corpus_HasAThousandDifferentFormulas()
    {
        Assert.IsGreaterThanOrEqualTo(LeastFormulas, s_formulas.Value.Select(static formula => formula.Latex).Distinct(StringComparer.Ordinal).Count());
        Assert.HasCount(s_formulas.Value.Length, s_formulas.Value.Select(static formula => formula.Latex).ToHashSet(StringComparer.Ordinal), "A formula is there twice.");
    }

    [TestMethod]
    public void Corpus_CoversEveryConstruct()
    {
        IEnumerable<string> missing = s_structures.Where(static name => !s_formulas.Value.Any(formula => formula.Omml.Contains("<m:" + name + ">", StringComparison.Ordinal)))
            .Concat(s_environments.Where(static name => !s_formulas.Value.Any(formula => formula.Latex.Contains(@"\begin{" + name + "}", StringComparison.Ordinal))))
            .Concat(s_commands.Where(static name => !s_formulas.Value.Any(formula => Uses(formula.Latex, name))));
        Assert.AreEqual(string.Empty, string.Join(", ", missing));
    }

    [TestMethod]
    public void EveryFormula_GivesItsGoldenOmml()
    {
        var differences = new StringBuilder();
        foreach ((_, string latex, string expected) in s_formulas.Value)
        {
            string actual;
            try
            {
                actual = WithoutMathFont(OmmlWriteHarness.Write(MathConverter.ParseLatex(latex, display: false)));
            }
            catch (MathParseException e)
            {
                actual = e.Code + " at " + e.Position;
            }

            string golden = expected.Length == 0 ? "<m:oMath/>" : "<m:oMath>" + expected + "</m:oMath>";
            if (!string.Equals(golden, actual, StringComparison.Ordinal))
            {
                differences.Append(latex).Append("\n  golden ").Append(golden).Append("\n  actual ").Append(actual).Append('\n');
            }
        }

        Assert.AreEqual(string.Empty, differences.ToString());
    }

    [TestMethod]
    [Requirement("FR-MTH-123")]
    public void EveryFormula_ReadsBackFromItsLatexAsTheSameStructure()
    {
        var differences = new StringBuilder();
        foreach ((_, string latex, _) in s_formulas.Value)
        {
            MathContent first = MathConverter.ParseLatex(latex, display: false);
            string written = MathConverter.ToLatex(first);
            MathContent second = MathConverter.ParseLatex(written, display: false);
            if (!string.Equals(WithPlainItalics(OmmlWriteHarness.Write(first)), OmmlWriteHarness.Write(second), StringComparison.Ordinal))
            {
                differences.Append(latex).Append("  ->  ").Append(written).Append('\n');
            }
            else if (!string.Equals(written, MathConverter.ToLatex(second), StringComparison.Ordinal))
            {
                differences.Append(latex).Append("  ->  ").Append(written).Append("  ->  ").Append(MathConverter.ToLatex(second)).Append('\n');
            }
        }

        Assert.AreEqual(string.Empty, differences.ToString());
    }

    // What a file cannot hold must not be in the model that the importer makes: bold and italic of normal text once were (T19.20.05).
    [TestMethod]
    [Requirement("FR-MTH-123")]
    public void EveryFormula_IsTheSameAfterAFile()
    {
        var differences = new StringBuilder();
        foreach ((_, string latex, _) in s_formulas.Value)
        {
            MathContent content = MathConverter.ParseLatex(latex, display: false);
            string omml = OmmlWriteHarness.Write(content);
            var read = (MathItem)OmmlReadHarness.Read(omml, out _);
            string before = MathConverter.ToLatex(content);
            string after = MathConverter.ToLatex(read.Content);
            if (!string.Equals(before, after, StringComparison.Ordinal))
            {
                differences.Append(latex).Append("  ->  ").Append(before).Append("  ->  ").Append(after).Append('\n');
            }
        }

        Assert.AreEqual(string.Empty, differences.ToString());
        Assert.AreEqual(@"\textbf{a }\textbf{\textit{b}}\textit{c}\text{d}", MathConverter.ToLatex(((MathItem)OmmlReadHarness.Read(OmmlWriteHarness.Write(MathConverter.ParseLatex(@"\textbf{a \textit{b}}\textit{c}\text{d}", display: false)), out _)).Content));
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Equations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Equations.Latex;

/// <summary>
/// Round trips of the LaTeX writer and reader (T19.07.04, FR-MTH-123): formulas generated from the commands of chapter 19 section 6.3
/// with a fixed seed read back as the same structure.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-123")]
public sealed class LatexRoundTripTests
{
    // 5,000 formulas in five batches, so that a loaded machine does not reach the time limit of one test.
    private const int Formulas = 1000;

    private static readonly string[] s_atoms =
    [
        "a", "b", "x", "y", "n", "0", "1", "2", "+", "-", "=", ",", "(", ")", "[", "]", "|", @"\alpha", @"\beta", @"\Gamma", @"\pi",
        @"\infty", @"\partial", @"\nabla", @"\le", @"\to", @"\times", @"\cdot", @"\pm", @"\in", @"\,", @"\quad", "~", @"\ ", @"\{", @"\}",
        @"\%", @"\#", @"\&", @"\_", @"\$", @"\mathbf{v}", @"\mathrm{dx}", @"\mathit{AB}", @"\boldsymbol{\mu}", @"\mathcal{L}",
        @"\mathfrak{g}", @"\mathbb{R}", @"\mathsf{T}", @"\mathtt{id}", @"\text{if }", @"\text{a  b}", @"\text{50\% \_ \$}", @"\textbf{no}",
        @"\textcolor[HTML]{FF0000}{z}", "f'", "'", "<", ">", "!", "?", ":", ";", "/", ".", "*",
    ];

    private static readonly string[] s_functions = [@"\sin", @"\cos", @"\log", @"\lim", @"\max", @"\det", @"\exp", @"\operatorname{tr}"];

    private static readonly string[] s_accents = [@"\hat", @"\tilde", @"\bar", @"\vec", @"\dot", @"\ddot", @"\check", @"\breve", @"\acute", @"\grave", @"\mathring", @"\overline", @"\underline"];

    private static readonly string[] s_operators = [@"\sum", @"\prod", @"\int", @"\oint", @"\bigcup", @"\bigcap", @"\coprod", @"\iint"];

    private static readonly string[] s_delimiters = ["(", ")", "[", "]", @"\{", @"\}", "|", @"\|", @"\langle", @"\rangle", @"\lfloor", @"\rfloor", @"\lceil", @"\rceil", "."];

    private static readonly string[] s_matrices = ["matrix", "pmatrix", "bmatrix", "Bmatrix", "vmatrix", "Vmatrix", "smallmatrix", "cases", "aligned", "gathered"];

    private Random _random = new(0);

    private string Pick(string[] values)
    {
        return values[_random.Next(values.Length)];
    }

    private string Group(int depth)
    {
        var text = new StringBuilder("{");
        int count = _random.Next(4) == 0 ? 0 : 1 + _random.Next(2);
        for (int i = 0; i < count; i++)
        {
            text.Append(Term(depth + 1));
        }

        return text.Append('}').ToString();
    }

    private string Term(int depth)
    {
        if (depth > 3 || _random.Next(100) < 40)
        {
            return Pick(s_atoms) + " ";
        }

        switch (_random.Next(17))
        {
            case 0:
                return @"\frac" + Group(depth) + Group(depth);
            case 1:
                return _random.Next(2) == 0 ? @"\sqrt" + Group(depth) : @"\sqrt[" + _random.Next(9) + "]" + Group(depth);
            case 2:
                return Group(depth) + "^" + Group(depth);
            case 3:
                return Pick(s_atoms) + "_" + Group(depth);
            case 4:
                return Group(depth) + "_" + Group(depth) + "^" + Group(depth);
            case 5:
                string limits = _random.Next(3) switch { 0 => @"\limits", 1 => @"\nolimits", _ => string.Empty };
                return Pick(s_operators) + limits + (_random.Next(2) == 0 ? "_" + Group(depth) : string.Empty)
                    + (_random.Next(2) == 0 ? "^" + Group(depth) : string.Empty) + Group(depth);
            case 6:
                return @"\left" + Pick(s_delimiters) + " " + Term(depth + 1) + (_random.Next(4) == 0 ? @"\middle| " + Term(depth + 1) : string.Empty)
                    + @"\right" + Pick(s_delimiters) + " ";
            case 7:
                return Pick(s_functions) + " " + (_random.Next(3) == 0 ? "_" + Group(depth) : string.Empty)
                    + (_random.Next(3) == 0 ? "^" + Group(depth) : string.Empty) + Group(depth);
            case 8:
                return Pick(s_accents) + Group(depth);
            case 9:
                string environment = Pick(s_matrices);
                var rows = new StringBuilder(@"\begin{" + environment + "}");
                int columns = environment is "aligned" or "cases" ? 2 : environment == "gathered" ? 1 : 1 + _random.Next(3);
                int count = 1 + _random.Next(3);
                for (int r = 0; r < count; r++)
                {
                    for (int c = 0; c < columns; c++)
                    {
                        rows.Append(c > 0 ? "&" : string.Empty).Append(Term(depth + 1));
                    }

                    rows.Append(r < count - 1 ? @"\\ " : string.Empty);
                }

                return rows.Append(@"\end{" + environment + "}").ToString();
            case 10:
                return @"\binom" + Group(depth) + Group(depth);
            case 11:
                return (_random.Next(2) == 0 ? @"\overbrace" + Group(depth) + "^" : @"\underbrace" + Group(depth) + "_") + Group(depth);
            case 12:
                return (_random.Next(2) == 0 ? @"\overset" : @"\underset") + Group(depth) + Group(depth);
            case 13:
                return (_random.Next(2) == 0 ? @"\xrightarrow" : @"\xleftarrow") + (_random.Next(2) == 0 ? "[" + Pick(s_atoms) + " ]" : string.Empty) + Group(depth);
            case 14:
                return Pick([@"\boxed", @"\cancel", @"\bcancel", @"\xcancel", @"\phantom", @"\hphantom", @"\vphantom", @"\smash", @"\smash[t]", @"\smash[b]"]) + Group(depth);
            case 15:
                return "{}_" + Group(depth) + "^" + Group(depth) + Group(depth);
            default:
                return @"\begin{array}{" + Pick(["lc", "rr", "cl"]) + "}" + Term(depth + 1) + "&" + Term(depth + 1) + @"\end{array}";
        }
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    public void GeneratedFormulas_ReadBackAsTheSameStructure(int batch)
    {
        _random = new Random(19_07_04 + batch);
        int checkedFormulas = 0;
        for (int i = 0; checkedFormulas < Formulas; i++)
        {
            var source = new StringBuilder();
            int terms = 1 + _random.Next(3);
            for (int t = 0; t < terms; t++)
            {
                source.Append(Term(0));
            }

            Assert.IsLessThan(Formulas * 2, i, "Too many generated formulas are not accepted by the reader.");
            MathContent first;
            try
            {
                first = MathConverter.ParseLatex(source.ToString(), false);
            }
            catch (MathParseException)
            {
                continue;
            }

            string latex = MathConverter.ToLatex(first);
            MathContent second;
            try
            {
                second = MathConverter.ParseLatex(latex, false);
            }
            catch (MathParseException e)
            {
                Assert.Fail(source + "\n" + latex + "\n" + e.Position);
                return;
            }


            Assert.AreEqual(MathOmmlSketch.Write(first), MathOmmlSketch.Write(second), $"#{i}: {source} -> {latex}");
            Assert.AreEqual(latex, MathConverter.ToLatex(second), $"#{i}: {source}");
            checkedFormulas++;
        }
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using PowerSharp.Equations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Equations.Latex;

/// <summary>Tests of the generated LaTeX symbol table (T19.08.01, FR-MTH-111).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-111")]
public sealed class LatexSymbolTests
{
    // ---- Counts and uniqueness ----

    [TestMethod]
    public void Table_HasAtLeast600Commands()
    {
        Assert.IsGreaterThanOrEqualTo(600, LatexSymbols.Count);
        Assert.IsLessThan(LatexSymbols.Count, LatexSymbols.CharacterCount);
        Assert.IsGreaterThanOrEqualTo(500, LatexSymbols.CharacterCount);
    }

    [TestMethod]
    public void Table_IsSortedOrdinallyWithoutDuplicates_AndEveryCommandResolvesToItself()
    {
        string? previous = null;
        for (int i = 0; i < LatexSymbols.Count; i++)
        {
            string command = LatexSymbols.GetCommand(i).ToString();
            if (previous is not null)
            {
                Assert.IsLessThan(0, string.CompareOrdinal(previous, command), $"{previous} must sort before {command}");
            }

            Assert.IsLessThanOrEqualTo(LatexSymbols.MaxCommandLength, command.Length, command);
            Assert.IsTrue(LatexSymbols.TryGetSymbol(command, out LatexSymbol symbol), command);
            LatexSymbol byIndex = LatexSymbols.GetSymbol(i);
            Assert.AreEqual(byIndex.CodePoint, symbol.CodePoint, command);
            Assert.AreEqual(byIndex.Kind, symbol.Kind, command);
            Assert.AreEqual(byIndex.Package, symbol.Package, command);
            Assert.AreEqual(byIndex.IsAlias, symbol.IsAlias, command);
            Assert.IsTrue(LatexSymbols.TryGetCodePoint(command, out int codePoint), command);
            Assert.AreEqual(symbol.CodePoint, codePoint, command);
            previous = command;
        }
    }

    [TestMethod]
    public void CommandNames_AreLettersOnlyOrOneNonLetterCharacter()
    {
        for (int i = 0; i < LatexSymbols.Count; i++)
        {
            string command = LatexSymbols.GetCommand(i).ToString();
            bool letters = command.All(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z');
            Assert.IsTrue(letters || (command.Length == 1 && command[0] is > ' ' and <= '~'), command);
        }
    }

    [TestMethod]
    public void CodePoints_AreAssignedScalarValuesAndEveryCharacterHasOnePreferredCommand()
    {
        var preferred = new Dictionary<int, string>();
        for (int i = 0; i < LatexSymbols.Count; i++)
        {
            string command = LatexSymbols.GetCommand(i).ToString();
            LatexSymbol symbol = LatexSymbols.GetSymbol(i);
            Assert.IsTrue(symbol.CodePoint is >= 0x20 and <= 0x10FFFF and not (>= 0xD800 and <= 0xDFFF), command);
            if (!symbol.IsAlias)
            {
                Assert.IsTrue(preferred.TryAdd(symbol.CodePoint, command), $"{command} and {preferred.GetValueOrDefault(symbol.CodePoint)} are both preferred for U+{symbol.CodePoint:X4}");
            }
        }

        Assert.HasCount(LatexSymbols.CharacterCount, preferred);
        for (int i = 0; i < LatexSymbols.Count; i++)
        {
            LatexSymbol symbol = LatexSymbols.GetSymbol(i);
            Assert.IsTrue(LatexSymbols.TryGetCommand(symbol.CodePoint, out ReadOnlySpan<char> command), $"U+{symbol.CodePoint:X4}");
            Assert.AreEqual(preferred[symbol.CodePoint], command.ToString());
            if (!symbol.IsAlias)
            {
                Assert.AreEqual(LatexSymbols.GetCommand(i).ToString(), command.ToString());
            }
        }
    }

    // ---- Sample mappings ----

    [TestMethod]
    [DataRow("alpha", 0x03B1)]
    [DataRow("omega", 0x03C9)]
    [DataRow("Gamma", 0x0393)]
    [DataRow("Omega", 0x03A9)]
    [DataRow("epsilon", 0x03F5)]
    [DataRow("varepsilon", 0x03B5)]
    [DataRow("phi", 0x03D5)]
    [DataRow("varphi", 0x03C6)]
    [DataRow("leq", 0x2264)]
    [DataRow("le", 0x2264)]
    [DataRow("geq", 0x2265)]
    [DataRow("neq", 0x2260)]
    [DataRow("approx", 0x2248)]
    [DataRow("equiv", 0x2261)]
    [DataRow("in", 0x2208)]
    [DataRow("notin", 0x2209)]
    [DataRow("subseteq", 0x2286)]
    [DataRow("pm", 0x00B1)]
    [DataRow("times", 0x00D7)]
    [DataRow("cdot", 0x22C5)]
    [DataRow("oplus", 0x2295)]
    [DataRow("cup", 0x222A)]
    [DataRow("rightarrow", 0x2192)]
    [DataRow("to", 0x2192)]
    [DataRow("Rightarrow", 0x21D2)]
    [DataRow("Leftrightarrow", 0x21D4)]
    [DataRow("iff", 0x27FA)]
    [DataRow("mapsto", 0x21A6)]
    [DataRow("sum", 0x2211)]
    [DataRow("prod", 0x220F)]
    [DataRow("int", 0x222B)]
    [DataRow("oint", 0x222E)]
    [DataRow("bigcup", 0x22C3)]
    [DataRow("langle", 0x27E8)]
    [DataRow("rangle", 0x27E9)]
    [DataRow("lfloor", 0x230A)]
    [DataRow("lbrace", 0x007B)]
    [DataRow("{", 0x007B)]
    [DataRow("}", 0x007D)]
    [DataRow("|", 0x2016)]
    [DataRow("Vert", 0x2016)]
    [DataRow("vert", 0x007C)]
    [DataRow("infty", 0x221E)]
    [DataRow("partial", 0x2202)]
    [DataRow("nabla", 0x2207)]
    [DataRow("forall", 0x2200)]
    [DataRow("exists", 0x2203)]
    [DataRow("emptyset", 0x2205)]
    [DataRow("varnothing", 0x2205)]
    [DataRow("aleph", 0x2135)]
    [DataRow("hbar", 0x210F)]
    [DataRow("ell", 0x2113)]
    [DataRow("ldots", 0x2026)]
    [DataRow("cdots", 0x22EF)]
    [DataRow("vdots", 0x22EE)]
    [DataRow("ddots", 0x22F1)]
    [DataRow("leqslant", 0x2A7D)]
    [DataRow("nexists", 0x2204)]
    [DataRow("Bbbk", 0x1D55C)]
    [DataRow("therefore", 0x2234)]
    [DataRow("checkmark", 0x2713)]
    [DataRow("$", 0x0024)]
    [DataRow(",", 0x2009)]
    [DataRow(":", 0x205F)]
    [DataRow(";", 0x2004)]
    [DataRow("quad", 0x2003)]
    public void Command_MapsToItsCodePoint(string command, int expected)
    {
        Assert.IsTrue(LatexSymbols.TryGetCodePoint(command, out int codePoint), command);
        Assert.AreEqual(expected, codePoint, command);
    }

    [TestMethod]
    [DataRow("alpha", "Greek", "Latex", false)]
    [DataRow("Delta", "Greek", "Latex", false)]
    [DataRow("digamma", "Greek", "Amssymb", false)]
    [DataRow("leq", "Relation", "Latex", false)]
    [DataRow("le", "Relation", "Latex", true)]
    [DataRow("leqslant", "Relation", "Amssymb", false)]
    [DataRow("times", "BinaryOperator", "Latex", false)]
    [DataRow("ltimes", "BinaryOperator", "Amssymb", false)]
    [DataRow("rightarrow", "Arrow", "Latex", false)]
    [DataRow("to", "Arrow", "Latex", true)]
    [DataRow("twoheadrightarrow", "Arrow", "Amssymb", false)]
    [DataRow("sum", "LargeOperator", "Latex", false)]
    [DataRow("iint", "LargeOperator", "Extra", false)]
    [DataRow("langle", "Delimiter", "Latex", false)]
    [DataRow("infty", "Ordinary", "Latex", false)]
    [DataRow("hbar", "Letter", "Latex", false)]
    [DataRow("hslash", "Letter", "Amssymb", true)]
    [DataRow(",", "Space", "Latex", false)]
    public void Command_HasKindPackageAndAliasFlag(string command, string kind, string package, bool isAlias)
    {
        Assert.IsTrue(LatexSymbols.TryGetSymbol(command, out LatexSymbol symbol), command);
        Assert.AreEqual(kind, symbol.Kind.ToString(), command);
        Assert.AreEqual(package, symbol.Package.ToString(), command);
        Assert.AreEqual(isAlias, symbol.IsAlias, command);
    }

    [TestMethod]
    [DataRow(0x03B1, "alpha")]
    [DataRow(0x2264, "leq")]
    [DataRow(0x2192, "rightarrow")]
    [DataRow(0x221E, "infty")]
    [DataRow(0x2211, "sum")]
    [DataRow(0x2205, "emptyset")]
    [DataRow(0x2016, "Vert")]
    [DataRow(0x007B, "lbrace")]
    [DataRow(0x27FA, "Longleftrightarrow")]
    [DataRow(0x2009, ",")]
    public void ToLatexCommand_IsThePrimaryNameNotTheAlias(int codePoint, string expected)
    {
        Assert.IsTrue(LatexSymbols.TryGetCommand(codePoint, out ReadOnlySpan<char> command));
        Assert.AreEqual(expected, command.ToString());
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("Alpha1")]
    [DataRow("ALPHA")]
    [DataRow("nosuchcommand")]
    [DataRow("alphabeta")]
    [DataRow("\\alpha")]
    [DataRow("alph")]
    [DataRow("sqrt")]
    [DataRow("frac")]
    public void UnknownCommands_AreNotFound(string command)
    {
        Assert.IsFalse(LatexSymbols.TryGetSymbol(command, out _), command);
        Assert.IsFalse(LatexSymbols.TryGetCodePoint(command, out int codePoint), command);
        Assert.AreEqual(0, codePoint);
    }

    [TestMethod]
    [DataRow(0x61)]
    [DataRow(0x1)]
    [DataRow(0x2FFFF)]
    [DataRow(0x10FFFF)]
    public void CharactersWithoutACommand_AreNotFound(int codePoint)
    {
        Assert.IsFalse(LatexSymbols.TryGetCommand(codePoint, out ReadOnlySpan<char> command));
        Assert.IsTrue(command.IsEmpty);
    }

    [TestMethod]
    public void Lookup_IsCaseSensitive()
    {
        Assert.IsTrue(LatexSymbols.TryGetCodePoint("Delta", out int upper));
        Assert.IsTrue(LatexSymbols.TryGetCodePoint("delta", out int lower));
        Assert.AreNotEqual(upper, lower);
        Assert.IsFalse(LatexSymbols.TryGetCodePoint("DELTA", out _));
    }

    [TestMethod]
    public void GetCommandAndGetSymbol_RejectOutOfRangeIndexes()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => LatexSymbols.GetCommand(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => LatexSymbols.GetCommand(LatexSymbols.Count));
        Assert.Throws<ArgumentOutOfRangeException>(() => LatexSymbols.GetSymbol(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => LatexSymbols.GetSymbol(LatexSymbols.Count));
    }

    // ---- Coverage of the categories of FR-MTH-111 ----

    [TestMethod]
    public void EveryCategoryOfFrMth111_IsCovered()
    {
        var kinds = new Dictionary<LatexSymbolKind, int>();
        var packages = new Dictionary<LatexPackage, int>();
        for (int i = 0; i < LatexSymbols.Count; i++)
        {
            LatexSymbol symbol = LatexSymbols.GetSymbol(i);
            kinds[symbol.Kind] = kinds.GetValueOrDefault(symbol.Kind) + 1;
            packages[symbol.Package] = packages.GetValueOrDefault(symbol.Package) + 1;
        }

        Assert.IsGreaterThanOrEqualTo(45, kinds[LatexSymbolKind.Greek]);
        Assert.IsGreaterThanOrEqualTo(100, kinds[LatexSymbolKind.Relation]);
        Assert.IsGreaterThanOrEqualTo(50, kinds[LatexSymbolKind.BinaryOperator]);
        Assert.IsGreaterThanOrEqualTo(60, kinds[LatexSymbolKind.Arrow]);
        Assert.IsGreaterThanOrEqualTo(25, kinds[LatexSymbolKind.LargeOperator]);
        Assert.IsGreaterThanOrEqualTo(25, kinds[LatexSymbolKind.Delimiter]);
        Assert.IsGreaterThanOrEqualTo(40, kinds[LatexSymbolKind.Ordinary]);
        Assert.IsGreaterThanOrEqualTo(10, kinds[LatexSymbolKind.Letter]);
        Assert.IsGreaterThanOrEqualTo(250, packages[LatexPackage.Latex]);
        Assert.IsGreaterThanOrEqualTo(150, packages[LatexPackage.Amssymb]);
    }

    [TestMethod]
    public void EveryGreekLetterOfTheAlphabet_HasACommandInBothCases()
    {
        string[] lower = ["alpha", "beta", "gamma", "delta", "zeta", "eta", "theta", "iota", "kappa", "lambda", "mu", "nu", "xi", "pi", "rho", "sigma", "tau", "upsilon", "chi", "psi", "omega"];
        foreach (string name in lower)
        {
            Assert.IsTrue(LatexSymbols.TryGetCodePoint(name, out int small), name);
            Assert.IsTrue(small is >= 0x03B1 and <= 0x03C9, name);
        }

        string[] upper = ["Gamma", "Delta", "Theta", "Lambda", "Xi", "Pi", "Sigma", "Upsilon", "Phi", "Psi", "Omega"];
        foreach (string name in upper)
        {
            Assert.IsTrue(LatexSymbols.TryGetCodePoint(name, out int capital), name);
            Assert.IsTrue(capital is >= 0x0391 and <= 0x03A9, name);
        }
    }

    // ---- Agreement with the Unicode data ----

    // LaTeX classes a few characters differently from MathClass.txt: the kind of the symbol table follows LaTeX (TeX atom classes),
    // so these code points are the documented differences, not table errors.
    private static readonly HashSet<int> s_latexClassDiffers =
    [
        0x03A5, 0x03C2, 0x03F6, 0x2020, 0x2021, 0x223E, 0x223F, 0x23B0, 0x23B1, 0x25C0, 0x25B6, 0x25EF, 0x2A1D, 0x2A1F, 0x2B1D,
    ];

    [TestMethod]
    public void MathClassOfEachKind_MatchesUnicodeMathClassTxt()
    {
        Dictionary<int, UnicodeMathClass> classes = EquationTestData.ReadMathClassFile();
        var problems = new List<string>();
        for (int i = 0; i < LatexSymbols.Count; i++)
        {
            LatexSymbol symbol = LatexSymbols.GetSymbol(i);
            string command = LatexSymbols.GetCommand(i).ToString();
            UnicodeMathClass[]? allowed = symbol.Kind switch
            {
                LatexSymbolKind.Greek => [UnicodeMathClass.Alphabetic],
                LatexSymbolKind.Relation or LatexSymbolKind.Arrow => [UnicodeMathClass.Relation],
                LatexSymbolKind.LargeOperator => [UnicodeMathClass.Large],
                LatexSymbolKind.BinaryOperator => [UnicodeMathClass.Binary, UnicodeMathClass.Vary],
                LatexSymbolKind.Delimiter => [UnicodeMathClass.Opening, UnicodeMathClass.Closing, UnicodeMathClass.Fence],
                _ => null,
            };
            if (allowed is null || s_latexClassDiffers.Contains(symbol.CodePoint))
            {
                continue;
            }

            if (!classes.TryGetValue(symbol.CodePoint, out UnicodeMathClass actual))
            {
                actual = UnicodeMathClass.Normal;
            }

            if (Array.IndexOf(allowed, actual) < 0)
            {
                problems.Add($"\\{command} (U+{symbol.CodePoint:X4}, {symbol.Kind}) has math class {actual}");
            }
        }

        Assert.IsEmpty(problems, string.Join("; ", problems));
    }

    [TestMethod]
    public void EveryCodePoint_IsAnAssignedCharacterOfUnicodeData()
    {
        var wanted = new HashSet<int>();
        for (int i = 0; i < LatexSymbols.Count; i++)
        {
            wanted.Add(LatexSymbols.GetSymbol(i).CodePoint);
        }

        Dictionary<int, EquationTestData.UnicodeDataRow> rows = EquationTestData.ReadUnicodeData(wanted);
        foreach (int codePoint in wanted)
        {
            Assert.IsTrue(rows.ContainsKey(codePoint), $"U+{codePoint:X4} is not in UnicodeData.txt");
            Assert.IsFalse(rows[codePoint].Category.StartsWith('C'), $"U+{codePoint:X4} is a control, format or unassigned character");
        }
    }

    [TestMethod]
    public void SpacingCommands_FollowTheOutputRulesOfSection6_4()
    {
        // Chapter 19 section 6.4 item 5: U+2009 \, U+205F \: U+2004 \; U+2003 \quad.
        Assert.IsTrue(LatexSymbols.TryGetCommand(0x2009, out ReadOnlySpan<char> thin));
        Assert.AreEqual(",", thin.ToString());
        Assert.IsTrue(LatexSymbols.TryGetCommand(0x205F, out ReadOnlySpan<char> medium));
        Assert.AreEqual(":", medium.ToString());
        Assert.IsTrue(LatexSymbols.TryGetCommand(0x2004, out ReadOnlySpan<char> thick));
        Assert.AreEqual(";", thick.ToString());
        Assert.IsTrue(LatexSymbols.TryGetCommand(0x2003, out ReadOnlySpan<char> quad));
        Assert.AreEqual("quad", quad.ToString());
    }

    // ---- The generated file matches its source ----

    [TestMethod]
    public void GeneratedTable_MatchesSymbolsJson()
    {
        string path = Path.Combine(EquationTestData.RepositoryRoot(), "src", "PowerSharp", "Equations", "Latex", "Symbols.json");
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        int commands = 0;
        foreach (JsonElement group in document.RootElement.GetProperty("groups").EnumerateArray())
        {
            foreach (JsonProperty symbol in group.GetProperty("symbols").EnumerateObject())
            {
                int expected = int.Parse(symbol.Value.GetString()!, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
                Assert.IsTrue(LatexSymbols.TryGetSymbol(symbol.Name, out LatexSymbol found), symbol.Name);
                Assert.AreEqual(expected, found.CodePoint, symbol.Name);
                Assert.IsFalse(found.IsAlias, symbol.Name);
                Assert.AreEqual(group.GetProperty("kind").GetString(), found.Kind.ToString(), symbol.Name);
                Assert.AreEqual(group.GetProperty("package").GetString(), found.Package.ToString(), symbol.Name);
                commands++;
            }

            if (group.TryGetProperty("aliases", out JsonElement aliases))
            {
                foreach (JsonProperty alias in aliases.EnumerateObject())
                {
                    Assert.IsTrue(LatexSymbols.TryGetSymbol(alias.Name, out LatexSymbol found), alias.Name);
                    Assert.IsTrue(LatexSymbols.TryGetCodePoint(alias.Value.GetString()!, out int target), alias.Name);
                    Assert.AreEqual(target, found.CodePoint, alias.Name);
                    Assert.IsTrue(found.IsAlias, alias.Name);
                    commands++;
                }
            }
        }

        Assert.AreEqual(LatexSymbols.Count, commands, "LatexSymbols.g.cs is out of date; run tools/MathTablesGen");
    }
}

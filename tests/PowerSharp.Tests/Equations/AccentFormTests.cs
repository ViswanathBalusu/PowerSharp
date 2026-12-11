// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Equations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Equations;

/// <summary>Tests of the accent and delimiter forms (T19.08.03, FR-MTH-187, FR-MTH-114, chapter 19 sections 6.3 and 6.6.4).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-187")]
public sealed class AccentFormTests
{
    // ---- Accents: the commands of chapter 19 section 6.3 ----

    [TestMethod]
    [DataRow("hat", 0x0302)]
    [DataRow("widehat", 0x0302)]
    [DataRow("check", 0x030C)]
    [DataRow("widecheck", 0x030C)]
    [DataRow("tilde", 0x0303)]
    [DataRow("widetilde", 0x0303)]
    [DataRow("acute", 0x0301)]
    [DataRow("grave", 0x0300)]
    [DataRow("dot", 0x0307)]
    [DataRow("ddot", 0x0308)]
    [DataRow("dddot", 0x20DB)]
    [DataRow("ddddot", 0x20DC)]
    [DataRow("breve", 0x0306)]
    [DataRow("bar", 0x0305)]
    [DataRow("vec", 0x20D7)]
    [DataRow("mathring", 0x030A)]
    [DataRow("overleftarrow", 0x20D6)]
    [DataRow("overrightarrow", 0x20D7)]
    [DataRow("overleftrightarrow", 0x20E1)]
    public void AccentCommand_MapsToItsCombiningCharacter(string command, int combining)
    {
        Assert.IsTrue(AccentForms.TryGetByCommand(command, out AccentForm form), command);
        Assert.AreEqual(combining, form.Combining, command);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("Hat")]
    [DataRow("underline")]
    [DataRow("overline")]
    [DataRow("alpha")]
    [DataRow("overbrace")]
    public void NonAccentCommands_AreNotFound(string command)
    {
        Assert.IsFalse(AccentForms.TryGetByCommand(command, out _), command);
    }

    [TestMethod]
    [DataRow(0x0302, "hat", "widehat")]
    [DataRow(0x0303, "tilde", "widetilde")]
    [DataRow(0x030C, "check", "widecheck")]
    [DataRow(0x20D7, "vec", "overrightarrow")]
    public void NarrowAndWideCommands_ShareTheForm(int combining, string narrow, string wide)
    {
        Assert.IsTrue(AccentForms.TryGet(combining, out AccentForm form));
        Assert.AreEqual(narrow, form.Command);
        Assert.AreEqual(wide, form.WideCommand);
        Assert.IsTrue(AccentForms.TryGetByCommand(narrow, out AccentForm byNarrow));
        Assert.IsTrue(AccentForms.TryGetByCommand(wide, out AccentForm byWide));
        Assert.AreEqual(form, byNarrow);
        Assert.AreEqual(form, byWide);
    }

    // ---- Spacing forms ----

    [TestMethod]
    [DataRow(0x0300, 0x0060)]
    [DataRow(0x0301, 0x00B4)]
    [DataRow(0x0302, 0x02C6)]
    [DataRow(0x0303, 0x02DC)]
    [DataRow(0x0304, 0x00AF)]
    [DataRow(0x0305, 0x203E)]
    [DataRow(0x0306, 0x02D8)]
    [DataRow(0x0307, 0x02D9)]
    [DataRow(0x0308, 0x00A8)]
    [DataRow(0x030A, 0x02DA)]
    [DataRow(0x030B, 0x02DD)]
    [DataRow(0x030C, 0x02C7)]
    [DataRow(0x20D6, 0x2190)]
    [DataRow(0x20D7, 0x2192)]
    [DataRow(0x20E1, 0x2194)]
    [DataRow(0x20DB, 0x20DB)]
    public void SpacingForm_OfTheCombiningAccent(int combining, int spacing)
    {
        Assert.AreEqual(spacing, AccentForms.GetSpacingForm(combining));
    }

    [TestMethod]
    public void SpacingForm_OfASpacingCharacterOrAnUnknownOne_IsItself()
    {
        Assert.AreEqual(0x02C6, AccentForms.GetSpacingForm(0x02C6));
        Assert.AreEqual('x', AccentForms.GetSpacingForm('x'));
        Assert.AreEqual(0x1F600, AccentForms.GetSpacingForm(0x1F600));
    }

    [TestMethod]
    public void SpacingForms_AreTheUnicodeSpacingClonesWhereUnicodeDataNamesOne()
    {
        // A spacing clone has the compatibility decomposition "<compat> 0020 <mark>" in UnicodeData.txt.
        var codePoints = new List<int>();
        foreach (AccentForm form in AccentForms.All)
        {
            codePoints.Add(form.Combining);
            codePoints.Add(form.Spacing);
        }

        Dictionary<int, EquationTestData.UnicodeDataRow> rows = EquationTestData.ReadUnicodeData(codePoints);
        int clones = 0;
        foreach (AccentForm form in AccentForms.All)
        {
            string decomposition = rows[form.Spacing].Decomposition;
            if (decomposition.StartsWith("<compat> 0020 ", StringComparison.Ordinal))
            {
                Assert.AreEqual(
                    "<compat> 0020 " + form.Combining.ToString("X4", CultureInfo.InvariantCulture),
                    decomposition,
                    $"U+{form.Spacing:X4} is not the spacing clone of U+{form.Combining:X4}");
                clones++;
            }
        }

        // 0301, 0303, 0304, 0305, 0306, 0307, 0308, 030A, 030B, 0327, 0328.
        Assert.IsGreaterThanOrEqualTo(11, clones);
        foreach (int combining in new[] { 0x0301, 0x0303, 0x0304, 0x0305, 0x0306, 0x0307, 0x0308, 0x030A, 0x030B })
        {
            AccentForms.TryGet(combining, out AccentForm form);
            Assert.AreEqual("<compat> 0020 " + combining.ToString("X4", CultureInfo.InvariantCulture), rows[form.Spacing].Decomposition, $"U+{combining:X4}");
        }
    }

    [TestMethod]
    public void Combining_IsAMarkOfTheRightPosition_AndSpacingIsNotAMark()
    {
        var codePoints = new List<int>();
        foreach (AccentForm form in AccentForms.All)
        {
            codePoints.Add(form.Combining);
            codePoints.Add(form.Spacing);
        }

        Dictionary<int, EquationTestData.UnicodeDataRow> rows = EquationTestData.ReadUnicodeData(codePoints);
        foreach (AccentForm form in AccentForms.All)
        {
            EquationTestData.UnicodeDataRow mark = rows[form.Combining];
            Assert.AreEqual("Mn", mark.Category, $"U+{form.Combining:X4}");
            if (form.Position == AccentPosition.Over)
            {
                Assert.AreEqual(230, mark.CombiningClass, $"U+{form.Combining:X4} is not an above mark");
            }
            else
            {
                // Below (220) or attached below (202).
                Assert.IsTrue(mark.CombiningClass is 220 or 202, $"U+{form.Combining:X4} is not a below mark");
            }

            if (form.Spacing != form.Combining)
            {
                Assert.AreNotEqual("Mn", rows[form.Spacing].Category, $"U+{form.Spacing:X4} must be a spacing character");
            }
        }
    }

    [TestMethod]
    public void Combining_IsDiacriticInMathClassWhereTheFileListsIt()
    {
        Dictionary<int, UnicodeMathClass> classes = EquationTestData.ReadMathClassFile();
        foreach (AccentForm form in AccentForms.All)
        {
            if (classes.TryGetValue(form.Combining, out UnicodeMathClass mathClass))
            {
                Assert.AreEqual(UnicodeMathClass.Diacritic, mathClass, $"U+{form.Combining:X4}");
            }
        }
    }

    // ---- Stretchiness ----

    [TestMethod]
    [DataRow(0x0302, true)]
    [DataRow(0x0303, true)]
    [DataRow(0x030C, true)]
    [DataRow(0x0305, true)]
    [DataRow(0x20D6, true)]
    [DataRow(0x20D7, true)]
    [DataRow(0x20E1, true)]
    [DataRow(0x0300, false)]
    [DataRow(0x0301, false)]
    [DataRow(0x0306, false)]
    [DataRow(0x0307, false)]
    [DataRow(0x0308, false)]
    [DataRow(0x030A, false)]
    [DataRow(0x20DB, false)]
    [DataRow(0x20DC, false)]
    [DataRow(0x02C6, true)]
    [DataRow(0x02D9, false)]
    [DataRow(0x0041, false)]
    public void IsStretchy_FollowsTheMathMlOperatorDictionary(int accent, bool expected)
    {
        Assert.AreEqual(expected, AccentForms.IsStretchy(accent));
    }

    [TestMethod]
    public void FlattenedForms_AreForTheTopAccentsNotForArrowsAndBars()
    {
        foreach (int combining in new[] { 0x0300, 0x0301, 0x0302, 0x0303, 0x0306, 0x0307, 0x0308, 0x030A, 0x030C })
        {
            Assert.IsTrue(AccentForms.TryGet(combining, out AccentForm form));
            Assert.IsTrue(form.AllowsFlattened, $"U+{combining:X4}");
        }

        foreach (int combining in new[] { 0x0305, 0x20D6, 0x20D7, 0x20DB, 0x20E1 })
        {
            Assert.IsTrue(AccentForms.TryGet(combining, out AccentForm form));
            Assert.IsFalse(form.AllowsFlattened, $"U+{combining:X4}");
        }
    }

    // ---- Lookup by character ----

    [TestMethod]
    public void TryGet_FindsByCombiningAndBySpacingForm()
    {
        Assert.IsTrue(AccentForms.TryGet(0x0302, out AccentForm byCombining));
        Assert.IsTrue(AccentForms.TryGet(0x02C6, out AccentForm bySpacing));
        Assert.AreEqual(byCombining, bySpacing);
        Assert.IsFalse(AccentForms.TryGet('a', out _));
    }

    [TestMethod]
    public void TryGet_ArrowSpacingForm_SelectsByPosition()
    {
        Assert.IsTrue(AccentForms.TryGet(0x2192, out AccentForm over));
        Assert.AreEqual(0x20D7, over.Combining);
        Assert.AreEqual(AccentPosition.Over, over.Position);
        Assert.IsTrue(AccentForms.TryGet(0x2192, out AccentForm under, AccentPosition.Under));
        Assert.AreEqual(0x20EF, under.Combining);
        Assert.AreEqual(AccentPosition.Under, under.Position);
    }

    [TestMethod]
    public void Table_HasUniqueCombiningCharactersAndCommands()
    {
        var combining = new HashSet<int>();
        var commands = new HashSet<string>(StringComparer.Ordinal);
        foreach (AccentForm form in AccentForms.All)
        {
            Assert.IsTrue(combining.Add(form.Combining), $"U+{form.Combining:X4}");
            foreach (string? command in new[] { form.Command, form.WideCommand })
            {
                if (command is not null)
                {
                    Assert.IsTrue(commands.Add(command), command);
                }
            }
        }

        Assert.IsGreaterThanOrEqualTo(16, AccentForms.All.Count(f => f.Position == AccentPosition.Over));
        Assert.IsGreaterThanOrEqualTo(6, AccentForms.All.Count(f => f.Position == AccentPosition.Under));
    }

    // ---- Delimiters ----

    [TestMethod]
    [DataRow('(', "(")]
    [DataRow(')', ")")]
    [DataRow('[', "[")]
    [DataRow('{', "\\{")]
    [DataRow('}', "\\}")]
    [DataRow(0x27E8, "\\langle")]
    [DataRow(0x27E9, "\\rangle")]
    [DataRow(0x230A, "\\lfloor")]
    [DataRow(0x2309, "\\rceil")]
    [DataRow('|', "|")]
    [DataRow(0x2016, "\\|")]
    [DataRow('/', "/")]
    [DataRow('\\', "\\backslash")]
    [DataRow(0x2191, "\\uparrow")]
    [DataRow(0x21D5, "\\Updownarrow")]
    [DataRow(0x27E6, "\\llbracket")]
    public void DelimiterCharacter_MapsToItsLatexName(int codePoint, string name)
    {
        Assert.IsTrue(DelimiterForms.TryGetLatexName(codePoint, out string actual));
        Assert.AreEqual(name, actual);
        Assert.IsTrue(DelimiterForms.TryGet(codePoint, out DelimiterForm form));
        Assert.AreEqual(name, form.LatexName);
    }

    [TestMethod]
    [DataRow('x')]
    [DataRow('+')]
    [DataRow(0x03B1)]
    [DataRow(0x302)]
    public void NonDelimiters_HaveNoLatexName(int codePoint)
    {
        Assert.IsFalse(DelimiterForms.TryGetLatexName(codePoint, out string name));
        Assert.AreEqual(string.Empty, name);
        Assert.IsFalse(DelimiterForms.TryGet(codePoint, out _));
    }

    [TestMethod]
    [DataRow("(", '(')]
    [DataRow("|", '|')]
    [DataRow("/", '/')]
    [DataRow("\\langle", 0x27E8)]
    [DataRow("\\lbrace", '{')]
    [DataRow("\\{", '{')]
    [DataRow("\\}", '}')]
    [DataRow("\\|", 0x2016)]
    [DataRow("\\Vert", 0x2016)]
    [DataRow("\\lVert", 0x2016)]
    [DataRow("\\vert", '|')]
    [DataRow("\\lvert", '|')]
    [DataRow("\\lceil", 0x2308)]
    [DataRow("\\backslash", '\\')]
    [DataRow("\\downarrow", 0x2193)]
    public void LatexToken_NamesTheDelimiter(string token, int codePoint)
    {
        Assert.IsTrue(DelimiterForms.TryGetByLatexName(token, out DelimiterForm form), token);
        Assert.AreEqual(codePoint, form.CodePoint, token);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(".")]
    [DataRow("x")]
    [DataRow("ab")]
    [DataRow("\\")]
    [DataRow("\\alpha")]
    [DataRow("\\sum")]
    [DataRow("\\nosuchcommand")]
    [DataRow("langle")]
    public void LatexToken_ThatIsNoDelimiter_IsRejected(string token)
    {
        Assert.IsFalse(DelimiterForms.TryGetByLatexName(token, out _), token);
    }

    [TestMethod]
    public void NullDelimiter_IsTheDot()
    {
        Assert.IsTrue(DelimiterForms.IsNullDelimiter("."));
        Assert.IsFalse(DelimiterForms.IsNullDelimiter(".."));
        Assert.IsFalse(DelimiterForms.IsNullDelimiter(string.Empty));
        Assert.IsFalse(DelimiterForms.IsNullDelimiter("("));
    }

    [TestMethod]
    public void Delimiters_ArePairedByTheirCounterpartAndRole()
    {
        foreach (DelimiterForm form in DelimiterForms.All)
        {
            Assert.IsTrue(DelimiterForms.TryGet(form.Counterpart, out DelimiterForm other), $"U+{form.CodePoint:X4}");
            Assert.AreEqual(form.CodePoint, other.Counterpart, $"U+{form.CodePoint:X4}");
            switch (form.Role)
            {
                case DelimiterRole.Open:
                    Assert.AreEqual(DelimiterRole.Close, other.Role, $"U+{form.CodePoint:X4}");
                    break;
                case DelimiterRole.Close:
                    Assert.AreEqual(DelimiterRole.Open, other.Role, $"U+{form.CodePoint:X4}");
                    break;
                default:
                    Assert.AreEqual(form.CodePoint, form.Counterpart, $"U+{form.CodePoint:X4}");
                    break;
            }
        }

        Assert.AreEqual(DelimiterForms.All.Count, DelimiterForms.All.Select(f => f.CodePoint).Distinct().Count());
        Assert.AreEqual(DelimiterForms.All.Count, DelimiterForms.All.Select(f => f.LatexName).Distinct(StringComparer.Ordinal).Count());
    }

    [TestMethod]
    public void DelimiterLatexNames_AgreeWithTheSymbolTable()
    {
        foreach (DelimiterForm form in DelimiterForms.All)
        {
            string name = form.LatexName;
            if (name[0] == '\\')
            {
                Assert.IsTrue(LatexSymbols.TryGetCodePoint(name.AsSpan(1), out int codePoint), name);
                Assert.AreEqual(form.CodePoint, codePoint, name);
            }
            else
            {
                Assert.AreEqual(1, name.Length, name);
                Assert.AreEqual(form.CodePoint, (int)name[0], name);
            }

            Assert.IsTrue(DelimiterForms.TryGetByLatexName(name, out DelimiterForm back), name);
            Assert.AreEqual(form, back, name);
        }
    }

    [TestMethod]
    public void DelimiterRoles_AgreeWithMathClassWhereTheClassIsOpeningOrClosing()
    {
        Dictionary<int, UnicodeMathClass> classes = EquationTestData.ReadMathClassFile();
        foreach (DelimiterForm form in DelimiterForms.All)
        {
            // Angle brackets < > and the moustaches are relations in MathClass.txt; the pairs need no check there.
            if (!classes.TryGetValue(form.CodePoint, out UnicodeMathClass mathClass) || mathClass is UnicodeMathClass.Relation or UnicodeMathClass.Binary)
            {
                continue;
            }

            UnicodeMathClass expected = form.Role switch
            {
                DelimiterRole.Open => UnicodeMathClass.Opening,
                DelimiterRole.Close => UnicodeMathClass.Closing,
                _ => UnicodeMathClass.Fence,
            };
            Assert.AreEqual(expected, mathClass, $"U+{form.CodePoint:X4} ({form.LatexName})");
        }
    }

    [TestMethod]
    public void DelimiterTable_CoversTheDelimitersOfLatex()
    {
        // The delimiters LaTeX accepts after \left: ( ) [ ] \{ \} \lfloor \rfloor \lceil \rceil \langle \rangle / \backslash | \| and the six arrows.
        string[] names = ["(", ")", "[", "]", "\\{", "\\}", "\\lfloor", "\\rfloor", "\\lceil", "\\rceil", "\\langle", "\\rangle", "/", "\\backslash", "|", "\\|", "\\uparrow", "\\downarrow", "\\updownarrow", "\\Uparrow", "\\Downarrow", "\\Updownarrow"];
        foreach (string name in names)
        {
            Assert.IsTrue(DelimiterForms.TryGetByLatexName(name, out _), name);
        }

        Assert.IsGreaterThanOrEqualTo(30, DelimiterForms.All.Count);
    }

    [TestMethod]
    [DataRow('(', true)]
    [DataRow('[', true)]
    [DataRow('{', true)]
    [DataRow('|', true)]
    [DataRow(0x2016, true)]
    [DataRow(0x27E8, true)]
    [DataRow(0x2308, true)]
    [DataRow(0x2191, true)]
    [DataRow('/', false)]
    [DataRow('\\', false)]
    [DataRow('<', false)]
    [DataRow(0x231C, false)]
    public void DelimiterStretchiness_FollowsTheMathMlOperatorDictionary(int codePoint, bool expected)
    {
        Assert.IsTrue(DelimiterForms.TryGet(codePoint, out DelimiterForm form));
        Assert.AreEqual(expected, form.IsStretchy);
    }
}

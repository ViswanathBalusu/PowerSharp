// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;
using static PowerSharp.Text.Tests.Layout.LayoutTestFonts;

namespace PowerSharp.Text.Tests.Layout;

/// <summary>
/// The ligature features of a layout (FR-LYT-148). PowerPoint 16.0 build 20625 drew "fi", "fl", "ti" and "Th" as separate letters in 18
/// fonts that have <c>liga</c>, applied <c>calt</c> in Cascadia Code and kept the ligatures of Arabic and Devanagari.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-148")]
public sealed class LigatureCompatibilityTests
{
    private const int Letter = 1;
    private const int Substitute = 3;

    [TestMethod]
    [DataRow("\u03B1", "liga", false)]
    [DataRow("\u03B1", "clig", false)]
    [DataRow("\u03B1", "calt", true)]
    [DataRow("\u03B1", "ccmp", true)]
    [DataRow("\u0915", "liga", true)]
    public void LikePowerPoint_OnlyScriptsWithAShaperHaveOptionalLigatures(string text, string feature, bool applies)
    {
        Assert.AreEqual(applies, IsSubstituted(text, feature, LayoutCompatibility.PowerPoint));
    }

    [TestMethod]
    public void TypographicLayout_HasThem()
    {
        Assert.IsTrue(IsSubstituted("\u03B1", "liga", LayoutCompatibility.Typographic));
    }

    private static bool IsSubstituted(string text, string feature, LayoutCompatibility profile)
    {
        using FontProvider provider = Provider(Font("Latin", [("GSUB", SingleSubstitution(feature, [Letter], [Substitute]))], (text, 500), (" ", 250)));
        ItemizedParagraph paragraph = Itemizer(provider).Itemize(Paragraph(null, (text, Style("Latin"))));

        ShapedParagraph shaped = new ParagraphShaper(provider, profile: profile).Shape(paragraph);

        // The letter is 500 units wide, the glyph that replaces it 900.
        float advance = shaped.Clusters[0].AdvancePt;
        Assert.IsTrue(advance is 5f or 9f, $"{advance}");
        return advance == 9f;
    }
}

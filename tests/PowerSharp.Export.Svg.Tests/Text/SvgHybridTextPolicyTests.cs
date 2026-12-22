// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Svg.Text;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Svg.Tests.Text;

/// <summary>Tests of the hybrid rule (T29.09.02, FR-SVG-069, FR-SVG-071).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SvgHybridTextPolicyTests
{
    [TestMethod]
    [Requirement("FR-SVG-069")]
    [DataRow("Hello, world", false, DisplayName = "Latin")]
    [DataRow("Привет", false, DisplayName = "Cyrillic")]
    [DataRow("Ελλάδα", false, DisplayName = "Greek")]
    [DataRow("日本語 한국어", false, DisplayName = "East Asian")]
    [DataRow("\u05E9\u05DC\u05D5\u05DD", false, DisplayName = "Hebrew")]
    [DataRow("\u05E9\u05C1\u05DC", true, DisplayName = "Hebrew with a mark")]
    [DataRow("\u0633\u0644\u0627\u0645", true, DisplayName = "Arabic")]
    [DataRow("\u0710\u0712", true, DisplayName = "Syriac")]
    [DataRow("\u0780\u07A6", true, DisplayName = "Thaana")]
    [DataRow("\u07CA\u07CB", true, DisplayName = "N'Ko")]
    [DataRow("\u0915\u094D\u0937", true, DisplayName = "Devanagari")]
    [DataRow("\u0995", true, DisplayName = "Bengali")]
    [DataRow("\u0A15", true, DisplayName = "Gurmukhi")]
    [DataRow("\u0A95", true, DisplayName = "Gujarati")]
    [DataRow("\u0B15", true, DisplayName = "Oriya")]
    [DataRow("\u0B95", true, DisplayName = "Tamil")]
    [DataRow("\u0C15", true, DisplayName = "Telugu")]
    [DataRow("\u0C95", true, DisplayName = "Kannada")]
    [DataRow("\u0D15", true, DisplayName = "Malayalam")]
    [DataRow("\u0D9A", true, DisplayName = "Sinhala")]
    [DataRow("a \u0E01", true, DisplayName = "Thai in Latin text")]
    [DataRow("\u0E81", true, DisplayName = "Lao")]
    [DataRow("\u1780", true, DisplayName = "Khmer")]
    [DataRow("\u1000", true, DisplayName = "Myanmar")]
    [DataRow("\u0F40", true, DisplayName = "Tibetan")]
    [DataRow("\u1820", true, DisplayName = "Mongolian")]
    public void TheScript_DecidesWhetherTheTextIsShapedAcrossClusters(string text, bool expected)
    {
        Assert.AreEqual(expected, SvgHybridTextPolicy.HasComplexScript(text));
    }

    [TestMethod]
    [Requirement("FR-SVG-069")]
    public void LatinLigaturesAndCombiningMarks_StayText()
    {
        FontFace face = SvgTextScene.Face();

        Assert.AreEqual(SvgTextVerdict.Text, SvgHybridTextPolicy.Judge(SvgTextScene.Run(face, "AB", [3], [new(0, 2)]), face));
        Assert.AreEqual(SvgTextVerdict.Text, SvgHybridTextPolicy.Judge(SvgTextScene.Run(face, "A\u0301", [1, 6], [new(0, 2), new(0, 2)]), face));
    }

    [TestMethod]
    [Requirement("FR-SVG-069")]
    public void AnotherGlyphThanThatOfTheCharacter_IsASubstitution()
    {
        FontFace face = SvgTextScene.Face();

        // Glyph 7 stands for an alternate of A, "--" for an arrow ligature.
        Assert.AreEqual(SvgTextVerdict.Substitution, SvgHybridTextPolicy.Judge(SvgTextScene.Run(face, "A", [7]), face));
        Assert.AreEqual(SvgTextVerdict.Substitution, SvgHybridTextPolicy.Judge(SvgTextScene.Run(face, "--", [7], [new(0, 2)]), face));
        Assert.AreEqual(SvgTextVerdict.Substitution, SvgHybridTextPolicy.Judge(SvgTextScene.Run(face, "A", [1, 6], [new(0, 1), new(0, 1)]), face));
    }

    [TestMethod]
    [Requirement("FR-SVG-069")]
    public void ASpaceShownByAnEmptyGlyph_StaysText()
    {
        FontFace face = SvgTextScene.Face();

        // The font has no U+00A0; the layout uses the glyph of the space.
        Assert.AreEqual(SvgTextVerdict.Text, SvgHybridTextPolicy.Judge(SvgTextScene.Run(face, "A\u00A0B", [1, 5, 2]), face));
    }

    [TestMethod]
    [Requirement("FR-SVG-069")]
    public void AVerticalRun_IsOutlines()
    {
        FontFace face = SvgTextScene.Face();

        Assert.AreEqual(SvgTextVerdict.Vertical, SvgHybridTextPolicy.Judge(SvgTextScene.Run(face, "A", [1], [new(0, 1)], orientation: GlyphOrientation.Vertical), face));
    }

    [TestMethod]
    [Requirement("FR-SVG-069")]
    [Requirement("FR-SVG-071")]
    public void OutlinesOfTheHybridRule_AreReportedOnce_AndAMissingGlyphIsNot()
    {
        FontFace face = SvgTextScene.Face();
        var sink = new RecordingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);

        string missing = SvgTextScene.Emit([SvgTextScene.Run(face, "Z", [0])], reporter: reporter);
        Assert.Contains("<use", missing);
        Assert.IsEmpty(sink.Diagnostics);

        _ = SvgTextScene.Emit([SvgTextScene.Run(face, "A", [7]), SvgTextScene.Run(face, "B", [7])], reporter: reporter);
        Assert.AreEqual("PS2906", sink.Diagnostics.Single().Code.ToString());
    }
}

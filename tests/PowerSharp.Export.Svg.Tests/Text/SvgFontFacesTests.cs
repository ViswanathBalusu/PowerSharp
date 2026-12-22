// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Svg.Text;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Svg.Tests.Text;

/// <summary>Tests of the declared fonts and of synthetic styles (T29.08.02, FR-SVG-062, FR-SVG-063, FR-SVG-066).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SvgFontFacesTests
{
    [TestMethod]
    [Requirement("FR-SVG-062")]
    [Requirement("FR-SVG-064")]
    public void EveryFace_IsAFamilyOfNormalWeightAndStyle_DeclaredInDefs()
    {
        string svg = SvgTextScene.Emit(
        [
            SvgTextScene.Run(SvgTextScene.Face(), "A", [1]),
            SvgTextScene.Run(SvgTextScene.Face(family: "Other", weight: 700), "B", [2]),
            SvgTextScene.Run(SvgTextScene.Face(), "B", [2]),
        ]);

        const string Rule = "\";src:url(data:font/woff2;base64,FONT) format(\"woff2\");font-weight:normal;font-style:normal}";
        Assert.StartsWith("<defs><style type=\"text/css\"><![CDATA[@font-face{font-family:\"ft1" + Rule + "@font-face{font-family:\"ft2" + Rule + "]]></style></defs>", svg);
        Assert.DoesNotContain("ft3", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-062")]
    public void SyntheticBold_IsAStrokeInTheFillColor()
    {
        // 0.05 em of 20 points is 1 point.
        string svg = SvgTextScene.Emit([SvgTextScene.Run(SvgTextScene.Face(), "A", [1], style: new SyntheticStyle(0.05f, 0f))], new ColorF(1f, 0f, 0f, 1f));

        Assert.Contains("fill=\"#ff0000\" stroke=\"#ff0000\" stroke-width=\"1\" stroke-linejoin=\"round\"", svg);
        Assert.Contains("font-synthesis:none", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-062")]
    public void SyntheticBold_InATranslucentColor_IsOneOutline()
    {
        // The stroke would darken the edge of the letter.
        string svg = SvgTextScene.Emit([SvgTextScene.Run(SvgTextScene.Face(), "A", [1], style: new SyntheticStyle(0.05f, 0f))], new ColorF(1f, 0f, 0f, 0.5f));

        Assert.StartsWith("<path d=", svg);
        Assert.DoesNotContain("<text", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-062")]
    public void SyntheticOblique_IsASkewAboutTheBaseline()
    {
        // tan 45° = 1: x' = x - y + 50, which leaves the baseline y = 50 where it is.
        string svg = SvgTextScene.Emit([SvgTextScene.Run(SvgTextScene.Face(), "A", [1], style: new SyntheticStyle(0f, MathF.PI / 4f))]);

        Assert.Contains("<text transform=\"matrix(1 0 -1 1 50", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-063")]
    public void SystemOnly_NamesTheFamilyAndAGenericOne_AndEmbedsNothing()
    {
        string svg = SvgTextScene.Emit([SvgTextScene.Run(SvgTextScene.Face(family: "Synth Serif", weight: 700, italic: true), "A", [1])], fonts: SvgFontMode.SystemOnly);

        Assert.StartsWith("<text y=\"50\" font-family=\"'Synth Serif', serif\" font-weight=\"700\" font-style=\"italic\" font-size=\"20\"", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-063")]
    [DataRow("Consolas", "monospace")]
    [DataRow("Times New Roman", "serif")]
    [DataRow("Noto Sans", "sans-serif")]
    [DataRow("Calibri", "sans-serif")]
    public void TheGenericFamily_FollowsTheName(string family, string expected)
    {
        Assert.AreEqual(expected, SvgTextWriter.GenericFamily(family));
    }

    [TestMethod]
    [Requirement("FR-SVG-063")]
    public void AFamilyName_CannotLeaveItsString()
    {
        Assert.AreEqual("'a\\27 \\3c /style\\3e \\5c '", SvgFontFaces.CssString("a'</style>\\", '\''));
    }

    [TestMethod]
    [Requirement("FR-SVG-066")]
    public void ARestrictedFont_IsNotEmbedded_AndItsTextIsOutlinesWithPs2911Once()
    {
        // fsType 2 is "restricted license embedding" (OpenType OS/2).
        FontFace face = SvgTextScene.Face(fsType: 2);
        var sink = new RecordingDiagnosticsSink();
        int outlined = 0;

        string svg = SvgTextScene.Emit(
            [SvgTextScene.Run(face, "A", [1]), SvgTextScene.Run(face, "B", [2])],
            accessibility: true,
            reporter: new DiagnosticsReporter(sink),
            inspect: writer => outlined = writer.OutlinedRuns);

        Assert.DoesNotContain("font-face", svg);
        Assert.Contains("<use xlink:href=\"#gl1\"", svg);
        Assert.Contains("fill-opacity=\"0\"", svg);
        Assert.AreEqual(2, outlined);
        Assert.AreEqual(1, sink.Diagnostics.Count(static d => d.Code.ToString() == "PS2911"));
        Assert.AreEqual(0, sink.Diagnostics.Count(static d => d.Code.ToString() == "PS2906"));
    }
}

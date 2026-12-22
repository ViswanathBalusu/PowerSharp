// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;
using static PowerSharp.Text.Tests.Layout.LayoutTestFonts;

namespace PowerSharp.Text.Tests.Layout;

/// <summary>The search for the font scale of changed text (T12.10.02, FR-LYT-261, FR-LYT-262). The steps are those of chapter 12 section 6.13.1.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class NormalAutofitSearchTests
{
    private static readonly byte[] s_font = Font("Latin", null, ("ab", 500), (" ", 250));
    private static readonly float[] s_scales = [1, 0.925f, 0.85f, 0.775f, 0.7f, 0.625f, 0.55f, 0.475f, 0.4f, 0.325f, 0.25f];

    [TestMethod]
    [Requirement("FR-LYT-262")]
    public void Find_ReturnsTheFirstStepThatFits()
    {
        var steps = new List<(float, float)> { (1, 0) };
        foreach (float scale in s_scales[1..])
        {
            steps.AddRange([(scale, 0), (scale, 0.1f), (scale, 0.2f)]);
        }

        for (int i = 0; i < steps.Count; i++)
        {
            var tried = new List<(float, float)>();
            (float fontScale, float reduction, bool fits) = NormalAutofitSearch.Find((s, r) =>
            {
                tried.Add((s, r));
                return tried.Count == i + 1;
            });

            Assert.IsTrue(fits);
            Assert.AreEqual(steps[i], (fontScale, reduction));
            CollectionAssert.AreEqual(steps[..(i + 1)], tried);
        }

        Assert.AreEqual((0.25f, 0.2f, false), NormalAutofitSearch.Find(static (_, _) => false));
    }

    [TestMethod]
    [Requirement("FR-LYT-261")]
    [DataRow(48f, 1f, 0f, 20f)]
    [DataRow(47.995f, 1f, 0f, 20f)]
    [DataRow(47.98f, 0.925f, 0f, 19f)]
    [DataRow(45.6f, 0.925f, 0f, 19f)]
    [DataRow(45.5f, 0.925f, 0.1f, 19f)]
    [DataRow(41.04f, 0.925f, 0.1f, 19f)]
    [DataRow(41f, 0.925f, 0.2f, 19f)]
    [DataRow(36.4f, 0.85f, 0.2f, 17f)]
    [DataRow(9.6f, 0.25f, 0.2f, 5f)]
    public void ChangedText_IsShrunkUntilItFits(float height, float scale, float reduction, float size)
    {
        // Two lines at 20 pt are 48 pt high; at 92.5 % the size is 19 pt and the height 45.6 pt, 41.04 pt or 36.48 pt.
        TextLayout layout = Lay(height, new LayoutAutofit(LayoutAutofitKind.Normal, 0.4f, 0.1f, IsStale: true), out CollectingDiagnosticsSink sink);

        Assert.AreEqual(new AutofitResult(LayoutAutofitKind.Normal, scale, reduction), layout.Autofit);
        Assert.IsTrue(layout.GlyphRuns.All(r => r.Run.EmSize == size));
        Assert.IsTrue(layout.Overflow.Fits);
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    [Requirement("FR-LYT-262")]
    public void TextThatNeverFits_HasTheSmallestStepAndIsReported()
    {
        TextLayout layout = Lay(5, new LayoutAutofit(LayoutAutofitKind.Normal, IsStale: true), out CollectingDiagnosticsSink sink);

        Assert.AreEqual(new AutofitResult(LayoutAutofitKind.Normal, 0.25f, 0.2f), layout.Autofit);
        Assert.IsFalse(layout.Overflow.Fits);
        Assert.AreEqual("PS1214", sink.Diagnostics.Single().Code.Value);
    }

    [TestMethod]
    [Requirement("FR-LYT-261")]
    public void DeclaredValues_AreUsedWhenTheTextDidNotChangeOrTheOptionIsOff()
    {
        var expected = new AutofitResult(LayoutAutofitKind.Normal, 0.4f, 0.1f);

        Assert.AreEqual(expected, Lay(48, new LayoutAutofit(LayoutAutofitKind.Normal, 0.4f, 0.1f), out _).Autofit);
        Assert.AreEqual(expected, Lay(48, new LayoutAutofit(LayoutAutofitKind.Normal, 0.4f, 0.1f, IsStale: true), out _, recompute: false).Autofit);
        Assert.IsNull(Lay(48, new LayoutAutofit(LayoutAutofitKind.None, 0.4f, 0.1f, IsStale: true), out _).Autofit);
    }

    [TestMethod]
    [Requirement("FR-LYT-262")]
    public void Columns_AreFilledBeforeTheTextShrinks()
    {
        TextBoxSettings two = NoInsets with { ColumnCount = 2 };

        Assert.AreEqual(1f, Lay(24, new LayoutAutofit(LayoutAutofitKind.Normal, IsStale: true), out _, box: two).Autofit!.FontScale);
        Assert.AreEqual(0.925f, Lay(23, new LayoutAutofit(LayoutAutofitKind.Normal, IsStale: true), out _, box: two).Autofit!.FontScale);
    }

    private static TextLayout Lay(float height, LayoutAutofit autofit, out CollectingDiagnosticsSink sink, bool recompute = true, TextBoxSettings? box = null)
    {
        sink = new CollectingDiagnosticsSink();
        var options = new FontOptions();
        using var provider = FontProvider.Create(options with { Sources = options.Sources with { MemoryFonts = [s_font], IncludeSystemFonts = false } }, sink);
        LayoutRunStyle style = Style("Latin", size: 20);
        var input = new TextLayoutInput { TextRectangle = new SizeF(200, height), Box = (box ?? NoInsets) with { Autofit = autofit }, Paragraphs = [Paragraph(null, ("a", style)), Paragraph(null, ("b", style))] };
        return TextLayoutEngine.Layout(input, provider, new TextLayoutOptions { RecomputeDirtyAutofit = recompute });
    }
}

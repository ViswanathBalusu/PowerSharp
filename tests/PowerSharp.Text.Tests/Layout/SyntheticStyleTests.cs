// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;
using PowerSharp.Text.Tests.Fonts.OpenType;
using PowerSharp.Text.Tests.Fonts.Variations;
using PowerSharp.Text.Tests.Shaping;

namespace PowerSharp.Text.Tests.Layout;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-295")]
[Requirement("FR-LYT-296")]
public sealed class SyntheticStyleTests
{
    // 12 degrees in radians and 1/24 em, from spec 12 section 6.21.
    private const float Oblique = 0.20943951f;
    private const float Bold = 0.041666668f;

    private static FontFace Static()
    {
        return ShapingTestFaces.Build(ShapingTestFaces.LatinMap());
    }

    private static FontFace Variable()
    {
        return FontFace.Load(VariableFontTestData.Font(vertical: false)).Single();
    }

    [TestMethod]
    [Requirement("RR-LYT-008")]
    public void StaticFace_SynthesizesBothStylesAndReportsPs1207()
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        SyntheticSelection selection = SyntheticStyles.Select(Static(), bold: true, italic: true, "Some Family", FontSlot.Latin, reporter);

        Assert.IsTrue(selection.Coordinates.IsDefault);
        Assert.AreEqual(Bold, selection.Style.BoldWidth, 1e-7f);
        Assert.AreEqual(Oblique, selection.Style.ObliqueAngle, 1e-6f);
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1207"));
    }

    [TestMethod]
    public void Widen_AddsTheStrokeStrengthTimesTheSize_AndLeavesMarks()
    {
        SyntheticSelection selection = SyntheticStyles.Select(Static(), bold: true, italic: false, "F", FontSlot.Latin, reporter: null);

        // 1/24 of 24 pt is 1 pt.
        Assert.AreEqual(11f, selection.Widen(10f, 24f), 1e-5f);
        Assert.AreEqual(-11f, selection.Widen(-10f, 24f), 1e-5f);
        Assert.AreEqual(0f, selection.Widen(0f, 24f));
        Assert.AreEqual(0f, selection.Style.ObliqueAngle);
    }

    [TestMethod]
    public void NothingMissing_SelectsNothingAndReportsNothing()
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        SyntheticSelection selection = SyntheticStyles.Select(Static(), bold: false, italic: false, "F", FontSlot.Latin, reporter);

        Assert.IsTrue(selection.Style.IsNone);
        Assert.AreEqual(10f, selection.Widen(10f, 24f));
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    public void VariableFace_BoldUsesTheWeightAxisAndIsNotSynthesized()
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        SyntheticSelection selection = SyntheticStyles.Select(Variable(), bold: true, italic: false, "Var Test", FontSlot.Latin, reporter);

        // wght 700 on an axis 100..400..900 is (700 - 400) / (900 - 400) = 0.6 in F2DOT14.
        Assert.AreEqual((int)Math.Round(0.6 * 16384), selection.Coordinates[0]);
        Assert.IsTrue(selection.Style.IsNone);
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    public void VariableFace_WithoutAnItalicAxis_SlantsSynthetically()
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        SyntheticSelection selection = SyntheticStyles.Select(Variable(), bold: true, italic: true, "Var Test", FontSlot.Latin, reporter);

        Assert.IsFalse(selection.Coordinates.IsDefault);
        Assert.AreEqual(0f, selection.Style.BoldWidth);
        Assert.AreEqual(Oblique, selection.Style.ObliqueAngle, 1e-6f);
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1207"));
    }
}

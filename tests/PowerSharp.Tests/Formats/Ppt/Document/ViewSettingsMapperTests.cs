// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ppt.Text;
using D = PowerSharp.Tests.Formats.Ppt.Slides.PptDeck;

namespace PowerSharp.Tests.Formats.Ppt.Document;

/// <summary>The view, privacy and font settings of a .ppt file (T22.16.04, FR-PPT-262, FR-PPT-263), read from records written byte by byte.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ViewSettingsMapperTests
{
    private const ushort SlideView = 0x03FA;

    private static byte[] Info(int numerator, int denominator, int x = 0, int y = 0, bool variable = false, bool draft = false)
    {
        uint n = (uint)numerator;
        uint d = (uint)denominator;
        return PptRecords.Atom(0x03FD, new ByteWriter().U32(n, d, n, d, 0, 0, 0, 0, 0, 0, (uint)x, (uint)y).U8(variable ? 1 : 0, draft ? 1 : 0, 0, 0).ToArray());
    }

    private static byte[] Snap(int grid, int shape)
    {
        return PptRecords.Atom(0x03FE, [0, (byte)grid, (byte)shape]);
    }

    private static byte[] Guide(uint type, int position)
    {
        return PptRecords.Atom(0x03FB, PptRecords.U32(type, (uint)position), 7);
    }

    private static ViewProperties Views(params byte[][] list)
    {
        var deck = new D();
        deck.DocumentRecords.Add(PptRecords.Container(0x07D0, 0, list));
        return deck.Load().ViewProperties;
    }

    [TestMethod]
    [Requirement("FR-PPT-262")]
    public void SlideAndNotesViews_HaveScaleOriginSnapAndGuides()
    {
        ViewProperties views = Views(
            PptRecords.Container(SlideView, 0, Snap(0, 1), Info(3, 4, -914400, 457200, variable: true), Guide(0, 1152), Guide(1, 1872)),
            PptRecords.Container(SlideView, 1, Snap(1, 0), Info(1, 2), Guide(0, 2880)));

        CommonSlideViewProperties slide = views.Slide!;
        Assert.AreEqual(new Rational(3, 4), slide.ScaleX);
        Assert.AreEqual(new Rational(3, 4), slide.ScaleY);
        Assert.AreEqual(new Point2D(new(-914400), new(457200)), slide.Origin);
        Assert.IsTrue(slide.VariableScale);
        Assert.IsFalse(slide.SnapToGrid);
        Assert.IsTrue(slide.SnapToObjects);
        CollectionAssert.AreEqual(
            new[] { (DrawingGuideOrientation.Horizontal, 1828800L), (DrawingGuideOrientation.Vertical, 2971800L) },
            slide.Guides.Select(static g => (g.Orientation, g.Position.Emu)).ToArray());
        Assert.IsTrue(slide.Guides.All(static g => g.Color is null), "The file has no colors; the PPTX writer gives the default.");
        Assert.AreEqual(new Rational(1, 2), views.Notes!.ScaleX);
        Assert.IsNull(views.Notes.SnapToGrid);
        Assert.IsNull(views.Notes.SnapToObjects);
        Assert.AreEqual(4572000, views.Notes.Guides.Single().Position.Emu);
    }

    [TestMethod]
    [Requirement("FR-PPT-262")]
    public void OutlineSorterAndNotesTextViews_HaveTheirScales()
    {
        ViewProperties views = Views(
            PptRecords.Container(0x0407, 0, Info(33, 100)),
            PptRecords.Container(0x0408, 0, Info(66, 100, draft: true)),
            PptRecords.Container(0x0413, 0, Info(3, 2)));

        Assert.AreEqual(new Rational(33, 100), views.Outline!.ScaleX);
        Assert.AreEqual(new Rational(66, 100), views.Sorter!.ScaleX);
        Assert.IsFalse(views.Sorter.ShowFormatting);
        Assert.AreEqual(new Rational(3, 2), views.NotesText!.ScaleY);
    }

    [TestMethod]
    [Requirement("FR-PPT-262")]
    public void NormalView_HasItsPanes()
    {
        // PowerPoint 16.0 writes the numerators with a minus.
        byte[] atom = PptRecords.Atom(
            0x0415, new ByteWriter().U32(unchecked((uint)-200_000_002), 1_000_000_000, 7, 10).U8(0, 2, 1, 2).ToArray());

        NormalViewProperties normal = Views(PptRecords.Container(0x0414, 1, atom)).Normal!;

        Assert.AreEqual(new Ratio(20_000), normal.RestoredLeft!.Value.Size);
        Assert.AreEqual(new Ratio(70_000), normal.RestoredTop!.Value.Size);
        Assert.AreEqual(SplitterBarState.Minimized, normal.VerticalBarState);
        Assert.AreEqual(SplitterBarState.Maximized, normal.HorizontalBarState);
        Assert.IsTrue(normal.PreferSingleView);
        Assert.IsTrue(normal.SnapVerticalSplitter);
    }

    [TestMethod]
    [Requirement("FR-PPT-262")]
    public void DamagedViews_AreLeftOut()
    {
        byte[] atom = PptRecords.Atom(0x0415, new ByteWriter().U32(1, 0, 5, 2).U8(9, 9, 0, 0).ToArray());

        ViewProperties views = Views(PptRecords.Container(0x0414, 1, atom), PptRecords.Container(0x0407, 0, PptRecords.Atom(0x03FD, [1, 2])));

        Assert.IsNull(views.Normal!.RestoredLeft);
        Assert.IsNull(views.Normal.RestoredTop);
        Assert.IsNull(views.Normal.VerticalBarState);
        Assert.IsNull(views.Outline);
    }

    [TestMethod]
    [Requirement("FR-PPT-262")]
    [Requirement("FR-PPT-263")]
    [DataRow(1u, true)]
    [DataRow(0u, null)]
    public void GridPrivacyAndFontFlags_AreInTheExtension(uint flag, bool? expected)
    {
        var deck = new D();
        deck.DocumentRecords.Add(ProgTags.Extension(
            "___PPT10",
            PptRecords.Atom(0x040D, PptRecords.U32(0x24000, 0xC000)),
            PptRecords.Atom(0x36B0, PptRecords.U32(flag)),
            PptRecords.Atom(0x32C8, PptRecords.U32(flag))));

        Presentation presentation = deck.Load();

        Assert.AreEqual(new Size2D(new(228600), new(76200)), presentation.ViewProperties.GridSpacing);
        Assert.AreEqual(expected, presentation.Settings.RemovePersonalInfoOnSave);
        Assert.AreEqual(expected, presentation.Settings.SaveSubsetFonts);
    }

    [TestMethod]
    [Requirement("FR-PPT-262")]
    [DataRow("ppt-review")]
    [DataRow("ppt-views")]
    public void RealDeck_HasTheViewsOfThePowerPointConversion(string name)
    {
        using Presentation actual = PptCorpus.Load(name);
        using Presentation expected = PptCorpus.Load(name + "-converted");

        Assert.AreEqual(Describe(expected.ViewProperties), Describe(actual.ViewProperties));
        Assert.IsTrue(actual.Settings.RemovePersonalInfoOnSave);
    }

    // The snapping of the notes view is left out: PowerPoint takes it from the application and not from the file.
    private static string Describe(ViewProperties views)
    {
        NormalViewProperties? n = views.Normal;
        return $"{Describe(views.Slide)} {views.Slide?.SnapToGrid} {views.Slide?.SnapToObjects} | {Describe(views.Notes)} | {Scale(views.Outline)} | {Scale(views.Sorter)} "
            + $"{views.Sorter?.ShowFormatting} | {Scale(views.NotesText)} | {views.GridSpacing} | {n?.RestoredLeft} {n?.RestoredTop} {n?.VerticalBarState} "
            + $"{n?.HorizontalBarState} {n?.PreferSingleView} {n?.SnapVerticalSplitter}";
    }

    private static string Describe(CommonSlideViewProperties? view)
    {
        return Scale(view) + " " + (view is null ? "none" : string.Join(',', view.Guides.Select(static g => g.Orientation + " " + g.Position.Emu)));
    }

    private static string Scale(CommonViewProperties? view)
    {
        return $"{view?.VariableScale} {view?.ScaleX} {view?.ScaleY} {view?.Origin}";
    }
}

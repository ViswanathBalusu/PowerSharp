// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Tests.SlideShow;

/// <summary>
/// Tests of the slide show settings: defaults, the mode, the flags, the colors and the validation of ranges (T07.08.03,
/// FR-DOM-260, FR-DOM-261, SR-DOM-100).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-260")]
[Requirement("FR-DOM-261")]
public sealed class SlideShowSettingsTests
{
    // ---- Ownership and defaults ----

    [TestMethod]
    public void SlideShow_IsOwnedByThePresentationAndReadingItChangesNothing()
    {
        var presentation = new Presentation();

        SlideShowSettings show = presentation.SlideShow;

        Assert.AreSame(show, presentation.SlideShow);
        Assert.AreSame(presentation, show.Presentation);
        Assert.IsNull(show.Parent);
        Assert.AreEqual(0L, presentation.Version);
        Assert.IsNull(typeof(Presentation).GetProperty(nameof(Presentation.SlideShow))!.GetSetMethod(nonPublic: false));
    }

    [TestMethod]
    public void SlideShow_DefaultsAreAPresenterShowOfAllSlides()
    {
        SlideShowSettings show = new Presentation().SlideShow;

        Assert.AreEqual(SlideShowMode.Presenter, show.Mode);
        Assert.IsNull(show.ShowScrollbar);
        Assert.IsNull(show.KioskRestart);
        Assert.IsNull(show.Loop);
        Assert.IsNull(show.ShowNarration);
        Assert.IsNull(show.ShowAnimation);
        Assert.IsNull(show.UseTimings);
        Assert.IsNull(show.PenColor);
        Assert.IsNull(show.LaserColor);
        Assert.IsNull(show.ShowMediaControls);
        Assert.AreEqual(SlideShowRange.All, show.Range);
        Assert.AreEqual(SlideShowRangeKind.All, show.Range.Kind);
    }

    [TestMethod]
    public void SlideShow_EffectiveValuesAreTheSchemaDefaults()
    {
        SlideShowSettings show = new Presentation().SlideShow;

        Assert.IsTrue(show.EffectiveShowScrollbar);
        Assert.AreEqual(TimeSpan.FromMinutes(5), show.EffectiveKioskRestart);
        Assert.AreEqual(300_000.0, show.EffectiveKioskRestart.TotalMilliseconds);
        Assert.IsFalse(show.EffectiveLoop);
        Assert.IsFalse(show.EffectiveShowNarration);
        Assert.IsTrue(show.EffectiveShowAnimation);
        Assert.IsTrue(show.EffectiveUseTimings);
        Assert.IsTrue(show.EffectiveShowMediaControls);
    }

    // ---- Setters ----

    [TestMethod]
    public void SlideShow_SettersKeepDeclaredValuesIncludingDefaultOnesAndReportOneMutationEach()
    {
        var presentation = new Presentation();
        SlideShowSettings show = presentation.SlideShow;

        show.Mode = SlideShowMode.Browsed;
        show.ShowScrollbar = true;
        show.Loop = true;
        show.ShowNarration = true;
        show.ShowAnimation = false;
        show.UseTimings = false;
        show.ShowMediaControls = false;

        Assert.AreEqual(SlideShowMode.Browsed, show.Mode);
        Assert.AreEqual(true, show.ShowScrollbar);
        Assert.IsTrue(show.EffectiveLoop);
        Assert.IsTrue(show.EffectiveShowNarration);
        Assert.IsFalse(show.EffectiveShowAnimation);
        Assert.IsFalse(show.EffectiveUseTimings);
        Assert.IsFalse(show.EffectiveShowMediaControls);
        Assert.AreEqual(7L, presentation.Version);
    }

    [TestMethod]
    public void SlideShow_AssigningTheCurrentValueChangesNothing()
    {
        var presentation = new Presentation();
        SlideShowSettings show = presentation.SlideShow;
        show.Mode = SlideShowMode.Kiosk;
        show.Loop = false;
        long version = presentation.Version;

        show.Mode = SlideShowMode.Kiosk;
        show.Loop = false;
        show.KioskRestart = null;
        show.Range = SlideShowRange.All;
        show.PenColor = null;

        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void SlideShow_ModeRejectsAValueThatIsNotAMember()
    {
        SlideShowSettings show = new Presentation().SlideShow;

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => show.Mode = (SlideShowMode)3);
        Assert.AreEqual(SlideShowMode.Presenter, show.Mode);
    }

    [TestMethod]
    public void SlideShow_TheScrollbarAndRestartIntervalAreKeptWhateverTheMode()
    {
        SlideShowSettings show = new Presentation().SlideShow;

        show.ShowScrollbar = false;
        show.KioskRestart = TimeSpan.FromSeconds(30);
        show.Mode = SlideShowMode.Presenter;

        Assert.IsFalse(show.EffectiveShowScrollbar);
        Assert.AreEqual(TimeSpan.FromSeconds(30), show.EffectiveKioskRestart);
    }

    // ---- Kiosk restart ----

    [TestMethod]
    public void SlideShow_KioskRestartAcceptsZeroAndTheLargestWholeMillisecondCount()
    {
        SlideShowSettings show = new Presentation().SlideShow;

        show.KioskRestart = TimeSpan.Zero;
        Assert.AreEqual(TimeSpan.Zero, show.KioskRestart);

        show.KioskRestart = SlideShowSettings.MaxKioskRestart;
        Assert.AreEqual(4_294_967_295.0, show.KioskRestart!.Value.TotalMilliseconds);
    }

    [TestMethod]
    public void SlideShow_KioskRestartRejectsNegativeAndTooLongIntervals()
    {
        SlideShowSettings show = new Presentation().SlideShow;
        show.KioskRestart = TimeSpan.FromSeconds(10);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => show.KioskRestart = TimeSpan.FromMilliseconds(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => show.KioskRestart = SlideShowSettings.MaxKioskRestart + TimeSpan.FromMilliseconds(1));
        Assert.AreEqual(TimeSpan.FromSeconds(10), show.KioskRestart);
    }

    // ---- Colors ----

    [TestMethod]
    public void SlideShow_ColorsAreKeptAsDeclaredAndEqualColorsChangeNothing()
    {
        var presentation = new Presentation();
        SlideShowSettings show = presentation.SlideShow;

        show.PenColor = ColorSpec.FromSrgb(255, 0, 0);
        show.LaserColor = ColorSpec.FromSrgb(0, 176, 80);
        long version = presentation.Version;
        show.PenColor = ColorSpec.FromSrgb(255, 0, 0);

        Assert.AreEqual(ColorSpec.FromSrgb(255, 0, 0), show.PenColor);
        Assert.AreEqual(ColorSpec.FromSrgb(0, 176, 80), show.LaserColor);
        Assert.AreEqual(version, presentation.Version);

        show.PenColor = null;
        Assert.IsNull(show.PenColor);
        Assert.AreEqual(version + 1, presentation.Version);
    }

    // ---- Ranges ----

    [TestMethod]
    public void SlideShowRange_DefaultIsAllSlides()
    {
        var range = default(SlideShowRange);

        Assert.AreEqual(SlideShowRange.All, range);
        Assert.AreEqual(SlideShowRangeKind.All, range.Kind);
        Assert.AreEqual(0, range.Start);
        Assert.AreEqual(0, range.End);
    }

    [TestMethod]
    [DataRow(1, 1)]
    [DataRow(1, 10)]
    [DataRow(5, 5)]
    [DataRow(2, int.MaxValue)]
    public void SlideShowRange_FromSlidesAcceptsAnInclusiveRange(int start, int end)
    {
        var range = SlideShowRange.FromSlides(start, end);

        Assert.AreEqual(SlideShowRangeKind.Slides, range.Kind);
        Assert.AreEqual(start, range.Start);
        Assert.AreEqual(end, range.End);
        Assert.AreNotEqual(SlideShowRange.All, range);
    }

    [TestMethod]
    [DataRow(0, 5)]
    [DataRow(-3, 5)]
    [DataRow(int.MinValue, int.MaxValue)]
    [DataRow(3, 2)]
    [DataRow(5, 0)]
    [DataRow(1, -1)]
    public void SlideShowRange_FromSlidesRejectsInvalidRanges(int start, int end)
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SlideShowRange.FromSlides(start, end));
    }

    [TestMethod]
    public void SlideShowRange_EqualityComparesKindAndBounds()
    {
        Assert.AreEqual(SlideShowRange.FromSlides(2, 4), SlideShowRange.FromSlides(2, 4));
        Assert.AreNotEqual(SlideShowRange.FromSlides(2, 4), SlideShowRange.FromSlides(2, 5));
        Assert.AreEqual(SlideShowRange.FromSlides(2, 4).GetHashCode(), SlideShowRange.FromSlides(2, 4).GetHashCode());
    }

    [TestMethod]
    public void SlideShow_RangeIsKeptAndReplacedWithOneMutationEach()
    {
        var presentation = new Presentation();
        SlideShowSettings show = presentation.SlideShow;

        show.Range = SlideShowRange.FromSlides(2, 6);
        show.Range = SlideShowRange.FromSlides(2, 6);
        show.Range = SlideShowRange.All;

        Assert.AreEqual(SlideShowRange.All, show.Range);
        Assert.AreEqual(2L, presentation.Version);
    }
}

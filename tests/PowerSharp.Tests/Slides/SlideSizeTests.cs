// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Slides;

/// <summary>
/// Tests of the slide size, the notes size and the first slide number (T07.01.04, FR-DOM-080, FR-DOM-082, FR-DOM-084,
/// FR-DOM-085, FR-DOM-027, IR-DOM-003, spec 07 section 6.4).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-080")]
[Requirement("FR-DOM-082")]
[Requirement("FR-DOM-084")]
[Requirement("FR-DOM-085")]
public sealed class SlideSizeTests
{
    private const long MaxExtent = 51_206_400;

    // ---- Fixtures ----

    private static SlideSize Size(long width, long height, SlideSizePreset preset = SlideSizePreset.Custom)
    {
        return new SlideSize(new Length(width), new Length(height), preset);
    }

    private static Size2D Notes(long width, long height)
    {
        return new Size2D(new Length(width), new Length(height));
    }

    private static Presentation WithSlides(int count)
    {
        var presentation = new Presentation();
        for (int i = 0; i < count; i++)
        {
            var slide = new Slide(presentation);
            presentation.PageIds.AssignNewId(slide);
            presentation.Slides.AttachLast(slide);
        }

        return presentation;
    }

    // ---- SlideSize value ----

    [TestMethod]
    public void Constructor_HoldsWidthHeightAndPreset()
    {
        SlideSize size = Size(9_144_000, 6_858_000, SlideSizePreset.Screen4x3);

        Assert.AreEqual(9_144_000L, size.Width.Emu);
        Assert.AreEqual(6_858_000L, size.Height.Emu);
        Assert.AreEqual(SlideSizePreset.Screen4x3, size.Preset);
        Assert.AreEqual(SlideSizePreset.Custom, Size(1_000_000, 2_000_000).Preset, "The preset defaults to Custom.");
    }

    [TestMethod]
    [DataRow(12_192_000L, 6_858_000L, SlideOrientation.Landscape)]
    [DataRow(6_858_000L, 12_192_000L, SlideOrientation.Portrait)]
    [DataRow(6_858_000L, 6_858_000L, SlideOrientation.Landscape)]
    [DataRow(914_400L, 914_400L, SlideOrientation.Landscape)]
    [DataRow(6_858_000L, 6_858_001L, SlideOrientation.Portrait)]
    [DataRow(6_858_001L, 6_858_000L, SlideOrientation.Landscape)]
    public void Orientation_IsPortraitOnlyWhenHeightExceedsWidth(long width, long height, SlideOrientation expected)
    {
        Assert.AreEqual(expected, Size(width, height).Orientation);
    }

    [TestMethod]
    public void Equality_ComparesWidthHeightAndPreset()
    {
        Assert.AreEqual(Size(9_144_000, 6_858_000, SlideSizePreset.Letter), Size(9_144_000, 6_858_000, SlideSizePreset.Letter));
        Assert.AreNotEqual(Size(9_144_000, 6_858_000, SlideSizePreset.Letter), Size(9_144_000, 6_858_000, SlideSizePreset.Screen4x3));
        Assert.AreNotEqual(Size(9_144_000, 6_858_000), Size(6_858_000, 9_144_000));
    }

    // ---- FromPreset ----

    [TestMethod]
    [DataRow(SlideSizePreset.Screen4x3, 9_144_000L, 6_858_000L)]
    [DataRow(SlideSizePreset.Letter, 9_144_000L, 6_858_000L)]
    [DataRow(SlideSizePreset.A4, 9_906_000L, 6_858_000L)]
    [DataRow(SlideSizePreset.Slide35mm, 10_287_000L, 6_858_000L)]
    [DataRow(SlideSizePreset.Overhead, 9_144_000L, 6_858_000L)]
    [DataRow(SlideSizePreset.Banner, 7_315_200L, 914_400L)]
    [DataRow(SlideSizePreset.Screen16x9, 9_144_000L, 5_143_500L)]
    [DataRow(SlideSizePreset.Screen16x10, 9_144_000L, 5_715_000L)]
    [DataRow(SlideSizePreset.Widescreen, 12_192_000L, 6_858_000L)]
    public void FromPreset_ConfirmedPreset_ReturnsSection64Dimensions(SlideSizePreset preset, long width, long height)
    {
        var landscape = SlideSize.FromPreset(preset);
        var explicitLandscape = SlideSize.FromPreset(preset, SlideOrientation.Landscape);
        var portrait = SlideSize.FromPreset(preset, SlideOrientation.Portrait);

        Assert.AreEqual(Size(width, height, preset), landscape);
        Assert.AreEqual(landscape, explicitLandscape);
        Assert.AreEqual(SlideOrientation.Landscape, landscape.Orientation);
        Assert.AreEqual(Size(height, width, preset), portrait, "Portrait swaps the width and the height.");
        Assert.AreEqual(SlideOrientation.Portrait, portrait.Orientation);
        Assert.IsTrue(SlideSize.IsSlideExtent(landscape.Width) && SlideSize.IsSlideExtent(landscape.Height));
    }

    [TestMethod]
    [DataRow(SlideSizePreset.Ledger)]
    [DataRow(SlideSizePreset.A3)]
    [DataRow(SlideSizePreset.B4Iso)]
    [DataRow(SlideSizePreset.B5Iso)]
    [DataRow(SlideSizePreset.B4Jis)]
    [DataRow(SlideSizePreset.B5Jis)]
    [DataRow(SlideSizePreset.HagakiCard)]
    public void FromPreset_MeasuredPreset_ThrowsNotSupported(SlideSizePreset preset)
    {
        NotSupportedException exception = Assert.ThrowsExactly<NotSupportedException>(() => SlideSize.FromPreset(preset));
        Assert.Contains(preset.ToString(), exception.Message);
        Assert.ThrowsExactly<NotSupportedException>(() => SlideSize.FromPreset(preset, SlideOrientation.Portrait));
    }

    [TestMethod]
    public void FromPreset_Custom_ThrowsArgumentException()
    {
        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => SlideSize.FromPreset(SlideSizePreset.Custom));
        Assert.AreEqual("preset", exception.ParamName);
    }

    [TestMethod]
    public void FromPreset_UndefinedValues_ThrowArgumentOutOfRange()
    {
        ArgumentOutOfRangeException preset = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SlideSize.FromPreset((SlideSizePreset)17));
        ArgumentOutOfRangeException orientation = Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => SlideSize.FromPreset(SlideSizePreset.Widescreen, (SlideOrientation)2));

        Assert.AreEqual("preset", preset.ParamName);
        Assert.AreEqual("orientation", orientation.ParamName);
    }

    [TestMethod]
    public void FromPreset_EveryPreset_IsCoveredByTheTableOrRefused()
    {
        int confirmed = 0;
        foreach (SlideSizePreset preset in Enum.GetValues<SlideSizePreset>())
        {
            try
            {
                SlideSize.FromPreset(preset);
                confirmed++;
            }
            catch (NotSupportedException)
            {
            }
            catch (ArgumentException) when (preset == SlideSizePreset.Custom)
            {
            }
        }

        Assert.AreEqual(9, confirmed);
        Assert.HasCount(17, Enum.GetValues<SlideSizePreset>());
    }

    [TestMethod]
    [DataRow(914_399L, false)]
    [DataRow(914_400L, true)]
    [DataRow(51_206_400L, true)]
    [DataRow(51_206_401L, false)]
    [DataRow(0L, false)]
    [DataRow(-914_400L, false)]
    public void IsSlideExtent_FollowsStSlideSizeCoordinate(long emu, bool expected)
    {
        Assert.AreEqual(expected, SlideSize.IsSlideExtent(new Length(emu)));
    }

    // ---- Presentation.SlideSize ----

    [TestMethod]
    public void PresentationSlideSize_DefaultsToWidescreen()
    {
        var presentation = new Presentation();

        Assert.AreEqual(SlideSize.FromPreset(SlideSizePreset.Widescreen), presentation.SlideSize);
    }

    [TestMethod]
    public void PresentationSlideSize_LoadedValue_IsKeptAndVersioned()
    {
        var presentation = new Presentation();
        long before = presentation.Version;
        SlideSize loaded = Size(7_000_000, 9_000_000);

        presentation.SlideSize = loaded;
        presentation.SlideSize = loaded;

        Assert.AreEqual(loaded, presentation.SlideSize);
        Assert.AreEqual(SlideOrientation.Portrait, presentation.SlideSize.Orientation);
        Assert.AreEqual(before + 1, presentation.Version, "Assigning the current size records nothing.");
    }

    // ---- NotesSize ----

    [TestMethod]
    public void NotesSize_DefaultsToPortraitLetter()
    {
        Assert.AreEqual(Notes(6_858_000, 9_144_000), new Presentation().NotesSize);
    }

    [TestMethod]
    [DataRow(1L, 1L)]
    [DataRow(9_144_000L, 6_858_000L)]
    [DataRow(MaxExtent, MaxExtent)]
    public void NotesSize_PositiveUpTo51206400_IsAccepted(long width, long height)
    {
        var presentation = new Presentation();
        long before = presentation.Version;

        presentation.NotesSize = Notes(width, height);
        presentation.NotesSize = Notes(width, height);

        Assert.AreEqual(Notes(width, height), presentation.NotesSize);
        Assert.AreEqual(before + 1, presentation.Version);
    }

    [TestMethod]
    [DataRow(0L, 9_144_000L)]
    [DataRow(9_144_000L, 0L)]
    [DataRow(-1L, 9_144_000L)]
    [DataRow(9_144_000L, -1L)]
    [DataRow(MaxExtent + 1, 9_144_000L)]
    [DataRow(9_144_000L, MaxExtent + 1)]
    public void NotesSize_OutOfRange_ThrowsAndChangesNothing(long width, long height)
    {
        var presentation = new Presentation();
        long before = presentation.Version;

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => presentation.NotesSize = Notes(width, height));

        Assert.AreEqual(Notes(6_858_000, 9_144_000), presentation.NotesSize);
        Assert.AreEqual(before, presentation.Version);
    }

    [TestMethod]
    public void NotesSize_LoadedOutOfSetterRange_IsKept()
    {
        var presentation = new Presentation();
        Size2D loaded = Notes(60_000_000, 0);

        presentation.LoadNotesSize(loaded);

        Assert.AreEqual(loaded, presentation.NotesSize);
    }

    [TestMethod]
    public void NotesSize_Change_DoesNotChangeSlideSize()
    {
        var presentation = new Presentation();
        SlideSize slideSize = presentation.SlideSize;

        presentation.NotesSize = Notes(5_000_000, 5_000_000);

        Assert.AreEqual(slideSize, presentation.SlideSize);
    }

    // ---- FirstSlideNumber ----

    [TestMethod]
    public void FirstSlideNumber_DefaultsToOne()
    {
        Presentation presentation = WithSlides(2);

        Assert.AreEqual(1, presentation.FirstSlideNumber);
        Assert.AreEqual(1, presentation.Slides[0].Number);
        Assert.AreEqual(2, presentation.Slides[1].Number);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(42)]
    [DataRow(9999)]
    public void FirstSlideNumber_0To9999_IsAcceptedAndNumbersFollow(int value)
    {
        Presentation presentation = WithSlides(3);
        presentation.Slides[1].Hidden = true;
        long before = presentation.Version;

        presentation.FirstSlideNumber = value;

        Assert.AreEqual(value, presentation.FirstSlideNumber);
        CollectionAssert.AreEqual(new[] { value, value + 1, value + 2 }, presentation.Slides.Select(static s => s.Number).ToArray());
        Assert.AreEqual(value == 1 ? before : before + 1, presentation.Version);
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(10000)]
    [DataRow(int.MinValue)]
    [DataRow(int.MaxValue)]
    public void FirstSlideNumber_OutOfRange_ThrowsAndChangesNothing(int value)
    {
        var presentation = new Presentation();
        presentation.FirstSlideNumber = 7;
        long before = presentation.Version;

        ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => presentation.FirstSlideNumber = value);

        Assert.AreEqual("value", exception.ParamName);
        Assert.AreEqual(7, presentation.FirstSlideNumber);
        Assert.AreEqual(before, presentation.Version);
    }

    [TestMethod]
    [DataRow(-5)]
    [DataRow(10000)]
    [DataRow(123456)]
    public void FirstSlideNumber_LoadedOutOfSetterRange_IsKept(int value)
    {
        Presentation presentation = WithSlides(2);

        presentation.LoadFirstSlideNumber(value);

        Assert.AreEqual(value, presentation.FirstSlideNumber);
        Assert.AreEqual(value + 1, presentation.Slides[1].Number);
    }
}

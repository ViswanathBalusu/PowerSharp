// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Tests.SlideShow;

/// <summary>
/// Tests of the print, photo album and kinsoku settings: defaults, enumeration tokens and ownership (T07.08.05, FR-DOM-264,
/// FR-DOM-265, FR-DOM-266, SR-DOM-008, SR-DOM-009, SR-DOM-102).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-264")]
[Requirement("FR-DOM-265")]
[Requirement("FR-DOM-266")]
public sealed class PrintAndAlbumSettingsTests
{
    // ---- Print settings ----

    [TestMethod]
    public void Print_IsOwnedByThePresentationAndReadingItChangesNothing()
    {
        var presentation = new Presentation();

        PrintSettings print = presentation.Print;

        Assert.AreSame(print, presentation.Print);
        Assert.AreSame(presentation, print.Presentation);
        Assert.IsNull(print.Parent);
        Assert.AreEqual(0L, presentation.Version);
        Assert.IsNull(typeof(Presentation).GetProperty(nameof(Presentation.Print))!.GetSetMethod(nonPublic: false));
    }

    [TestMethod]
    public void Print_DefaultsDeclareNothingAndEffectiveValuesAreTheSchemaDefaults()
    {
        PrintSettings print = new Presentation().Print;

        Assert.IsNull(print.What);
        Assert.IsNull(print.ColorMode);
        Assert.IsNull(print.PrintHiddenSlides);
        Assert.IsNull(print.ScaleToFitPaper);
        Assert.IsNull(print.FrameSlides);
        Assert.AreEqual(PrintWhat.Slides, print.EffectiveWhat);
        Assert.AreEqual(PrintColorMode.Color, print.EffectiveColorMode);
        Assert.IsFalse(print.EffectivePrintHiddenSlides);
        Assert.IsFalse(print.EffectiveScaleToFitPaper);
        Assert.IsFalse(print.EffectiveFrameSlides);
    }

    [TestMethod]
    public void Print_SettersKeepDeclaredValuesAndReportOneMutationEach()
    {
        var presentation = new Presentation();
        PrintSettings print = presentation.Print;

        print.What = PrintWhat.Handouts6;
        print.ColorMode = PrintColorMode.Grayscale;
        print.PrintHiddenSlides = true;
        print.ScaleToFitPaper = true;
        print.FrameSlides = false;
        print.FrameSlides = false;

        Assert.AreEqual(PrintWhat.Handouts6, print.EffectiveWhat);
        Assert.AreEqual(PrintColorMode.Grayscale, print.ColorMode);
        Assert.IsTrue(print.EffectivePrintHiddenSlides);
        Assert.IsTrue(print.EffectiveScaleToFitPaper);
        Assert.AreEqual(false, print.FrameSlides);
        Assert.IsFalse(print.EffectiveFrameSlides);
        Assert.AreEqual(5L, presentation.Version);
    }

    [TestMethod]
    public void Print_RejectsEnumerationValuesThatAreNotMembers()
    {
        PrintSettings print = new Presentation().Print;

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => print.What = (PrintWhat)9);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => print.ColorMode = (PrintColorMode)(-1));
        Assert.IsNull(print.What);
        Assert.IsNull(print.ColorMode);
    }

    // ---- Photo album settings ----

    [TestMethod]
    public void PhotoAlbum_IsAbsentUntilAssigned()
    {
        var presentation = new Presentation();

        Assert.IsNull(presentation.PhotoAlbum);
        Assert.IsNull(presentation.Kinsoku);
        Assert.AreEqual(0L, presentation.Version);
    }

    [TestMethod]
    public void PhotoAlbum_DefaultsDeclareNothingAndEffectiveValuesAreTheSchemaDefaults()
    {
        var album = new PhotoAlbumSettings();

        Assert.IsNull(album.BlackAndWhite);
        Assert.IsNull(album.ShowCaptions);
        Assert.IsNull(album.Layout);
        Assert.IsNull(album.FrameShape);
        Assert.IsFalse(album.EffectiveBlackAndWhite);
        Assert.IsFalse(album.EffectiveShowCaptions);
        Assert.AreEqual(PhotoAlbumLayout.FitToSlide, album.EffectiveLayout);
        Assert.AreEqual(PhotoAlbumFrameShape.FrameStyle1, album.EffectiveFrameShape);
    }

    [TestMethod]
    public void PhotoAlbum_SettersKeepDeclaredValues()
    {
        var presentation = new Presentation();
        var album = new PhotoAlbumSettings();
        presentation.PhotoAlbum = album;
        long version = presentation.Version;

        album.BlackAndWhite = true;
        album.ShowCaptions = true;
        album.Layout = PhotoAlbumLayout.FourPicturesWithTitle;
        album.FrameShape = PhotoAlbumFrameShape.FrameStyle7;
        album.FrameShape = PhotoAlbumFrameShape.FrameStyle7;

        Assert.IsTrue(album.EffectiveBlackAndWhite);
        Assert.IsTrue(album.EffectiveShowCaptions);
        Assert.AreEqual(PhotoAlbumLayout.FourPicturesWithTitle, album.Layout);
        Assert.AreEqual(PhotoAlbumFrameShape.FrameStyle7, album.EffectiveFrameShape);
        Assert.AreEqual(version + 4, presentation.Version);
    }

    [TestMethod]
    public void PhotoAlbum_RejectsEnumerationValuesThatAreNotMembers()
    {
        var album = new PhotoAlbumSettings();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => album.Layout = (PhotoAlbumLayout)7);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => album.FrameShape = (PhotoAlbumFrameShape)7);
        Assert.IsNull(album.Layout);
        Assert.IsNull(album.FrameShape);
    }

    [TestMethod]
    public void PhotoAlbum_AssigningReplacingAndClearingIsOwnedAndVersioned()
    {
        var presentation = new Presentation();
        var first = new PhotoAlbumSettings();
        var second = new PhotoAlbumSettings();

        presentation.PhotoAlbum = first;
        presentation.PhotoAlbum = first;

        Assert.AreSame(presentation, first.Presentation);
        Assert.IsNull(first.Parent);
        Assert.AreEqual(1L, presentation.Version);

        presentation.PhotoAlbum = second;

        Assert.IsNull(first.Presentation);
        Assert.AreSame(presentation, second.Presentation);
        Assert.AreEqual(2L, presentation.Version);

        presentation.PhotoAlbum = null;
        presentation.PhotoAlbum = null;

        Assert.IsNull(presentation.PhotoAlbum);
        Assert.IsNull(second.Presentation);
        Assert.AreEqual(3L, presentation.Version);
    }

    [TestMethod]
    public void PhotoAlbum_ASettingsNodeOfAnotherPresentationIsRefused()
    {
        var presentation = new Presentation();
        var other = new Presentation();
        var album = new PhotoAlbumSettings();
        other.PhotoAlbum = album;
        long version = presentation.Version;

        Assert.ThrowsExactly<InvalidOperationException>(() => presentation.PhotoAlbum = album);

        Assert.IsNull(presentation.PhotoAlbum);
        Assert.AreSame(other, album.Presentation);
        Assert.AreEqual(version, presentation.Version);
    }

    // ---- Kinsoku settings ----

    [TestMethod]
    public void Kinsoku_DefaultsDeclareNoLanguageAndEmptyLists()
    {
        var kinsoku = new KinsokuSettings();

        Assert.IsNull(kinsoku.Language);
        Assert.AreEqual(string.Empty, kinsoku.InvalidLineStartChars);
        Assert.AreEqual(string.Empty, kinsoku.InvalidLineEndChars);
    }

    [TestMethod]
    public void Kinsoku_ListsAreKeptAsGivenAndAssigningTheSameChangesNothing()
    {
        var presentation = new Presentation();
        var kinsoku = new KinsokuSettings();
        presentation.Kinsoku = kinsoku;
        long version = presentation.Version;

        kinsoku.Language = "ja-JP";
        kinsoku.InvalidLineStartChars = "\u3001\u3002\uFF0C\uFF0E";
        kinsoku.InvalidLineEndChars = "\uFF08\u300C";
        kinsoku.InvalidLineEndChars = "\uFF08\u300C";

        Assert.AreEqual("ja-JP", kinsoku.Language);
        Assert.AreEqual("\u3001\u3002\uFF0C\uFF0E", kinsoku.InvalidLineStartChars);
        Assert.AreEqual("\uFF08\u300C", kinsoku.InvalidLineEndChars);
        Assert.AreEqual(version + 3, presentation.Version);

        kinsoku.Language = null;

        Assert.IsNull(kinsoku.Language);
    }

    [TestMethod]
    public void Kinsoku_ListsRefuseNull()
    {
        var kinsoku = new KinsokuSettings { InvalidLineStartChars = "!" };

        Assert.ThrowsExactly<ArgumentNullException>(() => kinsoku.InvalidLineStartChars = null!);
        Assert.ThrowsExactly<ArgumentNullException>(() => kinsoku.InvalidLineEndChars = null!);
        Assert.AreEqual("!", kinsoku.InvalidLineStartChars);
        Assert.AreEqual(string.Empty, kinsoku.InvalidLineEndChars);
    }

    [TestMethod]
    public void Kinsoku_AssigningIsOwnedAndANodeCannotHaveTwoOwners()
    {
        var presentation = new Presentation();
        var other = new Presentation();
        var kinsoku = new KinsokuSettings();

        presentation.Kinsoku = kinsoku;

        Assert.AreSame(presentation, kinsoku.Presentation);
        Assert.ThrowsExactly<InvalidOperationException>(() => other.Kinsoku = kinsoku);
        Assert.IsNull(other.Kinsoku);

        presentation.Kinsoku = null;

        Assert.IsNull(kinsoku.Presentation);
    }

    // ---- Enumeration tokens ----

    [TestMethod]
    public void PrintWhat_TokensMapOneToOneToTheNineSchemaValues()
    {
        string[] tokens = ["slides", "handouts1", "handouts2", "handouts3", "handouts4", "handouts6", "handouts9", "notes", "outline"];

        Assert.AreEqual(tokens.Length, Enum.GetValues<PrintWhat>().Length);
        for (int i = 0; i < tokens.Length; i++)
        {
            var value = (PrintWhat)i;

            Assert.AreEqual(tokens[i], PrintAlbumTokens.ToToken(value));
            Assert.IsTrue(PrintAlbumTokens.TryParse(tokens[i], out PrintWhat parsed), tokens[i]);
            Assert.AreEqual(value, parsed);
        }
    }

    [TestMethod]
    public void PrintColorMode_TokensMapOneToOneToTheThreeSchemaValues()
    {
        string[] tokens = ["bw", "gray", "clr"];

        Assert.AreEqual(tokens.Length, Enum.GetValues<PrintColorMode>().Length);
        for (int i = 0; i < tokens.Length; i++)
        {
            var value = (PrintColorMode)i;

            Assert.AreEqual(tokens[i], PrintAlbumTokens.ToToken(value));
            Assert.IsTrue(PrintAlbumTokens.TryParse(tokens[i], out PrintColorMode parsed), tokens[i]);
            Assert.AreEqual(value, parsed);
        }
    }

    [TestMethod]
    public void PhotoAlbumLayout_TokensMapOneToOneToTheSevenSchemaValues()
    {
        string[] tokens = ["fitToSlide", "1pic", "2pic", "4pic", "1picTitle", "2picTitle", "4picTitle"];

        Assert.AreEqual(tokens.Length, Enum.GetValues<PhotoAlbumLayout>().Length);
        for (int i = 0; i < tokens.Length; i++)
        {
            var value = (PhotoAlbumLayout)i;

            Assert.AreEqual(tokens[i], PrintAlbumTokens.ToToken(value));
            Assert.IsTrue(PrintAlbumTokens.TryParse(tokens[i], out PhotoAlbumLayout parsed), tokens[i]);
            Assert.AreEqual(value, parsed);
        }
    }

    [TestMethod]
    public void PhotoAlbumFrameShape_TokensMapOneToOneToTheSevenSchemaValues()
    {
        Assert.AreEqual(7, Enum.GetValues<PhotoAlbumFrameShape>().Length);
        for (int i = 0; i < 7; i++)
        {
            string token = "frameStyle" + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            var value = (PhotoAlbumFrameShape)i;

            Assert.AreEqual(token, PrintAlbumTokens.ToToken(value));
            Assert.IsTrue(PrintAlbumTokens.TryParse(token, out PhotoAlbumFrameShape parsed), token);
            Assert.AreEqual(value, parsed);
        }
    }

    [TestMethod]
    public void Tokens_UnknownSpellingsAreNotParsedAndFallBackToTheSchemaDefault()
    {
        Assert.IsFalse(PrintAlbumTokens.TryParse("Slides", out PrintWhat what));
        Assert.AreEqual(PrintWhat.Slides, what);
        Assert.IsFalse(PrintAlbumTokens.TryParse("color", out PrintColorMode mode));
        Assert.AreEqual(PrintColorMode.Color, mode);
        Assert.IsFalse(PrintAlbumTokens.TryParse("fitToSlide ", out PhotoAlbumLayout layout));
        Assert.AreEqual(PhotoAlbumLayout.FitToSlide, layout);
        Assert.IsFalse(PrintAlbumTokens.TryParse("frameStyle8", out PhotoAlbumFrameShape frame));
        Assert.AreEqual(PhotoAlbumFrameShape.FrameStyle1, frame);
    }

    [TestMethod]
    public void Tokens_AMemberOutsideTheEnumerationHasNoTokenAndANullTokenIsRefused()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PrintAlbumTokens.ToToken((PrintWhat)99));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PrintAlbumTokens.ToToken((PrintColorMode)99));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PrintAlbumTokens.ToToken((PhotoAlbumLayout)99));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PrintAlbumTokens.ToToken((PhotoAlbumFrameShape)99));
        Assert.ThrowsExactly<ArgumentNullException>(() => PrintAlbumTokens.TryParse(null!, out PrintWhat _));
    }
}

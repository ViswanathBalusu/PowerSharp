// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Themes;

/// <summary>The fill and background fill style lists as chapter 10 fills (T08.04.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-THM-060")]
[Requirement("FR-THM-063")]
public sealed class FormatSchemeFillTests
{
    private static readonly ColorSpec s_phClr = ColorSpec.FromScheme(SchemeColor.PlaceholderColor);
    private static readonly ColorSpec s_red = ColorSpec.FromSrgb(0xC0, 0x10, 0x20);

    private static Fill[] Fills =>
    [
        Fill.Solid(s_phClr),
        Fill.LinearGradient(Angle.FromDegrees(90), new GradientStop(Ratio.Zero, s_phClr), new GradientStop(Ratio.One, s_red)),
        Fill.Pattern(PresetPattern.DiagonalCross, s_phClr, s_red),
        Fill.None,
    ];

    [TestMethod]
    public void SolidGradientPatternAndNoFill_RoundTripInBothLists()
    {
        var theme = new Theme();
        foreach (Fill fill in Fills)
        {
            theme.Formats.AddFillStyle(fill);
            theme.Formats.AddBackgroundFillStyle(fill);
        }

        FormatScheme read = FormatSchemeRoundTrip.Read(FormatSchemeRoundTrip.Write(theme)).Formats;

        CollectionAssert.AreEqual(Fills, read.FillStyles.Skip(3).ToArray());
        CollectionAssert.AreEqual(Fills, read.BackgroundFillStyles.Skip(3).ToArray());
        Assert.AreEqual(Fill.Solid(s_phClr), read.FillStyles[0]);
    }

    [TestMethod]
    public void AnEdit_ChangesOnlyItsEntry_AndKeepsItsUnknownContent()
    {
        const string Kept = "<a:solidFill><a:schemeClr val=\"phClr\"/><x:mark xmlns:x=\"urn:x\" v=\"1\"/></a:solidFill>";
        Theme theme = FormatSchemeRoundTrip.Lists(fills: Kept + Kept + Kept);
        byte[] before = FormatSchemeRoundTrip.Write(theme);

        theme.Formats.SetFillStyle(1, Fill.Solid(s_red));
        theme.Formats.SetFillStyle(2, Fill.Solid(s_phClr));
        byte[] after = FormatSchemeRoundTrip.Write(theme);

        List<System.Xml.Linq.XElement> old = FormatSchemeRoundTrip.Entries(before, "fillStyleLst");
        List<System.Xml.Linq.XElement> now = FormatSchemeRoundTrip.Entries(after, "fillStyleLst");
        Assert.AreEqual(old[0].ToString(), now[0].ToString());
        Assert.AreEqual(old[2].ToString(), now[2].ToString());
        Assert.AreEqual("C01020", (string?)now[1].Elements().First().Attribute("val"));
        Assert.AreEqual("1", (string?)now[1].Elements(System.Xml.Linq.XName.Get("mark", "urn:x")).Single().Attribute("v"));
    }

    [TestMethod]
    public void APictureFill_KeepsItsImage_ThroughSaveAndLoad()
    {
        byte[] png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
        var deck = new EffectiveThemeDeck();
        using Presentation presentation = deck.Presentation;
        PresentationImage image = presentation.Images.Add(png);
        SlideMaster master = deck.Master;
        master.Theme.Formats.SetBackgroundFillStyle(1, Fill.Picture(image.Reference));
        using var first = new MemoryStream();
        presentation.Save(first, DocumentFormat.Pptx);

        using var loaded = Presentation.Load(new MemoryStream(first.ToArray()), new LoadOptions { Format = DocumentFormat.Pptx });
        var picture = (PictureFill)((SlideMaster)loaded.Masters[0]).Theme.Formats.BackgroundFillStyles[1];
        using var second = new MemoryStream();
        loaded.Save(second, DocumentFormat.Pptx);

        Assert.AreEqual(image.Reference, picture.Blip.Image);
        CollectionAssert.AreEqual(ThemeBytes(first), ThemeBytes(second), "An unedited theme part is written back unchanged.");

        ((SlideMaster)loaded.Masters[0]).Theme.Formats.SetFillStyle(0, picture);
        using var third = new MemoryStream();
        loaded.Save(third, DocumentFormat.Pptx);
        using var again = Presentation.Load(new MemoryStream(third.ToArray()), new LoadOptions { Format = DocumentFormat.Pptx });
        FormatScheme formats = ((SlideMaster)again.Masters[0]).Theme.Formats;
        Assert.AreEqual(image.Reference, ((PictureFill)formats.FillStyles[0]).Blip.Image);
        Assert.AreEqual(image.Reference, ((PictureFill)formats.BackgroundFillStyles[1]).Blip.Image);
    }

    [TestMethod]
    public void APictureOfNoPresentation_IsRefused()
    {
        using var presentation = Presentation.Create();
        PresentationImage image = presentation.Images.Add(Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg=="));

        Assert.ThrowsExactly<ArgumentException>(() => new Theme().Formats.SetFillStyle(0, Fill.Picture(image.Reference)));
    }

    private static byte[] ThemeBytes(MemoryStream package)
    {
        using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(package.ToArray()));
        using Stream part = zip.GetEntry("ppt/theme/theme1.xml")!.Open();
        using var bytes = new MemoryStream();
        part.CopyTo(bytes);
        return bytes.ToArray();
    }
}

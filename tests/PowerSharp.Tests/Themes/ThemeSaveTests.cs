// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Themes;

/// <summary>Saving theme packages (T08.06.02, FR-THM-161, SR-THM-051).</summary>
[TestClass]
[Requirement("FR-THM-161")]
[Requirement("SR-THM-051")]
public sealed class ThemeSaveTests
{
    [TestMethod]
    public void Save_WritesAThemeManagerAndAThemePart_WithoutAThumbnail()
    {
        using var zip = new ZipArchive(new MemoryStream(ThemeFiles.Thmx(new Theme { Name = "Team" })), ZipArchiveMode.Read);

        string names = string.Join(" ", zip.Entries.Select(static e => e.FullName).Order(StringComparer.Ordinal));

        Assert.AreEqual("[Content_Types].xml _rels/.rels theme/theme/_rels/themeManager.xml.rels theme/theme/theme1.xml theme/theme/themeManager.xml", names);
    }

    [TestMethod]
    public void Save_IsDeterministic_AndReloadsWhatTheThemeHolds()
    {
        var theme = new Theme { Name = "Team" };
        theme.Colors.Accent2 = ColorSpec.FromSrgb(9, 8, 7);
        theme.CustomColors.Add(new CustomColor("Brand", ColorSpec.FromSrgb(1, 2, 3)));
        _ = theme.ExtraColorSchemes.Add(new ColorScheme { Name = "Dark" }, new ColorMap { Background1 = ThemeColorSlot.Dark1 });

        byte[] saved = ThemeFiles.Thmx(theme);
        var read = Theme.Load(new MemoryStream(saved));

        Assert.AreEqual(Parts(saved), Parts(ThemeFiles.Thmx(theme)));
        Assert.AreEqual("Team", read.Name);
        Assert.AreEqual(ColorSpec.FromSrgb(9, 8, 7), read.Colors.Accent2);
        Assert.AreEqual("Brand", read.CustomColors[0].Name);
        Assert.AreEqual(ThemeColorSlot.Dark1, read.ExtraColorSchemes[0].Map!.Background1);
        Assert.IsTrue(XNode.DeepEquals(XDocument.Load(new MemoryStream(ThemeFiles.Xml(theme))), XDocument.Load(new MemoryStream(ThemeFiles.Xml(read)))));
    }

    private static string Parts(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        return string.Join("\n", zip.Entries.Select(static e =>
        {
            using var reader = new StreamReader(e.Open());
            return e.FullName + " " + e.LastWriteTime.ToString("O", System.Globalization.CultureInfo.InvariantCulture) + " " + reader.ReadToEnd();
        }));
    }

    [TestMethod]
    public void Save_TakesThePicturesOfTheThemeAlong()
    {
        byte[] png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
        var deck = new EffectiveThemeDeck();
        PresentationImage image = deck.Presentation.Images.Add(png);
        deck.Master.Theme.Formats.SetFillStyle(0, Fill.Picture(image.Reference));

        byte[] saved = ThemeFiles.Thmx(deck.Master.Theme);
        var read = Theme.Load(new MemoryStream(saved));
        using var zip = new ZipArchive(new MemoryStream(ThemeFiles.Thmx(read)), ZipArchiveMode.Read);

        Assert.IsNotNull(zip.GetEntry("theme/media/image1.png"));
        var target = new EffectiveThemeDeck();
        target.Presentation.ApplyTheme(read);
        var picture = (PictureFill)target.Master.Theme.Formats.FillStyles[0];
        PresentationImage copied = target.Presentation.Images[0];
        Assert.AreEqual(copied.Reference, picture.Blip.Image);
        using var copy = new MemoryStream();
        using (Stream content = copied.OpenRead())
        {
            content.CopyTo(copy);
        }

        CollectionAssert.AreEqual(png, copy.ToArray());
    }
}

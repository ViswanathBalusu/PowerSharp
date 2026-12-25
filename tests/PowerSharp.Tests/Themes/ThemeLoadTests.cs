// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Themes;

/// <summary>Loading theme files (T08.06.01, FR-THM-160, SR-THM-050).</summary>
[TestClass]
[Requirement("FR-THM-160")]
[Requirement("SR-THM-050")]
public sealed class ThemeLoadTests
{
    private static readonly ColorSpec s_accent = ColorSpec.FromSrgb(0x44, 0x55, 0x66);

    [TestMethod]
    public void Load_ReadsAThemePackage()
    {
        Theme theme = Load(ThemeFiles.Thmx(Sample()));

        Assert.AreEqual("Team", theme.Name);
        Assert.AreEqual(s_accent, theme.Colors.Accent1);
        Assert.IsNull(theme.Parent);
    }

    [TestMethod]
    public void Load_ReadsAPackageWhoseMainPartIsTheTheme()
    {
        byte[] package = ThemeFiles.Package(("theme/theme1.xml", "application/vnd.openxmlformats-officedocument.theme+xml", ThemeFiles.Xml(Sample())), main: "theme/theme1.xml");

        Assert.AreEqual(s_accent, Load(package).Colors.Accent1);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Load_ReadsThemeXml(bool byteOrderMark)
    {
        byte[] xml = ThemeFiles.Xml(Sample());
        if (byteOrderMark && xml[0] != 0xEF)
        {
            xml = [0xEF, 0xBB, 0xBF, .. xml];
        }

        Assert.AreEqual(s_accent, Load(xml).Colors.Accent1);
    }

    [TestMethod]
    [DataRow(DocumentFormat.Pptx)]
    [DataRow(DocumentFormat.Potx)]
    [DataRow(DocumentFormat.Ppsx)]
    public void Load_ReadsTheThemeOfTheFirstMasterOfAPresentation(DocumentFormat format)
    {
        var deck = new EffectiveThemeDeck();
        deck.Master.Theme.Name = "Team";
        using var stream = new MemoryStream();
        deck.Presentation.Save(stream, format);

        Theme theme = Load(stream.ToArray());

        Assert.AreEqual("Team", theme.Name);
        Assert.AreEqual(EffectiveThemeDeck.MasterAccent, theme.Colors.Accent1);
        Assert.IsNull(theme.Parent);
    }

    [TestMethod]
    public void Load_RejectsOtherInputs()
    {
        byte[] otherXml = Encoding.UTF8.GetBytes("<root/>");
        byte[] otherPackage = ThemeFiles.Package(("data.xml", "application/xml", otherXml), main: "data.xml");

        Assert.ThrowsExactly<UnsupportedFormatException>(() => Load("plain text"u8.ToArray()));
        Assert.ThrowsExactly<UnsupportedFormatException>(() => Load([]));
        Assert.ThrowsExactly<UnsupportedFormatException>(() => Load(otherXml));
        Assert.ThrowsExactly<UnsupportedFormatException>(() => Load(otherPackage));
    }

    [TestMethod]
    public void Load_ReportsDamagedInputAsPowerSharpExceptions()
    {
        byte[] whole = ThemeFiles.Thmx(Sample());
        byte[] noTheme = ThemeFiles.Package(("theme/theme/themeManager.xml", "application/vnd.openxmlformats-officedocument.themeManager+xml", "<x/>"u8.ToArray()), main: "theme/theme/themeManager.xml");

        Assert.ThrowsExactly<CorruptDocumentException>(() => Load("<a:theme"u8.ToArray()));
        Assert.ThrowsExactly<CorruptDocumentException>(() => Load(noTheme));
        foreach (int length in new[] { 4, 40, whole.Length / 2, whole.Length - 30 })
        {
            try
            {
                _ = Load(whole[..length]);
            }
            catch (PowerSharpException)
            {
            }
        }
    }

    [TestMethod]
    public void Load_AppliesTheInputLimit()
    {
        var options = new ThemeLoadOptions { Limits = ResourceLimits.Server with { MaxInputBytes = 100 } };

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => Theme.Load(new MemoryStream(ThemeFiles.Thmx(Sample())), options));
    }

    private static Theme Sample()
    {
        var theme = new Theme { Name = "Team" };
        theme.Colors.Accent1 = s_accent;
        return theme;
    }

    private static Theme Load(byte[] bytes)
    {
        return Theme.Load(new MemoryStream(bytes));
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Themes;

/// <summary>Loading and applying an external theme on a master (T08.06.04, FR-THM-165).</summary>
[TestClass]
[Requirement("FR-THM-165")]
public sealed class ApplyExternalThemeTests
{
    [TestMethod]
    public void ApplyExternalTheme_FromAStream_AppliesToThisMaster()
    {
        var deck = new EffectiveThemeDeck();

        deck.Master.ApplyExternalTheme(new MemoryStream(ThemeFiles.Thmx(ApplyThemeTests.Sample())));

        Assert.AreEqual("New", deck.Master.Theme.Name);
        Assert.AreEqual(ApplyThemeTests.Sample().Colors.Accent1, deck.Slide.GetEffectiveTheme().Colors.Accent1);
        Assert.AreEqual(EffectiveThemeDeck.NotesAccent, deck.NotesMaster.Theme.Colors.Accent1);
    }

    [TestMethod]
    public void ApplyExternalTheme_FromAFile_AppliesToThisMaster()
    {
        var deck = new EffectiveThemeDeck();
        string path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".thmx");
        File.WriteAllBytes(path, ThemeFiles.Thmx(ApplyThemeTests.Sample()));
        try
        {
            deck.Master.ApplyExternalTheme(path);
        }
        finally
        {
            File.Delete(path);
        }

        Assert.AreEqual("New", deck.Master.Theme.Name);
    }

    [TestMethod]
    public void ApplyExternalTheme_OfAnotherInput_ChangesNothing()
    {
        var deck = new EffectiveThemeDeck();

        Assert.ThrowsExactly<UnsupportedFormatException>(() => deck.Master.ApplyExternalTheme(new MemoryStream("text"u8.ToArray())));
        Assert.AreEqual(EffectiveThemeDeck.MasterAccent, deck.Master.Theme.Colors.Accent1);
    }
}

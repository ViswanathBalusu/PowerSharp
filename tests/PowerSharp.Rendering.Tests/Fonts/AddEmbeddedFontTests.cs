// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.Rendering.Text;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Tests.Fonts;

/// <summary>Adding fonts to a presentation (T12.17.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-393")]
public sealed class AddEmbeddedFontTests
{
    private const string Family = "Added";

    [TestMethod]
    public void InstalledTypeface_HasEveryStyleThatExists()
    {
        using var deck = new FitTestDeck();
        EmbeddingTestFont.SetFont(deck.AddTextBox("hello"), Family);
        using FontProvider provider = EmbeddingTestFont.CreateProvider(EmbeddingTestFont.Create(Family), EmbeddingTestFont.Create(Family, bold: true));

        EmbeddedFont font = deck.Presentation.Fonts.AddEmbeddedFont(Family, FontEmbeddingScope.UsedCharacters, provider, null);

        Assert.IsNotNull(font.Regular);
        Assert.IsNotNull(font.Bold);
        Assert.IsNull(font.Italic);
        Assert.IsNull(font.BoldItalic);
        Assert.AreEqual((EmbeddedFontFormat.Eot, true), (font.Format, font.IsSubset));
        Assert.IsTrue(deck.Presentation.Fonts.EmbedTrueTypeFonts);
        Assert.AreEqual(FontEmbeddingScope.UsedCharacters, deck.Presentation.Fonts.EmbedScope);
        Assert.AreSame(font, deck.Presentation.Fonts.EmbeddedFonts.Single());
    }

    [TestMethod]
    [DataRow("sfnt")]
    [DataRow("woff")]
    [DataRow("woff2")]
    public void FontData_IsAddedStyleByStyle(string format)
    {
        using var deck = new FitTestDeck();
        PresentationFonts fonts = deck.Presentation.Fonts;

        _ = fonts.AddEmbeddedFont(Pack(EmbeddingTestFont.Create(Family), format), FontEmbeddingScope.AllCharacters);
        EmbeddedFont both = fonts.AddEmbeddedFont(Pack(EmbeddingTestFont.Create(Family, bold: true), format), FontEmbeddingScope.AllCharacters);

        Assert.HasCount(1, fonts.EmbeddedFonts);
        Assert.IsNotNull(both.Regular);
        Assert.IsNotNull(both.Bold);
        Assert.IsFalse(both.IsSubset);
        Assert.AreEqual(FontEmbeddingScope.AllCharacters, fonts.EmbedScope);
    }

    [TestMethod]
    [Requirement("FR-LYT-362")]
    [DataRow((ushort)0x0002)]
    [DataRow((ushort)0x0200)]
    public void FontThatForbidsEmbedding_IsRejected(ushort fsType)
    {
        using var deck = new FitTestDeck();
        long version = deck.Presentation.Version;
        var sink = new RecordingDiagnosticsSink();

        FeatureNotSupportedException e = Assert.ThrowsExactly<FeatureNotSupportedException>(() => deck.Presentation.Fonts.AddEmbeddedFont(EmbeddingTestFont.Create(Family, fsType: fsType), FontEmbeddingScope.AllCharacters, 0, sink));

        Assert.AreEqual("PS1205", e.Code.ToString());
        Assert.IsTrue(sink.Diagnostics.Any(static d => d.Code.ToString() == "PS1205"));
        Assert.IsEmpty(deck.Presentation.Fonts.EmbeddedFonts);
        Assert.AreEqual(version, deck.Presentation.Version);
    }

    [TestMethod]
    [Requirement("FR-LYT-362")]
    public void FontThatForbidsSubsets_IsEmbeddedWhole()
    {
        using var deck = new FitTestDeck();

        Assert.IsFalse(deck.Presentation.Fonts.AddEmbeddedFont(EmbeddingTestFont.Create(Family, fsType: 0x0108), FontEmbeddingScope.UsedCharacters).IsSubset);
    }

    [TestMethod]
    public void WrongInput_ChangesNothing()
    {
        using var deck = new FitTestDeck();
        long version = deck.Presentation.Version;
        byte[] font = EmbeddingTestFont.Create(Family);

        Assert.AreEqual("PS1201", Assert.ThrowsExactly<CorruptDocumentException>(() => deck.Presentation.Fonts.AddEmbeddedFont(new byte[] { 1, 2, 3 }, FontEmbeddingScope.AllCharacters)).Code.ToString());
        _ = Assert.ThrowsExactly<ArgumentException>(() => deck.Presentation.Fonts.AddEmbeddedFont("No Such Font", FontEmbeddingScope.AllCharacters, deck.Fonts, null));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => deck.Presentation.Fonts.AddEmbeddedFont(font, (FontEmbeddingScope)7));
        Assert.AreEqual(version, deck.Presentation.Version);
    }

    [TestMethod]
    [Requirement("FR-LYT-399")]
    public void Permissions_AreReadFromTheBytes()
    {
        Assert.IsTrue(EmbeddingPermissionsReader.TryRead(EmbeddingTestFont.Create(Family, fsType: 0x0108), out FontEmbeddingPermissions? permissions));
        Assert.AreEqual(FontEmbeddingPermissions.Editable | FontEmbeddingPermissions.NoSubsetting, permissions);
        Assert.IsFalse(EmbeddingPermissionsReader.TryRead(new byte[] { 1, 2, 3 }, out _));
    }

    private static byte[] Pack(byte[] font, string format)
    {
        return format switch { "woff" => WoffCodec.Encode(font), "woff2" => Woff2Codec.Encode(font), _ => font };
    }
}

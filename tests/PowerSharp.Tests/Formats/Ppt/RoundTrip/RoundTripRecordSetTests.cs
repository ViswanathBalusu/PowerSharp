// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Formats.Ppt.RoundTrip;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Tests.Formats.Ppt.Document;
using PowerSharp.Tests.Formats.Ppt.Slides;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Formats.Ppt.RoundTrip;

/// <summary>The framework of the round-trip records (T22.13.01, FR-PPT-280, FR-PPT-289).</summary>
[TestClass]
public sealed class RoundTripRecordSetTests
{
    [TestMethod]
    public void Load_ValidThemeRecord_ReplacesTheScheme()
    {
        var deck = new PptDeck(RoundTripPackages.Theme(RoundTripPackages.ThemeXml("Kept", "AB12CD")));

        using Presentation presentation = deck.Load();

        Theme theme = presentation.Masters.Single().Theme;
        Assert.AreEqual("Kept", theme.Name);
        Assert.AreEqual(ColorSpec.FromSrgb(0xAB, 0x12, 0xCD), theme.Colors[ThemeColorSlot.Accent1]);
        Assert.AreEqual("Verdana", theme.Fonts.Minor.Latin.Typeface);
        CollectionAssert.DoesNotContain(deck.Codes, "PS2212");
    }

    [TestMethod]
    [DataRow("<a:theme")]
    [DataRow("<other/>")]
    public void Load_ThemeThatIsNone_ReportsItAndUsesTheScheme(string content)
    {
        var deck = new PptDeck(RoundTripPackages.Theme(content));

        using Presentation presentation = deck.Load();

        Assert.AreEqual(ColorSpec.FromSrgb(0x50, 0x50, 0x50), presentation.Masters.Single().Theme.Colors[ThemeColorSlot.Accent1]);
        CollectionAssert.Contains(deck.Codes, "PS2212");
    }

    [TestMethod]
    public void Load_RecordThatIsNoPackage_IsReportedWithItsPlace()
    {
        var deck = new PptDeck(PptRecords.Atom(0x040E, "This is not a ZIP archive."u8.ToArray()));

        using Presentation presentation = deck.Load();

        Diagnostic report = deck.Sink.Diagnostics.Single(static d => d.Code.Value == "PS2212");
        Assert.AreEqual("PowerPoint Document", report.Location!.PartName);
        Assert.IsGreaterThan(0L, report.Location.ByteOffset!.Value);
    }

    [TestMethod]
    public void Load_ZipBomb_ExceedsTheRatioLimit()
    {
        var deck = new PptDeck(RoundTripPackages.Theme("<a:theme xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\">" + new string(' ', 4_000_000)));

        ResourceLimitExceededException error = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => deck.Load(new LoadOptions { Limits = ResourceLimits.Server with { MaxCompressionRatio = 100 } }));

        Assert.AreEqual(LimitIds.MaxCompressionRatio, error.LimitId);
    }

    [TestMethod]
    public void ComputeAnimationHash_ShapesAndAtoms_CountInTheHash()
    {
        // Computed with a second implementation of the algorithm of [MS-PPT], which gives the hashes that PowerPoint writes.
        byte[] atom = [.. Enumerable.Range(1, RoundTripHashes.AnimationAtomLength).Select(static value => (byte)(value * 7))];

        Assert.AreEqual(0x348E64A3u, RoundTripHashes.ComputeAnimationHash([(2050u, atom)]));
        Assert.AreEqual(0x9FD625CBu, RoundTripHashes.ComputeAnimationHash([(2050u, atom), (2051u, new byte[28])]));
        Assert.AreEqual(0u, RoundTripHashes.ComputeAnimationHash([]), "A slide without animation has the hash 0.");
    }

    [TestMethod]
    public void ComputeAnimationHash_ChangedAtom_DiffersInEveryByte()
    {
        byte[] atom = new byte[RoundTripHashes.AnimationAtomLength];
        uint valid = RoundTripHashes.ComputeAnimationHash([(2050u, atom)]);

        for (int i = 0; i < atom.Length; i++)
        {
            byte[] tampered = (byte[])atom.Clone();
            tampered[i] = 1;
            Assert.AreNotEqual(valid, RoundTripHashes.ComputeAnimationHash([(2050u, tampered)]), "Byte " + i.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }
}

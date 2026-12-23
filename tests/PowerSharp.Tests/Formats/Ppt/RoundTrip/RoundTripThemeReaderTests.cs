// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Tests.Formats.Ppt.Document;
using PowerSharp.Tests.Formats.Ppt.Slides;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Formats.Ppt.RoundTrip;

/// <summary>Themes and color maps of round-trip records (T22.13.02, FR-PPT-281, FR-PPT-282).</summary>
[TestClass]
public sealed class RoundTripThemeReaderTests
{
    [TestMethod]
    public void Load_DeckOfPowerPoint_HasTheThemesOfItsConversion()
    {
        using Presentation actual = PptCorpus.Load("ppt-round-trip");
        using Presentation expected = PptCorpus.Load("ppt-round-trip-converted");

        Assert.HasCount(expected.Masters.Count, actual.Masters);
        for (int i = 0; i < expected.Masters.Count; i++)
        {
            Theme theme = expected.Masters[i].Theme;
            Theme read = actual.Masters[i].Theme;
            Assert.AreEqual(theme.Name, read.Name);
            Assert.AreEqual(theme.Fonts.Major.Latin.Typeface, read.Fonts.Major.Latin.Typeface);
            Assert.AreEqual(theme.Fonts.Minor.Latin.Typeface, read.Fonts.Minor.Latin.Typeface);
            foreach (ThemeColorSlot slot in Enum.GetValues<ThemeColorSlot>())
            {
                Assert.AreEqual(theme.Colors[slot], read.Colors[slot], slot.ToString());
            }

            Assert.AreEqual(expected.Masters[i].ColorMap.Background1, actual.Masters[i].ColorMap.Background1);
            Assert.AreEqual(expected.Masters[i].ColorMap.Accent1, actual.Masters[i].ColorMap.Accent1);
        }
    }

    [TestMethod]
    public void Load_ColorMapOfMaster_IsRead()
    {
        var deck = new PptDeck(
            RoundTripPackages.Theme(RoundTripPackages.ThemeXml("Dark", "AB12CD")),
            Map("<a:clrMap " + RoundTripPackages.Namespaces + " bg1=\"dk1\" tx1=\"lt1\" bg2=\"dk2\" tx2=\"lt2\"" + Accents + "/>"));

        using Presentation presentation = deck.Load();

        ColorMap map = presentation.Masters.Single().ColorMap;
        Assert.AreEqual(ThemeColorSlot.Dark1, map.Background1);
        Assert.AreEqual(ThemeColorSlot.Light1, map.Text1);
        Assert.AreEqual(ThemeColorSlot.Accent2, map.Accent1);
    }

    [TestMethod]
    public void Load_SlideWithMapAndThemeOverride_HasBoth()
    {
        byte[] theme = PptRecords.Atom(
            0x040E,
            RoundTripPackages.Zip(
                ("_rels/.rels", RoundTripPackages.Rels((RoundTripPackages.Relations + "officeDocument", "theme/themeManager.xml"))),
                ("theme/themeManager.xml", "<a:themeManager " + RoundTripPackages.Namespaces + "/>"),
                ("theme/_rels/themeManager.xml.rels", RoundTripPackages.Rels((RoundTripPackages.Relations + "themeOverride", "themeOverride1.xml"))),
                ("theme/themeOverride1.xml", Override("00AA00"))));
        var deck = new PptDeck(RoundTripPackages.Theme(RoundTripPackages.ThemeXml("Base", "AB12CD")));
        deck.AddSlide(
            256,
            PptDeck.SlideAtom(0, PptDeck.MasterId, 7),
            null,
            theme,
            Map("<a:clrMapOvr " + RoundTripPackages.Namespaces + "><a:overrideClrMapping bg1=\"dk1\" tx1=\"lt1\" bg2=\"dk2\" tx2=\"lt2\"" + Accents + "/></a:clrMapOvr>"));
        deck.AddSlide(
            257, PptDeck.SlideAtom(0, PptDeck.MasterId, 7), null, Map("<a:clrMapOvr " + RoundTripPackages.Namespaces + "><a:masterClrMapping/></a:clrMapOvr>"));

        using Presentation presentation = deck.Load();

        Slide slide = presentation.Slides[0];
        Assert.AreEqual(ThemeColorSlot.Dark1, slide.ColorMapOverride!.Background1);
        Assert.AreEqual(ColorSpec.FromSrgb(0, 0xAA, 0), slide.ThemeOverride!.Colors![ThemeColorSlot.Accent1]);
        Assert.IsNull(presentation.Slides[1].ColorMapOverride);
        Assert.IsNull(presentation.Slides[1].ThemeOverride);
        CollectionAssert.DoesNotContain(deck.Codes, "PS2212");
    }

    private const string Accents =
        " accent1=\"accent2\" accent2=\"accent1\" accent3=\"accent3\" accent4=\"accent4\" accent5=\"accent5\" accent6=\"accent6\" hlink=\"hlink\" folHlink=\"folHlink\"";

    private static byte[] Map(string xml)
    {
        return PptRecords.Atom(0x040F, System.Text.Encoding.UTF8.GetBytes(xml));
    }

    private static string Override(string accent1)
    {
        string theme = RoundTripPackages.ThemeXml("Override", accent1);
        int start = theme.IndexOf("<a:clrScheme", StringComparison.Ordinal);
        int end = theme.IndexOf("</a:clrScheme>", StringComparison.Ordinal);
        return "<a:themeOverride " + RoundTripPackages.Namespaces + ">" + theme[start..end] + "</a:clrScheme></a:themeOverride>";
    }
}

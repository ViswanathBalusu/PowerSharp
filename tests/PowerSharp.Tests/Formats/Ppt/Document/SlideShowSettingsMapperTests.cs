// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using D = PowerSharp.Tests.Formats.Ppt.Slides.PptDeck;

namespace PowerSharp.Tests.Formats.Ppt.Document;

/// <summary>The custom shows and the settings of the slide show of a .ppt file (T22.16.02, FR-PPT-253, FR-PPT-254), read from records written byte by byte.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SlideShowSettingsMapperTests
{
    // fAutoAdvance: without it the show ignores the timings, which is not the default of PPTX.
    private const int Advance = 0x001;

    private static byte[] Atom(int flags, int restart = int.MaxValue, short start = 0, short end = 0, string show = "", uint color = 0xFE0000FF)
    {
        byte[] body = new byte[80];
        BinaryPrimitives.WriteUInt32LittleEndian(body, color);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(4), restart);
        BinaryPrimitives.WriteInt16LittleEndian(body.AsSpan(8), start);
        BinaryPrimitives.WriteInt16LittleEndian(body.AsSpan(10), end);
        _ = Encoding.Unicode.GetBytes(show, body.AsSpan(12, 64));
        BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(76), (ushort)flags);
        return PptRecords.Record(0x0401, 1, 0, body);
    }

    private static byte[] Show(string name, params uint[] slides)
    {
        return PptRecords.Container(0x0411, 0, PptRecords.CString(0, name), PptRecords.Atom(0x0412, PptRecords.U32(slides)));
    }

    private static Presentation Load(out D deck, params byte[][] records)
    {
        deck = new D();
        deck.DocumentRecords.AddRange(records);
        for (uint id = 256; id < 260; id++)
        {
            deck.AddSlide(id, D.SlideAtom(7, D.MasterId, 7), null, D.Drawing());
        }

        return deck.Load();
    }

    private static SlideShowSettings Settings(byte[] atom)
    {
        return Load(out _, atom).SlideShow;
    }

    [TestMethod]
    [Requirement("FR-PPT-253")]
    public void TwoShows_KeepNamesOrderAndRepeats()
    {
        Presentation presentation = Load(out _, PptRecords.Container(0x0410, 0, Show("Short show", 256, 258), Show("Backwards", 259, 257, 259)));

        Assert.HasCount(2, presentation.CustomShows);
        Assert.AreEqual("Short show", presentation.CustomShows[0].Name);
        Assert.AreEqual("1,3", string.Join(',', presentation.CustomShows[0].Slides.Select(static s => s.Number)));
        Assert.AreEqual("Backwards", presentation.CustomShows[1].Name);
        Assert.AreEqual("4,2,4", string.Join(',', presentation.CustomShows[1].Slides.Select(static s => s.Number)));
    }

    [TestMethod]
    [Requirement("FR-PPT-253")]
    public void DamagedShows_AreReported()
    {
        Presentation presentation = Load(out D deck, PptRecords.Container(0x0410, 0, Show("A", 256, 999), Show("a", 257), Show(string.Empty, 257)));

        Assert.AreEqual("1", string.Join(',', presentation.CustomShows.Single().Slides.Select(static s => s.Number)));
        CollectionAssert.Contains(deck.Codes, "PS2203");
        CollectionAssert.Contains(deck.Codes, "PS2206");
    }

    [TestMethod]
    [Requirement("FR-PPT-254")]
    public void WithoutAnAtom_NothingIsDeclared()
    {
        SlideShowSettings settings = Load(out _).SlideShow;

        Assert.IsNull(settings.PenColor);
        Assert.IsNull(settings.ShowNarration);
        Assert.IsNull(settings.UseTimings);
        Assert.AreEqual(SlideShowMode.Presenter, settings.Mode);
    }

    [TestMethod]
    [Requirement("FR-PPT-254")]
    [DataRow(Advance, null, true, null, null)]
    [DataRow(0, null, true, null, false)]
    [DataRow(Advance | 0x002, null, true, false, null)]
    [DataRow(Advance | 0x040, null, null, null, null)]
    [DataRow(Advance | 0x080, true, true, null, null)]
    public void Flags_AreLoopNarrationAnimationAndTimings(int flags, bool? loop, bool? narration, bool? animation, bool? timings)
    {
        SlideShowSettings settings = Settings(Atom(flags));

        Assert.AreEqual(loop, settings.Loop);
        Assert.AreEqual(narration, settings.ShowNarration);
        Assert.AreEqual(animation, settings.ShowAnimation);
        Assert.AreEqual(timings, settings.UseTimings);
        Assert.AreEqual(SlideShowRange.All, settings.Range);
        Assert.AreEqual(ColorSpec.FromSrgb(255, 0, 0), settings.PenColor);
    }

    [TestMethod]
    [Requirement("FR-PPT-254")]
    public void BrowseAndKiosk_AreModes()
    {
        SlideShowSettings browse = Settings(Atom(Advance | 0x010 | 0x100));
        SlideShowSettings kiosk = Settings(Atom(Advance | 0x020, restart: 90_000));

        Assert.AreEqual(SlideShowMode.Browsed, browse.Mode);
        Assert.IsFalse(browse.ShowScrollbar);
        Assert.IsNull(browse.KioskRestart);
        Assert.AreEqual(SlideShowMode.Kiosk, kiosk.Mode);
        Assert.AreEqual(TimeSpan.FromSeconds(90), kiosk.KioskRestart);
        Assert.IsNull(Settings(Atom(Advance | 0x020)).KioskRestart, "The largest number is the default of the application.");
        Assert.IsNull(Settings(Atom(Advance | 0x020, restart: -5)).KioskRestart);
    }

    [TestMethod]
    [Requirement("FR-PPT-254")]
    public void Range_IsOfSlidesOrANamedShow()
    {
        byte[] shows = PptRecords.Container(0x0410, 0, Show("Pick", 258));

        Assert.AreEqual(SlideShowRange.FromSlides(2, 3), Settings(Atom(Advance | 0x004, start: 2, end: 3)).Range);
        Assert.AreEqual(SlideShowRange.All, Settings(Atom(Advance | 0x004, start: 3, end: 2)).Range);
        Presentation named = Load(out _, shows, Atom(Advance | 0x008, show: "Pick"));
        Assert.AreSame(named.CustomShows[0], named.SlideShow.Range.Show);
        Assert.AreEqual(SlideShowRange.All, Load(out _, shows, Atom(Advance | 0x008, show: "Other")).SlideShow.Range);
        Assert.AreEqual(SlideShowRange.FromSlides(1, 2), Load(out _, shows, Atom(Advance | 0x00C, start: 1, end: 2, show: "Pick")).SlideShow.Range);
    }

    [TestMethod]
    [Requirement("FR-PPT-254")]
    public void PenColor_CanBeOfTheScheme()
    {
        Assert.AreEqual(ColorSpec.FromScheme(SchemeColor.Accent1), Settings(Atom(Advance, color: 0x04000000)).PenColor);
        Assert.IsNull(Settings(Atom(Advance, color: 0xFF000000)).PenColor);
    }

    [TestMethod]
    [Requirement("FR-PPT-253")]
    [Requirement("FR-PPT-254")]
    [DataRow("ppt-review", 2)]
    [DataRow("ppt-browse", 1)]
    public void RealDeck_HasTheSettingsOfThePowerPointConversion(string name, int shows)
    {
        using Presentation actual = PptCorpus.Load(name);
        using Presentation expected = PptCorpus.Load(name + "-converted");

        Assert.HasCount(shows, actual.CustomShows);
        Assert.AreEqual(Describe(expected), Describe(actual));
    }

    private static string Describe(Presentation presentation)
    {
        SlideShowSettings s = presentation.SlideShow;
        string shows = string.Join(';', presentation.CustomShows.Select(static c => c.Name + ":" + string.Join(',', c.Slides.Select(static x => x.Number))));
        return $"{s.Mode} {s.Loop} {s.ShowNarration} {s.ShowAnimation} {s.UseTimings} {s.ShowScrollbar} {s.PenColor} {s.Range.Kind} {s.Range.Start} {s.Range.End} {s.Range.Show?.Name} | {shows}";
    }
}

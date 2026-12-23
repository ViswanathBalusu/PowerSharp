// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Xml.Linq;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ppt.Document;
using PowerSharp.Tests.Formats.Ppt.Ole;
using PowerSharp.Tests.Formats.Ppt.Slides;
using PowerSharp.Tests.Formats.Ppt.Text;
using static PowerSharp.Tests.Formats.Ppt.Timing.TimeRecords;

namespace PowerSharp.Tests.Formats.Ppt.Timing;

/// <summary>
/// The animation settings of PowerPoint 97 (T22.14.03, FR-PPT-202), read from records written byte by byte. What is expected is what PowerPoint made of the same settings when it
/// converted the decks of docs/research/ppt-legacy-animation.md.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class LegacyAnimationConverterTests
{
    private const uint Reverse = 1;
    private const uint Automatic = 1 << 2;
    private const uint Sound = 1 << 4;
    private const uint StopSound = 1 << 6;
    private const uint Play = 1 << 8;
    private const uint Hide = 1 << 12;
    private const uint Background = 1 << 14;

    private static XElement Load(out PptDeck deck, params byte[][] shapes)
    {
        deck = Deck(shapes);
        return Saved(deck.Load(), "timing")!;
    }

    private static XElement Load(byte[] settings, string text = "One\rTwo")
    {
        return Load(out _, Shape(settings: settings, text: text));
    }

    private static XElement[] Effects(XElement timing)
    {
        return [.. timing.Descendants().Where(static e => e.Attribute("presetClass") is not null)];
    }

    private static string Describe(XElement effect)
    {
        XElement target = effect.Descendants().First(static e => e.Name.LocalName == "spTgt");
        XElement? part = target.Descendants().FirstOrDefault(static e => !e.HasElements);
        string range = part is null ? "all" : part.Name.LocalName == "bg" ? "bg" : part.Attribute("st")!.Value;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{(string?)effect.Attribute("nodeType")} {(string?)effect.Elements().First().Elements().First().Attribute("delay")} {target.Attribute("spid")!.Value} {range}");
    }

    private static string Builds(XElement timing)
    {
        return Markup(timing.Elements().SingleOrDefault(static e => e.Name.LocalName == "bldLst"));
    }

    [TestMethod]
    [Requirement("FR-PPT-202")]
    [DataRow(0x00, 0, 1, 0, 0)]
    [DataRow(0x00, 1, 0, 0, 0)]
    [DataRow(0x00, 2, 0, 0, 0)]
    [DataRow(0x01, 0, 24, 0, 0)]
    [DataRow(0x02, 0, 3, 5, 500)]
    [DataRow(0x02, 1, 3, 10, 500)]
    [DataRow(0x03, 0, 5, 10, 500)]
    [DataRow(0x03, 1, 5, 5, 500)]
    [DataRow(0x04, 0, 0, 0, 0)]
    [DataRow(0x04, 7, 0, 0, 0)]
    [DataRow(0x05, 0, 9, 0, 500)]
    [DataRow(0x06, 0, 0, 0, 0)]
    [DataRow(0x07, 0, 0, 0, 0)]
    [DataRow(0x07, 7, 0, 0, 0)]
    [DataRow(0x08, 0, 14, 10, 500)]
    [DataRow(0x08, 1, 14, 5, 500)]
    [DataRow(0x09, 4, 18, 9, 500)]
    [DataRow(0x09, 5, 18, 3, 500)]
    [DataRow(0x09, 6, 18, 12, 500)]
    [DataRow(0x09, 7, 18, 6, 500)]
    [DataRow(0x0A, 0, 22, 2, 500)]
    [DataRow(0x0A, 1, 22, 4, 500)]
    [DataRow(0x0A, 2, 22, 8, 500)]
    [DataRow(0x0A, 3, 22, 1, 500)]
    [DataRow(0x0B, 0, 4, 32, 500)]
    [DataRow(0x0B, 1, 4, 16, 500)]
    [DataRow(0x0C, 0, 2, 8, 500)]
    [DataRow(0x0C, 1, 2, 1, 500)]
    [DataRow(0x0C, 2, 2, 2, 500)]
    [DataRow(0x0C, 3, 2, 4, 500)]
    [DataRow(0x0C, 4, 2, 9, 500)]
    [DataRow(0x0C, 5, 2, 3, 500)]
    [DataRow(0x0C, 6, 2, 12, 500)]
    [DataRow(0x0C, 7, 2, 6, 500)]
    [DataRow(0x0C, 8, 12, 8, 500)]
    [DataRow(0x0C, 9, 12, 4, 500)]
    [DataRow(0x0C, 10, 12, 2, 500)]
    [DataRow(0x0C, 11, 12, 1, 500)]
    [DataRow(0x0C, 12, 7, 8, 5000)]
    [DataRow(0x0C, 13, 7, 1, 5000)]
    [DataRow(0x0C, 14, 7, 2, 5000)]
    [DataRow(0x0C, 15, 7, 4, 5000)]
    [DataRow(0x0C, 16, 23, 16, 500)]
    [DataRow(0x0C, 17, 23, 272, 500)]
    [DataRow(0x0C, 18, 23, 32, 500)]
    [DataRow(0x0C, 19, 23, 288, 500)]
    [DataRow(0x0C, 20, 23, 528, 500)]
    [DataRow(0x0C, 21, 23, 36, 500)]
    [DataRow(0x0C, 22, 17, 10, 500)]
    [DataRow(0x0C, 23, 17, 8, 500)]
    [DataRow(0x0C, 24, 17, 1, 500)]
    [DataRow(0x0C, 25, 17, 2, 500)]
    [DataRow(0x0C, 26, 17, 4, 500)]
    [DataRow(0x0C, 27, 19, 10, 5000)]
    [DataRow(0x0C, 28, 15, 0, 1000)]
    [DataRow(0x0D, 0, 16, 42, 500)]
    [DataRow(0x0D, 1, 16, 26, 500)]
    [DataRow(0x0D, 2, 16, 37, 500)]
    [DataRow(0x0D, 3, 16, 21, 500)]
    [DataRow(0x0E, 0, 11, 0, 75)]
    [DataRow(0x0E, 1, 11, 0, 500)]
    [DataRow(0x0E, 2, 11, 0, 1000)]
    [DataRow(0x11, 0, 8, 32, 500)]
    [DataRow(0x12, 0, 13, 32, 500)]
    [DataRow(0x13, 0, 20, 0, 500)]
    [DataRow(0x1A, 1, 21, 1, 500)]
    [DataRow(0x1A, 2, 21, 2, 500)]
    [DataRow(0x1A, 3, 21, 3, 500)]
    [DataRow(0x1A, 4, 21, 4, 500)]
    [DataRow(0x1A, 8, 21, 8, 500)]
    [DataRow(0x1B, 0, 6, 32, 500)]
    public void Effect_IsThePresetOfTheTable(int effect, int direction, int preset, int subtype, int duration)
    {
        XElement timing = Load(out PptDeck deck, Shape(settings: Settings((byte)effect, (byte)direction)));

        XElement node = Effects(timing).Single();
        Assert.AreEqual(
            $"{preset} {subtype} entr clickEffect 0", $"{(string?)node.Attribute("presetID")} {(string?)node.Attribute("presetSubtype")} {(string?)node.Attribute("presetClass")} {(string?)node.Attribute("nodeType")} {(string?)node.Attribute("grpId")}");
        XElement[] times = [.. node.Descendants().Where(static e => e.Name.LocalName == "cTn")];
        if (duration == 0)
        {
            // The shape appears at the end of the half second that other effects take.
            Assert.AreEqual("1", (string?)times.Single().Attribute("dur"));
            Assert.AreEqual("499", (string?)times[0].Elements().First().Elements().First().Attribute("delay"));
        }
        else
        {
            Assert.AreEqual(duration, times.Max(static time => (int?)time.Attribute("dur")));
        }

        CollectionAssert.DoesNotContain(deck.Codes, "PS2206");
        Assert.AreEqual("<bldLst><bldP spid='2050' grpId='0' animBg='1' autoUpdateAnimBg='0'/></bldLst>", Builds(timing));
    }

    [TestMethod]
    [Requirement("FR-PPT-202")]
    [DataRow(0x0F, 0)]
    [DataRow(0x0C, 29)]
    [DataRow(0x1A, 5)]
    public void Effect_ThatIsNotDefined_AppearsAndIsReported(int effect, int direction)
    {
        XElement timing = Load(out PptDeck deck, Shape(settings: Settings((byte)effect, (byte)direction)));

        Assert.AreEqual("1", (string?)Effects(timing).Single().Attribute("presetID"));
        CollectionAssert.Contains(deck.Codes, "PS2206");
    }

    [TestMethod]
    [Requirement("FR-PPT-202")]
    [DataRow(0, "500")]
    [DataRow(1, "0")]
    [DataRow(2, "0")]
    public void AutomaticEffect_FollowsTheOneBefore(int unit, string expected)
    {
        XElement timing = Load(
            out _,
            Shape(2050, Settings(0x0A, order: 1, unit: (byte)unit)),
            Shape(2051, Settings(0x0A, order: 2, unit: (byte)unit, flags: Background | Automatic)));

        // The group of the second effect. PowerPoint counts no time for a text by words or letters of another shape.
        XElement group = Effects(timing)[1].Ancestors().First(static e => e.Name.LocalName == "cTn");
        Assert.AreEqual(expected, (string?)group.Elements().First().Elements().First().Attribute("delay"));
    }

    [TestMethod]
    [Requirement("FR-PPT-202")]
    [DataRow(0x05, 0, 1, "300", "tmPct 100000")]
    [DataRow(0x05, 0, 2, "75", "tmPct 100000")]
    [DataRow(0x0C, 28, 1, "750", "tmPct 100000")]
    [DataRow(0x0C, 28, 2, "500", "tmPct 100000")]
    [DataRow(0x0C, 12, 1, "1000", "tmPct 100000")]
    [DataRow(0x0C, 12, 2, "750", "tmPct 100000")]
    [DataRow(0x00, 0, 1, "1", "tmAbs 300")]
    [DataRow(0x00, 0, 2, "1", "tmAbs 75")]
    [DataRow(0x06, 0, 2, "1", "tmPct 100000")]
    public void TextUnit_IsAnIterationWithShorterEffects(int effect, int direction, int unit, string duration, string interval)
    {
        XElement node = Effects(Load(Settings((byte)effect, (byte)direction, unit: (byte)unit))).Single();

        XElement iterate = node.Elements().Single(static e => e.Name.LocalName == "iterate");
        Assert.AreEqual(unit == 1 ? "wd" : "lt", (string?)iterate.Attribute("type"));
        Assert.AreEqual(interval, iterate.Elements().Single().Name.LocalName + " " + (string?)iterate.Elements().Single().Attribute("val"));
        Assert.AreEqual(duration, (string?)node.Descendants().Last(static e => e.Name.LocalName == "cTn").Attribute("dur"));
    }

    [TestMethod]
    [Requirement("FR-PPT-202")]
    [DataRow(2, 0u, "clickEffect 0 2050 0; withEffect 0 2050 1; withEffect 0 2050 2; clickEffect 0 2050 3", "build='p' autoUpdateAnimBg='0'")]
    [DataRow(3, 0u, "clickEffect 0 2050 0; clickEffect 0 2050 1; withEffect 0 2050 2; clickEffect 0 2050 3", "build='p' bldLvl='2' autoUpdateAnimBg='0'")]
    [DataRow(4, 0u, "clickEffect 0 2050 0; clickEffect 0 2050 1; clickEffect 0 2050 2; clickEffect 0 2050 3", "build='p' bldLvl='3' autoUpdateAnimBg='0'")]
    [DataRow(2, Reverse, "clickEffect 0 2050 3; clickEffect 0 2050 2; withEffect 0 2050 1; withEffect 0 2050 0", "build='p' autoUpdateAnimBg='0' rev='1'")]
    [DataRow(2, Background, "clickEffect 0 2050 bg; clickEffect 0 2050 0; withEffect 0 2050 1; withEffect 0 2050 2; clickEffect 0 2050 3", "build='p' animBg='1' autoUpdateAnimBg='0'")]
    public void Build_ByLevel_HasAnEffectForEachParagraph(int build, uint flags, string expected, string expectedBuild)
    {
        // The paragraphs have the levels 0, 1, 2 and 0.
        byte[] style = PptRecords.Atom(0x0FA1, new ByteWriter().U32(2).U16(0).U32(0).U32(2).U16(1).U32(0).U32(2).U16(2).U32(0).U32(2).U16(0).U32(0).U32(8, 0).ToArray());
        byte[] shape = PptDeck.Shape(
            ShapeId, 100, 100, 900, 500, text: [PptText.Header(4), PptText.Bytes("A\rB\rC\rD"), style], clientData: Settings(0x05, build: (byte)build, flags: flags));

        XElement timing = Load(out _, shape);

        Assert.AreEqual(expected, string.Join("; ", Effects(timing).Select(Describe)));
        Assert.AreEqual("<bldLst><bldP spid='2050' grpId='0' " + expectedBuild + "/></bldLst>", Builds(timing));
    }

    [TestMethod]
    [Requirement("FR-PPT-202")]
    [DataRow(0)]
    [DataRow(0xFE)]
    public void Build_ThatIsNone_HasNoEffect(int build)
    {
        Assert.IsNull(Saved(Deck([Shape(settings: Settings(0x05, build: (byte)build))]).Load(), "timing"));
    }

    [TestMethod]
    [Requirement("FR-PPT-202")]
    public void Order_IsTheOrderIdThenTheOrderOfTheShapes()
    {
        XElement timing = Load(
            out _,
            Shape(2050, Settings(0x05, order: 3)),
            Shape(2051, Settings(0x05, order: 1, flags: Background | Automatic, delay: 1500)),
            Shape(2052, Settings(0x05, order: 3)),
            Shape(2053, Settings(0x05, order: -2)),
            Shape(2054, Settings(0x05, order: 0)));

        Assert.AreEqual("clickEffect 0 2054 all; afterEffect 1500 2051 all; clickEffect 0 2050 all; clickEffect 0 2052 all", string.Join("; ", Effects(timing).Select(Describe)));
        Assert.AreEqual(
            "2050 2051 2052 2054", string.Join(' ', timing.Elements().Last().Elements().Select(static e => e.Attribute("spid")!.Value)), "The builds have the order of the shapes.");
    }

    [TestMethod]
    [Requirement("FR-PPT-202")]
    public void AutomaticBuild_StatesTheDelay()
    {
        XElement timing = Load(Settings(0x05, build: 2, flags: Automatic, delay: 700));

        Assert.AreEqual("afterEffect 700 2050 0; afterEffect 700 2050 1", string.Join("; ", Effects(timing).Select(Describe)));
        Assert.Contains("advAuto='700'", Builds(timing));
    }

    [TestMethod]
    [Requirement("FR-PPT-202")]
    [DataRow(1, 0x07000000u, "<animClr ", "<schemeClr val='folHlink'/>")]
    [DataRow(1, 0xFE0080FFu, "<animClr ", "<srgbClr val='FF8000'/>")]
    [DataRow(2, 0u, "masterRel='nextClick'", "<strVal val='hidden'/>")]
    [DataRow(3, 0u, "masterRel='sameClick'", "<strVal val='hidden'/>")]
    public void AfterEffect_IsASubNode(int after, uint color, string expected, string expectedValue)
    {
        string sub = Markup(Load(Settings(0x05, after: (byte)after, dim: color)).Descendants().Single(static e => e.Name.LocalName == "subTnLst"));

        Assert.Contains("afterEffect='1'", sub);
        Assert.Contains(expected, sub);
        Assert.Contains(expectedValue, sub);
    }

    private static byte[] Sounds()
    {
        return PptRecords.Container(
            0x07E4,
            5,
            PptRecords.Atom(0x07E5, PptRecords.U32(10)),
            PptRecords.Container(
                0x07E6, 0, PptRecords.CString(0, "ding.wav"), PptRecords.CString(1, ".WAV"), PptRecords.CString(2, "7"), PptRecords.Atom(0x07E7, "RIFF\0\0\0\0WAVE"u8.ToArray())));
    }

    [TestMethod]
    [Requirement("FR-PPT-202")]
    public void Sound_StartsWithTheEffect()
    {
        PptDeck deck = Deck([Shape(settings: Settings(0x05, flags: Background | Sound, sound: 7))]);
        deck.DocumentRecords.Add(Sounds());

        string sub = Markup(Saved(deck.Load(), "subTnLst"));

        Assert.Contains("<audio>", sub);
        Assert.Contains("name='ding.wav'", sub);
    }

    [TestMethod]
    [Requirement("FR-PPT-202")]
    public void StopSound_StopsTheSoundBefore()
    {
        Assert.Contains("<cmd type='evt' cmd='onstopaudio'>", Markup(Load(Settings(0x05, flags: Background | StopSound))));
    }

    [TestMethod]
    [Requirement("FR-PPT-202")]
    [DataRow(0, Play, "mediacall 1")]
    [DataRow(1, Play, "entr 9; mediacall 1")]
    [DataRow(1, 0u, "entr 9")]
    public void Media_PlaysAfterItsEntrance(int build, uint flags, string expected)
    {
        byte[] sound = PptRecords.Container(0x1010, 0, PptRecords.Atom(0x1004, PptRecords.U32(1, 3)), PptRecords.CString(0, @"C:\a.wav"));
        PptDeck deck = ObjectRecords.Deck(
            ObjectRecords.PictureFrame, 0, sound, ObjectRecords.Reference(1), Settings(0x05, build: (byte)build, flags: flags | Hide, slides: 3));

        XElement timing = Saved(deck.Load(), "timing")!;

        Assert.AreEqual(expected, string.Join("; ", Effects(timing).Select(static e => (string?)e.Attribute("presetClass") + " " + (string?)e.Attribute("presetID"))));
        string media = Markup(timing.Descendants().SingleOrDefault(static e => e.Name.LocalName == "audio"));
        if (flags == Play)
        {
            Assert.Contains("cmd='playFrom(0.0)'", Markup(timing));
            Assert.Contains("<cMediaNode vol='80000' numSld='3' showWhenStopped='0'>", media);
            Assert.Contains("repeatCount='indefinite' fill='remove'", media);
        }
        else
        {
            Assert.AreEqual("none", media);
        }
    }

    [TestMethod]
    [Requirement("FR-PPT-202")]
    public void OleObject_DoesItsVerb()
    {
        PptDeck deck = ObjectRecords.Deck(
            ObjectRecords.PictureFrame, 0x10, ObjectRecords.Embed(1, 0, "Package"), ObjectRecords.Reference(1), Settings(0x05, flags: Play, verb: 1));

        string markup = Markup(Saved(deck.Load(), "timing"));

        Assert.Contains("presetID='1' presetClass='verb'", markup);
        Assert.Contains("<cmd type='verb' cmd='1'>", markup);
    }

    [TestMethod]
    [Requirement("FR-PPT-202")]
    [DataRow("ppt-animation-legacy")]
    [DataRow("ppt-animation-legacy-text")]
    public void RealDeck_HasTheEffectsOfThePowerPointConversion(string name)
    {
        // Slide 4 has the random effect, to which PowerPoint adds an animation of an attribute without a name. Slides 136 to 140 have media that only a click starts;
        // PowerPoint puts the node of the sound behind the sequence.
        TimingPairs.AssertEqual(name, TimingPairs.Timing, static slide => slide is not (4 or (>= 136 and <= 140)));
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Formats.Ppt.Writer;

/// <summary>The records for PowerPoint 2007 and later are read back, and stay as they were while nothing changes (T22.21.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class RoundTripWriterTests
{
    private static readonly RecordType[] s_payloads =
    [
        RecordType.RoundTripTheme12Atom, RecordType.RoundTripColorMapping12Atom, RecordType.RoundTripOArtTextStyles12Atom, RecordType.RoundTripContentMasterInfo12Atom,
        RecordType.RoundTripNotesMasterTextStyles12Atom, RecordType.RoundTripCustomTableStyles12Atom,
    ];

    [TestMethod]
    [Requirement("FR-PPT-290")]
    [TestCategory(TestCategories.Integration)]
    [DataRow("ppt-basic")]
    [DataRow("ppt-round-trip")]
    [DataRow("ppt-review")]
    public void PayloadsOfAnUnchangedDeck_AreWrittenAsTheyWere(string name)
    {
        using Presentation presentation = PptCorpus.Load(name);

        var written = WrittenPpt.Write(presentation);

        WrittenRecord[] source = WrittenPpt.ReadCorpus(name);
        foreach (RecordType type in s_payloads)
        {
            byte[][] before = [.. Payloads(source, type)];
            byte[][] after = [.. Payloads(written.Records, type)];

            // A deck without content masters gets them.
            Assert.IsGreaterThanOrEqualTo(before.Length, after.Length, type.ToString());
            int kept = before.Count(payload => after.Any(item => item.AsSpan().SequenceEqual(payload)));
            Assert.AreEqual(before.Length, kept, type.ToString());
        }
    }

    [TestMethod]
    [Requirement("FR-PPT-290")]
    public void ChangedTheme_IsWrittenAnew_AndTheRestStays()
    {
        using Presentation presentation = PptCorpus.Load("ppt-basic");
        presentation.Masters[0].Theme.Colors.Accent1 = ColorSpec.FromHex("123456");

        var written = WrittenPpt.Write(presentation);

        byte[] theme = Payloads(WrittenPpt.ReadCorpus("ppt-basic"), RecordType.RoundTripTheme12Atom).First();
        Assert.IsFalse(Payloads(written.MainMasters, RecordType.RoundTripTheme12Atom).Any(item => item.AsSpan().SequenceEqual(theme)));
        Assert.AreEqual(ColorSpec.FromHex("123456"), written.Presentation.Masters[0].Theme.Colors.Accent1);
        byte[] styles = Payloads(WrittenPpt.ReadCorpus("ppt-basic"), RecordType.RoundTripOArtTextStyles12Atom).First();
        Assert.IsTrue(Payloads(written.MainMasters, RecordType.RoundTripOArtTextStyles12Atom).All(item => item.AsSpan().SequenceEqual(styles)));
    }

    [TestMethod]
    [Requirement("FR-PPT-332")]
    public void HeaderAndFooterDefaults_AreReadBack()
    {
        using var presentation = Presentation.Create();
        var flags = new HeaderFooterFlags(SlideNumber: true, Header: false, Footer: true, DateTime: false);
        presentation.Masters[0].HeaderFooter = flags;

        var written = WrittenPpt.Write(presentation);

        Assert.AreEqual(0x0A, written.MainMasters[0][RecordType.RoundTripHeaderFooterDefaults12Atom].Body.Single());
        Assert.AreEqual(flags, written.Presentation.Masters[0].HeaderFooter);
        Assert.IsFalse(WrittenPpt.Write(presentation, new PptSaveOptions { WriteRoundTripRecords = false }).MainMasters[0].Has(RecordType.RoundTripHeaderFooterDefaults12Atom));
    }

    [TestMethod]
    [Requirement("FR-PPT-332")]
    public void TableStyles_AreReadBack()
    {
        using var presentation = Presentation.Create();
        TableStyle style = presentation.TableStyles.AddCustom("Harbor");

        var written = WrittenPpt.Write(presentation);

        Assert.AreEqual("Harbor", written.Presentation.TableStyles.Single(item => item.StyleId == style.StyleId).Name);
        Assert.AreEqual(presentation.TableStyles.DefaultStyleId, written.Presentation.TableStyles.DefaultStyleId);
    }

    [TestMethod]
    [Requirement("FR-PPT-332")]
    public void OverridesOfAPage_AreReadBack()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        var colors = new ColorScheme { Name = "Own", Accent1 = ColorSpec.FromHex("AB12CD") };
        slide.ThemeOverride = new ThemeOverride { Colors = colors };
        slide.ColorMapOverride = new ColorMap { Background1 = ThemeColorSlot.Dark1, Text1 = ThemeColorSlot.Light1 };

        Slide again = WrittenPpt.Write(presentation).Presentation.Slides[0];

        Assert.AreEqual(ColorSpec.FromHex("AB12CD"), again.ThemeOverride!.Colors!.Accent1);
        Assert.AreEqual((ThemeColorSlot.Dark1, ThemeColorSlot.Light1), (again.ColorMapOverride!.Background1, again.ColorMapOverride.Text1));
    }

    [TestMethod]
    [Requirement("FR-PPT-327")]
    public void Timing_IsReadFromItsXml()
    {
        // The accumulation has no place in the binary records.
        Presentation presentation = TimingRoundTrip.Create(
            "<p:set><p:cBhvr accumulate='always'><p:cTn id='2' dur='500'/><p:tgtEl><p:spTgt spid='SHAPE'/></p:tgtEl><p:attrNameLst><p:attrName>ppt_x</p:attrName></p:attrNameLst></p:cBhvr>"
            + "<p:to><p:strVal val='visible'/></p:to></p:set>");

        var with = WrittenPpt.Write(presentation);
        var without = WrittenPpt.Write(presentation, new PptSaveOptions { WriteRoundTripRecords = false });

        Assert.AreEqual(TimingRoundTrip.Describe(presentation)[0], TimingRoundTrip.Describe(with.Presentation)[0]);
        Assert.IsTrue(with.Slides[0].Has(RecordType.RoundTripAnimationHashAtom12Atom));
        Assert.DoesNotContain("accumulate", TimingRoundTrip.Describe(without.Presentation)[0]);
        Assert.IsFalse(without.Slides[0].Has(RecordType.RoundTripAnimationAtom12Atom));
    }

    [TestMethod]
    [Requirement("FR-PPT-332")]
    public void SavingTwice_GivesTheSameBytes()
    {
        using Presentation presentation = PptCorpus.Load("ppt-animation");

        CollectionAssert.AreEqual(WrittenPpt.Write(presentation).File, WrittenPpt.Write(presentation).File);
    }

    private static IEnumerable<byte[]> Payloads(WrittenRecord[] records, RecordType type)
    {
        return records.SelectMany(static record => record.Children).Where(record => record.Type == type).Select(static record => record.Body);
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Tests.Formats.Ppt.Document;
using PowerSharp.Tests.Formats.Ppt.Slides;
using PowerSharp.Tests.Formats.Ppt.Text;

namespace PowerSharp.Tests.Formats.Ppt.RoundTrip;

/// <summary>Text styles, header and footer defaults, flags and table styles (T22.13.04, FR-PPT-285, FR-PPT-286, FR-PPT-288).</summary>
[TestClass]
public sealed class RoundTripStylesReaderTests
{
    private const string BodyStyle =
        "<p:bodyStyle><a:lvl1pPr marL=\"0\" indent=\"0\" algn=\"l\"><a:defRPr sz=\"3200\"/></a:lvl1pPr>"
        + "<a:lvl7pPr marL=\"2971800\" indent=\"-228600\" algn=\"r\"><a:defRPr sz=\"1500\" i=\"1\"/></a:lvl7pPr></p:bodyStyle>";

    [TestMethod]
    public void Load_StylesOfNineLevels_HasLevelSeven()
    {
        var deck = new PptDeck(RoundTripPackages.TextStyles(BodyStyle));

        using Presentation presentation = deck.Load();

        ParagraphProperties level = presentation.Masters.Single().BodyStyle.GetLevel(6)!;
        Assert.AreEqual(TextAlignment.Right, level.Alignment);
        Assert.AreEqual(2971800, level.MarginLeft!.Value.Emu);
        Assert.AreEqual(Length.FromPoints(15), level.DefaultRunProperties.Size);
        Assert.IsTrue(level.DefaultRunProperties.Italic);
    }

    [TestMethod]
    public void Load_BinaryStyleThatWasChanged_WinsOverTheRecord()
    {
        // Level 1 is centered with 40 points in the binary style; an older program made it so after PowerPoint had written the record.
        byte[] changed = PptRecords.Atom(0x0FA3, new ByteWriter().U16(1).U32(0x800).U16(1).U32(0x20000).U16(40).ToArray(), 1);
        var deck = new PptDeck(changed, RoundTripPackages.TextStyles(BodyStyle));

        using Presentation presentation = deck.Load();

        ListStyle style = presentation.Masters.Single().BodyStyle;
        Assert.AreEqual(TextAlignment.Center, style.GetLevel(0)!.Alignment);
        Assert.AreEqual(Length.FromPoints(40), style.GetLevel(0)!.DefaultRunProperties.Size);
        Assert.AreEqual(Length.FromPoints(15), style.GetLevel(6)!.DefaultRunProperties.Size, "The other levels stay those of the record.");
    }

    [TestMethod]
    public void Load_NotesMaster_HasTheStyleOfItsRecord()
    {
        var deck = new PptDeck();
        deck.SetNotesMaster(RoundTripPackages.TextStyles(BodyStyle, 0x0427));

        using Presentation presentation = deck.Load();

        Assert.AreEqual(Length.FromPoints(15), presentation.NotesMaster!.NotesStyle.GetLevel(6)!.DefaultRunProperties.Size);
    }

    [TestMethod]
    [DataRow(0b0001, true, false, false, false)]
    [DataRow(0b0010, false, true, false, false)]
    [DataRow(0b0100, false, false, true, false)]
    [DataRow(0b1000, false, false, false, true)]
    public void Load_HeaderFooterDefaults_AreThoseOfTheMaster(int flags, bool date, bool footer, bool header, bool number)
    {
        var deck = new PptDeck(PptRecords.Atom(0x0424, [(byte)flags]));

        using Presentation presentation = deck.Load();

        HeaderFooterFlags actual = presentation.Masters.Single().HeaderFooter!;
        Assert.AreEqual(date, actual.DateTime);
        Assert.AreEqual(footer, actual.Footer);
        Assert.AreEqual(header, actual.Header);
        Assert.AreEqual(number, actual.SlideNumber);
    }

    [TestMethod]
    public void Load_DocumentFlagsAndTableStyles_AreRead()
    {
        const string Id = "{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}";
        const string Own = "{0A1B2C3D-0000-4000-8000-123456789ABC}";
        var deck = new PptDeck();
        byte[] styles = RoundTripPackages.Zip(
            ("_rels/.rels", RoundTripPackages.Rels((RoundTripPackages.Relations + "tableStyles", "tableStyles.xml"))),
            ("tableStyles.xml", "<a:tblStyleLst " + RoundTripPackages.Namespaces + " def=\"" + Id + "\"><a:tblStyle styleId=\"" + Own + "\" styleName=\"Harbor\"/></a:tblStyleLst>"));
        byte[] tag = PptRecords.Container(
            0x138A, 0, PptRecords.CString(0, "___PPT12"), PptRecords.Record(0x138B, 0, 0, PptRecords.Atom(0x0425, [0])));
        deck.DocumentRecords.Add(PptRecords.Atom(0x0428, styles));
        deck.DocumentRecords.Add(PptRecords.Container(0x07D0, 0, PptRecords.Container(0x1388, 0, tag)));

        using Presentation presentation = deck.Load();

        Assert.AreEqual("Harbor", presentation.TableStyles.Single(static style => style.StyleId == System.Guid.Parse(Own)).Name);
        Assert.IsFalse(presentation.Settings.AutoCompressPictures);
    }

    [TestMethod]
    public void Load_DeckOfPowerPoint_HasTheStylesOfItsConversion()
    {
        using Presentation actual = PptCorpus.Load("ppt-round-trip");
        using Presentation expected = PptCorpus.Load("ppt-round-trip-converted");

        for (int i = 0; i < expected.Masters.Count; i++)
        {
            for (int level = 0; level < 9; level++)
            {
                ParagraphProperties style = expected.Masters[i].BodyStyle.GetLevel(level)!;
                ParagraphProperties read = actual.Masters[i].BodyStyle.GetLevel(level)!;
                Assert.AreEqual(style.DefaultRunProperties.Size ?? Length.FromPoints(18), read.DefaultRunProperties.Size, "PowerPoint leaves out the default of 18 points.");
                Assert.AreEqual(style.MarginLeft, read.MarginLeft);
                Assert.AreEqual(style.Indent, read.Indent);
                Assert.AreEqual(style.LineSpacing, read.LineSpacing);
            }
        }

        PptText.AssertSequence([.. actual.TableStyles.Select(static style => style.StyleId)], [.. expected.TableStyles.Select(static style => style.StyleId)]);
        PowerSharp.Tables.Table table = actual.Slides[8].Shapes.Shapes.OfType<PowerSharp.Tables.Table>().Single();
        Assert.AreEqual(expected.Slides[8].Shapes.Shapes.OfType<PowerSharp.Tables.Table>().Single().Style, table.Style);
    }
}

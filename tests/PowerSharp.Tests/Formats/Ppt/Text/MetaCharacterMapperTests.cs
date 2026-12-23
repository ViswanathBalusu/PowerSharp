// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Formats.Ppt.Slides;
using PowerSharp.Formats.Ppt.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tests.Formats.Ppt.Document;
using PowerSharp.Tests.Formats.Ppt.Slides;

namespace PowerSharp.Tests.Formats.Ppt.Text;

/// <summary>Fields, links and bookmarks in text (T22.06.06, FR-PPT-104 to FR-PPT-108).</summary>
[TestClass]
public sealed class MetaCharacterMapperTests
{
    private const ushort SlideNumber = 0x0FD8;
    private const ushort DateTime = 0x0FF7;
    private const ushort GenericDate = 0x0FF8;
    private const ushort Header = 0x0FF9;
    private const ushort Footer = 0x0FFA;
    private const ushort RtfDateTime = 0x1015;

    [TestMethod]
    public void Fill_SlideNumber_IsAFieldBetweenRuns()
    {
        Paragraph paragraph = new PptText(PptText.Header(4), PptText.Bytes("No * of 9"), PptDeck.Meta(SlideNumber, 3)).Fill().Paragraphs.Single();

        Assert.HasCount(3, paragraph.Items);
        Assert.AreEqual("No ", ((Run)paragraph.Items[0]).Text);
        var field = (TextField)paragraph.Items[1];
        Assert.AreEqual(FieldType.SlideNumber, field.Type);
        Assert.AreEqual("7", field.CachedText);
        Assert.AreEqual(" of 9", ((Run)paragraph.Items[2]).Text);
    }

    [TestMethod]
    public void Fill_DateTime_MapsAllThirteenFormats()
    {
        for (int index = 0; index <= 12; index++)
        {
            byte[] atom = PptRecords.Atom(DateTime, new ByteWriter().U32(0).U8(index, 0, 0, 0).ToArray());
            var field = (TextField)new PptText(PptText.Header(4), PptText.Bytes("*"), atom).Fill().Paragraphs.Single().Items.Single();
            Assert.AreEqual(FieldType.DateTimeFormat(index + 1), field.Type);
        }
    }

    [TestMethod]
    public void Fill_GenericDate_FollowsTheSettings()
    {
        PptText automatic = Generic(new HeadersFooters { DateFormat = 4, HasDate = true, HasTodayDate = true });
        PptText fixedDate = Generic(new HeadersFooters { DateFormat = 4, HasDate = true, HasUserDate = true, UserDate = "Spring" });

        Assert.AreEqual(FieldType.DateTimeFormat(5), ((TextField)automatic.Fill().Paragraphs.Single().Items.Single()).Type);
        Assert.AreEqual("Spring", ((Run)fixedDate.Fill().Paragraphs.Single().Items.Single()).Text);
    }

    [TestMethod]
    public void Fill_HeaderAndFooter_ShowTheTextOfTheSettings()
    {
        var text = new PptText(PptText.Header(4), PptText.Bytes("**"), PptDeck.Meta(Header, 0), PptDeck.Meta(Footer, 1))
        {
            HeadersFooters = new HeadersFooters { Header = "Up", Footer = "Down\rline" },
        };

        PptText.AssertSequence([.. text.Fill().Paragraphs.Single().Items.Select(static i => ((Run)i).Text)], "Up", "Down line");
    }

    [TestMethod]
    [DataRow("dddd, d MMMM yyyy", 2)]
    [DataRow("d MMMM yyyy", 3)]
    [DataRow("MMMM d, yyyy", 4)]
    [DataRow("dd-MMM-yy", 5)]
    [DataRow("MMMM yy", 6)]
    [DataRow("MMM-yy", 7)]
    [DataRow("dd/MM/yyyy HH:mm", 8)]
    [DataRow("dd/MM/yyyy h:mm:ss", 9)]
    [DataRow("HH:mm", 10)]
    [DataRow("HH:mm:ss", 11)]
    [DataRow("h:mm", 12)]
    [DataRow("h:mm:ss", 13)]
    [DataRow("yyyy'd'", 1)]
    [DataRow("", 1)]
    public void Fill_CustomDate_TakesTheNearestFormatAndKeepsTheString(string format, int expected)
    {
        byte[] body = new byte[132];
        _ = Encoding.Unicode.GetBytes(format, 0, format.Length, body, 4);
        var field = (TextField)new PptText(PptText.Header(4), PptText.Bytes("*"), PptRecords.Atom(RtfDateTime, body)).Fill().Paragraphs.Single().Items.Single();

        Assert.AreEqual(FieldType.DateTimeFormat(expected), field.Type);
        Assert.AreEqual(format, Encoding.Unicode.GetString(field.Preserved.Single().Data.Span));
    }

    [TestMethod]
    public void Fill_PositionsOutsideTheText_AreIgnored()
    {
        TextBody body = new PptText(
            PptText.Header(4), PptText.Bytes("ab"), PptDeck.Meta(SlideNumber, 2), PptDeck.Meta(SlideNumber, uint.MaxValue), PptDeck.Meta(SlideNumber, 1), PptDeck.Meta(Footer, 1)).Fill();

        Assert.HasCount(2, body.Paragraphs.Single().Items);
        Assert.IsInstanceOfType<TextField>(body.Paragraphs.Single().Items[1]);
    }

    [TestMethod]
    public void Fill_Bookmark_IsPreserved()
    {
        byte[] body = PptRecords.U32(0, 2, 9);

        TextBody text = new PptText(PptText.Header(4), PptText.Bytes("ab"), PptRecords.Atom(0x0FA7, body)).Fill();

        CollectionAssert.AreEqual(body, text.Preserved.Single().Data.ToArray());
    }

    [TestMethod]
    public void Load_TextLinks_CoverTheirRange()
    {
        // The external object list holds one address (id 1) and one place in the document (id 2).
        byte[] objects = PptRecords.Container(
            0x0409,
            0,
            PptRecords.Atom(0x040A, PptRecords.U32(3)),
            PptRecords.Container(0x0FD7, 0, PptRecords.Atom(0x0FD3, PptRecords.U32(1)), PptRecords.CString(0, "site"), PptRecords.CString(1, "https://example.org/")),
            PptRecords.Container(0x0FD7, 0, PptRecords.Atom(0x0FD3, PptRecords.U32(2)), PptRecords.CString(0, "Two"), PptRecords.CString(3, "257,2,Two")));
        var deck = new PptDeck();
        deck.DocumentRecords.Add(objects);
        byte[][] text =
        [
            PptText.Header(4),
            PptText.Bytes("web slide next hover"),
            .. Link(0, 1, 4, 0, 8, 0, 3),
            .. Link(0, 2, 4, 0, 7, 4, 9),
            .. Link(0, 0, 3, 1, 0, 10, 14),
            .. Link(1, 0, 3, 4, 0, 15, 20),
        ];
        deck.AddSlide(256, PptDeck.SlideAtom(0x10, PptDeck.MasterId, 7), null, PptDeck.Drawing(PptDeck.Shape(2050, 0, 0, 900, 900, text: text)));
        deck.AddSlide(257, PptDeck.SlideAtom(0x10, PptDeck.MasterId, 7));

        using Presentation presentation = deck.Load();

        Run[] runs = [.. ((AutoShape)presentation.Slides[0].Shapes.Shapes[0]).TextBody!.Paragraphs.Single().Runs];
        PptText.AssertSequence([.. runs.Select(static r => r.Text)], "web", " ", "slide", " ", "next", " ", "hover");
        Assert.AreEqual("https://example.org/", runs[0].Properties.ClickHyperlink!.Url);
        Assert.IsNull(runs[1].Properties.ClickHyperlink);
        Assert.AreSame(presentation.Slides[1], runs[2].Properties.ClickHyperlink!.TargetSlide);
        Assert.AreEqual(Hyperlink.NextSlide, runs[4].Properties.ClickHyperlink);
        Assert.IsNull(runs[6].Properties.ClickHyperlink);
        Assert.AreEqual(Hyperlink.LastSlide, runs[6].Properties.HoverHyperlink);
    }

    [TestMethod]
    public void Load_TextLink_SpansTwoRuns()
    {
        byte[] objects = PptRecords.Container(
            0x0409,
            0,
            PptRecords.Atom(0x040A, PptRecords.U32(2)),
            PptRecords.Container(0x0FD7, 0, PptRecords.Atom(0x0FD3, PptRecords.U32(1)), PptRecords.CString(1, "https://example.org/")));

        // One paragraph run; the first two characters are bold, the next three (with the end of the paragraph) are not.
        byte[] style = PptRecords.Atom(
            PptText.StyleType, new ByteWriter().U32(5).U16(0).U32(0).U32(2).U32(1).U16(1).U32(3).U32(0).ToArray());
        var deck = new PptDeck();
        deck.DocumentRecords.Add(objects);
        byte[][] text = [PptText.Header(4), PptText.Bytes("abcd"), style, .. Link(0, 1, 4, 0, 8, 1, 3)];
        deck.AddSlide(256, PptDeck.SlideAtom(0x10, PptDeck.MasterId, 7), null, PptDeck.Drawing(PptDeck.Shape(2050, 0, 0, 900, 900, text: text)));

        using Presentation presentation = deck.Load();

        Run[] runs = [.. ((AutoShape)presentation.Slides[0].Shapes.Shapes[0]).TextBody!.Paragraphs.Single().Runs];
        PptText.AssertSequence([.. runs.Select(static r => r.Text)], "a", "b", "c", "d");
        PptText.AssertSequence(
            [.. runs.Select(static r => r.Properties.ClickHyperlink?.Url)], null, "https://example.org/", "https://example.org/", null);
        Assert.IsTrue(runs[1].Properties.Bold);
        Assert.AreNotEqual(true, runs[2].Properties.Bold);
    }

    private static byte[][] Link(ushort instance, uint hyperlink, int action, int jump, int type, uint begin, uint end)
    {
        byte[] atom = PptRecords.Atom(0x0FF3, new ByteWriter().U32(0, hyperlink).U8(action, 0, jump, 0, type, 0, 0, 0).ToArray());
        return [PptRecords.Container(0x0FF2, instance, atom), PptRecords.Atom(0x0FDF, PptRecords.U32(begin, end), instance)];
    }

    private static PptText Generic(HeadersFooters settings)
    {
        return new PptText(PptText.Header(4), PptText.Bytes("*"), PptDeck.Meta(GenericDate, 0)) { HeadersFooters = settings };
    }
}

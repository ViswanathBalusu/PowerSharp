// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.RichText;
using PowerSharp.Tests.Formats.Ppt.Document;

namespace PowerSharp.Tests.Formats.Ppt.Slides;

/// <summary>Headers and footers (T22.05.04, FR-PPT-250, FR-PPT-251). The flags are those of the <c>HeadersFootersAtom</c>.</summary>
[TestClass]
public sealed class HeadersFootersMapperTests
{
    private const int Date = 1;
    private const int Today = 2;
    private const int UserDate = 4;
    private const int Number = 8;
    private const int Header = 16;
    private const int Footer = 32;

    [TestMethod]
    public void Load_FixedDateFooterAndNumber_AreOnTheSlide()
    {
        PptDeck deck = Deck(PptDeck.HeadersFooters(3, 0, Date | UserDate | Number | Footer, "4 May", null, "Confidential"));

        using Presentation presentation = deck.Load();

        SlideHeaderFooter items = presentation.Slides[0].HeaderFooter;
        Assert.AreEqual("4 May", items.DateTime!.Text);
        Assert.AreEqual("Confidential", items.FooterText);
        Assert.IsTrue(items.IsSlideNumberVisible);
    }

    [TestMethod]
    public void Load_AutomaticDate_HasTheFormatOfTheSettings()
    {
        for (int format = 0; format <= 13; format++)
        {
            using Presentation presentation = Deck(PptDeck.HeadersFooters(3, format, Date | Today)).Load();

            Assert.AreEqual(format == 13 ? FieldType.DateTimeFigureOut : FieldType.DateTimeFormat(format + 1), presentation.Slides[0].HeaderFooter.DateTime!.Field);
            Assert.IsFalse(presentation.Slides[0].HeaderFooter.IsFooterVisible);
        }
    }

    [TestMethod]
    public void Load_SlideOverride_CountsForThatSlideOnly()
    {
        PptDeck deck = Deck(PptDeck.HeadersFooters(3, 0, Footer, null, null, "All"));
        deck.AddSlide(257, PptDeck.SlideAtom(0x10, PptDeck.MasterId, 7), null, PptDeck.HeadersFooters(0, 0, Footer, null, null, "Mine"));
        deck.AddSlide(258, PptDeck.SlideAtom(0x10, PptDeck.MasterId, 7), null, PptDeck.HeadersFooters(0, 0, 0));

        using Presentation presentation = deck.Load();

        Assert.AreEqual("All", presentation.Slides[0].HeaderFooter.FooterText);
        Assert.AreEqual("Mine", presentation.Slides[1].HeaderFooter.FooterText);
        Assert.IsNull(presentation.Slides[2].HeaderFooter.FooterText);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Load_TitleSlide_IsSuppressedByTheDocumentFlag(bool omit)
    {
        PptDeck deck = Deck(PptDeck.HeadersFooters(3, 0, Footer, null, null, "All"));
        deck.OmitTitlePlace = omit;
        deck.AddSlide(257, PptDeck.SlideAtom(0, PptDeck.MasterId, 7, PptDeck.SlideCenterTitle, PptDeck.SlideSubTitle));

        using Presentation presentation = deck.Load();

        Assert.AreEqual(omit ? null : "All", presentation.Slides[1].HeaderFooter.FooterText);
        Assert.AreEqual("All", presentation.Slides[0].HeaderFooter.FooterText);
        Assert.AreEqual(!omit, presentation.Settings.ShowSpecialPlaceholdersOnTitleSlide ?? true);
    }

    [TestMethod]
    public void Load_HeaderOfNotes()
    {
        PptDeck deck = new();
        deck.DocumentRecords.Add(PptDeck.HeadersFooters(4, 0, Header | Footer, null, "Top", "Bottom"));
        deck.SetNotesMaster(PptDeck.Drawing(
            PptDeck.Shape(3074, 0, 0, 1872, 288, 0x0A, 0, 2, [Text.PptText.Header(4), Text.PptText.Bytes("*"), PptDeck.Meta(0x0FF9, 0)]),
            PptDeck.Shape(3075, 0, 5472, 1872, 5760, PptDeck.MasterFooter, 1, 2, [Text.PptText.Header(4), Text.PptText.Bytes("*"), PptDeck.Meta(0x0FFA, 0)])));
        byte[] atom = PptDeck.SlideAtom(0x10, PptDeck.MasterId, 7);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(atom.AsSpan(8 + 16), 512);
        deck.AddSlide(256, atom);
        deck.AddNotes(512, 256, 7);

        using Presentation presentation = deck.Load();

        Assert.AreEqual("Top", presentation.Slides[0].Notes!.HeaderFooter.HeaderText);
        Assert.AreEqual("Bottom", presentation.Slides[0].Notes!.HeaderFooter.FooterText);
    }

    private static PptDeck Deck(byte[] settings)
    {
        var deck = new PptDeck();
        deck.DocumentRecords.Add(settings);
        deck.AddSlide(256, PptDeck.SlideAtom(0x10, PptDeck.MasterId, 7));
        return deck;
    }
}

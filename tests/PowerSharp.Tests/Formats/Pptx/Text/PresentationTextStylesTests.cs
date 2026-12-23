// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using static PowerSharp.Tests.Formats.Pptx.Text.TextStyleDeck;

using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Text;

/// <summary>Tests of the mapping of <c>p:notesStyle</c> and <c>p:defaultTextStyle</c> (T11.04.02, SR-TXT-142, SR-TXT-143, FR-TXT-112).</summary>
[TestClass]
[Requirement("SR-TXT-142")]
[Requirement("SR-TXT-143")]
[Requirement("FR-TXT-112")]
public sealed class PresentationTextStylesTests
{
    private static readonly string s_main = Part(new RepairDeck().Build().Build(), RepairDeck.Main);

    [TestMethod]
    public void RoundTrip_NotesStyle_IsMappedAndStaysBehindTheHeaderFooterFlags()
    {
        byte[] source = Build((RepairDeck.NotesMaster1, Page("notesMaster", string.Empty, "<p:hf hdr=\"0\"/><p:notesStyle>" + NineLevels(1300) + "</p:notesStyle><p:extLst><p:ext uri=\"{X}\"/></p:extLst>")));
        using Presentation presentation = Load(source);
        NotesMaster master = presentation.NotesMaster!;
        for (int level = 0; level < 9; level++)
        {
            Assert.AreEqual(Length.FromPoints(12 - level), master.NotesStyle.GetLevel(level)!.DefaultRunProperties.Size);
        }

        master.Name = "edited";
        string before = Part(source, RepairDeck.NotesMaster1);
        string after = Part(Save(presentation), RepairDeck.NotesMaster1);
        Assert.AreEqual(Child(before, "notesStyle"), Child(after, "notesStyle"));
        Assert.AreEqual("cSld clrMap hf notesStyle extLst", Children(after));
    }

    [TestMethod]
    public void Save_NotesStyleThatTheFileDoesNotHave_IsWrittenWhenItDeclaresSomething()
    {
        using Presentation presentation = Load(Build());
        presentation.NotesMaster!.Name = "edited";
        Assert.IsNull(Child(Part(Save(presentation), RepairDeck.NotesMaster1), "notesStyle"));

        presentation.NotesMaster.NotesStyle.GetOrCreateLevel(0).DefaultRunProperties.Size = Length.FromPoints(12);
        string part = Part(Save(presentation), RepairDeck.NotesMaster1);
        Assert.AreEqual("<notesStyle><lvl1pPr><defRPr sz=\"1200\"></></></>", Child(part, "notesStyle"));
        Assert.AreEqual("cSld clrMap notesStyle", Children(part));
    }

    [TestMethod]
    public void RoundTrip_DefaultTextStyle_IsMappedAtItsSchemaPosition()
    {
        string style = "<p:defaultTextStyle><a:defPPr><a:defRPr lang=\"en-US\"/></a:defPPr>" + NineLevels(1900)
            + "<a:extLst>" + Extension + "</a:extLst></p:defaultTextStyle>";
        byte[] source = Build((RepairDeck.Main, WithMain("<p:kinsoku invalStChars=\"!\" invalEndChars=\"(\"/>" + style + "<p:extLst><p:ext uri=\"{X}\"/></p:extLst>")));
        using Presentation presentation = Load(source);
        Assert.AreEqual("en-US", presentation.DefaultTextStyle.DefaultLevel!.DefaultRunProperties.Language);
        for (int level = 0; level < 9; level++)
        {
            Assert.AreEqual(Length.FromPoints(18 - level), presentation.DefaultTextStyle.GetLevel(level)!.DefaultRunProperties.Size);
        }

        string before = Part(source, RepairDeck.Main);
        Assert.AreEqual(before, Part(Save(presentation), RepairDeck.Main));

        presentation.FirstSlideNumber = 5;
        string after = Part(Save(presentation), RepairDeck.Main);
        Assert.AreEqual(Child(before, "defaultTextStyle"), Child(after, "defaultTextStyle"));
        Assert.AreEqual(Children(before), Children(after));

        presentation.DefaultTextStyle.GetLevel(0)!.DefaultRunProperties.Size = Length.FromPoints(30);
        Assert.AreEqual(
            Child(before, "defaultTextStyle")!.Replace("sz=\"1800\"", "sz=\"3000\"", StringComparison.Ordinal),
            Child(Part(Save(presentation), RepairDeck.Main), "defaultTextStyle"));
    }

    [TestMethod]
    public void Save_EditOfTheDefaultTextStyleAlone_WritesThePresentationPart()
    {
        byte[] source = Build();
        using Presentation presentation = Load(source);
        Assert.IsTrue(presentation.DefaultTextStyle.IsEmpty);

        presentation.DefaultTextStyle.GetOrCreateLevel(0).DefaultRunProperties.Bold = true;
        byte[] saved = Save(presentation);

        Assert.AreEqual("<defaultTextStyle><lvl1pPr><defRPr b=\"1\"></></></>", Child(Part(saved, RepairDeck.Main), "defaultTextStyle"));
        Assert.AreEqual(Part(source, RepairDeck.Master1), Part(saved, RepairDeck.Master1));
    }

    [TestMethod]
    public void RoundTrip_LinkAndEmptyElementsOfTheDefaultTextStyle_AreKept()
    {
        const string Style = "<p:defaultTextStyle><a:lvl1pPr><a:defRPr sz=\"1800\"><a:hlinkClick r:id=\"\" action=\"ppaction://noaction\"/></a:defRPr></a:lvl1pPr><a:lvl2pPr><a:defRPr/></a:lvl2pPr></p:defaultTextStyle>";
        byte[] source = Build((RepairDeck.Main, WithMain(Style)));
        using Presentation presentation = Load(source);
        Assert.AreEqual(Length.FromPoints(18), presentation.DefaultTextStyle.GetLevel(0)!.DefaultRunProperties.Size);

        presentation.FirstSlideNumber = 5;
        Assert.AreEqual(Child(Part(source, RepairDeck.Main), "defaultTextStyle"), Child(Part(Save(presentation), RepairDeck.Main), "defaultTextStyle"));
    }

    [TestMethod]
    public void Effective_TextBoxOfALoadedDeck_TakesTheDefaultTextStyle()
    {
        using Presentation presentation = Load(Build(
            (RepairDeck.Main, WithMain("<p:defaultTextStyle><a:lvl1pPr><a:defRPr sz=\"2100\"/></a:lvl1pPr></p:defaultTextStyle>")),
            (RepairDeck.Slide1, Page("sld", Placeholder(string.Empty, Paragraph(0, "text")), string.Empty))));

        CollectionAssert.AreEqual(new[] { Length.FromPoints(21) }, Sizes(presentation.Slides[0], "S2"));
    }

    private static string WithMain(string children)
    {
        return s_main
            .Replace("<p:presentation ", "<p:presentation xmlns:a=\"" + RepairDeck.A + "\" xmlns:x=\"urn:test:x\" ", StringComparison.Ordinal)
            .Replace("</p:presentation>", children + "</p:presentation>", StringComparison.Ordinal);
    }
}

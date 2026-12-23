// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Odf.Slides;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Slides;

/// <summary>Tests of <see cref="OdfNotesReader"/> (T23.13.01): the notes page of a slide and the notes masters of a deck, in the form that LibreOffice 26.8 writes.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-320")]
[Requirement("FR-ODP-321")]
public sealed class OdfNotesReaderTests
{
    private const string NotesPage = "<style:page-layout style:name=\"PM0\"><style:page-layout-properties fo:page-width=\"21cm\" fo:page-height=\"28cm\"/></style:page-layout>";

    private const string Thumbnail = "<draw:page-thumbnail svg:x=\"1.5cm\" svg:y=\"2cm\" svg:width=\"18cm\" svg:height=\"10cm\" presentation:class=\"page\"/>";

    private const string Body = "<draw:frame presentation:style-name=\"Default-notes\" svg:x=\"2cm\" svg:y=\"13cm\" svg:width=\"17cm\" svg:height=\"12cm\" presentation:class=\"notes\" presentation:placeholder=\"true\"><draw:text-box/></draw:frame>";

    private const string Footers =
        "<draw:frame svg:x=\"0cm\" svg:y=\"0cm\" svg:width=\"9cm\" svg:height=\"1cm\" presentation:class=\"header\"><draw:text-box><text:p><presentation:header/></text:p></draw:text-box></draw:frame>"
        + "<draw:frame svg:x=\"12cm\" svg:y=\"0cm\" svg:width=\"9cm\" svg:height=\"1cm\" presentation:class=\"date-time\"><draw:text-box><text:p><presentation:date-time/></text:p></draw:text-box></draw:frame>"
        + "<draw:frame svg:x=\"0cm\" svg:y=\"27cm\" svg:width=\"9cm\" svg:height=\"1cm\" presentation:class=\"footer\"><draw:text-box><text:p><presentation:footer/></text:p></draw:text-box></draw:frame>"
        + "<draw:frame svg:x=\"12cm\" svg:y=\"27cm\" svg:width=\"9cm\" svg:height=\"1cm\" presentation:class=\"page-number\"><draw:text-box><text:p><text:page-number>&lt;number&gt;</text:page-number></text:p></draw:text-box></draw:frame>";

    private const string NotesStyle =
        "<style:style style:name=\"Default-notes\" style:family=\"presentation\"><style:text-properties fo:font-size=\"20pt\" fo:font-weight=\"bold\"/></style:style>";

    private static string MasterNotes(string children = Thumbnail + Body + Footers, string layout = "PM0")
    {
        return "<presentation:notes style:page-layout-name=\"" + layout + "\">" + children + "</presentation:notes>";
    }

    private static string Master(string name, string notes)
    {
        return OdfReadRun.Master.Replace("\"Default\"", "\"" + name + "\"", StringComparison.Ordinal).Replace("</style:master-page>", notes + "</style:master-page>", StringComparison.Ordinal);
    }

    private static string Page(string notes, string master = "Default")
    {
        return "<draw:page draw:name=\"a\" draw:master-page-name=\"" + master + "\">" + notes + "</draw:page>";
    }

    private static OdfReadRun Read(string masters, string pages, string automatic = "", string layouts = "")
    {
        return new OdfReadRun().ReadStyles(NotesStyle, masters, OdfReadRun.PageLayout + NotesPage + layouts).ReadContent(pages, automatic);
    }

    [TestMethod]
    public void ReadMaster_FirstMasterPage_BecomesTheNotesMaster()
    {
        using OdfReadRun run = Read(Master("Default", MasterNotes()), Page(string.Empty));
        NotesMaster master = run.Presentation.NotesMaster!;
        Assert.AreEqual("SlideImage 2|Body 3|Header|DateTime 1|Footer 4|SlideNumber 5", string.Join('|', OdfReadRun.Placeholders(master)));
        Assert.AreEqual(new Size2D(new(OdfReadRun.Cm(21)), new(OdfReadRun.Cm(28))), run.Presentation.NotesSize);
        Assert.AreEqual((OdfReadRun.Cm(1.5), OdfReadRun.Cm(2), OdfReadRun.Cm(18), OdfReadRun.Cm(10)), OdfReadRun.Box(master.Shapes.Shapes[0]));
        RunProperties style = master.NotesStyle.GetLevel(0)!.DefaultRunProperties;
        Assert.AreEqual(Length.FromPoints(20), style.Size);
        Assert.IsTrue(style.Bold);
        Assert.IsNull(run.Presentation.Slides[0].Notes);
        Assert.AreEqual(0, run.Count("PS2324"));
        Assert.AreEqual(0, run.Count("PS2311"));
    }

    [TestMethod]
    public void Read_NotesOfAPage_HaveTheSlideImageAndTheBody()
    {
        string notes = "<presentation:notes>" + Thumbnail.Replace("/>", " draw:page-number=\"1\"/>", StringComparison.Ordinal)
            + Body.Replace("presentation:placeholder=\"true\"", string.Empty, StringComparison.Ordinal).Replace("<draw:text-box/>", "<draw:text-box><text:p>One</text:p><text:p>Two</text:p></draw:text-box>", StringComparison.Ordinal)
            + "</presentation:notes>";
        using OdfReadRun run = Read(Master("Default", MasterNotes()), Page(notes));
        Slide slide = run.Presentation.Slides[0];
        Assert.AreEqual("One\nTwo", slide.Notes!.Text);
        Assert.AreSame(slide, slide.Notes.Slide);
        Assert.AreEqual("SlideImage 2|Body 1|SlideNumber 5", string.Join('|', OdfReadRun.Placeholders(slide.Notes)));
        Assert.IsNull(slide.Notes.Shapes.Shapes[0].DeclaredTransform, "the frame is where the notes master has it");
        Assert.IsNull(slide.Notes.Shapes.Shapes[1].DeclaredTransform);
        Assert.IsEmpty(slide.Shapes.Shapes);
        Assert.AreEqual(0, run.Count("PS2305"), "the number of the page in the thumbnail is the slide itself");
        Run text = slide.Notes.NotesText!.Paragraphs[0].Runs.Single();
        Assert.IsNull(text.Properties.Size, "the notes style of the notes master gives it");
    }

    [TestMethod]
    [DataRow("presentation:user-transformed=\"true\"", "2cm", true)]
    [DataRow("", "3cm", true)]
    [DataRow("", "2.0005cm", false)]
    [DataRow("", "2cm", false)]
    public void Read_Frame_KeepsAPositionOfItsOwn(string attributes, string x, bool declared)
    {
        string notes = "<presentation:notes>" + Body.Replace("svg:x=\"2cm\"", "svg:x=\"" + x + "\" " + attributes, StringComparison.Ordinal) + "</presentation:notes>";
        using OdfReadRun run = Read(Master("Default", MasterNotes()), Page(notes));
        Assert.AreEqual(declared, run.Presentation.Slides[0].Notes!.Shapes.Shapes[0].DeclaredTransform is not null);
    }

    [TestMethod]
    public void Read_HeaderAndFooterDeclarations_AreItemsOfTheNotes()
    {
        const string Declarations =
            "<presentation:header-decl presentation:name=\"h\">Head</presentation:header-decl><presentation:footer-decl presentation:name=\"f\">Foot</presentation:footer-decl>"
            + "<presentation:date-time-decl presentation:name=\"d\" presentation:source=\"fixed\">1 May</presentation:date-time-decl>";
        const string Style = "<style:style style:name=\"dp2\" style:family=\"drawing-page\"><style:drawing-page-properties presentation:display-header=\"true\" presentation:display-footer=\"{0}\" presentation:display-date-time=\"true\" presentation:display-page-number=\"false\"/></style:style>";
        string notes = "<presentation:notes draw:style-name=\"dp2\" presentation:use-header-name=\"h\" presentation:use-footer-name=\"f\" presentation:use-date-time-name=\"d\">" + Body + "</presentation:notes>";
        using OdfReadRun shown = Read(Master("Default", MasterNotes()), Declarations + Page(notes), Style.Replace("{0}", "true", StringComparison.Ordinal));
        NotesSlide page = shown.Presentation.Slides[0].Notes!;
        Assert.AreEqual("Head", page.HeaderFooter.HeaderText);
        Assert.AreEqual("Foot", page.HeaderFooter.FooterText);
        Assert.AreEqual("1 May", page.HeaderFooter.DateTime!.Text);
        Assert.IsFalse(page.HeaderFooter.IsSlideNumberVisible);

        using OdfReadRun hidden = Read(Master("Default", MasterNotes()), Declarations + Page(notes), Style.Replace("{0}", "false", StringComparison.Ordinal));
        Assert.IsFalse(hidden.Presentation.Slides[0].Notes!.HeaderFooter.IsFooterVisible);
    }

    [TestMethod]
    public void Read_PageStyle_GivesBackgroundAndMasterShapes()
    {
        const string Style = "<style:style style:name=\"dp2\" style:family=\"drawing-page\"><style:drawing-page-properties draw:fill=\"solid\" draw:fill-color=\"#102030\" presentation:background-objects-visible=\"false\"/></style:style>";
        using OdfReadRun run = Read(Master("Default", MasterNotes()), Page("<presentation:notes draw:style-name=\"dp2\">" + Body + "</presentation:notes>"), Style);
        NotesSlide notes = run.Presentation.Slides[0].Notes!;
        Assert.IsFalse(notes.ShowMasterShapes);
        Assert.IsInstanceOfType<SolidFill>(notes.Background.Properties!.Fill);
    }

    [TestMethod]
    public void ReadMaster_TwoMastersWithTheSameNotes_AreOneWithoutAReport()
    {
        // The frame names another style and rounds its position otherwise: that is no other layout.
        string second = MasterNotes().Replace("Default-notes", "Second-notes", StringComparison.Ordinal).Replace("13cm", "13.001cm", StringComparison.Ordinal);
        using OdfReadRun run = Read(Master("Default", MasterNotes()) + Master("Second", second), Page("<presentation:notes>" + Body + "</presentation:notes>", "Second"));
        Assert.AreEqual(0, run.Count("PS2324"));
        Assert.IsTrue(run.Presentation.Masters[1].Preserved.Any(static p => p.LocalName == "notes"), "the notes of the other master are kept");
        Assert.AreEqual(1, run.Presentation.Slides.Count(static s => s.Notes is not null));
    }

    [TestMethod]
    [DataRow("frame")]
    [DataRow("size")]
    [DataRow("missing")]
    public void ReadMaster_TwoMastersWithDifferentNotes_KeepBothAndReportPS2324(string difference)
    {
        string second = difference switch
        {
            "frame" => MasterNotes().Replace("13cm", "15cm", StringComparison.Ordinal),
            "size" => MasterNotes(layout: "PM2"),
            _ => MasterNotes(Thumbnail + Body),
        };
        const string Wide = "<style:page-layout style:name=\"PM2\"><style:page-layout-properties fo:page-width=\"30cm\" fo:page-height=\"28cm\"/></style:page-layout>";
        string moved = Body.Replace("13cm", "15cm", StringComparison.Ordinal);
        using OdfReadRun run = Read(
            Master("Default", MasterNotes()) + Master("Second", second),
            Page("<presentation:notes>" + Body + "</presentation:notes>") + Page("<presentation:notes>" + moved + "</presentation:notes>", "Second"),
            layouts: Wide);
        Assert.AreEqual(1, run.Count("PS2324"));
        Assert.AreEqual(OdfReadRun.Cm(21), run.Presentation.NotesSize.Width.Emu, "the first notes page counts");
        Assert.IsTrue(run.Presentation.Masters[1].Preserved.Any(static p => p.LocalName == "notes"));
        Shape own = run.Presentation.Slides[1].Notes!.Shapes.Shapes[0];
        Assert.AreEqual((OdfReadRun.Cm(2), OdfReadRun.Cm(15), OdfReadRun.Cm(17), OdfReadRun.Cm(12)), OdfReadRun.Box(own), "the notes page stays as it was");
    }

    [TestMethod]
    public void Read_NoMasterHasNotes_UsesTheDefaultNotesMaster()
    {
        using OdfReadRun run = Read(Master("Default", string.Empty), Page("<presentation:notes>" + Body + "</presentation:notes>"));
        Assert.IsNotNull(run.Presentation.NotesMaster);
        Assert.AreEqual(Length.FromPoints(20), run.Presentation.NotesMaster.NotesStyle.GetLevel(0)!.DefaultRunProperties.Size);
        Assert.IsNotNull(run.Presentation.Slides[0].Notes!.NotesText);
    }

    [TestMethod]
    public void Read_ForeignClassOrSecondBody_IsAnOrdinaryShape()
    {
        string notes = "<presentation:notes>" + Body + Body + Body.Replace("\"notes\"", "\"title\"", StringComparison.Ordinal) + "</presentation:notes>";
        using OdfReadRun run = Read(Master("Default", MasterNotes()), Page(notes));
        Assert.AreEqual("Body 1|SlideNumber 5", string.Join('|', OdfReadRun.Placeholders(run.Presentation.Slides[0].Notes!)));
        Assert.HasCount(4, run.Presentation.Slides[0].Notes!.Shapes.Shapes);
        Assert.AreEqual(2, run.Count("PS2311"));
    }
}

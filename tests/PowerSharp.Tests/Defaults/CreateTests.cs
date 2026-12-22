// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Tests.Agent.Refs;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Defaults;

/// <summary>
/// Tests of the content of a new presentation (T07.12.02, FR-DOM-320, FR-DOM-322, FR-DOM-323): the default master, layouts, theme and sizes, saving, templates and prompts. The
/// saved packages are read with <see cref="ZipArchive"/> and LINQ to XML.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-320")]
[Requirement("FR-DOM-322")]
[Requirement("FR-DOM-323")]
public sealed class CreateTests
{
    private static readonly XNamespace s_p = "http://schemas.openxmlformats.org/presentationml/2006/main";

    private static readonly (string Name, SlideLayoutType Type)[] s_layouts =
    [
        ("Title Slide", SlideLayoutType.Title), ("Title and Content", SlideLayoutType.SingleObject), ("Section Header", SlideLayoutType.SectionHeader),
        ("Two Content", SlideLayoutType.TwoObjects), ("Comparison", SlideLayoutType.TwoTextAndTwoObjects), ("Title Only", SlideLayoutType.TitleOnly), ("Blank", SlideLayoutType.Blank),
        ("Content with Caption", SlideLayoutType.ObjectWithCaption), ("Picture with Caption", SlideLayoutType.PictureWithCaption), ("Title and Vertical Text", SlideLayoutType.VerticalText),
        ("Vertical Title and Text", SlideLayoutType.VerticalTitleAndText),
    ];

    // ---- the default content ------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Create_GivesOneMasterElevenLayoutsAndTheWidescreenSize()
    {
        using var presentation = Presentation.Create();

        Assert.AreEqual(0, presentation.Slides.Count);
        SlideMaster master = presentation.Masters.Single();
        Assert.AreEqual("PowerSharp", master.Name);
        CollectionAssert.AreEqual(s_layouts, master.Layouts.Select(static layout => (layout.Name!, layout.LayoutType)).ToArray());
        Assert.AreEqual(SlideSizePreset.Widescreen, presentation.SlideSize.Preset);
        Assert.AreEqual((12_192_000L, 6_858_000L), (presentation.SlideSize.Width.Emu, presentation.SlideSize.Height.Emu));
        Assert.AreEqual((6_858_000L, 9_144_000L), (presentation.NotesSize.Width.Emu, presentation.NotesSize.Height.Emu));
        Assert.AreEqual(5, master.Shapes.Shapes.Count(static shape => shape.Placeholder is not null));
    }

    [TestMethod]
    public void Create_HasTheDefaultTheme_AndEachPresentationItsOwn()
    {
        using var first = Presentation.Create();
        using var second = Presentation.Create();
        Theme expected = BuiltInThemes.Default;

        first.Masters[0].Theme.Colors.Accent1 = ColorSpec.FromSrgb(1, 2, 3);

        Assert.AreEqual(expected.Name, second.Masters[0].Theme.Name);
        foreach (ThemeColorSlot slot in Enum.GetValues<ThemeColorSlot>())
        {
            Assert.AreEqual(expected.Colors[slot], second.Masters[0].Theme.Colors[slot]);
        }
    }

    [TestMethod]
    public void Create_IsANewPresentation_NotALoadedOne()
    {
        using var presentation = Presentation.Create();

        Assert.AreEqual(0L, presentation.Version);
        Assert.IsNull(presentation.SourceFormat);
        Assert.IsNull(presentation.SourceConformance);
        Assert.IsNull(presentation.LoadedVersion);
        Assert.IsNull(presentation.SourcePackage);
        Assert.AreSame(LoadReport.Empty, presentation.LoadReport);
        Assert.AreEqual("Widescreen", presentation.Properties.Extended.PresentationFormat);
    }

    // ---- saving -------------------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("SR-TXT-144")]
    public void Save_OfANewPresentation_WritesEveryDefaultPartAndLoadsWithoutRepairs()
    {
        using var presentation = Presentation.Create(new CreateOptions { TimeProvider = new TestClock() });

        byte[] saved = Save(presentation, DocumentFormat.Pptx);

        using var zip = new ZipArchive(new MemoryStream(saved));
        Assert.HasCount(11, zip.Entries.Where(static e => e.FullName.StartsWith("ppt/slideLayouts/slideLayout", StringComparison.Ordinal)).ToArray());
        Assert.HasCount(1, zip.Entries.Where(static e => e.FullName.StartsWith("ppt/theme/", StringComparison.Ordinal)).ToArray());
        Assert.HasCount(9, Read(zip, "ppt/presentation.xml").Element(s_p + "defaultTextStyle")!.Elements().ToArray());
        XElement styles = Read(zip, "ppt/slideMasters/slideMaster1.xml").Element(s_p + "txStyles")!;
        Assert.AreEqual("titleStyle bodyStyle otherStyle", string.Join(' ', styles.Elements().Select(static e => e.Name.LocalName)));
        Assert.AreEqual("4400", Sizes(styles, "titleStyle").Split(' ')[0]);
        Assert.AreEqual("2800 2400 2000 1800 1800 1800 1800 1800 1800", Sizes(styles, "bodyStyle"));
        Assert.AreEqual("1800 1800 1800 1800 1800 1800 1800 1800 1800", Sizes(styles, "otherStyle"));

        using Presentation again = Load(saved, DocumentFormat.Pptx);
        Assert.AreEqual(0, again.LoadReport.Repairs.Count);
        CollectionAssert.AreEqual(s_layouts, again.Masters.Single().Layouts.Select(static layout => (layout.Name!, layout.LayoutType)).ToArray());
        Assert.AreEqual(1, again.Masters[0].Theme.ExtraColorSchemes.Count);
    }

    [TestMethod]
    public void Save_OfTwoEqualPresentations_IsTheSame()
    {
        var options = new CreateOptions { TimeProvider = new TestClock() };
        using var first = Presentation.Create(options);
        using var second = Presentation.Create(options);

        CollectionAssert.AreEqual(Save(first, DocumentFormat.Pptx), Save(second, DocumentFormat.Pptx));
    }

    [TestMethod]
    public void Save_WithASlidePerLayout_LoadsWithTheSameLayouts()
    {
        using var presentation = Presentation.Create();
        foreach (SlideLayout layout in presentation.Masters[0].Layouts)
        {
            RefFixtures.AddSlide(presentation).Layout = layout;
        }

        using Presentation again = Load(Save(presentation, DocumentFormat.Pptx), DocumentFormat.Pptx);

        Assert.AreEqual(0, again.LoadReport.Repairs.Count);
        CollectionAssert.AreEqual(s_layouts, again.Slides.Select(static slide => (slide.Layout!.Name!, slide.Layout.LayoutType)).ToArray());
    }

    // The edits are of the default content itself: the master, a layout, the theme and the text styles.
    [TestMethod]
    public void Undo_OfTheFirstEdits_GivesTheBytesOfTheNewPresentation()
    {
        using var presentation = Presentation.Create(new CreateOptions { TimeProvider = new TestClock(), EnableHistory = true });
        SlideMaster master = presentation.Masters[0];
        byte[] before = Save(presentation, DocumentFormat.Pptx);

        master.Name = "Changed";
        master.Theme.Colors.Accent1 = ColorSpec.FromSrgb(1, 2, 3);
        master.BodyStyle.GetOrCreateLevel(0).Alignment = TextAlignment.Right;
        master.Layouts[0].Shapes.Shapes.RemoveAt(0);
        ((AutoShape)master.Shapes.Shapes[0]).TextBody!.Paragraphs[0].Runs.First().Text = "Changed";
        byte[] changed = Save(presentation, DocumentFormat.Pptx);
        while (presentation.History!.Undo() is not null)
        {
        }

        CollectionAssert.AreNotEqual(before, changed);
        CollectionAssert.AreEqual(before, Save(presentation, DocumentFormat.Pptx));
        while (presentation.History.Redo() is not null)
        {
        }

        CollectionAssert.AreEqual(changed, Save(presentation, DocumentFormat.Pptx));
    }

    // ---- templates ----------------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow(DocumentFormat.Pptx)]
    [DataRow(DocumentFormat.Potx)]
    [DataRow(DocumentFormat.PptxFlatXml)]
    public void Create_FromATemplate_TakesItsMasterAndThemeAndDropsItsSlides(DocumentFormat format)
    {
        byte[] template = Template(format);

        using Presentation presentation = FromTemplate(template, keepSlides: false);

        Assert.AreEqual(0, presentation.Slides.Count);
        Assert.AreEqual("House style", presentation.Masters.Single().Name);
        Assert.AreEqual(ColorSpec.FromSrgb(9, 8, 7), presentation.Masters[0].Theme.Colors.Accent1);
        Assert.IsNull(presentation.SourceFormat);
        Assert.IsNull(presentation.LoadedVersion);
        Assert.IsNull(presentation.Properties.Core.Title);

        byte[] saved = Save(presentation, DocumentFormat.Pptx);
        using var zip = new ZipArchive(new MemoryStream(saved));
        Assert.IsFalse(zip.Entries.Any(static e => e.FullName.StartsWith("ppt/slides/", StringComparison.Ordinal)));
        StringAssert.Contains(
            Encoding.UTF8.GetString(Bytes(zip, "[Content_Types].xml")),
            "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml",
            StringComparison.Ordinal);
        using Presentation again = Load(saved, DocumentFormat.Pptx);
        Assert.AreEqual(0, again.LoadReport.Repairs.Count);
        Assert.AreEqual("House style", again.Masters[0].Name);
        Assert.IsNull(again.Properties.Core.Title);
    }

    [TestMethod]
    public void Create_FromATemplate_KeepsTheSlidesWhenAsked()
    {
        using Presentation presentation = FromTemplate(Template(DocumentFormat.Pptx), keepSlides: true);

        Assert.AreEqual(1, presentation.Slides.Count);
        Assert.AreEqual(1, presentation.Sections.Count);
        using Presentation again = Load(Save(presentation, DocumentFormat.Pptx), DocumentFormat.Pptx);
        Assert.AreEqual(1, again.Slides.Count);
    }

    [TestMethod]
    public void Create_FromATemplate_DropsTheSectionsWithTheSlides()
    {
        using Presentation presentation = FromTemplate(Template(DocumentFormat.Pptx), keepSlides: false);

        Assert.AreEqual(0, presentation.Sections.Count);
    }

    [TestMethod]
    public void Create_FromAnotherProducersFile_Works()
    {
        using Presentation presentation = FromTemplate(MinimalPptx.Transitional(), keepSlides: false);

        Assert.AreEqual(0, presentation.Slides.Count);
        using Presentation again = Load(Save(presentation, DocumentFormat.Pptx), DocumentFormat.Pptx);
        Assert.AreEqual(presentation.Masters[0].Layouts.Count, again.Masters[0].Layouts.Count);
    }

    [TestMethod]
    public void Create_WithATemplateThatCannotBeRead_Throws()
    {
        var closed = new MemoryStream();
        closed.Dispose();

        ArgumentException thrown = Assert.Throws<ArgumentException>(() => Presentation.Create(new CreateOptions { Template = closed }));

        Assert.AreEqual("Template", thrown.ParamName);
    }

    [TestMethod]
    public void Create_ReportsTheRepairsOfADamagedTemplate_AndNothingElse()
    {
        byte[] damaged = Template(DocumentFormat.Pptx);
        using (var package = new MemoryStream())
        {
            package.Write(damaged);
            using (var zip = new ZipArchive(package, ZipArchiveMode.Update, leaveOpen: true))
            {
                zip.GetEntry("ppt/theme/theme1.xml")!.Delete();
            }

            damaged = package.ToArray();
        }

        CollectionAssert.Contains(CodesOf(damaged), "PS0801");
        Assert.IsEmpty(CodesOf(Template(DocumentFormat.Potx)));
        Assert.IsEmpty(CodesOf(null));
    }

    private static string[] CodesOf(byte[]? template)
    {
        var sink = new RecordingDiagnosticsSink();
        using var stream = new MemoryStream(template ?? []);
        using var presentation = Presentation.Create(new CreateOptions { Template = template is null ? null : stream, Diagnostics = new DiagnosticsOptions { Sink = sink } });
        return [.. sink.Codes];
    }

    // ---- prompts ------------------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void EveryLayoutPlaceholderForContent_HasAPrompt()
    {
        using var presentation = Presentation.Create();

        foreach (Shape shape in presentation.Masters[0].Layouts.SelectMany(static layout => layout.Shapes.Shapes))
        {
            if (shape.Placeholder is { HasCustomPrompt: true })
            {
                Assert.StartsWith("Add ", shape.PromptText!);
            }
        }
    }

    [TestMethod]
    public void PromptTexts_ReplaceThePromptsOfTheirPlaceholdersOnly()
    {
        var prompts = new PlaceholderPromptTexts { Title = "Titel", Content = "Inhalt", MasterTitle = "Titelformat", MasterTextLevels = ["Ebene 1", "Ebene 2"] };

        using var presentation = Presentation.Create(new CreateOptions { PromptTexts = prompts });

        SlideMaster master = presentation.Masters[0];
        Assert.AreEqual(0L, presentation.Version);
        Assert.AreEqual("Titelformat", Prompt(master, PlaceholderType.Title));
        Assert.AreEqual("Ebene 1\nEbene 2\nLevel three\nLevel four\nLevel five", Prompt(master, PlaceholderType.Body));
        Assert.AreEqual("Titel", Prompt(master.Layouts[0], PlaceholderType.CenteredTitle));
        Assert.AreEqual("Add a subtitle", Prompt(master.Layouts[0], PlaceholderType.Subtitle));
        Assert.AreEqual("Titel", Prompt(master.Layouts[1], PlaceholderType.Title));
        Assert.AreEqual("Inhalt", Prompt(master.Layouts[1], PlaceholderType.Object));
        Assert.AreEqual("Add text", Prompt(master.Layouts[2], PlaceholderType.Body));
    }

    private static string Sizes(XElement styles, string style)
    {
        return string.Join(' ', styles.Element(s_p + style)!.Elements().Select(static level => level.Elements().Single(static e => e.Name.LocalName == "defRPr").Attribute("sz")!.Value));
    }

    private static string? Prompt(SlideBase page, PlaceholderType type)
    {
        return page.Shapes.Shapes.First(shape => shape.Placeholder?.Type == type).PromptText;
    }

    private static byte[] Template(DocumentFormat format)
    {
        using var presentation = Presentation.Create();
        presentation.Masters[0].Name = "House style";
        presentation.Masters[0].Theme.Colors.Accent1 = ColorSpec.FromSrgb(9, 8, 7);
        presentation.Properties.Core.Title = "Title of the template";
        RefFixtures.AddSlide(presentation).Layout = presentation.Masters[0].Layouts[0];
        _ = presentation.Sections.Add("First", presentation.Slides[0]);
        return Save(presentation, format);
    }

    private static Presentation FromTemplate(byte[] template, bool keepSlides)
    {
        using var stream = new MemoryStream(template);
        return Presentation.Create(new CreateOptions { Template = stream, KeepSlides = keepSlides });
    }

    private static Presentation Load(byte[] package, DocumentFormat format)
    {
        return Presentation.Load(package, new LoadOptions { Format = format });
    }

    private static byte[] Save(Presentation presentation, DocumentFormat format)
    {
        using var output = new MemoryStream();
        presentation.Save(output, format);
        return output.ToArray();
    }

    private static XElement Read(ZipArchive zip, string part)
    {
        using var content = new MemoryStream(Bytes(zip, part));
        return XElement.Load(content);
    }

    private static byte[] Bytes(ZipArchive zip, string part)
    {
        using Stream content = zip.GetEntry(part)!.Open();
        using var copy = new MemoryStream();
        content.CopyTo(copy);
        return copy.ToArray();
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Animation;
using PowerSharp.Charts;
using PowerSharp.Equations;
using PowerSharp.Formats;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Tables;
using PowerSharp.Transitions;

namespace PowerSharp.CorpusGen;

/// <summary>
/// The compatibility corpus (T35.15.01, NFR-NFR-247): one small deck for each family of features, in PPTX, PPT and ODP. corpus/compat/manifest.json says what a viewer has to show for each; the open checks
/// of T35.15.02 and T35.15.03 read it.
/// </summary>
public static class CompatFixtures
{
    /// <summary>The formats that each fixture is written in.</summary>
    public static IReadOnlyList<DocumentFormat> Formats { get; } = [DocumentFormat.Pptx, DocumentFormat.Ppt, DocumentFormat.Odp];

    private static readonly SortedDictionary<string, Action<Presentation, Slide>> s_builders = new(StringComparer.Ordinal)
    {
        ["animation"] = Animation,
        ["charts"] = Charts,
        ["charts-extended"] = ChartsExtended,
        ["comments"] = Comments,
        ["connectors-and-groups"] = ConnectorsAndGroups,
        ["controls"] = Controls,
        ["custom-shows-and-sections"] = CustomShowsAndSections,
        ["fills-and-lines"] = FillsAndLines,
        ["effects-and-3d"] = EffectsAnd3D,
        ["headers-and-footers"] = HeadersAndFooters,
        ["hyperlinks"] = Hyperlinks,
        ["ink"] = Ink,
        ["math"] = Math,
        ["media"] = Media,
        ["model-3d"] = Model3D,
        ["notes"] = Notes,
        ["ole-objects"] = OleObjects,
        ["pictures"] = Pictures,
        ["shapes"] = Shapes,
        ["smartart"] = SmartArt,
        ["tables"] = Tables,
        ["text"] = Text,
        ["transitions"] = Transitions,
        ["zoom"] = Zoom,
    };

    /// <summary>Gets the families in ordinal order.</summary>
    public static IReadOnlyCollection<string> Families => s_builders.Keys;

    /// <summary>Builds the deck of a family; the caller disposes it.</summary>
    /// <param name="family">One of <see cref="Families"/>.</param>
    public static Presentation Create(string family)
    {
        Presentation presentation = CorpusGenerator.CreateEmpty(seed: 1);
        Slide slide = presentation.Slides.Add(Blank(presentation));
        s_builders[family](presentation, slide);
        return presentation;
    }

    /// <summary>Builds the deck of a family and saves it; the bytes do not depend on the clock.</summary>
    /// <param name="family">One of <see cref="Families"/>.</param>
    /// <param name="format">One of <see cref="Formats"/>.</param>
    /// <param name="layout">What draws charts and diagrams for PPT and ODP, <c>RenderingLayoutServices.Default</c> of PowerSharp.Rendering. This project does not refer to it.</param>
    public static byte[] Generate(string family, DocumentFormat format, LayoutServices layout)
    {
        using Presentation presentation = Create(family);
        return CorpusGenerator.Save(presentation, format, layout);
    }

    private static SlideLayout Blank(Presentation presentation)
    {
        return presentation.Layouts.First(static layout => layout.LayoutType == SlideLayoutType.Blank);
    }

    private static Rect2D Box(double x, double y, double width = 200, double height = 100)
    {
        return TypicalSlide.Box(x, y, width, height);
    }

    private static ColorSpec Accent(SchemeColor color = SchemeColor.Accent1)
    {
        return ColorSpec.FromScheme(color);
    }

    private static AutoShape Rectangle(Slide slide, double x, double y, string? text = null)
    {
        return slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, Box(x, y), text);
    }

    private static void Animation(Presentation presentation, Slide slide)
    {
        MainSequence sequence = slide.GetOrCreateTiming().MainSequence;
        _ = sequence.AddEffect(Rectangle(slide, 40, 40, "Appears on a click"), EffectPresets.Resolve(EffectType.Fade), EffectTrigger.OnClick);
        _ = sequence.AddEffect(Rectangle(slide, 300, 40, "Flies in after it"), EffectPresets.Resolve(EffectType.Fly, EffectSubtype.Left), EffectTrigger.AfterPrevious);
    }

    private static void Charts(Presentation presentation, Slide slide)
    {
        ChartType[] types = [ChartType.ClusteredColumn, ChartType.Line, ChartType.Pie];
        for (int i = 0; i < types.Length; i++)
        {
            _ = slide.Shapes.Shapes.AddChart(types[i], Box(20 + (i * 310), 40, 300, 300), Data(types[i] == ChartType.Pie ? 1 : 2));
        }
    }

    private static NewChartData Data(int series)
    {
        return new NewChartData(["North", "South", "West"], [.. Enumerable.Range(1, series).Select(static i => new NewChartSeries(i == 1 ? "First" : "Second", [3 * i, 5, 4 + i]))]);
    }

    private static void ChartsExtended(Presentation presentation, Slide slide)
    {
        _ = slide.Shapes.Shapes.AddChart(ChartType.Waterfall, Box(40, 40, 420, 300), Data(1));
    }

    private static void Comments(Presentation presentation, Slide slide)
    {
        _ = Rectangle(slide, 40, 40, "The slide has a comment");
        _ = slide.Comments.Add(presentation.CommentAuthors.Add("Reviewer", "R"), "Check the title");
    }

    private static void ConnectorsAndGroups(Presentation presentation, Slide slide)
    {
        ShapeCollection shapes = slide.Shapes.Shapes;
        AutoShape first = Rectangle(slide, 40, 40, "From");
        AutoShape second = Rectangle(slide, 400, 240, "To");
        _ = shapes.AddConnector(ConnectorRouting.Elbow, ConnectorEndpoint.To(first, 3), ConnectorEndpoint.To(second, 1));
        _ = slide.Shapes.Group([Rectangle(slide, 40, 380, "Grouped"), shapes.AddAutoShape(PresetShape.Ellipse, Box(260, 380), "with this")]);
    }

    private static void Controls(Presentation presentation, Slide slide)
    {
        _ = Rectangle(slide, 40, 40, "A media player control");
        _ = slide.Controls.AddWindowsMediaPlayer(Box(40, 200, 320, 240), new Uri("https://example.com/film.wmv"));
    }

    private static void CustomShowsAndSections(Presentation presentation, Slide slide)
    {
        _ = Rectangle(slide, 40, 40, "Section one");
        Slide second = presentation.Slides.Add(Blank(presentation));
        _ = Rectangle(second, 40, 40, "Section two");
        _ = presentation.Sections.Add("One", slide);
        _ = presentation.Sections.Add("Two", second);
        _ = presentation.CustomShows.Add("Second only", [second]);
    }

    private static void FillsAndLines(Presentation presentation, Slide slide)
    {
        Rectangle(slide, 40, 40, "Solid").Format.Fill = Fill.Solid(Accent());
        Rectangle(slide, 280, 40, "None").Format.Fill = new NoFill();
        Rectangle(slide, 520, 40, "Picture").Format.Fill = new PictureFill(new Blip(Image(presentation)));
        AutoShape lined = Rectangle(slide, 40, 200, "Thick line");
        lined.Format.Line = new LineProperties { Width = Length.FromPoints(6), Fill = Fill.Solid(Accent(SchemeColor.Accent2)) };
    }

    private static void EffectsAnd3D(Presentation presentation, Slide slide)
    {
        Rectangle(slide, 40, 40, "Glow").Format.Effects = new EffectList(Glow: new Glow(Accent(), Length.FromPoints(12)));
        Rectangle(slide, 300, 40, "Soft edge").Format.Effects = new EffectList(SoftEdge: new SoftEdge(Length.FromPoints(8)));
        Rectangle(slide, 560, 40, "Extruded").Format.Shape3D = new Shape3D(null, Length.FromPoints(20), null, null, null, null, null, null, null);
    }

    private static void HeadersAndFooters(Presentation presentation, Slide slide)
    {
        slide.ApplyLayout(presentation.Layouts[0]);
        foreach (AutoShape placeholder in slide.Shapes.Shapes.OfType<AutoShape>())
        {
            placeholder.TextBody?.SetText("A placeholder of the title slide");
        }

        slide.HeaderFooter.SetFooterVisible(true);
        slide.HeaderFooter.FooterText = "The footer";
        slide.HeaderFooter.SetSlideNumberVisible(true);
        slide.HeaderFooter.SetDateTimeVisible(true);
        slide.HeaderFooter.DateTime = DateTimeItem.Fixed("1 January 2026");
    }

    private static void Hyperlinks(Presentation presentation, Slide slide)
    {
        AutoShape text = slide.Shapes.Shapes.AddTextBox(Box(40, 40, 400), "A link in text");
        text.TextBody!.Paragraphs[0].Runs.Single().Properties.ClickHyperlink = Hyperlink.ToUrl("https://example.com/");
        Slide second = presentation.Slides.Add(Blank(presentation));
        _ = Rectangle(second, 40, 40, "The target");
        Rectangle(slide, 40, 200, "Goes to slide 2").ClickAction = Hyperlink.ToSlide(second);
    }

    private static void Ink(Presentation presentation, Slide slide)
    {
        _ = Rectangle(slide, 40, 200, "A stroke is above");
        InkPoint[] points = [.. Enumerable.Range(0, 20).Select(static i => new InkPoint(Length.FromPoints(i * 10), Length.FromPoints(i % 2 * 40), null, null))];
        var brush = new InkBrush(null, Accent(), Length.FromPoints(3), Length.FromPoints(3), InkTip.Ellipse, Ratio.Zero, IsHighlighter: false, IgnorePressure: true, FitToCurve: true, AntiAliased: true, InkEffect.None, null);
        _ = slide.Shapes.Shapes.AddInk([new InkTrace(null, brush, points, null, null)], Box(40, 40, 300, 60));
    }

    private static void Math(Presentation presentation, Slide slide)
    {
        AutoShape text = slide.Shapes.Shapes.AddTextBox(Box(40, 40, 600), "The equation: ");
        text.TextBody!.Paragraphs[0].InsertMath(14, MathItem.FromLatex(@"x=\frac{-b\pm\sqrt{b^2-4ac}}{2a}"));
    }

    private static void Media(Presentation presentation, Slide slide)
    {
        _ = slide.Shapes.Shapes.AddVideo(CorpusGenerator.Mp4(1, 4096), Box(40, 40, 320, 180), "video/mp4");
        _ = slide.Shapes.Shapes.AddAudio(Silence(), Box(400, 40, 60, 60), "audio/wav");
    }

    // A tenth of a second of 8-bit silence.
    private static byte[] Silence()
    {
        const int Samples = 800;
        byte[] data = new byte[44 + Samples];
        "RIFF"u8.CopyTo(data);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4), data.Length - 8);
        "WAVEfmt "u8.CopyTo(data.AsSpan(8));
        int[] format = [16, 0x0001_0001, 8000, 8000, 0x0008_0001];
        for (int i = 0; i < format.Length; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(16 + (i * 4)), format[i]);
        }

        "data"u8.CopyTo(data.AsSpan(36));
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(40), Samples);
        data.AsSpan(44).Fill(0x80);
        return data;
    }

    private static void Model3D(Presentation presentation, Slide slide)
    {
        // One triangle: positions of three corners in a buffer that the binary chunk holds.
        const string Json = "{\"asset\":{\"version\":\"2.0\"},\"scene\":0,\"scenes\":[{\"nodes\":[0]}],\"nodes\":[{\"mesh\":0}],\"meshes\":[{\"primitives\":[{\"attributes\":{\"POSITION\":0}}]}],\"buffers\":[{\"byteLength\":36}],"
            + "\"bufferViews\":[{\"buffer\":0,\"byteLength\":36}],\"accessors\":[{\"bufferView\":0,\"componentType\":5126,\"count\":3,\"type\":\"VEC3\",\"min\":[0,0,0],\"max\":[1,1,0]}]}";
        byte[] json = Encoding.ASCII.GetBytes(Json.PadRight((Json.Length + 3) / 4 * 4));
        float[] corners = [0, 0, 0, 1, 0, 0, 0, 1, 0];
        byte[] file = new byte[12 + 8 + json.Length + 8 + 36];
        "glTF"u8.CopyTo(file);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(4), 2);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(8), file.Length);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(12), json.Length);
        "JSON"u8.CopyTo(file.AsSpan(16));
        json.CopyTo(file, 20);
        int binary = 20 + json.Length;
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(binary), 36);
        "BIN\0"u8.CopyTo(file.AsSpan(binary + 4));
        for (int i = 0; i < corners.Length; i++)
        {
            BinaryPrimitives.WriteSingleLittleEndian(file.AsSpan(binary + 8 + (i * 4)), corners[i]);
        }

        using var stream = new MemoryStream(file);
        _ = slide.Shapes.Shapes.AddModel3D(stream, Box(40, 40, 300, 300), new PictureFill(new Blip(Image(presentation))));
    }

    private static void Notes(Presentation presentation, Slide slide)
    {
        _ = Rectangle(slide, 40, 40, "The slide has notes");
        slide.EnsureNotes().Text = "The speaker says this.";
    }

    private static void OleObjects(Presentation presentation, Slide slide)
    {
        var request = new OleEmbeddingRequest(Encoding.ASCII.GetBytes("A text file inside the deck.\r\n"), "note.txt");
        _ = slide.Shapes.Shapes.AddOleObject(request, Box(40, 40), new PictureFill(new Blip(Image(presentation))));
    }

    private static ImageReference Image(Presentation presentation)
    {
        return presentation.Images.Add(CorpusGenerator.Jpeg(1, 160, 120, 4)).Reference;
    }

    private static void Pictures(Presentation presentation, Slide slide)
    {
        _ = slide.Shapes.Shapes.AddPicture(Image(presentation), Box(40, 40, 320, 240));
        PictureFrame cropped = slide.Shapes.Shapes.AddPicture(Image(presentation), Box(400, 40, 160, 240));
        cropped.Fill = cropped.Fill.WithCrop(Ratio.FromPercent(25), Ratio.Zero, Ratio.FromPercent(25), Ratio.Zero);
    }

    private static void Shapes(Presentation presentation, Slide slide)
    {
        PresetShape[] presets = [PresetShape.Rectangle, PresetShape.RoundRectangle, PresetShape.Ellipse, PresetShape.Triangle, PresetShape.RightArrow, PresetShape.Star5, PresetShape.Cloud, PresetShape.Heart];
        for (int i = 0; i < presets.Length; i++)
        {
            _ = slide.Shapes.Shapes.AddAutoShape(presets[i], Box(20 + (i % 4 * 230), 40 + (i / 4 * 160), 200, 120), presets[i].ToString());
        }
    }

    private static void SmartArt(Presentation presentation, Slide slide)
    {
        SmartArtNodeSpec[] nodes = [new SmartArtNodeSpec("Plan"), new SmartArtNodeSpec("Build"), new SmartArtNodeSpec("Check")];
        _ = slide.Shapes.Shapes.AddSmartArt(Box(40, 40, 600, 300), SmartArtLayout.BasicBlockList, new SmartArtCreateOptions { Nodes = nodes });
    }

    private static void Tables(Presentation presentation, Slide slide)
    {
        Table table = slide.Shapes.Shapes.AddTableFromData([["Region", "Sales", "Change"], ["North", "120", "+4%"], ["South", "95", "-1%"], ["Total over both regions", null, null]], Box(40, 40, 600, 200));
        _ = table.MergeCells(new TableRange(3, 0, 1, 3));
    }

    private static void Text(Presentation presentation, Slide slide)
    {
        AutoShape box = slide.Shapes.Shapes.AddTextBox(Box(40, 40, 800, 400), "Bold and italic");
        TextBody body = box.TextBody!;
        RunProperties first = body.Paragraphs[0].Runs.Single().Properties;
        first.Bold = true;
        first.Italic = true;
        body.AddParagraph("A bullet").Properties.Bullet = new Bullet.Character("\u2022");
        body.AddParagraph("A number").Properties.Bullet = new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod);
        _ = body.AddParagraph("\u05E9\u05DC\u05D5\u05DD and \u65E5\u672C\u8A9E and \U0001F600");
    }

    private static void Transitions(Presentation presentation, Slide slide)
    {
        _ = Rectangle(slide, 40, 40, "Pushed in");
        slide.GetOrCreateTransition().Set(TransitionKind.Push, new SideDirectionOptions(SideDirection.Up));
        Slide second = presentation.Slides.Add(Blank(presentation));
        _ = Rectangle(second, 300, 200, "Morphed");
        second.GetOrCreateTransition().Set(TransitionKind.Morph);
    }

    private static void Zoom(Presentation presentation, Slide slide)
    {
        Slide second = presentation.Slides.Add(Blank(presentation));
        _ = Rectangle(second, 40, 40, "The target");
        _ = Rectangle(slide, 40, 300, "Two zooms are above");
        _ = presentation.Sections.Add("One", slide);
        Section target = presentation.Sections.Add("Two", second);
        slide.Shapes.Shapes.AddSlideZoom(second, Box(40, 40, 240, 135)).Image = new PictureFill(new Blip(Image(presentation)));
        slide.Shapes.Shapes.AddSectionZoom(target, Box(320, 40, 240, 135)).Image = new PictureFill(new Blip(Image(presentation)));
    }
}

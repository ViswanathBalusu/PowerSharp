// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Pictures;
using PowerSharp.Rendering.Tests.Scene.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Testing;

/// <summary>
/// The fixtures of the group "text" (T24.25.05, TR-SCN-007). Texts are black, 20 points high and start at the top left of boxes without fill and line, whose insets
/// are the 7.2 and 3.6 points of the schema.
/// </summary>
internal static class TextFixtures
{
    /// <summary>Four Arabic letters, for each of which the test font has a glyph.</summary>
    public const string Arabic = "\u0633\u0644\u0627\u0645";

    /// <summary>Two ideographs.</summary>
    public const string Cjk = "\u6F22\u5B57";

    public const string Words = "one two three four five six seven";

    public static IReadOnlyList<CatalogFixture> All { get; } =
    [
        Text("Decorations", Decorations),
        Text("Bullets", Bullets),
        Text("Numbers", Numbers),
        Text("Frames", Frames),
        .. Enum.GetValues<VerticalTextKind>().Where(static kind => kind != VerticalTextKind.Unknown).Select(static kind => Text("Direction-" + kind, scene => Direction(scene, kind))),
        Text("Columns", static scene => Columns(scene, false)),
        Text("Columns_RightToLeft", static scene => Columns(scene, true)),
        .. Enum.GetValues<TextVerticalOverflow>().Where(static overflow => overflow != TextVerticalOverflow.Unknown).Select(static overflow => Text("Overflow-" + overflow, scene => Overflow(scene, overflow))),
        Text("Overflow-Horizontal", HorizontalOverflow),
        Text("Fields", Fields, new RenderOptions { Time = new TestClock(new DateTimeOffset(2024, 1, 15, 10, 30, 0, TimeSpan.Zero)) }),
        .. from script in new[] { "Latin", "Bidi", "Cjk" }
           from level in Enum.GetValues<ElementMarkerLevel>()
           select Text($"Markers-{script}-{level}", scene => Markers(scene, script), new RenderOptions { ElementMarkers = level }),
    ];

    public static RunProperties Format(uint color = 0, string language = "en-US")
    {
        return new RunProperties
        {
            Language = language,
            Size = Length.FromPoints(20),
            Fill = Fill.Solid(SceneDeckFactory.Rgb(color)),
            Latin = new TextFont(TestFonts.DefaultRegularFamily),
            EastAsian = new TextFont(TestFonts.DefaultEastAsianFamily),
            ComplexScript = new TextFont("Noto Sans Arabic"),
        };
    }

    /// <summary>Adds a box for text.</summary>
    public static AutoShape AddBox(Slide slide, string name, double x, double y, double width = 100, double height = 50)
    {
        AutoShape shape = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestSceneEnvironment.Box(x, y, width, height), "x");
        shape.Name = name;
        shape.Format.Fill = Fill.None;
        shape.Format.Line = new LineProperties(fill: Fill.None);
        TextBody body = shape.TextBody!;
        body.Paragraphs[0].RemoveItemAt(0);
        body.Paragraphs[0].Properties.Alignment = TextAlignment.Left;
        body.Properties.Anchor = TextAnchor.Top;
        return shape;
    }

    private static CatalogFixture Text(string name, Func<TestSceneEnvironment, SlideBase> build, RenderOptions? options = null)
    {
        return new CatalogFixture("text", name, build) { HasFonts = true, Options = options };
    }

    private static TextBody AddText(Slide slide, string name, double x, double y, string text, RunProperties? format = null, double width = 100, double height = 50)
    {
        TextBody body = AddBox(slide, name, x, y, width, height).TextBody!;
        _ = body.Paragraphs[0].AppendRun(text, format ?? Format());
        return body;
    }

    private static Paragraph AddParagraph(TextBody body, string text)
    {
        Paragraph paragraph = body.AddParagraph();
        paragraph.Properties.Alignment = TextAlignment.Left;
        _ = paragraph.AppendRun(text, Format());
        return paragraph;
    }

    /// <summary>What the snapshots of the underlines, which are those of the decoration emitter, do not show: strikethroughs, highlights and the paints of underlines.</summary>
    private static Slide Decorations(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        AddText(slide, "strike", 50, 50, "Hi").Paragraphs[0].Runs.First().Properties.Strike = TextStrike.Single;
        AddText(slide, "doubleStrike", 200, 50, "Hi").Paragraphs[0].Runs.First().Properties.Strike = TextStrike.Double;
        AddText(slide, "highlight", 350, 50, "Hi").Paragraphs[0].Runs.First().Properties.Highlight = SceneDeckFactory.Rgb(0xFFFF00);
        RunProperties painted = AddText(slide, "ownPaints", 500, 50, "Hi").Paragraphs[0].Runs.First().Properties;
        painted.Underline = TextUnderline.Single;
        RunXml.Declare(painted, "<a:uLn w=\"25400\"><a:solidFill><a:srgbClr val=\"0000FF\"/></a:solidFill></a:uLn><a:uFill><a:solidFill><a:srgbClr val=\"00FF00\"/></a:solidFill></a:uFill>");
        return slide;
    }

    /// <summary>A red bullet of half the size, and one that is a picture of 20 by 10 pixels.</summary>
    private static Slide Bullets(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        ParagraphProperties character = Indented(AddText(slide, "character", 50, 50, "Hi").Paragraphs[0]);
        character.Bullet = new Bullet.Character("\u2022");
        character.BulletFont = new BulletTypeface.Explicit(new TextFont(TestFonts.DefaultRegularFamily));
        character.BulletColor = new BulletColor.Explicit(SceneDeckFactory.Rgb(0xFF0000));
        character.BulletSize = new BulletSize.Percent(new Ratio(50_000));
        ParagraphProperties picture = Indented(AddText(slide, "picture", 200, 50, "Hi").Paragraphs[0]);
        picture.Bullet = new Bullet.Picture(PictureScene.AddImage(scene, 20, 10));
        return slide;
    }

    /// <summary>Numbers that start at 3, of which one is on a deeper level, and other kinds of numbers.</summary>
    private static Slide Numbers(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        TextBody body = AddText(slide, "numbers", 50, 50, "a", width: 200, height: 200);
        foreach (string text in new[] { "b", "c", "d", "e" })
        {
            _ = AddParagraph(body, text);
        }

        AutoNumberScheme[] schemes = [AutoNumberScheme.ArabicPeriod, AutoNumberScheme.AlphaUcParenR, AutoNumberScheme.ArabicPeriod, AutoNumberScheme.RomanLcParenBoth, AutoNumberScheme.RomanLcParenBoth];
        for (int i = 0; i < schemes.Length; i++)
        {
            ParagraphProperties properties = Indented(body.Paragraphs[i]);
            properties.Bullet = new Bullet.AutoNumber(schemes[i], schemes[i] == AutoNumberScheme.ArabicPeriod ? 3 : 1);
            properties.Level = i == 1 ? 1 : 0;
        }

        return slide;
    }

    private static ParagraphProperties Indented(Paragraph paragraph)
    {
        paragraph.Properties.MarginLeft = Length.FromPoints(30);
        paragraph.Properties.Indent = Length.FromPoints(-30);
        return paragraph.Properties;
    }

    /// <summary>The same text in boxes that are turned or mirrored, and with a direction of its own.</summary>
    private static Slide Frames(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        _ = AddText(slide, "plain", 50, 50, "Hi");
        Pose("turned", 200, 50, 30);
        Pose("mirrored", 350, 50, 0, flipHorizontal: true);
        Pose("upsideDown", 500, 50, 0, flipVertical: true);
        Pose("upright", 650, 50, 90).Upright = true;
        AddText(slide, "turnedInTheShape", 50, 200, "Hi").Properties.Rotation = Angle.FromDegrees(45);
        AddText(slide, "down", 200, 200, "Hi").Properties.VerticalType = VerticalTextKind.Vertical;
        AddText(slide, "up", 350, 200, "Hi").Properties.VerticalType = VerticalTextKind.Vertical270;
        return slide;

        TextBodyProperties Pose(string name, double x, double y, double degrees, bool flipHorizontal = false, bool flipVertical = false)
        {
            TextBody body = AddText(slide, name, x, y, "Hi");
            Shape shape = slide.Shapes.Shapes.Single(candidate => candidate.Name == name);
            shape.Transform = shape.Transform! with { Rotation = Angle.FromDegrees(degrees), FlipHorizontal = flipHorizontal, FlipVertical = flipVertical };
            return body.Properties;
        }
    }

    /// <summary>Two paragraphs, which show how lines follow each other, with an ideograph and a Latin letter.</summary>
    private static Slide Direction(TestSceneEnvironment scene, VerticalTextKind kind)
    {
        Slide slide = scene.AddSlide();
        TextBody body = AddText(slide, "text", 50, 50, Cjk[..1] + "a", width: 200, height: 100);
        body.Properties.VerticalType = kind;
        _ = AddParagraph(body, Cjk[..1] + "b");
        return slide;
    }

    private static Slide Columns(TestSceneEnvironment scene, bool isRightToLeft)
    {
        Slide slide = scene.AddSlide();
        TextBody body = AddText(slide, "text", 50, 50, "one", width: 240, height: 60);
        foreach (string text in new[] { "two", "three" })
        {
            _ = AddParagraph(body, text);
        }

        body.Properties.ColumnCount = 2;
        body.Properties.ColumnSpacing = Length.FromPoints(20);
        body.Properties.RightToLeftColumns = isRightToLeft;
        return slide;
    }

    private static Slide Overflow(TestSceneEnvironment scene, TextVerticalOverflow overflow)
    {
        Slide slide = scene.AddSlide();
        AddText(slide, "text", 50, 50, Words, width: 100, height: 60).Properties.VerticalOverflow = overflow;
        return slide;
    }

    /// <summary>A line that is not broken and leaves its box, in one that cuts it at the sides and in one that does not.</summary>
    private static Slide HorizontalOverflow(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        foreach ((string name, int x, TextHorizontalOverflow overflow) in new[] { ("clipped", 50, TextHorizontalOverflow.Clip), ("whole", 350, TextHorizontalOverflow.Overflow) })
        {
            TextBodyProperties properties = AddText(slide, name, x, 50, "one two three").Properties;
            properties.Wrap = TextWrapping.None;
            properties.HorizontalOverflow = overflow;
        }

        return slide;
    }

    /// <summary>The second slide, whose number is 11 because the first one has 10 and is hidden; the clock shows 2024-01-15.</summary>
    private static Slide Fields(TestSceneEnvironment scene)
    {
        scene.Presentation.FirstSlideNumber = 10;
        scene.AddSlide().Hidden = true;
        Slide slide = scene.AddSlide();
        AddField("number", 50, FieldType.SlideNumber, "en-US");
        AddField("date", 200, new FieldType("datetime1"), "en-US");
        AddField("germanDate", 350, new FieldType("datetime1"), "de-DE");
        AddField("other", 500, new FieldType("futureField"), "en-US");
        return slide;

        void AddField(string name, double x, FieldType type, string language)
        {
            AddBox(slide, name, x, 50, 130).TextBody!.Paragraphs[0].AppendField(type, Format(language: language)).CachedText = "cached";
        }
    }

    private static Slide Markers(TestSceneEnvironment scene, string script)
    {
        Slide slide = scene.AddSlide();
        Paragraph paragraph = AddBox(slide, "text", 50, 50, 200).TextBody!.Paragraphs[0];
        switch (script)
        {
            case "Latin":
                _ = paragraph.AppendRun("ab ", Format());
                _ = paragraph.AppendRun("cd", Format(0xFF0000));
                break;
            case "Bidi":
                _ = paragraph.AppendRun("ab " + Arabic, Format());
                break;
            default:
                _ = paragraph.AppendRun(Cjk, Format(language: "ja-JP"));
                break;
        }

        return slide;
    }
}

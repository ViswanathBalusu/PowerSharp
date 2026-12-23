// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Charts;
using PowerSharp.Conformance.Determinism;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Determinism;

/// <summary>The entry of the child process of <see cref="DeterminismHarness"/>; without a job it does nothing.</summary>
[TestClass]
public sealed class DeterminismChildTests
{
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Child_DoesTheJobItWasGiven()
    {
        if (Environment.GetEnvironmentVariable(DeterminismHarness.JobVariable) is { Length: > 0 } job)
        {
            DeterminismHarness.RunJob(job);
        }
    }
}

/// <summary>
/// The pages of a deck are the same in every run (NFR-SCN-009, T24.19.06): twice in this process and once in a child process, where strings and objects have
/// other hash codes and the culture, the time zone, the directory and the number of threads are others too.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Slow)]
[Requirement("NFR-SCN-009")]
public sealed class RepeatBuildTests
{
    private const int Slides = 30;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void ADeckOf30Slides_BuildsTheSameThreeTimes()
    {
        // The runs get the deck as a file: making one gives the parts of a diagram random names.
        byte[] deck = MakeDeck();
        string text = Encoding.UTF8.GetString(Build(deck));
        Assert.HasCount(Slides + 1, text.Split("==== page "));
        foreach (string command in new[] { "DrawGlyphRun", "FillPath", "StrokePath", "PushLayer", "DrawList" })
        {
            Assert.Contains(command, text);
        }

        Assert.IsNull(DeterminismHarness.Run(new DeterminismSubject("scenes", Build), [("30 slides", deck)]));
    }

    private static byte[] MakeDeck()
    {
        using var scene = new TestSceneEnvironment(Slides);
        AddText(TestSceneEnvironment.AddBox(scene.Presentation.Masters[0].Shapes.Shapes, "on the master", x: 600, y: 500), "shared by all slides");
        for (int i = 0; i < Slides; i++)
        {
            Fill(scene.Presentation.Slides[i].Shapes.Shapes, i);
        }

        using var file = new MemoryStream();
        scene.Presentation.Save(file, DocumentFormat.Pptx);
        return file.ToArray();
    }

    /// <summary>Builds the pages of a deck and gets their display lists and metrics in their text forms, and the diagnostics.</summary>
    private static byte[] Build(byte[] deck)
    {
        using var presentation = Presentation.Load(new MemoryStream(deck, writable: false));
        var sink = new RecordingDiagnosticsSink();

        // The structure and the markers use most of the dictionaries of a page.
        var options = new RenderOptions
        {
            Diagnostics = sink,
            MaxDegreeOfParallelism = EnvironmentVariation.CurrentMaxDegreeOfParallelism,
            Structure = StructureMode.Tagged,
            ReadingOrder = ReadingOrderMode.Visual,
            ElementMarkers = ElementMarkerLevel.Word,
        };
        using var session = RenderSession.Create(presentation, options, TestFonts.Provider);
        var text = new StringBuilder();
        foreach (ScenePage page in session.BuildPages(PageSelection.AllSlides))
        {
            _ = text.Append("==== page ").Append(System.Globalization.CultureInfo.InvariantCulture, $"{page.Page.Index}").Append('\n')
                .Append(TestSceneEnvironment.Text(page)).Append('\n').Append(MetricsSerializer.ToText(page.Metrics));
        }

        // Pages are built on several threads, which report in any order.
        return Encoding.UTF8.GetBytes(text.Append(string.Join(' ', sink.Codes.Order(StringComparer.Ordinal))).ToString());
    }

    private static void Fill(ShapeCollection shapes, int slide)
    {
        AutoShape gradient = TestSceneEnvironment.AddBox(shapes, "gradient", x: 10 + slide, y: 10);
        gradient.Format.Fill = Formatting.Fill.LinearGradient(
            Angle.FromDegrees(slide * 12), new GradientStop(Ratio.Zero, ColorSpec.FromScheme(SchemeColor.Accent1)), new GradientStop(Ratio.One, ColorSpec.FromScheme(SchemeColor.Accent2)));
        AddText(gradient, FormattableString.Invariant($"Slide {slide}: words of a text that needs several lines"));

        AutoShape pattern = TestSceneEnvironment.AddBox(shapes, "pattern", x: 130, y: 10);
        pattern.Format.Fill = new PatternFill((PresetPattern)(slide % 20), ColorSpec.FromScheme(SchemeColor.Accent3), ColorSpec.FromSrgb((byte)slide, 200, 100));

        AutoShape shadow = shapes.AddAutoShape((slide % 3) switch { 0 => PresetShape.Star5, 1 => PresetShape.Cube, _ => PresetShape.RoundRectangle }, TestSceneEnvironment.Box(250, 10, 90, 60));
        shadow.Transform = shadow.Transform! with { Rotation = Angle.FromDegrees(slide * 7) };
        shadow.Format.Effects = new EffectList(OuterShadow: new OuterShadow(
            ColorSpec.FromSrgb(0, 0, 0), Length.FromPoints(4), Length.FromPoints(6), Angle.FromDegrees(45), Ratio.FromPercent(100), Ratio.FromPercent(100), default, default, RectAlignment.TopLeft, false));

        var group = new GroupShape();
        shapes.Add(group);
        for (int i = 0; i < 4; i++)
        {
            AddText(TestSceneEnvironment.AddBox(group.Shapes, "child", x: 360 + (i * 60), y: 10, width: 55, height: 40), FormattableString.Invariant($"{i}"));
        }

        switch (slide % 3)
        {
            case 0:
                Table table = shapes.AddTable(3, 4, TestSceneEnvironment.Box(20, 120, 400, 150));
                for (int i = 0; i < 12; i++)
                {
                    table[i / 4, i % 4].TextBody!.Paragraphs[0].AppendRun(FormattableString.Invariant($"cell {i}"), Run());
                }

                break;
            case 1:
                _ = shapes.AddChart(slide % 2 == 0 ? ChartType.ClusteredColumn : ChartType.Pie, TestSceneEnvironment.Box(20, 120, 400, 250));
                break;
            default:
                _ = shapes.AddSmartArt(TestSceneEnvironment.Box(20, 120, 400, 250), SmartArtLayout.BasicBlockList);
                break;
        }
    }

    private static void AddText(AutoShape shape, string text)
    {
        shape.EnsureTextBody().Paragraphs[0].AppendRun(text, Run());
    }

    private static RunProperties Run()
    {
        return new RunProperties { Latin = new TextFont(TestFonts.DefaultRegularFamily) };
    }
}

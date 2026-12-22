// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.CompilerServices;
using PowerSharp.AgentInterface;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Tests.Diagnostics;
using PowerSharp.Text;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Testing;

/// <summary>
/// What a scene test needs: a deck made in code, a fixed clock, a font provider without system fonts, a sink that records, and snapshots of
/// display lists. Results do not depend on the machine.
/// </summary>
internal sealed class TestSceneEnvironment : IDisposable
{
    private static readonly FontProvider s_noFonts = FontProvider.Create(new FontOptions { Sources = new FontSources { IncludeSystemFonts = false } });

    public TestSceneEnvironment(int slides = 0)
    {
        Presentation = Presentation.Create();

        // The layouts of a new deck have decorations, which would be drawn on every slide.
        foreach (Shape shape in Presentation.Layouts.SelectMany(layout => layout.Shapes.Shapes).Where(shape => shape.Placeholder is null).ToArray())
        {
            _ = shape.Tree!.Shapes.Remove(shape);
        }
        for (int i = 0; i < slides; i++)
        {
            _ = AddSlide();
        }
    }

    public Presentation Presentation { get; }

    public RecordingDiagnosticsSink Sink { get; } = new();

    /// <summary>Gets the clock of date fields: 2024-01-15T10:30:00Z.</summary>
    public TimeProvider Clock { get; } = new TestClock(new DateTimeOffset(2024, 1, 15, 10, 30, 0, TimeSpan.Zero));

    /// <summary>Gets the font provider. It has no fonts unless a test sets one with fonts.</summary>
    public IFontProvider Fonts { get; init; } = s_noFonts;

    /// <summary>Gets the builder, or <see langword="null"/> for the one that sessions use.</summary>
    public ISceneBuilder? Builder { get; init; }

    /// <summary>Adds a slide without shapes.</summary>
    public Slide AddSlide()
    {
        Slide slide = Presentation.Slides.Add(Presentation.Layouts[0]);
        slide.Shapes.Shapes.Clear();
        return slide;
    }

    /// <summary>Creates a session that reports to <see cref="Sink"/>.</summary>
    public RenderSession NewSession(RenderOptions? options = null)
    {
        return RenderSession.Create(Presentation, (options ?? new RenderOptions()) with { Diagnostics = Sink }, Fonts, Builder);
    }

    /// <summary>Builds the page of a slide, layout or master in a session of its own.</summary>
    public ScenePage Build(SlideBase source, RenderOptions? options = null)
    {
        (ScenePageKind kind, int index) = source switch
        {
            Slide slide => (ScenePageKind.Slide, slide.Index),
            SlideLayout layout => (ScenePageKind.Layout, Presentation.Layouts.ToList().IndexOf(layout)),
            _ => (ScenePageKind.Master, Presentation.Masters.ToList().IndexOf((SlideMaster)source)),
        };
        using RenderSession session = NewSession(options);
        return session.BuildPage(new PageRef(kind, index, ElementRef.Of(source)));
    }

    public ScenePage BuildSlide(int index, RenderOptions? options = null)
    {
        return Build(Presentation.Slides[index], options);
    }

    /// <summary>Adds a named rectangle; the lengths are points.</summary>
    public static AutoShape AddBox(ShapeCollection shapes, string name, double x = 0, double y = 0, double width = 100, double height = 50)
    {
        AutoShape shape = shapes.AddAutoShape(PresetShape.Rectangle, Box(x, y, width, height));
        shape.Name = name;
        return shape;
    }

    public static Rect2D Box(double x, double y, double width, double height)
    {
        return new Rect2D(Length.FromPoints(x), Length.FromPoints(y), Length.FromPoints(width), Length.FromPoints(height));
    }

    public static string Text(ScenePage page)
    {
        return DisplayListTextWriter.ToText(page.DisplayList);
    }

    /// <summary>Compares a page with the snapshot <c>Snapshots/&lt;test class&gt;.&lt;name&gt;.dl.txt</c> next to the test file.</summary>
    public static void AssertSnapshot(ScenePage page, string name, [CallerFilePath] string testFile = "")
    {
        string source = testFile.Replace('\\', '/');
        string folder = source[source.IndexOf("tests/PowerSharp.Rendering.Tests/", StringComparison.Ordinal)..source.LastIndexOf('/')];
        DisplayListSnapshot.AssertMatches(
            page.DisplayList,
            RepositoryFiles.Path($"{folder}/Snapshots/{Path.GetFileNameWithoutExtension(source)}.{name}.dl.txt"));
    }

    public void Dispose()
    {
        Presentation.Dispose();
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.SmartArt;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Rendering.SmartArt;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Text.Fonts;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Tests.SmartArt.Oracle;

/// <summary>A diagram with a definition of the test. Its frame is 160 mm wide and 100 mm high unless a test says otherwise.</summary>
internal sealed class TestDiagram : IDisposable
{
    private readonly FitTestDeck _deck = new();

    /// <summary>Creates a diagram.</summary>
    /// <param name="layoutNode">The root layout node of the definition, without namespace prefixes.</param>
    /// <param name="nodes">The nodes.</param>
    /// <param name="font">The font of the text, or <see langword="null"/> for one whose characters are half as wide as the font size.</param>
    public TestDiagram(string layoutNode, IReadOnlyList<SmartArtNodeSpec> nodes, string? font = null)
    {
        if (font is not null)
        {
            _deck.Presentation.Masters[0].Theme.Fonts.Minor.Latin = new ThemeFont(font);
        }

        Frame = new SmartArtFrame();
        Rect2D box = TestSceneEnvironment.Box(0, 0, 400, 250);
        Frame.DeclaredTransform = new DeclaredTransform(box.Location, box.Size, null, null, null);
        _deck.Slide.Shapes.Shapes.Add(Frame);
        LayoutDefinition definition = Read(layoutNode);
        Diagram.Data.PointList.Items.AttachLastForRead(new SmartArtPoint("{00000000-0000-4000-8000-000000000001}", PointType.Document));
        Diagram.Definitions = new SmartArtDefinitions(() => definition, static () => null, static () => null);
        if (nodes.Count > 0)
        {
            Diagram.SetNodes(nodes);
        }

        Assert.IsTrue(Diagram.RebuildPresentation());
    }

    public SmartArtFrame Frame { get; }

    public SmartArtDiagram Diagram => Frame.Diagram;

    public Presentation Presentation => _deck.Presentation;

    public IFontProvider Fonts => _deck.Fonts;

    /// <summary>Gets the codes that the last layout reported.</summary>
    public string Codes { get; private set; } = string.Empty;

    public IReadOnlyList<SmartArtFitReport> Fit { get; private set; } = [];

    /// <summary>Creates nodes without children: <c>A</c>, <c>B</c> and so on.</summary>
    public static SmartArtNodeSpec[] Nodes(int count)
    {
        return [.. Enumerable.Range(0, count).Select(static i => new SmartArtNodeSpec(((char)('A' + i)).ToString()))];
    }

    /// <summary>Lays out a definition and returns its shapes in millimeters.</summary>
    public static string[] Lay(string layoutNode, int nodes, double width = 160, double height = 100)
    {
        using var diagram = new TestDiagram(layoutNode, Nodes(nodes));
        return diagram.Lay(width, height);
    }

    /// <summary>Lays the diagram out.</summary>
    /// <returns>For each shape its layout node, left, top, width and height in millimeters, and its rotation when it has one.</returns>
    public string[] Lay(double width = 160, double height = 100)
    {
        return [.. Run(width, height).Select(static shape => FormattableString.Invariant(
            $"{shape.Item.Name} {Mm(shape.Bounds.X)} {Mm(shape.Bounds.Y)} {Mm(shape.Bounds.Width)} {Mm(shape.Bounds.Height)}") + (shape.Rotation == default ? string.Empty : FormattableString.Invariant($" r{shape.Rotation.Degrees:0.##}")))];
    }

    public IReadOnlyList<OutputShape> Run(double width = 160, double height = 100, IFontProvider? fonts = null)
    {
        var sink = new CollectingDiagnosticsSink();
        SmartArtLayoutEngine.Result result = SmartArtLayoutEngine.Run(
            Diagram, LayoutUnits.ToLength(width), LayoutUnits.ToLength(height), () => fonts ?? Fonts, new DiagnosticsReporter(sink), CancellationToken.None);
        Codes = string.Join(',', sink.Diagnostics.Select(static diagnostic => diagnostic.Code.ToString()));
        Fit = result.Fit;
        return result.Shapes;
    }

    public void Dispose()
    {
        _deck.Dispose();
    }

    private static double Mm(Length length)
    {
        return Math.Round(length.Emu / 36000.0, 1);
    }

    private static LayoutDefinition Read(string layoutNode)
    {
        string xml = $"""<layoutDef xmlns="http://schemas.openxmlformats.org/drawingml/2006/diagram" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships" uniqueId="urn:powersharp:test">{layoutNode}</layoutDef>""";
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), "/ppt/diagrams/layout1.xml", ownsStream: true);
        return LayoutDefinitionReader.Read(context, reader)!;
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Text;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.SmartArt;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.SmartArt;
using PowerSharp.Tests.SmartArt.Editing;
using PowerSharp.Themes;
using static PowerSharp.Tests.SmartArt.LayoutKit;

namespace PowerSharp.Tests.SmartArt.Styles;

/// <summary>A diagram of one shape per top-level node, label node1, on a slide of a new presentation with its full theme.</summary>
internal sealed class StyledDiagram : IDisposable
{
    public StyledDiagram(string outline = "1 2 3", QuickStyleDefinition? quickStyle = null, ColorsDefinition? colors = null, string label = "node1")
    {
        Deck = PowerSharp.Presentation.Create();
        var frame = new SmartArtFrame { Name = "Diagram" };
        Deck.Slides.Add(Deck.Masters[0].Layouts[0]).Shapes.Shapes.Add(frame);
        Diagram = frame.Diagram;
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        var context = new PptxReadContext(scope);
        const string Namespaces = " xmlns:dgm=\"http://schemas.openxmlformats.org/drawingml/2006/diagram\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"";
        using var part = new MemoryStream(Encoding.UTF8.GetBytes("<dgm:dataModel" + Namespaces + ">" + EditingDeck.Data(outline) + "</dgm:dataModel>"));
        using PptxPartReader reader = context.OpenStream(part, "/ppt/diagrams/data1.xml");
        var targets = new HyperlinkTargets.NoTargets();
        var content = new DiagramContentReader(context, reader, new DiagramContentReader.Holder(), targets, targets);
        Assert.IsTrue(content.ReadRoot(DataModelReader.Dgm, "dataModel", () => _ = DataModelReader.Read(content, Diagram.Data)));
        var item = new LayoutNode { Name = "item", StyleLabel = label, Children = Shown("item", On("self", "node")).Children };
        var layout = new LayoutDefinition(Node("root", Each(On("ch", "node"), item))) { UniqueId = "urn:test:layout" };
        Diagram.Definitions = new SmartArtDefinitions(() => layout, () => quickStyle, () => colors);
        Assert.IsTrue(Diagram.RebuildPresentation());
    }

    public PowerSharp.Presentation Deck { get; }

    public SmartArtDiagram Diagram { get; }

    public SmartArtShapeFormat Shape(int node = 0)
    {
        return Diagram.Nodes[node].Format.Primary;
    }

    public void Dispose()
    {
        Deck.Dispose();
    }

    public static ColorSpec Scheme(SchemeColor slot)
    {
        return ColorSpec.FromScheme(slot);
    }

    public static ColorList Colors(ColorApplicationMethod method, params ColorSpec[] colors)
    {
        return new ColorList(method, HueDirection.Clockwise, colors);
    }

    public static ColorsDefinition ColorStyle(string name, ColorList? fill = null, ColorList? line = null, ColorList? textFill = null)
    {
        return new ColorsDefinition
        {
            UniqueId = "urn:test:colors",
            Labels = [new ColorStyleLabel { Name = name, Fill = fill ?? ColorList.Absent, Line = line ?? ColorList.Absent, TextFill = textFill ?? ColorList.Absent }],
        };
    }

    public static ShapeStyleReference Reference(int line = 2, int fill = 1, ThemeFontCollectionIndex font = ThemeFontCollectionIndex.Minor)
    {
        return new ShapeStyleReference
        {
            Line = new StyleMatrixReference(line, Scheme(SchemeColor.Accent6)),
            Fill = new StyleMatrixReference(fill, Scheme(SchemeColor.Accent6)),
            Effect = new StyleMatrixReference(0, null),
            Font = new FontReference(font, Scheme(SchemeColor.Light1)),
        };
    }

    public static QuickStyleDefinition QuickStyle(params QuickStyleLabel[] labels)
    {
        return new QuickStyleDefinition { UniqueId = "urn:test:quick", Labels = labels };
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PowerSharp.AgentInterface;
using PowerSharp.Animation;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.SmartArt;
using PowerSharp.Rendering.Vision;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Text.Fonts;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Draws the shapes of a SmartArt diagram (RR-SMA-001 to RR-SMA-017): those of its drawing when it is up to date, else those that the layout engine makes, else those of the old drawing. Each one goes through the pipeline of
/// ordinary shapes. The model does not change.
/// </summary>
internal sealed class SmartArtSceneBuilder : IElementPart
{
    private readonly Func<IFontProvider, ISmartArtLayoutService> _createService;

    internal SmartArtSceneBuilder(Func<IFontProvider, ISmartArtLayoutService>? createService = null)
    {
        _createService = createService ?? (static fonts => new SmartArtLayoutService(fonts));
    }

    public void Emit(ElementContext element)
    {
        IReadOnlyList<DrawnShape> shapes = element.SmartArt;
        if (shapes.Count == 0)
        {
            _ = FrameFallbackChain.TryDraw(element);
            return;
        }

        if (element.Structure == ElementStructure.Blocks && element.Shape is SmartArtFrame listed)
        {
            EmitList(element, shapes, listed);
            SmartArtMarks.Add(element.Page, shapes);
            return;
        }

        Dictionary<DrawnShape, int>? order = element.Structure != ElementStructure.None && element.Shape is SmartArtFrame frame ? GetTextOrder(shapes, frame.Diagram) : null;
        foreach (DrawnShape shape in shapes)
        {
            element.Page.CancellationToken.ThrowIfCancellationRequested();
            ElementAnimationState? part = element.Page.Animation?.FindPart(element, shape);
            if (AnimatedSceneBuilder.IsHidden(part))
            {
                continue;
            }

            using AnimatedSceneBuilder.AnimatedScope animated = AnimatedSceneBuilder.Open(shape.Element, part);
            using ColorModeFilter.TextColorScope textColor = ColorModeFilter.OpenText(element.Builder, AnimatedSceneBuilder.GetText(part?.Colors));
            EmitShape(shape, fillAndLine: true, text: true, order);
        }

        SmartArtMarks.Add(element.Page, shapes);
    }

    // Fills and lines first, as artifacts; then the list of the nodes with their texts, and what belongs to no node after it (FR-SMA-272).
    private static void EmitList(ElementContext element, IReadOnlyList<DrawnShape> shapes, SmartArtFrame frame)
    {
        var texts = new Dictionary<SmartArtNode, List<DrawnShape>>(ReferenceEqualityComparer.Instance);
        var others = new List<DrawnShape>();
        foreach (DrawnShape shape in shapes)
        {
            element.Page.CancellationToken.ThrowIfCancellationRequested();
            using (var artifact = EmissionScope.Open(element.Builder))
            {
                element.Builder.BeginArtifact(ArtifactKind.Layout);
                EmitPart(element, shape, drawn => EmitShape(drawn, fillAndLine: true, text: false));
            }

            if (shape.Element.TextBody is not { } body || !PlaceholderFilter.HasContent(body))
            {
                continue;
            }

            if (shape.Node is not { } node)
            {
                others.Add(shape);
            }
            else
            {
                if (!texts.TryGetValue(node, out List<DrawnShape>? own))
                {
                    texts.Add(node, own = []);
                }

                own.Add(shape);
            }
        }

        DisplayListBuilder builder = element.Builder;
        string? alternate = string.IsNullOrWhiteSpace(frame.AltText) ? FigureTagger.Candidate(frame) : frame.AltText;
        using (var list = EmissionScope.Open(builder))
        {
            builder.BeginTag(builder.AddTag(new StructureTag(StructureRole.L, title: string.IsNullOrWhiteSpace(frame.AltTextTitle) ? null : frame.AltTextTitle, readingOrder: element.ReadingIndex)));
            if (alternate is not null)
            {
                using var caption = EmissionScope.Open(builder);
                builder.BeginTag(builder.AddTag(new StructureTag(StructureRole.Caption, actualText: alternate)));
            }

            EmitItems(element, frame.Diagram.Nodes, texts, depth: 0);
        }

        foreach (DrawnShape shape in others)
        {
            using var paragraph = EmissionScope.Open(builder);
            builder.BeginTag(builder.AddTag(new StructureTag(StructureRole.P)));
            EmitPart(element, shape, drawn => EmitShape(drawn, fillAndLine: false, text: true));
        }
    }

    private static void EmitItems(ElementContext element, IEnumerable<SmartArtNode> nodes, Dictionary<SmartArtNode, List<DrawnShape>> texts, int depth)
    {
        DisplayListBuilder builder = element.Builder;
        foreach (SmartArtNode node in nodes)
        {
            element.Page.CancellationToken.ThrowIfCancellationRequested();
            if (node.IsHidden)
            {
                continue;
            }

            using var item = EmissionScope.Open(builder);
            builder.BeginTag(builder.AddTag(new StructureTag(StructureRole.LI)));
            using var content = EmissionScope.Open(builder);
            builder.BeginTag(builder.AddTag(new StructureTag(StructureRole.LBody)));
            foreach (DrawnShape shape in texts.GetValueOrDefault(node) ?? [])
            {
                EmitPart(element, shape, drawn => EmitShape(drawn, fillAndLine: false, text: true));
            }

            // A tree deeper than the stack takes is listed flat below that depth.
            if (node.Children.Any(static child => !child.IsHidden) && depth < LayoutPass.MaxDepth)
            {
                using var nested = EmissionScope.Open(builder);
                builder.BeginTag(builder.AddTag(new StructureTag(StructureRole.L)));
                EmitItems(element, node.Children, texts, depth + 1);
            }
        }
    }

    // One shape with its animation and text color.
    private static void EmitPart(ElementContext element, DrawnShape shape, Action<DrawnShape> emit)
    {
        ElementAnimationState? part = element.Page.Animation?.FindPart(element, shape);
        if (AnimatedSceneBuilder.IsHidden(part))
        {
            return;
        }

        using AnimatedSceneBuilder.AnimatedScope animated = AnimatedSceneBuilder.Open(shape.Element, part);
        using ColorModeFilter.TextColorScope textColor = ColorModeFilter.OpenText(element.Builder, AnimatedSceneBuilder.GetText(part?.Colors));
        emit(shape);
    }

    /// <summary>Gets the shapes of a frame; the page keeps them, because a group measures its children apart from drawing them and the layout is costly.</summary>
    /// <param name="element">The frame.</param>
    /// <returns>The shapes.</returns>
    internal static IReadOnlyList<DrawnShape> GetShapes(ElementContext element)
    {
        if (element.Page.Components.SmartArt is not SmartArtSceneBuilder builder)
        {
            return [];
        }

        (Shape, Matrix3x2) key = (element.Shape, element.Transform);
        if (!element.Page.SmartArt.TryGetValue(key, out IReadOnlyList<DrawnShape>? shapes))
        {
            shapes = builder.CreateShapes(element);
            element.Page.SmartArt.Add(key, shapes);
        }

        return shapes;
    }

    /// <summary>Gets whether the diagram is, or as far as is known will be, drawn here and not by a contributor.</summary>
    /// <param name="element">The frame.</param>
    /// <returns><see langword="true"/> when the shapes tell how far the frame reaches.</returns>
    internal static bool IsDrawnBuiltIn(ElementContext element)
    {
        return element.Page.Options.Contributors?.SmartArt is null || element.Page.SmartArt.ContainsKey((element.Shape, element.Transform));
    }

    /// <summary>Gets the shapes of the diagram of a frame at their places on the page, in drawing order; a text with a rectangle of its own is a shape without fill and line. Empty when there is nothing to draw.</summary>
    /// <param name="element">The frame.</param>
    /// <returns>The shapes.</returns>
    internal IReadOnlyList<DrawnShape> CreateShapes(ElementContext element)
    {
        SmartArtDiagram? diagram = element.Shape switch
        {
            SmartArtFrame frame => frame.Diagram,
            UnknownGraphicFrame unknown => unknown.ReadOnlyDiagram,
            _ => null,
        };
        if (diagram is null)
        {
            return [];
        }

        var shapes = new List<DrawnShape>();
        var size = new Size2D(Length.FromPoints(element.Size.Width), Length.FromPoints(element.Size.Height));
        if (SmartArtConverter.CreateBackground(diagram.Background, size) is { } background)
        {
            shapes.Add(new DrawnShape(Place(element, background, element.Ref), true, null) { IsBackground = true });
        }

        SmartArtDrawing? drawing = GetDrawing(element, diagram);
        var sources = SmartArtStyleSources.Of(diagram);
        DiagramScene? scene = drawing?.Shapes.Any(static shape => shape.Properties.Format.Shape3D is not null) == true && SmartArtConverter.GetSharedScene(sources) is { } shared ? new DiagramScene(element, shared) : null;
        foreach (SmartArtDrawingShape source in drawing?.Shapes ?? [])
        {
            SmartArtNode? node = source.Node;
            string reference = SmartArtMarks.GetRef(node)?.ToString() ?? element.Ref;
            TextBody? text = GetText(source, node, element.Page.Options);
            ShapeStyleReference? style = SmartArtConverter.GetStyle(source, diagram, sources);
            bool hasOwnTextBox = source.TextTransform is not null && text is not null;
            if (source.Transform is not null)
            {
                AutoShape shape = CreateShape(source.Transform, source.Properties.Geometry, style, hasOwnTextBox ? null : text);
                shape.Format.CopyStateFrom(source.Properties.Format);
                shapes.Add(new DrawnShape(PlaceInScene(shape), true, node) { ModelId = source.ModelId });
            }

            if (hasOwnTextBox)
            {
                shapes.Add(new DrawnShape(PlaceInScene(CreateShape(SmartArtConverter.GetTextPlace(source), null, style?.Copy(), text)), false, node) { ModelId = source.ModelId });
            }

            // The shapes of a diagram stand in one scene, but for those whose presentation point says that they do not (FR-SMA-114).
            ElementContext PlaceInScene(AutoShape shape)
            {
                if (diagram.Data.FindPoint(source.ModelId) is { PropertySet.Coherent3DOff: true } point)
                {
                    shape.Format.Scene3D ??= SmartArtSceneResolver.Resolve(sources.QuickStyle, sources.GetQuickStyleLabel(point.PropertySet.StyleLabel), point).Scene;
                    return Place(element, shape, reference, hasOwnCamera: true);
                }

                // The lights of a drawing that names its own come first; the camera is always the shared one.
                if (scene is not null && shape.FormatOrNull?.Shape3D is not null)
                {
                    shape.Format.Scene3D ??= scene.Scene;
                }

                return Place(element, shape, reference, scene: scene, z: source.Properties.Format.Shape3D?.Z);
            }
        }

        return shapes;
    }

    private SmartArtDrawing? GetDrawing(ElementContext element, SmartArtDiagram diagram)
    {
        // Reading the drawing can tell that there is none.
        SmartArtDrawing? cached = diagram.Drawing;
        if ((cached is not null && diagram.DrawingState == SmartArtDrawingState.Fresh) || element.Shape is not SmartArtFrame frame)
        {
            return cached;
        }

        PageBuildState page = element.Page;
        SmartArtLayoutResult result = _createService(page.Snapshot.Fonts).Layout(frame, new SmartArtLayoutRequest(ProduceDrawing: true, ReportFit: false), page.CancellationToken);
        foreach (Diagnostic diagnostic in result.Diagnostics)
        {
            if (diagnostic.Code == DiagnosticDescriptors.LayoutDefinitionCouldNotBeEvaluated.Code)
            {
                page.ReportOnce(DiagnosticDescriptors.LayoutDefinitionCouldNotBeEvaluated, "smartArt:" + element.Ref, element.Ref);
            }
            else
            {
                page.Snapshot.Reporter.Report(diagnostic);
            }
        }

        return SmartArtDiagram.IsFailure(result) ? cached : result.Drawing;
    }

    // What the text of a drawing shape shows: never the prompt of an empty node, unless the options ask for it.
    private static TextBody? GetText(SmartArtDrawingShape source, SmartArtNode? node, RenderOptions options)
    {
        if (source.Text is not { } text || node?.Point is not { PropertySet.PlaceholderText: { Length: > 0 } prompt } point || !IsEmpty(point.TextBody))
        {
            return source.Text?.Clone();
        }

        bool isPrompt = text.GetPlainText() is var shown && (shown.Length == 0 || shown == prompt);
        if (!isPrompt)
        {
            return text.Clone();
        }

        if (!options.ShowPlaceholderPrompts)
        {
            return null;
        }

        TextBody copy = text.Clone();
        if (IsEmpty(copy))
        {
            Paragraph paragraph = copy.Paragraphs[0];
            RunProperties size = paragraph.EndProperties;
            paragraph.AppendRun(prompt).Properties.Size = size.Size;
        }

        return copy;
    }

    private static bool IsEmpty(TextBody? text)
    {
        return text is null || text.GetPlainText().Length == 0;
    }

    private static ElementContext Place(ElementContext element, AutoShape shape, string reference, bool hasOwnCamera = false, DiagramScene? scene = null, Length? z = null)
    {
        shape.AttachTo(element.Shape);
        Matrix3x2 own = element.Page.Components.Transforms.GetShapeTransform(shape, out SizeF size);
        return scene is not null
            ? new ElementContext(element.Page, shape, reference, own * element.Transform, size, scene, z)
            : new ElementContext(element.Page, shape, reference, own * element.Transform, size, hasOwnCamera);
    }

    // A shape for the time of the drawing: it has the values of the drawing shape and, attached to the frame, the theme of its page.
    private static AutoShape CreateShape(DeclaredTransform transform, ShapeGeometry? geometry, ShapeStyleReference? style, TextBody? text)
    {
        var shape = new AutoShape
        {
            DeclaredTransform = transform,
            DeclaredGeometry = geometry ?? new PresetGeometry(PresetShape.Rectangle, []),
            Style = style,
        };
        if (text is not null)
        {
            ((ITextBodyOwner)shape).SetTextBody(text);
        }

        return shape;
    }

    // As ElementEmitter draws a shape: the text above the fill and the line.
    private static void EmitShape(DrawnShape drawn, bool fillAndLine, bool text, Dictionary<DrawnShape, int>? order = null)
    {
        ElementContext element = drawn.Element;
        SceneComponents components = element.Page.Components;
        using ColorModeFilter.ColorModeScope colors = ColorModeFilter.OpenShape(element);
        using var view = EmissionScope.Open(element.Builder);
        if (element.Projection is { } projection)
        {
            element.Builder.PushTransform(projection);
        }

        using var layer = EmissionScope.Open(element.Builder);
        if (fillAndLine && drawn.FillAndLine)
        {
            components.Effects?.Open(element);
            using var front = EmissionScope.Open(element.Builder);
            var threeD = ThreeDEmitter.Open(element);
            Run(components.Fill, element);
            Run(components.Line, element);
            threeD?.Finish(front);
        }

        if (!text || element.TextBody is not { } body || !PlaceholderFilter.HasContent(body))
        {
            return;
        }

        using var tag = EmissionScope.Open(element.Builder);
        if (order is not null)
        {
            element.Builder.BeginTag(element.Builder.AddTag(new StructureTag(
                StructureRole.P, readingOrder: order[drawn])));
        }

        Run(components.Text, element);
    }

    private static void Run(IElementPart? part, ElementContext element)
    {
        using var scope = EmissionScope.Open(element.Builder);
        part?.Emit(element);
    }

    // The place of each shape in reading order: by node, and in drawing order for the shapes of one node and for those of none, which come last. Every shape has an index of its own, as siblings must (FR-DLS-104).
    private static Dictionary<DrawnShape, int> GetTextOrder(IReadOnlyList<DrawnShape> shapes, SmartArtDiagram diagram)
    {
        Dictionary<SmartArtNode, int> nodes = GetNodeOrder(diagram);
        var order = new Dictionary<DrawnShape, int>(ReferenceEqualityComparer.Instance);
        foreach (DrawnShape shape in shapes.OrderBy(shape => shape.Node is { } node && nodes.TryGetValue(node, out int position) ? position : int.MaxValue))
        {
            order.Add(shape, order.Count);
        }

        return order;
    }

    // The nodes in pre-order, which is the order to read them in; the z-order of the shapes is another one.
    private static Dictionary<SmartArtNode, int> GetNodeOrder(SmartArtDiagram diagram)
    {
        var order = new Dictionary<SmartArtNode, int>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<SmartArtNode>(diagram.Nodes.Reverse());
        while (pending.TryPop(out SmartArtNode? node))
        {
            order.Add(node, order.Count);
            foreach (SmartArtNode child in node.Children.Reverse())
            {
                pending.Push(child);
            }
        }

        return order;
    }
}

/// <summary>A shape of a diagram on its page.</summary>
/// <param name="Element">The shape with its place.</param>
/// <param name="FillAndLine">Whether it is more than a text.</param>
/// <param name="Node">The node that it shows, or <see langword="null"/>.</param>
internal sealed record DrawnShape(ElementContext Element, bool FillAndLine, SmartArtNode? Node)
{
    /// <summary>Gets a value indicating whether it is the background of the diagram.</summary>
    internal bool IsBackground { get; init; }

    /// <summary>Gets the ID of the shape in the drawing of the diagram, or <see langword="null"/>.</summary>
    internal string? ModelId { get; init; }
}

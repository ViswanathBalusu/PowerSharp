// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Diagnostics;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Draws one shape that is not a group: the marker of the element, its structure tag, the layer of its effects, its parts from fill to line,
/// and its links (spec 24 sections 3.2 and 6.20).
/// </summary>
internal sealed class ElementEmitter
{
    private readonly SceneComponents _components;
    private readonly Slot[][] _parts;

    internal ElementEmitter(SceneComponents components)
    {
        _components = components;
        _parts = [.. Enum.GetValues<ShapeKind>().Select(PartsOf)];
    }

    /// <summary>Draws a shape. Failures are reported and leave the builder ready for the next shape (FR-SCN-512).</summary>
    internal void Emit(Shape shape, PageBuildState page)
    {
        Emit(new ElementContext(page, shape));
    }

    /// <summary>Draws a shape that can have another look than its own.</summary>
    internal void Emit(ElementContext element)
    {
        PageBuildState page = element.Page;
        try
        {
            EmitMarked(element);

            // The table stands beside the figure, not in it.
            ChartHiddenDataTable.Emit(element);
        }
        catch (Exception exception) when (page.IsDrawingFailure(exception))
        {
            page.ReportOnce(DiagnosticDescriptors.ElementEmissionFailed, element.Ref, element.Ref);
        }
    }

    /// <summary>Draws a shape that is a part of another element, with a marker but without a structure element, links and metrics. Failures are reported.</summary>
    internal void EmitPart(ElementContext element)
    {
        PageBuildState page = element.Page;
        try
        {
            using var scope = EmissionScope.OpenElement(page.Builder, element.Ref);
            using ColorModeFilter.ColorModeScope colors = ColorModeFilter.OpenShape(element);
            EmitParts(element, static _ => true);
        }
        catch (Exception exception) when (page.IsDrawingFailure(exception))
        {
            page.ReportOnce(DiagnosticDescriptors.ElementEmissionFailed, element.Ref, element.Ref);
        }
    }

    private void EmitMarked(ElementContext element)
    {
        PageBuildState page = element.Page;
        int firstPart = page.SubElements.Count;
        int firstText = page.Texts.Count;
        using var scope = EmissionScope.OpenElement(page.Builder, element.Ref);
        using ColorModeFilter.ColorModeScope colors = ColorModeFilter.OpenShape(element);
        _components.Structure?.Open(element);
        TargetAnimationState? state = page.Animation?.Find(element.Shape);
        using AnimatedSceneBuilder.AnimatedScope animated = AnimatedSceneBuilder.OpenShape(element);
        using ColorModeFilter.TextColorScope textColor = ColorModeFilter.OpenText(page.Builder, AnimatedSceneBuilder.GetText(state?.Colors));
        page.Animation?.ReportModelEffects(element, state);
        if (state?.Background is { IsStatic: false } background)
        {
            EmitApart(element, background);
        }
        else if (ProjectiveIslandWarp.TryDraw(element, static (content, emitter) => emitter.EmitParts(content, static _ => true), this))
        {
            element.IsTextInvisible = true;
            EmitText(element);
            element.IsTextInvisible = false;
        }
        else
        {
            EmitParts(element, static _ => true);
        }

        if (_components.Links is { } links)
        {
            RunInView(links, element);
        }

        page.Elements.Add(element, firstPart, firstText);
    }

    // The shape without its text has a state of its own (RR-ANI-008).
    private void EmitApart(ElementContext element, BackgroundAnimationState background)
    {
        if (!AnimatedSceneBuilder.IsHidden(background))
        {
            using AnimatedSceneBuilder.AnimatedScope animated = AnimatedSceneBuilder.Open(element, background);
            EmitParts(element, static slot => !slot.IsText);
        }

        EmitText(element);
    }

    private void EmitText(ElementContext element)
    {
        foreach (Slot slot in _parts[(int)element.Shape.Kind].Where(static slot => slot.IsText && slot.Part is not null))
        {
            RunInView(slot.Part!, element);
        }
    }

    // Links and text that is drawn apart are where the camera of the shape shows them.
    private static void RunInView(IElementPart part, ElementContext element)
    {
        using var view = EmissionScope.Open(element.Builder);
        OpenView(element);
        Run(part, element);
    }

    private static void OpenView(ElementContext element)
    {
        if (element.Projection is { } projection)
        {
            element.Builder.PushTransform(projection);
        }
    }

    private void EmitParts(ElementContext element, Func<Slot, bool> isDrawn)
    {
        using var view = EmissionScope.Open(element.Builder);
        OpenView(element);
        using var layer = EmissionScope.Open(element.Builder);
        _components.Effects?.Open(element);
        using var shape = EmissionScope.Open(element.Builder);
        _components.Effects?.OpenShape(element);
        using var front = EmissionScope.Open(element.Builder);
        var threeD = ThreeDEmitter.Open(element);
        bool isIncomplete = false;
        foreach (Slot slot in _parts[(int)element.Shape.Kind].Where(isDrawn))
        {
            if (slot.IsText)
            {
                threeD?.Finish(front);
                threeD = null;
                shape.Dispose();
            }

            if (slot.Part is null)
            {
                if (slot.IsNeededBy(element))
                {
                    element.Page.ReportFallback(slot.Name, slot.Name, element.Ref);
                    isIncomplete = true;
                }
            }
            else if (!slot.IsContributor)
            {
                using var artifact = EmissionScope.Open(element.Builder);
                if (element.Structure == ElementStructure.Blocks && slot.Decorates?.Invoke(element) == true)
                {
                    element.Builder.BeginArtifact(ArtifactKind.Layout);
                }

                Run(slot.Part, element);
            }
            else if (!TryRunContributor(slot, element))
            {
                isIncomplete = true;
            }
        }

        threeD?.Finish(front);
        if (isIncomplete)
        {
            MissingPartBox.Emit(element);
        }
    }

    private static void Run(IElementPart part, ElementContext element)
    {
        element.Page.Work.CountEmitterCall();
        using var scope = EmissionScope.Open(element.Builder);
        part.Emit(element);
        scope.AssertBalanced();
    }

    private static bool TryRunContributor(Slot slot, ElementContext element)
    {
        try
        {
            Run(slot.Part!, element);
            return true;
        }
        catch (Exception exception) when (element.Page.IsDrawingFailure(exception))
        {
            element.Page.ReportFallback(slot.Name, slot.Name + " " + element.Ref, element.Ref, exception);
            return false;
        }
    }

    // The order of the slots is the drawing order: text is drawn above the fill and the outline, as measured in PowerPoint (FR-SCN-108).
    private Slot[] PartsOf(ShapeKind kind)
    {
        Slot fill = new("fill", _components.Fill);
        Slot line = new("line", _components.Line);
        return kind switch
        {
            ShapeKind.AutoShape or ShapeKind.TextBox => [fill with { Decorates = HasFill }, new("slide image", _components.SlideImage, SlideImageEmitter.IsSlideImage), line with { Decorates = HasLine }, new("text", _components.Text, HasText) { IsText = true }],
            ShapeKind.Connector => [line],
            ShapeKind.Picture => [fill, new("picture", _components.Picture), line],
            ShapeKind.Audio or ShapeKind.Video or ShapeKind.CameraFeed => [fill, new("media", _components.Media), line],
            ShapeKind.Table => [FrameOr("table", _components.Table, isContributor: true)],
            ShapeKind.Chart => [FrameOr("chart", _components.Chart, isContributor: true)],
            ShapeKind.SmartArt => [FrameOr("SmartArt", _components.SmartArt, isContributor: true)],
            ShapeKind.OleObject => [FrameOr("OLE object", _components.OleObject)],
            ShapeKind.SlideZoom or ShapeKind.SectionZoom or ShapeKind.SummaryZoom => [FrameOr("zoom", _components.Zoom)],
            ShapeKind.Model3D => [FrameOr("3D model", _components.Model3D, isContributor: true)],
            ShapeKind.UnknownGraphicFrame => [FrameOr("unknown content", _components.Unknown)],
            ShapeKind.Ink or ShapeKind.InkActions => [new("ink", _components.Ink, IsContributor: true)],
            ShapeKind.LegacyDiagram => [new("legacy diagram", _components.LegacyDiagram)],
            ShapeKind.UnknownContentPart => [new("unknown content", _components.Unknown ?? ContentPartFallback.Instance)],

            // ShapeTreeWalker takes groups apart.
            ShapeKind.Group => [],
            _ => [new("unknown content", _components.Unknown)],
        };
    }

    // A part that is registered for one kind of frame replaces the dispatcher for it.
    private Slot Frame(string name, IElementPart? own, bool isContributor)
    {
        return own is null && _components.Frames is { } frames ? new Slot(name, frames) : new Slot(name, own, IsContributor: isContributor);
    }

    // The dispatcher takes the built-in part of the kind itself.
    private Slot FrameOr(string name, IElementPart? builtIn, bool isContributor = false)
    {
        return _components.Frames is { } frames ? new Slot(name, frames) : new Slot(name, builtIn, IsContributor: isContributor);
    }

    private static bool HasFill(ElementContext element)
    {
        return element.Format.Fill.Value is not NoFill;
    }

    private static bool HasLine(ElementContext element)
    {
        return element.Format.Line.IsVisible;
    }

    private static bool HasText(ElementContext element)
    {
        return element.TextBody is { } body && PlaceholderFilter.HasContent(body);
    }

    private sealed record Slot(string Name, IElementPart? Part, Func<ElementContext, bool>? Needed = null, bool IsContributor = false)
    {
        /// <summary>Gets what tells whether the part draws something around the text of a shape, which is no part of the structure when the paragraphs are.</summary>
        internal Func<ElementContext, bool>? Decorates { get; init; }

        /// <summary>Gets a value indicating whether the part draws the text of a shape, which has fewer effects than the rest.</summary>
        internal bool IsText { get; init; }

        internal bool IsNeededBy(ElementContext element)
        {
            return Needed?.Invoke(element) ?? true;
        }
    }
}

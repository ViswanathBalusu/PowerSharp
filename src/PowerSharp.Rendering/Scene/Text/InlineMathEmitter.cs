// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PowerSharp.Equations;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Equations;
using PowerSharp.Rendering.Equations.Layout;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene;

/// <summary>Draws the equations of a line of text through the math renderer of the session (chapter 19 section 7.2, RR-MTH-001).</summary>
internal static class InlineMathEmitter
{
    private const string ContributorName = "math";

    /// <summary>
    /// Draws the <c>mc:Fallback</c> picture of a shape in place of its text when the session has no renderer for one of its equations (FR-SCN-148). The picture
    /// shows the whole text, so nothing else of the text is drawn with it.
    /// </summary>
    /// <returns><see langword="false"/> when the text is to be drawn: every equation has a renderer, or the shape has no such picture.</returns>
    internal static bool TryDrawFallback(ElementContext element, TextBody body)
    {
        IInlineMathRenderer? renderer = element.Page.Options.Contributors.Math;
        if (renderer is MathInlineRenderer || element.Shape.AlternateContent is null)
        {
            return false;
        }

        if (!body.Paragraphs.SelectMany(static paragraph => paragraph.Items).OfType<MathItem>().Any(item => !CanRender(element, renderer, item)) || !FrameFallbackChain.TryDraw(element, body))
        {
            return false;
        }

        ContributorIsolation.Report(element, ContributorName, exception: null);
        return true;
    }

    /// <summary>Draws the picture for equations whose renderer failed, when the text consists of nothing else.</summary>
    internal static void FinishText(ElementContext element, TextBody body)
    {
        if (element.HasMissingEquation && body.Paragraphs.SelectMany(static paragraph => paragraph.Items).All(static item => item is MathItem or LineBreak || (item is Run run && string.IsNullOrWhiteSpace(run.Text))))
        {
            // The equations have their structure elements already.
            using var artifact = EmissionScope.Open(element.Builder);
            if (element.Structure == ElementStructure.Blocks)
            {
                element.Builder.BeginArtifact(ArtifactKind.Layout);
            }

            _ = FrameFallbackChain.TryDraw(element);
        }
    }

    // What throws here throws again when it is to draw, and is reported then.
    private static bool CanRender(ElementContext element, IInlineMathRenderer? renderer, MathItem item)
    {
        try
        {
            return renderer?.CanRender(item.Content) == true;
        }
        catch (Exception exception) when (element.Page.IsDrawingFailure(exception))
        {
            return false;
        }
    }

    /// <summary>Draws an inline object when it is an equation.</summary>
    /// <param name="placed">The object at its place.</param>
    /// <param name="line">The line it stands in.</param>
    internal static void Emit(PositionedInlineObject placed, in TextLineFrame line)
    {
        ElementContext element = line.Element;
        PageBuildState page = element.Page;
        InlineObjectSource source = page.TextInputs.ObjectSources[placed.ObjectId];
        if (source.Item is not MathItem item || !(placed.Scale > 0))
        {
            return;
        }

        if (page.Options.Contributors.Math is not { } renderer)
        {
            ContributorIsolation.Report(element, ContributorName, exception: null);
            return;
        }

        MathLayoutBox box = page.MathLayouts.Layout(item, (float)source.Surrounding.Size.ToPoints(), source.AvailableWidthPt);
        Matrix3x2 local = Matrix3x2.CreateScale(placed.Scale) * Matrix3x2.CreateTranslation(placed.Bounds.X, placed.BaselinePt);
        var frame = new TextLineFrame(
            element,
            local * line.ToPage,
            new RectangleF((line.Box.X - placed.Bounds.X) / placed.Scale, (line.Box.Y - placed.BaselinePt) / placed.Scale, line.Box.Width / placed.Scale, line.Box.Height / placed.Scale))
        {
            Baseline = (line.Baseline - placed.BaselinePt) / placed.Scale,
        };

        // Runs mostly share a few sets of properties, or have none.
        var resolved = new Dictionary<RunProperties, TextPaintSource>(ReferenceEqualityComparer.Instance);
        var surrounding = new TextPaintSource(source.Surrounding);
        TextPaintSource Resolve(RunProperties? declared)
        {
            if (declared is null)
            {
                return surrounding;
            }

            if (!resolved.TryGetValue(declared, out TextPaintSource known))
            {
                known = new TextPaintSource(RunChains.Resolve(TextQuery.Of(item.Paragraph, declared)));
                resolved.Add(declared, known);
            }

            return known;
        }

        bool tagged = MathStructureTags.Begin(element, item, renderer, PathTransform.Transform(LinkRegionEmitter.GetPath([placed.Bounds]), line.ToPage).Bounds);
        using (element.Builder.Transform(local))
        {
            element.HasMissingEquation |= !SceneContext.Render(element, renderer, item, new MathSceneInput(box, frame, placed, source.Style, Resolve));
        }

        if (tagged)
        {
            element.Builder.EndTag();
        }
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Equations;
using PowerSharp.Graphics.Building;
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
    /// <summary>Draws an inline object when it is an equation.</summary>
    /// <param name="placed">The object at its place.</param>
    /// <param name="line">The line it stands in.</param>
    internal static void Emit(PositionedInlineObject placed, in TextLineFrame line)
    {
        ElementContext element = line.Element;
        PageBuildState page = element.Page;
        InlineObjectSource source = page.TextInputs.ObjectSources[placed.ObjectId];
        if (source.Item is not MathItem item || page.Options.Contributors.Math is not { } renderer || !(placed.Scale > 0))
        {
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

        bool tagged = MathStructureTags.Begin(element, item, PathTransform.Transform(LinkRegionEmitter.GetPath([placed.Bounds]), line.ToPage).Bounds);
        using (element.Builder.Transform(local))
        {
            SceneContext.Render(element, renderer, item, new MathSceneInput(box, frame, placed, source.Style, Resolve));
        }

        if (tagged)
        {
            element.Builder.EndTag();
        }
    }
}

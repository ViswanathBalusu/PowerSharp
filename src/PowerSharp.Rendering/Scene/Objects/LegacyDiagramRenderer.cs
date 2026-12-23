// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using PowerSharp.Diagnostics;
using PowerSharp.Objects;
using PowerSharp.Shapes;

using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Scene;

// Legacy diagrams (spec 15 RR-MED-006, FR-MED-154): the group that their conversion gives, computed once for a render session, or nothing and PS1507.
internal sealed class LegacyDiagramRenderer : IElementPart
{
    private static readonly ConditionalWeakTable<SessionSnapshot, ConcurrentDictionary<LegacyDiagramFrame, (GroupShape? Group, bool IsIncomplete)>> s_sessions = [];

    public void Emit(ElementContext element)
    {
        if (element.Shape is not LegacyDiagramFrame diagram)
        {
            return;
        }

        (GroupShape? group, bool isIncomplete) = Convert(element.Page, diagram);
        if (group is null || isIncomplete)
        {
            element.Page.ReportOnce(PowerSharp.Diagnostics.DiagnosticDescriptors.LegacyDiagramCouldNotBeConverted, element.Ref, element.Ref);
        }

        if (group is not null)
        {
            Draw(element, group.Shapes, 0);
        }
    }

    internal static (GroupShape? Group, bool IsIncomplete) Convert(PageBuildState page, LegacyDiagramFrame diagram)
    {
        return s_sessions.GetValue(page.Snapshot, static _ => new(ReferenceEqualityComparer.Instance))
            .GetOrAdd(diagram, static frame => frame.BuildPreviewGroup());
    }

    private static void Draw(ElementContext frame, ShapeCollection shapes, int depth)
    {
        PageBuildState page = frame.Page;
        foreach (Shape shape in shapes)
        {
            page.CancellationToken.ThrowIfCancellationRequested();
            if (shape.IsHidden)
            {
                continue;
            }

            if (shape is GroupShape group)
            {
                if (depth < page.Options.Limits.MaxGroupDepth)
                {
                    Draw(frame, group.Shapes, depth + 1);
                }

                continue;
            }

            Matrix3x2 transform = page.Components.Transforms.GetShapeTransform(shape, out SizeF size);
            var element = new ElementContext(page, shape, frame.Ref, transform, size);
            SceneComponents components = page.Components;
            using var layer = EmissionScope.Open(page.Builder);
            components.Effects?.Open(element);
            Run(components.Fill, element);
            Run(components.Line, element);
            if (element.TextBody is { } body && PlaceholderFilter.HasContent(body))
            {
                Run(components.Text, element);
            }
        }
    }

    private static void Run(IElementPart? part, ElementContext element)
    {
        using var scope = EmissionScope.Open(element.Builder);
        part?.Emit(element);
    }
}

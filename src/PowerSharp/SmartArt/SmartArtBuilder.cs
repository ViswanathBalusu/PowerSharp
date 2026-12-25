// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.SmartArt;

/// <summary>Builds a new diagram in its frame (spec 18 section 6.11).</summary>
internal static class SmartArtBuilder
{
    private const string Prompt = "[Text]";

    internal static SmartArtFrame Create(
        ShapeCollection shapes,
        Rect2D bounds,
        LayoutDefinition layout,
        QuickStyleDefinition quickStyle,
        ColorsDefinition colors,
        SmartArtLibrary library,
        SmartArtCreateOptions options,
        Action<SmartArtFrame>? attach = null)
    {
        _ = TransformValidation.CheckOffset(bounds.Location, nameof(bounds));
        _ = TransformValidation.CheckExtent(bounds.Size, nameof(bounds));
        Presentation presentation = shapes.OwningPresentation
            ?? throw new InvalidOperationException("Diagrams are added to a presentation, which this collection is not in.");

        // Everything that can be wrong is found before anything is added.
        var frame = new SmartArtFrame();
        SmartArtDiagram diagram = frame.Diagram;
        IReadOnlyList<SmartArtNodeSpec> nodes = options.Nodes ?? DefaultNodes(library, layout);
        CheckNodes(nodes, diagram.Limits.MaxSmartArtNodes);
        frame.DeclaredTransform = new DeclaredTransform(bounds.Location, bounds.Size, null, null, null);

        if (attach is null)
        {
            shapes.AddNewFrame(frame);
        }
        else
        {
            attach(frame);
        }

        using (ChangeBatch.Begin(frame))
        {
            diagram.Definitions = new SmartArtDefinitions(() => layout, () => quickStyle, () => colors);
            SmartArtDataModel data = diagram.Data;
            var document = new SmartArtPoint(ModelIdAllocator.Allocate(presentation.Ids, data), PointType.Document)
            {
                PropertySet = new PointPropertySet
                {
                    LayoutTypeId = layout.UniqueId,
                    LayoutCategoryId = CategoryOf(layout.Categories),
                    QuickStyleTypeId = quickStyle.UniqueId,
                    QuickStyleCategoryId = CategoryOf(quickStyle.Categories),
                    ColorsTypeId = colors.UniqueId,
                    ColorsCategoryId = CategoryOf(colors.Categories),
                },
                ShapeProperties = new SmartArtShapeProperties(),
            };
            document.SetTextBody(NodeFactory.CreateText(null));
            data.PointList.Items.AttachLast(document);
            diagram.SetNodes(nodes);
            foreach (SmartArtNode node in diagram.GetAllNodes())
            {
                if (node.Point.TextBody is not { } body || AgentText.GetText(body).Length == 0)
                {
                    (node.Point.PropertySet ??= new PointPropertySet()).PlaceholderText = Prompt;
                }
            }

            _ = diagram.RebuildPresentation();
            if (options.Reversed)
            {
                diagram.SetReversed(true);
            }

            // PowerPoint names inserted diagrams after their shape ID.
            frame.Name = "Diagram " + (frame.Id - 1).ToString(CultureInfo.InvariantCulture);
        }

        return frame;
    }

    internal static string? CategoryOf(IReadOnlyList<DefinitionCategory> categories)
    {
        return categories.Count > 0 ? categories[0].Type : null;
    }

    private static SmartArtNodeSpec[] DefaultNodes(SmartArtLibrary library, LayoutDefinition layout)
    {
        SmartArtLayoutInfo? info = library.Layouts.FirstOrDefault(entry => string.Equals(entry.UniqueId, layout.UniqueId, StringComparison.Ordinal));
        var nodes = new SmartArtNodeSpec[info?.DefaultNodeCount ?? 1];
        Array.Fill(nodes, new SmartArtNodeSpec(null));
        return nodes;
    }

    private static void CheckNodes(IReadOnlyList<SmartArtNodeSpec> nodes, long limit)
    {
        long count = 0;
        var pending = new Stack<IReadOnlyList<SmartArtNodeSpec>>();
        pending.Push(nodes);
        while (pending.TryPop(out IReadOnlyList<SmartArtNodeSpec>? level))
        {
            foreach (SmartArtNodeSpec? spec in level)
            {
                if (spec is null)
                {
                    throw new ArgumentException("A node must not be null.", nameof(nodes));
                }

                if (spec.Key is not null)
                {
                    throw new ArgumentException("A new diagram has no node with the key " + spec.Key + ".", nameof(nodes));
                }

                // Also the end of a list that holds itself.
                if (++count > limit)
                {
                    throw new ArgumentException(FormattableString.Invariant($"A diagram can have at most {limit} nodes."), nameof(nodes));
                }

                _ = NodeFactory.CreateText(spec.Text);
                if (spec.Children is { Count: > 0 } children)
                {
                    pending.Push(children);
                }
            }
        }
    }
}

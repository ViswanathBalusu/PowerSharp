// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.RichText;

namespace PowerSharp.SmartArt;

/// <summary>Creates nodes with the connection and the transition points that belong to them (spec 18 section 6.2).</summary>
internal static class NodeFactory
{
    /// <summary>Creates a node below a parent.</summary>
    /// <param name="diagram">The diagram.</param>
    /// <param name="parent">The parent, which is in the node tree of the diagram.</param>
    /// <param name="position">The position among the children.</param>
    /// <param name="text">The text, or <see langword="null"/> for none.</param>
    /// <returns>The node.</returns>
    /// <exception cref="ArgumentException"><paramref name="text"/> holds a character that XML 1.0 does not allow.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="position"/> is negative or greater than the number of children.</exception>
    /// <exception cref="InvalidOperationException">The diagram is not part of a presentation.</exception>
    public static SmartArtNode Insert(SmartArtDiagram diagram, SmartArtNode parent, int position, string? text)
    {
        ArgumentNullException.ThrowIfNull(diagram);
        ArgumentNullException.ThrowIfNull(parent);
        IReadOnlyList<SmartArtNode> siblings = parent.Children;
        if (position < 0 || position > siblings.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(position), position, FormattableString.Invariant($"The position must be from 0 to {siblings.Count}, the number of children."));
        }

        Presentation presentation = diagram.Presentation
            ?? throw new InvalidOperationException("The diagram is not part of a presentation, which gives new nodes their IDs. Add its frame to a slide first.");
        SmartArtDataModel data = diagram.Data;

        // The body is filled while it is on its own, so that a bad text changes nothing.
        var content = new TextBody();
        if (text is not null)
        {
            content.SetText(text);
        }

        HashSet<SmartArtInvariant>? broken = null;
        SmartArtInvariants.BeforeEdit(diagram, ref broken);
        SmartArtNode created;
        using (ChangeBatch.Begin(diagram))
        {
            string nodeId = ModelIdAllocator.Allocate(presentation.Ids, data);
            string connectionId = ModelIdAllocator.Allocate(presentation.Ids, data);
            SmartArtPoint parentTransition = CreateTransition(PointType.ParentTransition, connectionId, presentation.Ids, presentation.TextOptions.DefaultLanguage, data);
            SmartArtPoint siblingTransition = CreateTransition(PointType.SiblingTransition, connectionId, presentation.Ids, presentation.TextOptions.DefaultLanguage, data);
            var node = new SmartArtPoint(nodeId, PointType.Node) { PropertySet = new PointPropertySet(), ShapeProperties = new SmartArtShapeProperties() };
            node.SetTextBody(content);
            var connection = new SmartArtConnection(connectionId, ConnectionType.ParentOf, parent.ModelId, nodeId, (uint)position)
            {
                ParentTransitionId = parentTransition.ModelId,
                SiblingTransitionId = siblingTransition.ModelId,
            };

            for (int i = 0; i < siblings.Count; i++)
            {
                data.Tree.Find(siblings[i])!.Connection!.SourceOrder = (uint)(i < position ? i : i + 1);
            }

            data.PointList.Items.AttachLast(node);
            data.PointList.Items.AttachLast(parentTransition);
            data.PointList.Items.AttachLast(siblingTransition);
            data.ConnectionList.Items.AttachLast(connection);
            diagram.MarkStale(SmartArtStaleReason.NodeTree);
            created = node.Node;
        }

        SmartArtInvariants.AfterEdit(diagram, broken);
        return created;
    }

    internal static SmartArtPoint CreateTransition(PointType type, string connectionId, DeterministicIds ids, string? language, SmartArtDataModel data)
    {
        return CreateTransition(type, connectionId, ModelIdAllocator.Allocate(ids, data), language);
    }

    internal static SmartArtPoint CreateTransition(PointType type, string connectionId, string modelId, string? language)
    {
        var text = new TextBody();
        text.Paragraphs[0].EndProperties.Language = language;
        var point = new SmartArtPoint(modelId, type)
        {
            ConnectionId = connectionId,
            PropertySet = new PointPropertySet(),
            ShapeProperties = new SmartArtShapeProperties(),
        };
        point.SetTextBody(text);
        return point;
    }
}

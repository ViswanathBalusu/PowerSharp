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
        TextBody content = CreateText(text);
        HashSet<SmartArtInvariant>? broken = null;
        SmartArtInvariants.BeforeEdit(diagram, ref broken);
        SmartArtNode created;
        using (ChangeBatch.Begin(diagram))
        {
            for (int i = 0; i < siblings.Count; i++)
            {
                data.Tree.Find(siblings[i])!.Connection!.SourceOrder = (uint)(i < position ? i : i + 1);
            }

            SmartArtPoint node = Append(data, presentation, () => ModelIdAllocator.Allocate(presentation.Ids, data), parent.ModelId, (uint)position, PointType.Node, content);
            diagram.MarkStale(SmartArtStaleReason.NodeTree);
            created = node.Node;
        }

        SmartArtInvariants.AfterEdit(diagram, broken);
        return created;
    }

    internal static TextBody CreateText(string? text)
    {
        var content = new TextBody();
        if (text is not null)
        {
            content.SetText(text);
        }

        return content;
    }

    // Adds a node with its connection and its transition points. The caller numbers the siblings.
    internal static SmartArtPoint Append(SmartArtDataModel data, Presentation presentation, Func<string> allocate, string parentId, uint order, PointType type, TextBody content)
    {
        string nodeId = allocate();
        string connectionId = allocate();
        SmartArtPoint parentTransition = CreateTransition(PointType.ParentTransition, connectionId, allocate(), presentation.TextOptions.DefaultLanguage);
        SmartArtPoint siblingTransition = CreateTransition(PointType.SiblingTransition, connectionId, allocate(), presentation.TextOptions.DefaultLanguage);
        var node = new SmartArtPoint(nodeId, type) { PropertySet = new PointPropertySet(), ShapeProperties = new SmartArtShapeProperties() };
        node.SetTextBody(content);
        data.PointList.Items.AttachLast(node);
        data.PointList.Items.AttachLast(parentTransition);
        data.PointList.Items.AttachLast(siblingTransition);
        data.ConnectionList.Items.AttachLast(new SmartArtConnection(connectionId, ConnectionType.ParentOf, parentId, nodeId, order)
        {
            ParentTransitionId = parentTransition.ModelId,
            SiblingTransitionId = siblingTransition.ModelId,
        });
        return node;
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

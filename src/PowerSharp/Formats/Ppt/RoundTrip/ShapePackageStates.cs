// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Ppt.RoundTrip;

/// <summary>
/// Knows what a load made of the DrawingML packages of the binary shapes: which shapes come from their package and have not been touched since, and which packages were refused because the
/// binary shape says something else. A save writes the package of the former as it was read and leaves out the one of the latter, without reading either again (FR-PPT-290, FR-PPT-291).
/// </summary>
/// <remarks>
/// <para>
/// It listens to the change feed of the presentation, as <see cref="Pptx.SourcePartTracker"/> does for the parts of a PPTX package. An edit counts for the shape that holds the node
/// that changed. A shape that is taken out of the presentation counts as changed at once, because edits of a detached shape are not reported. A change of the presentation itself that
/// names no node counts for every shape. An edit that is undone still counts: the save then compares.
/// </para>
/// <para>A shape that is in neither group, such as a copy, is compared with its package. It belongs to one presentation and one thread, like the presentation.</para>
/// </remarks>
internal sealed class ShapePackageStates
{
    private readonly HashSet<ModelNode> _shapes = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<ModelNode> _refused = new(ReferenceEqualityComparer.Instance);

    /// <summary>Notes, while the presentation is loaded, that a shape is what its package describes.</summary>
    /// <param name="shape">The shape.</param>
    internal void Accept(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        _ = _shapes.Add(shape);
    }

    /// <summary>Notes, while the presentation is loaded, that the package of a shape describes another one.</summary>
    /// <param name="shape">The shape, which comes from the binary properties.</param>
    internal void Refuse(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        _ = _refused.Add(shape);
    }

    /// <summary>Notes, while the presentation is loaded, that a part of a shape does not come from its package after all.</summary>
    /// <param name="shape">The shape.</param>
    internal void Doubt(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        _ = _shapes.Remove(shape);
    }

    /// <summary>Starts to listen, when the load has made its last change.</summary>
    /// <param name="presentation">The presentation.</param>
    internal void Watch(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        if (_shapes.Count > 0)
        {
            presentation.VersionStamp.Mutated += OnMutated;
        }
    }

    /// <summary>Tells whether a shape is still what its package describes.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="false"/> also when that is not known.</returns>
    internal bool IsCurrent(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return _shapes.Contains(shape);
    }

    /// <summary>Tells whether the package that was read with a shape describes another one.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="false"/> also when that is not known.</returns>
    internal bool IsRefused(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return _refused.Contains(shape);
    }

    // An observer must not throw.
    private void OnMutated(ChangeKind kind, object scope, ModelNode? node, ModelNode? previous, IReadOnlyList<ModelNode>? removed)
    {
        if (_shapes.Count == 0)
        {
            return;
        }

        if (scope is not ModelNode && kind == ChangeKind.Property)
        {
            _shapes.Clear();
            return;
        }

        for (var current = scope as ModelNode; current is not null; current = current.Parent)
        {
            _ = _shapes.Remove(current);
        }

        switch (kind)
        {
            case ChangeKind.Remove when node is not null:
                Forget(node);
                break;
            case ChangeKind.Replace when previous is not null:
                Forget(previous);
                break;
            case ChangeKind.Clear when removed is not null:
                foreach (ModelNode child in removed)
                {
                    Forget(child);
                }

                break;
        }
    }

    // Text and other nodes inside a shape hold no shapes.
    private void Forget(ModelNode root)
    {
        if (root is Shape and not GroupShape)
        {
            _ = _shapes.Remove(root);
        }
        else if (root is GroupShape or SlideBase)
        {
            _ = _shapes.RemoveWhere(root.IsSelfOrAncestorOf);
        }
    }
}

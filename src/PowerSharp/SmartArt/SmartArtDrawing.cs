// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.RichText;

namespace PowerSharp.SmartArt;

/// <summary>
/// The cached drawing of a diagram (<c>dsp:drawing</c>, spec 18 section 3.7, SR-SMA-100): the shapes of the last layout. Shapes cannot be added or removed;
/// <see cref="SmartArtDiagram.DrawingState"/> says whether it still shows the content of the diagram.
/// </summary>
public sealed class SmartArtDrawing : ModelNode
{
    private readonly ShapeList _shapes;
    private readonly GroupNode _group;
    private readonly GroupNode _root;

    // The positions of the shapes of each model ID, built on first use. The shapes do not change after the drawing is attached.
    private Dictionary<string, List<int>>? _positions;

    internal SmartArtDrawing(IEnumerable<SmartArtDrawingShape> shapes)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        _group = Adopt(new GroupNode());
        _root = Adopt(new GroupNode());
        _shapes = new ShapeList(this);
        foreach (SmartArtDrawingShape shape in shapes)
        {
            _shapes.AttachLastForRead(shape);
        }
    }

    /// <summary>Gets the shapes in z-order, back to front. The shapes of nested groups stand at the place of their group.</summary>
    public IReadOnlyList<SmartArtDrawingShape> Shapes => _shapes;

    /// <summary>Gets the group properties of the drawing as preserved content (<c>dsp:nvGrpSpPr</c> and <c>dsp:grpSpPr</c>), or <see langword="null"/> when there is none.</summary>
    public PreservedContent? GroupProperties => _group.HasPreserved ? _group.Preserved : null;

    internal ModelNode GroupPropertiesNode => _group;

    // What dsp:drawing keeps around dsp:spTree; the drawing itself keeps what the tree has.
    internal ModelNode RootNode => _root;

    internal override string DiagnosticName => "the drawing of a SmartArt diagram";

    // The shapes with one of the model IDs, in z-order.
    internal IReadOnlyList<SmartArtDrawingShape> FindShapes(IEnumerable<string> modelIds)
    {
        Dictionary<string, List<int>> positions = GetPositions();
        var found = new SortedSet<int>();
        foreach (string id in modelIds)
        {
            if (positions.TryGetValue(id, out List<int>? own))
            {
                found.UnionWith(own);
            }
        }

        var result = new List<SmartArtDrawingShape>(found.Count);
        foreach (int position in found)
        {
            result.Add(_shapes[position]);
        }

        return result.AsReadOnly();
    }

    internal SmartArtDrawing Copy(TextCloneMap? map = null)
    {
        var shapes = new List<SmartArtDrawingShape>(_shapes.Count);
        foreach (SmartArtDrawingShape shape in _shapes)
        {
            shapes.Add(shape.Copy(map));
        }

        var copy = new SmartArtDrawing(shapes);
        ShapeFormat.CopyPreserved(_group, copy._group);
        ShapeFormat.CopyPreserved(_root, copy._root);
        ShapeFormat.CopyPreserved(this, copy);
        return copy;
    }

    private Dictionary<string, List<int>> GetPositions()
    {
        if (Volatile.Read(ref _positions) is { } existing)
        {
            return existing;
        }

        var positions = new Dictionary<string, List<int>>(_shapes.Count, StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < _shapes.Count; i++)
        {
            if (!positions.TryGetValue(_shapes[i].ModelId, out List<int>? own))
            {
                positions.Add(_shapes[i].ModelId, own = []);
            }

            own.Add(i);
        }

        Volatile.Write(ref _positions, positions);
        return positions;
    }

    private sealed class ShapeList(SmartArtDrawing owner) : ModelCollection<SmartArtDrawingShape>(owner);

    private sealed class GroupNode : ModelNode
    {
        internal override string DiagnosticName => "the group properties of a SmartArt drawing";
    }
}

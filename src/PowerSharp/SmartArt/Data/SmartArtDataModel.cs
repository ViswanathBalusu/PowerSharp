// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formatting;
using PowerSharp.RichText;

namespace PowerSharp.SmartArt;

/// <summary>
/// The raw data model of a SmartArt diagram (<c>dgm:dataModel</c>, spec 18 section 3.4, FR-SMA-020): every point and connection in the
/// order of the file, read-only. Content is edited through the nodes of the diagram.
/// </summary>
/// <remarks>
/// <para>
/// Model IDs are compared without regard to case, because they are integers or hexadecimal GUIDs. When a damaged file uses an ID twice, the
/// lookups return the first holder (FR-SMA-403).
/// </para>
/// <para>Extensions and other content the model does not know are in <see cref="ModelNode.Preserved"/> of the node they belong to.</para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class SmartArtDataModel : ModelNode
{
    // Built on first use and never changed after that; null after a change of anything the index or the node tree reads.
    private DataModelIndex? _index;

    internal SmartArtDataModel()
    {
        PointList = Adopt(new DataModelList<SmartArtPoint>());
        ConnectionList = Adopt(new DataModelList<SmartArtConnection>());
        Background = Adopt(new SmartArtBackground());
    }

    /// <summary>Gets the points (<c>dgm:ptLst</c>).</summary>
    public IReadOnlyList<SmartArtPoint> Points => PointList.Items;

    /// <summary>Gets the connections (<c>dgm:cxnLst</c>).</summary>
    public IReadOnlyList<SmartArtConnection> Connections => ConnectionList.Items;

    /// <summary>Gets the entries of the extension list (<c>dgm:dataModel/dgm:extLst</c>) in the order of the file, also those that PowerSharp does not interpret (FR-SMA-032).</summary>
    public IReadOnlyList<ExtensionPayload> Extensions => SmartArtExtensions.Of(PreservedOrNull);

    // The list elements: they hold the items and the unknown content between them.
    internal DataModelList<SmartArtPoint> PointList { get; }

    internal DataModelList<SmartArtConnection> ConnectionList { get; }

    internal SmartArtBackground Background { get; }

    // dsp:dataModelExt, which names the drawing part; null when the file has none.
    internal SmartArtDrawingLink? DrawingLink { get; set; }

    // The order of the extensions in the file.
    internal ExtensionListLayout? ExtensionLayout { get; set; }

    internal override string DiagnosticName => "a SmartArt data model";

    // The node tree of the current state.
    internal NodeTreeIndex Tree
    {
        get
        {
            DataModelIndex index = Index;
            NodeTreeIndex? tree = Volatile.Read(ref index.Tree);
            if (tree is null)
            {
                tree = new NodeTreeIndex(this);
                Volatile.Write(ref index.Tree, tree);
            }

            return tree;
        }
    }

    private DataModelIndex Index
    {
        get
        {
            DataModelIndex? index = Volatile.Read(ref _index);
            if (index is null)
            {
                index = new DataModelIndex(PointList.Items, ConnectionList.Items);
                Volatile.Write(ref _index, index);
            }

            return index;
        }
    }

    /// <summary>Returns the point with a model ID.</summary>
    /// <param name="modelId">The model ID.</param>
    /// <returns>The point, or <see langword="null"/> when there is none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="modelId"/> is <see langword="null"/>.</exception>
    public SmartArtPoint? FindPoint(string modelId)
    {
        ArgumentNullException.ThrowIfNull(modelId);
        return Index.Points.GetValueOrDefault(modelId);
    }

    /// <summary>Returns the connection with a model ID.</summary>
    /// <param name="modelId">The model ID.</param>
    /// <returns>The connection, or <see langword="null"/> when there is none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="modelId"/> is <see langword="null"/>.</exception>
    public SmartArtConnection? FindConnection(string modelId)
    {
        ArgumentNullException.ThrowIfNull(modelId);
        return Index.Connections.GetValueOrDefault(modelId);
    }

    /// <summary>Returns the connections whose source is a point, in the order of <see cref="Connections"/>.</summary>
    /// <param name="modelId">The model ID of the source.</param>
    /// <returns>The connections of every type; empty when there are none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="modelId"/> is <see langword="null"/>.</exception>
    public IReadOnlyList<SmartArtConnection> GetConnectionsFrom(string modelId)
    {
        ArgumentNullException.ThrowIfNull(modelId);
        return Index.Outgoing.TryGetValue(modelId, out List<SmartArtConnection>? found) ? found.AsReadOnly() : [];
    }

    /// <summary>Returns the connections whose destination is a point, in the order of <see cref="Connections"/>.</summary>
    /// <param name="modelId">The model ID of the destination.</param>
    /// <returns>The connections of every type; empty when there are none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="modelId"/> is <see langword="null"/>.</exception>
    public IReadOnlyList<SmartArtConnection> GetConnectionsTo(string modelId)
    {
        ArgumentNullException.ThrowIfNull(modelId);
        return Index.Incoming.TryGetValue(modelId, out List<SmartArtConnection>? found) ? found.AsReadOnly() : [];
    }

    // Sets a member that the index or the node tree is built from.
    internal static void SetIndexed<T>(ModelNode node, ref T field, T value)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        node.FindAncestor<SmartArtDataModel>()?.OnIndexedChanging();

        _ = ModelProperty.Set(node, ref field, value);
    }

    // Spec 18 section 3.6. The keys belong to the points, so that a node keeps its key wherever it is; only nodes of the tree are found.
    internal SmartArtNodeKey? FindKey(SmartArtNode node)
    {
        return Index.GetKeys(PointList.Items).ByNode.TryGetValue(node.Point, out SmartArtNodeKey key) ? key : null;
    }

    internal SmartArtNode? FindNode(SmartArtNodeKey key)
    {
        return Index.GetKeys(PointList.Items).ByKey.TryGetValue(key, out SmartArtPoint? point) ? InTree(point) : null;
    }

    internal SmartArtNode? FindNode(string modelId)
    {
        return FindPoint(modelId) is { IsNode: true } point ? InTree(point) : null;
    }

    // The presentation point whose layout node has blipPhldr shows the picture (FR-SMA-030). Its picture fill tells it without the layout definition.
    internal SmartArtNodePicture? FindPicture(SmartArtPoint node)
    {
        foreach (SmartArtPoint point in Index.GetPresentationPoints(PointList.Items, node.ModelId))
        {
            if (point.ShapeProperties?.Fill is PictureFill fill)
            {
                return new SmartArtNodePicture(point, fill);
            }
        }

        return null;
    }

    // The presentation points that presAssocID assigns to a data point, in the order of ptLst.
    internal IReadOnlyList<SmartArtPoint> GetPresentationPoints(string modelId)
    {
        return Index.GetPresentationPoints(PointList.Items, modelId);
    }

    // Whether the layout shows a node (spec 18 section 6.4). The answer is kept until the index is dropped.
    internal bool IsShown(SmartArtPoint node, SmartArtDiagram diagram)
    {
        DataModelIndex index = Index;
        HashSet<SmartArtPoint>? shown = Volatile.Read(ref index.Shown);
        if (shown is null)
        {
            shown = diagram.BuildShownNodes();
            Volatile.Write(ref index.Shown, shown);
        }

        return shown.Contains(node);
    }

    internal void ForgetShownNodes()
    {
        if (Volatile.Read(ref _index) is { } index)
        {
            Volatile.Write(ref index.Shown, null);
        }
    }

    internal void InvalidateIndex()
    {
        _index = null;
    }

    // Relationship IDs inside the model belong to the data part, which is copied with its relationships, so they stay as they are.
    internal SmartArtDataModel Copy(TextCloneMap? map = null)
    {
        var copy = new SmartArtDataModel();
        foreach (SmartArtPoint point in PointList.Items)
        {
            copy.PointList.Items.AttachLastForRead(point.Copy(map));
        }

        foreach (SmartArtConnection connection in ConnectionList.Items)
        {
            copy.ConnectionList.Items.AttachLastForRead(connection.Copy());
        }

        ShapeFormat.CopyPreserved(PointList, copy.PointList);
        ShapeFormat.CopyPreserved(ConnectionList, copy.ConnectionList);
        copy.PointList.IsDeclared = PointList.IsDeclared;
        copy.ConnectionList.IsDeclared = ConnectionList.IsDeclared;
        copy.DrawingLink = DrawingLink;
        copy.ExtensionLayout = ExtensionLayout;
        copy.Background.CopyStateFrom(Background);
        ShapeFormat.CopyPreserved(this, copy);
        return copy;
    }

    private SmartArtNode? InTree(SmartArtPoint point)
    {
        return Tree.Find(point.Node) is null ? null : point.Node;
    }

    // A rollback restores the member without its setter, so it must restore the index as well.
    internal void OnIndexedChanging()
    {
        ModelJournal.UnversionedFieldChanging(this, ref _index);
        _index = null;
    }

    private sealed class DataModelIndex
    {
        // Built on first use.
        internal NodeTreeIndex? Tree;

        // The data points that the layout shows as text; built on first use.
        internal HashSet<SmartArtPoint>? Shown;
        private NodeKeys? _keys;
        private Dictionary<string, List<SmartArtPoint>>? _presentationPoints;

        internal DataModelIndex(ModelCollection<SmartArtPoint> points, ModelCollection<SmartArtConnection> connections)
        {
            Points = new Dictionary<string, SmartArtPoint>(points.Count, StringComparer.OrdinalIgnoreCase);
            foreach (SmartArtPoint point in points)
            {
                _ = Points.TryAdd(point.ModelId, point);
            }

            Connections = new Dictionary<string, SmartArtConnection>(connections.Count, StringComparer.OrdinalIgnoreCase);
            foreach (SmartArtConnection connection in connections)
            {
                _ = Connections.TryAdd(connection.ModelId, connection);
                Add(Outgoing, connection.SourceId, connection);
                Add(Incoming, connection.DestinationId, connection);
            }
        }

        internal Dictionary<string, SmartArtPoint> Points { get; }

        internal Dictionary<string, SmartArtConnection> Connections { get; }

        internal Dictionary<string, List<SmartArtConnection>> Outgoing { get; } = new(StringComparer.OrdinalIgnoreCase);

        internal Dictionary<string, List<SmartArtConnection>> Incoming { get; } = new(StringComparer.OrdinalIgnoreCase);

        internal NodeKeys GetKeys(ModelCollection<SmartArtPoint> points)
        {
            NodeKeys? keys = Volatile.Read(ref _keys);
            if (keys is null)
            {
                keys = new NodeKeys(points);
                Volatile.Write(ref _keys, keys);
            }

            return keys;
        }

        // The presentation points that presAssocID assigns to a data point, in the order of ptLst.
        internal List<SmartArtPoint> GetPresentationPoints(ModelCollection<SmartArtPoint> points, string modelId)
        {
            Dictionary<string, List<SmartArtPoint>>? map = Volatile.Read(ref _presentationPoints);
            if (map is null)
            {
                map = new Dictionary<string, List<SmartArtPoint>>(StringComparer.OrdinalIgnoreCase);
                foreach (SmartArtPoint point in points)
                {
                    if (point.Type == PointType.Presentation && point.PropertySet?.PresentationAssociationId is { } id)
                    {
                        Add(map, id, point);
                    }
                }

                Volatile.Write(ref _presentationPoints, map);
            }

            return map.TryGetValue(modelId, out List<SmartArtPoint>? found) ? found : [];
        }

        private static void Add<T>(Dictionary<string, List<T>> map, string id, T item)
        {
            if (!map.TryGetValue(id, out List<T>? list))
            {
                // Most points have one connection of a kind.
                map.Add(id, list = new List<T>(1));
            }

            list.Add(item);
        }
    }

    private sealed class NodeKeys
    {
        // A point whose key is taken gets the next free one upward, in the order of ptLst.
        internal NodeKeys(ModelCollection<SmartArtPoint> points)
        {
            foreach (SmartArtPoint point in points)
            {
                if (point.IsNode && point.Type != PointType.Document)
                {
                    var key = SmartArtNodeKey.FromModelId(point.ModelId);
                    while (!ByKey.TryAdd(key, point))
                    {
                        key = new SmartArtNodeKey(key.Value + 1);
                    }

                    ByNode.Add(point, key);
                }
            }
        }

        internal Dictionary<SmartArtNodeKey, SmartArtPoint> ByKey { get; } = [];

        internal Dictionary<SmartArtPoint, SmartArtNodeKey> ByNode { get; } = new(ReferenceEqualityComparer.Instance);
    }
}

/// <summary>A list element of the data model (<c>dgm:ptLst</c> or <c>dgm:cxnLst</c>) with its items and the unknown content between them.</summary>
/// <typeparam name="T">The item type.</typeparam>
internal sealed class DataModelList<T> : ModelNode
    where T : ModelNode
{
    internal DataModelList()
    {
        Items = new ItemCollection(this);
    }

    internal ItemCollection Items { get; }

    // Whether the file has the element, so that an empty one is written back.
    internal bool IsDeclared { get; set; }

    internal override string DiagnosticName => "a list of a SmartArt data model";

    internal sealed class ItemCollection(DataModelList<T> owner) : ModelCollection<T>(owner)
    {
        private protected override void OnInserted(int index, T item)
        {
            Invalidate();
        }

        private protected override void OnDetached(T item)
        {
            Invalidate();
        }

        private protected override void OnAttached(T item)
        {
            Invalidate();
        }

        private protected override void OnMoved(int fromIndex, int toIndex, T item)
        {
            Invalidate();
        }

        private void Invalidate()
        {
            (owner.Parent as SmartArtDataModel)?.InvalidateIndex();
        }
    }
}

// The relationship ID is one of the page that shows the diagram, not of the data part.
internal sealed record SmartArtDrawingLink(string? RelationshipId, string? MinimumVersion);

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using PowerSharp.Formatting;

namespace PowerSharp.SmartArt;

/// <summary>A connection between two points of a SmartArt data model (<c>dgm:cxn</c>, SR-SMA-028).</summary>
/// <remarks>The extension list and other content the model does not know are in <see cref="ModelNode.Preserved"/>.</remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class SmartArtConnection : ModelNode
{
    private string _modelId;
    private string? _typeToken;
    private string _sourceId;
    private string _destinationId;
    private uint _sourceOrder;
    private uint _destinationOrder;
    private string? _parentTransitionId;
    private string? _siblingTransitionId;
    private string? _presentationId;

    internal SmartArtConnection(string modelId, string? typeToken, string sourceId, string destinationId, uint sourceOrder = 0, uint destinationOrder = 0)
    {
        ArgumentNullException.ThrowIfNull(modelId);
        ArgumentNullException.ThrowIfNull(sourceId);
        ArgumentNullException.ThrowIfNull(destinationId);
        _modelId = modelId;
        _typeToken = typeToken;
        _sourceId = sourceId;
        _destinationId = destinationId;
        _sourceOrder = sourceOrder;
        _destinationOrder = destinationOrder;
    }

    internal SmartArtConnection(string modelId, ConnectionType type, string sourceId, string destinationId, uint sourceOrder = 0, uint destinationOrder = 0)
        : this(modelId, type == ConnectionType.ParentOf ? null : DataModelTokens.ToToken(type), sourceId, destinationId, sourceOrder, destinationOrder)
    {
    }

    /// <summary>Gets the model ID as written, an integer or a GUID (<c>modelId</c>).</summary>
    public string ModelId
    {
        get => _modelId;
        internal set => SetId(ref _modelId, value);
    }

    /// <summary>Gets the entries of the extension list (<c>dgm:cxn/dgm:extLst</c>) in the order of the file, also those that PowerSharp does not interpret (FR-SMA-032).</summary>
    public IReadOnlyList<ExtensionPayload> Extensions => SmartArtExtensions.Of(PreservedOrNull);

    /// <summary>Gets what the connection means (<c>type</c>); an absent attribute means <see cref="ConnectionType.ParentOf"/>.</summary>
    public ConnectionType Type => DataModelTokens.ParseConnectionType(_typeToken);

    /// <summary>Gets the type as written, or <see langword="null"/> when the attribute is absent.</summary>
    public string? TypeToken
    {
        get => _typeToken;
        internal set => SmartArtDataModel.SetIndexed(this, ref _typeToken, value);
    }

    /// <summary>Gets the model ID of the source point (<c>srcId</c>).</summary>
    public string SourceId
    {
        get => _sourceId;
        internal set => SetId(ref _sourceId, value);
    }

    /// <summary>Gets the model ID of the destination point (<c>destId</c>).</summary>
    public string DestinationId
    {
        get => _destinationId;
        internal set => SetId(ref _destinationId, value);
    }

    /// <summary>Gets the position among the connections of the source (<c>srcOrd</c>).</summary>
    public uint SourceOrder
    {
        get => _sourceOrder;
        internal set => SmartArtDataModel.SetIndexed(this, ref _sourceOrder, value);
    }

    /// <summary>Gets the position among the connections of the destination (<c>destOrd</c>).</summary>
    public uint DestinationOrder
    {
        get => _destinationOrder;
        internal set => ModelProperty.Set(this, ref _destinationOrder, value);
    }

    /// <summary>Gets the model ID of the parent transition point (<c>parTransId</c>), or <see langword="null"/> when the attribute is absent, which means 0.</summary>
    public string? ParentTransitionId
    {
        get => _parentTransitionId;
        internal set => ModelProperty.Set(this, ref _parentTransitionId, value);
    }

    /// <summary>Gets the model ID of the sibling transition point (<c>sibTransId</c>), or <see langword="null"/> when the attribute is absent, which means 0.</summary>
    public string? SiblingTransitionId
    {
        get => _siblingTransitionId;
        internal set => ModelProperty.Set(this, ref _siblingTransitionId, value);
    }

    /// <summary>Gets the ID of the layout definition that a presentation connection belongs to (<c>presId</c>), or <see langword="null"/> when the attribute is absent, which means an empty string.</summary>
    public string? PresentationId
    {
        get => _presentationId;
        internal set => ModelProperty.Set(this, ref _presentationId, value);
    }

    /// <summary>Gets the source point, or <see langword="null"/> when it does not exist.</summary>
    public SmartArtPoint? Source => DataModel?.FindPoint(_sourceId);

    /// <summary>Gets the destination point, or <see langword="null"/> when it does not exist.</summary>
    public SmartArtPoint? Destination => DataModel?.FindPoint(_destinationId);

    /// <summary>Gets the parent transition point, or <see langword="null"/> when no point of that type has the ID.</summary>
    public SmartArtPoint? ParentTransition => FindTransition(_parentTransitionId, PointType.ParentTransition);

    /// <summary>Gets the sibling transition point, or <see langword="null"/> when no point of that type has the ID.</summary>
    public SmartArtPoint? SiblingTransition => FindTransition(_siblingTransitionId, PointType.SiblingTransition);

    internal SmartArtDataModel? DataModel => FindAncestor<SmartArtDataModel>();

    internal override string DiagnosticName => "the SmartArt connection " + _modelId;

    internal SmartArtConnection Copy()
    {
        var copy = new SmartArtConnection(_modelId, _typeToken, _sourceId, _destinationId, _sourceOrder, _destinationOrder)
        {
            _parentTransitionId = _parentTransitionId,
            _siblingTransitionId = _siblingTransitionId,
            _presentationId = _presentationId,
        };
        ShapeFormat.CopyPreserved(this, copy);
        return copy;
    }

    // The default ID 0 can also be the ID of a real point, such as the document point, so the type decides.
    private SmartArtPoint? FindTransition(string? id, PointType type)
    {
        return id is not null && DataModel?.FindPoint(id) is { } point && point.Type == type ? point : null;
    }

    private void SetId(ref string field, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        SmartArtDataModel.SetIndexed(this, ref field, value);
    }
}

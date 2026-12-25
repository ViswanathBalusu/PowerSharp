// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formatting;
using PowerSharp.RichText;

namespace PowerSharp.SmartArt;

/// <summary>A point of a SmartArt data model (<c>dgm:pt</c>, SR-SMA-021, SR-SMA-022).</summary>
/// <remarks>The extension list and other content the model does not know are in <see cref="ModelNode.Preserved"/>.</remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class SmartArtPoint : ModelNode, ITextBodyOwner
{
    private string _modelId;
    private string? _typeToken;
    private string? _connectionId;
    private PointPropertySet? _propertySet;
    private SmartArtShapeProperties? _shapeProperties;
    private TextBody? _textBody;
    private SmartArtNode? _node;
    private SmartArtTransition? _transition;

    // The body of a point without dgm:t that somebody read. It becomes the text of the point when it is changed.
    private TextBody? _emptyText;

    internal SmartArtPoint(string modelId, string? typeToken = null)
    {
        ArgumentNullException.ThrowIfNull(modelId);
        _modelId = modelId;
        _typeToken = typeToken;
    }

    internal SmartArtPoint(string modelId, PointType type)
        : this(modelId, type == PointType.Node ? null : DataModelTokens.ToToken(type))
    {
    }

    /// <summary>Gets the model ID as written, an integer or a GUID (<c>modelId</c>).</summary>
    public string ModelId
    {
        get => _modelId;
        internal set
        {
            ArgumentNullException.ThrowIfNull(value);
            SmartArtDataModel.SetIndexed(this, ref _modelId, value);
        }
    }

    /// <summary>Gets what the point stands for (<c>type</c>); an absent attribute means <see cref="PointType.Node"/>.</summary>
    public PointType Type => DataModelTokens.ParsePointType(_typeToken);

    /// <summary>Gets the type as written, or <see langword="null"/> when the attribute is absent.</summary>
    public string? TypeToken
    {
        get => _typeToken;
        internal set => SmartArtDataModel.SetIndexed(this, ref _typeToken, value);
    }

    /// <summary>Gets the model ID of the connection that owns a transition point (<c>cxnId</c>), or <see langword="null"/> when the attribute is absent, which means 0.</summary>
    public string? ConnectionId
    {
        get => _connectionId;
        internal set => ModelProperty.Set(this, ref _connectionId, value);
    }

    /// <summary>Gets the entries of the extension list (<c>dgm:pt/dgm:extLst</c>) in the order of the file, also those that PowerSharp does not interpret (FR-SMA-032).</summary>
    public IReadOnlyList<ExtensionPayload> Extensions => SmartArtExtensions.Of(PreservedOrNull);

    /// <summary>Gets the connection that owns the point, or <see langword="null"/> when the point is no transition or the connection does not exist.</summary>
    public SmartArtConnection? OwningConnection => IsTransition && _connectionId is { } id ? DataModel?.FindConnection(id) : null;

    /// <summary>Gets the property set (<c>dgm:prSet</c>), or <see langword="null"/> when the element is absent.</summary>
    public PointPropertySet? PropertySet
    {
        get => _propertySet;
        internal set
        {
            if (!ReferenceEquals(_propertySet, value))
            {
                DataModel?.OnIndexedChanging();
                _ = SetChild(ref _propertySet, value);
            }
        }
    }

    /// <summary>Gets the shape properties (<c>dgm:spPr</c>), or <see langword="null"/> when the element is absent.</summary>
    public SmartArtShapeProperties? ShapeProperties
    {
        get => _shapeProperties;
        internal set => SetChild(ref _shapeProperties, value);
    }

    /// <summary>Gets the text (<c>dgm:t</c>), or <see langword="null"/> when the element is absent.</summary>
    public TextBody? TextBody => _textBody;

    // What the read kept beside the text, for the writer. A copy has none.
    internal TextBodyReadResult? TextDetails { get; set; }

    internal bool IsTransition => Type is PointType.ParentTransition or PointType.SiblingTransition;

    // Whether the point is part of the node tree, the document point included.
    internal bool IsNode => Type is PointType.Document or PointType.Node or PointType.Assistant;

    // The one node object of the point.
    internal SmartArtNode Node
    {
        get
        {
            if (Volatile.Read(ref _node) is { } existing)
            {
                return existing;
            }

            var created = new SmartArtNode(this);
            return Interlocked.CompareExchange(ref _node, created, null) ?? created;
        }
    }

    // The one transition object of the point.
    internal SmartArtTransition Transition
    {
        get
        {
            if (Volatile.Read(ref _transition) is { } existing)
            {
                return existing;
            }

            var created = new SmartArtTransition(this);
            return Interlocked.CompareExchange(ref _transition, created, null) ?? created;
        }
    }

    // The text, or an empty body that is not part of the file (FR-SMA-024).
    internal TextBody TextOrEmpty
    {
        get
        {
            if (_textBody is { } text)
            {
                return text;
            }

            if (Volatile.Read(ref _emptyText) is { } existing)
            {
                return existing;
            }

            TextBody created = Adopt(TextBody.CreateFor(this));
            created.MarkLayoutClean();
            return Interlocked.CompareExchange(ref _emptyText, created, null) ?? created;
        }
    }

    internal SmartArtDataModel? DataModel => FindAncestor<SmartArtDataModel>();

    internal override string DiagnosticName => "the SmartArt point " + _modelId;

    void ITextBodyOwner.SetTextBody(TextBody? body)
    {
        SetTextBody(body);
    }

    internal void SetTextBody(TextBody? body)
    {
        SetChild(ref _textBody, body);
    }

    // The change records itself, so these fields only follow it; a rollback restores them, so there is nothing to derive while it runs.
    internal void OnTextChanged()
    {
        if (PresentationVersion.Find(this) is { IsReplaying: true })
        {
            return;
        }

        if (_textBody is null && _emptyText is not null)
        {
            ModelJournal.UnversionedFieldChanging(this, ref _textBody);
            ModelJournal.UnversionedFieldChanging(this, ref _emptyText);
            _textBody = _emptyText;
            _emptyText = null;
        }

        FindAncestor<SmartArtDiagram>()?.MarkStale(SmartArtStaleReason.Text);
    }

    // Marks the text of the node as sized by the user where the layout shows it (FR-SMA-064).
    internal void OnFontSizeDeclared()
    {
        if (IsNode && FindAncestor<SmartArtDiagram>() is { } diagram)
        {
            diagram.KeepFontSize(this);
        }
    }

    internal SmartArtPoint Copy(TextCloneMap? map = null)
    {
        var copy = new SmartArtPoint(_modelId, _typeToken)
        {
            _connectionId = _connectionId,
            PropertySet = _propertySet?.Copy(),
            ShapeProperties = _shapeProperties?.Copy(),
        };
        copy.SetTextBody(_textBody?.Clone(map));
        ShapeFormat.CopyPreserved(this, copy);
        return copy;
    }
}

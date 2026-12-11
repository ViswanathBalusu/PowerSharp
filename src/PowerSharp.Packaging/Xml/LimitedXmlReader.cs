// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Packaging.Xml;

/// <summary>
/// The wrapping reader of the safe XML reader stack (spec 06 section 6.15, FR-PKG-441, FR-PKG-523): it enforces
/// <see cref="ResourceLimits.MaxXmlDepth"/>, <see cref="ResourceLimits.MaxXmlAttributesPerElement"/>,
/// <see cref="ResourceLimits.MaxXmlNameLength"/> and <see cref="ResourceLimits.MaxXmlAttributeValueLength"/> on every element, and
/// checks the operation's cancellation every 1,024 nodes.
/// </summary>
/// <remarks>
/// <para>
/// The limits are checked when <see cref="Read"/> moves to an element (and to a processing instruction, whose target is a name).
/// The depth of an element is its nesting level, 1 for the root. Every attribute counts, namespace declarations included; a name is
/// counted with its prefix. A failure reports PS0511 through the operation's diagnostics and throws
/// <see cref="ResourceLimitExceededException"/>, with the part name, line and column of the offending node.
/// </para>
/// <para>
/// Every other member forwards to the wrapped reader. The movement helpers of <see cref="XmlReader"/> (<c>Skip</c>, <c>ReadSubtree</c>,
/// <c>ReadElementContentAsString</c> and the others) are not overridden, so they move through <see cref="Read"/> and are checked too.
/// </para>
/// </remarks>
internal sealed class LimitedXmlReader : XmlReader, IXmlLineInfo
{
    private readonly XmlReader _inner;
    private readonly DiagnosticsReporter _diagnostics;
    private readonly string? _partName;
    private readonly int _maxDepth;
    private readonly long _maxAttributes;
    private readonly long _maxNameLength;
    private readonly long _maxAttributeValueLength;
    private CancellationCheckpoint _checkpoint;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="inner">The reader to wrap; this reader disposes it.</param>
    /// <param name="scope">The operation, which gives the limits, the diagnostics and the cancellation.</param>
    /// <param name="partName">The part name that failures name, or <see langword="null"/>.</param>
    public LimitedXmlReader(XmlReader inner, OperationScope scope, string? partName)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(scope);
        _inner = inner;
        _diagnostics = scope.Diagnostics;
        _partName = partName;
        ResourceLimits limits = scope.Limits;
        _maxDepth = limits.MaxXmlDepth;
        _maxAttributes = limits.MaxXmlAttributesPerElement;
        _maxNameLength = limits.MaxXmlNameLength;
        _maxAttributeValueLength = limits.MaxXmlAttributeValueLength;
        _checkpoint = scope.CreateCheckpoint(CancellationCheckpoint.DefaultInterval);
    }

    /// <inheritdoc />
    public override int AttributeCount => _inner.AttributeCount;

    /// <inheritdoc />
    public override string BaseURI => _inner.BaseURI;

    /// <inheritdoc />
    public override bool CanResolveEntity => _inner.CanResolveEntity;

    /// <inheritdoc />
    public override int Depth => _inner.Depth;

    /// <inheritdoc />
    public override bool EOF => _inner.EOF;

    /// <inheritdoc />
    public override bool HasValue => _inner.HasValue;

    /// <inheritdoc />
    public override bool IsDefault => _inner.IsDefault;

    /// <inheritdoc />
    public override bool IsEmptyElement => _inner.IsEmptyElement;

    /// <inheritdoc />
    public override string LocalName => _inner.LocalName;

    /// <inheritdoc />
    public override string Name => _inner.Name;

    /// <inheritdoc />
    public override string NamespaceURI => _inner.NamespaceURI;

    /// <inheritdoc />
    public override XmlNameTable NameTable => _inner.NameTable;

    /// <inheritdoc />
    public override XmlNodeType NodeType => _inner.NodeType;

    /// <inheritdoc />
    public override string Prefix => _inner.Prefix;

    /// <inheritdoc />
    public override char QuoteChar => _inner.QuoteChar;

    /// <inheritdoc />
    public override ReadState ReadState => _inner.ReadState;

    /// <inheritdoc />
    public override XmlReaderSettings? Settings => _inner.Settings;

    /// <inheritdoc />
    public override string Value => _inner.Value;

    /// <inheritdoc />
    public override string XmlLang => _inner.XmlLang;

    /// <inheritdoc />
    public override XmlSpace XmlSpace => _inner.XmlSpace;

    /// <inheritdoc />
    public int LineNumber => _inner is IXmlLineInfo info ? info.LineNumber : 0;

    /// <inheritdoc />
    public int LinePosition => _inner is IXmlLineInfo info ? info.LinePosition : 0;

    /// <inheritdoc />
    public bool HasLineInfo()
    {
        return _inner is IXmlLineInfo info && info.HasLineInfo();
    }

    /// <inheritdoc />
    public override bool Read()
    {
        if (!_inner.Read())
        {
            return false;
        }

        _checkpoint.Tick();
        switch (_inner.NodeType)
        {
            case XmlNodeType.Element:
                CheckElement();
                break;
            case XmlNodeType.ProcessingInstruction:
                CheckName(_inner.Name);
                break;
            default:
                break;
        }

        return true;
    }

    /// <inheritdoc />
    public override void Close()
    {
        _inner.Close();
    }

    /// <inheritdoc />
    public override string GetAttribute(int i)
    {
        return _inner.GetAttribute(i);
    }

    /// <inheritdoc />
    public override string? GetAttribute(string name)
    {
        return _inner.GetAttribute(name);
    }

    /// <inheritdoc />
    public override string? GetAttribute(string name, string? namespaceURI)
    {
        return _inner.GetAttribute(name, namespaceURI);
    }

    /// <inheritdoc />
    public override string? LookupNamespace(string prefix)
    {
        return _inner.LookupNamespace(prefix);
    }

    /// <inheritdoc />
    public override void MoveToAttribute(int i)
    {
        _inner.MoveToAttribute(i);
    }

    /// <inheritdoc />
    public override bool MoveToAttribute(string name)
    {
        return _inner.MoveToAttribute(name);
    }

    /// <inheritdoc />
    public override bool MoveToAttribute(string name, string? ns)
    {
        return _inner.MoveToAttribute(name, ns);
    }

    /// <inheritdoc />
    public override bool MoveToElement()
    {
        return _inner.MoveToElement();
    }

    /// <inheritdoc />
    public override bool MoveToFirstAttribute()
    {
        return _inner.MoveToFirstAttribute();
    }

    /// <inheritdoc />
    public override bool MoveToNextAttribute()
    {
        return _inner.MoveToNextAttribute();
    }

    /// <inheritdoc />
    public override bool ReadAttributeValue()
    {
        return _inner.ReadAttributeValue();
    }

    /// <inheritdoc />
    public override void ResolveEntity()
    {
        _inner.ResolveEntity();
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _inner.Dispose();
        }

        base.Dispose(disposing);
    }

    private void CheckElement()
    {
        int depth = _inner.Depth + 1;
        if (depth > _maxDepth)
        {
            Fail(LimitIds.MaxXmlDepth, _maxDepth, depth);
        }

        CheckName(_inner.Name);
        int count = _inner.AttributeCount;
        if (count == 0)
        {
            return;
        }

        if (count > _maxAttributes)
        {
            Fail(LimitIds.MaxXmlAttributesPerElement, _maxAttributes, count);
        }

        for (int i = 0; i < count; i++)
        {
            _inner.MoveToAttribute(i);
            CheckName(_inner.Name);
            int length = _inner.Value.Length;
            if (length > _maxAttributeValueLength)
            {
                Fail(LimitIds.MaxXmlAttributeValueLength, _maxAttributeValueLength, length);
            }
        }

        _ = _inner.MoveToElement();
    }

    private void CheckName(string name)
    {
        if (name.Length > _maxNameLength)
        {
            Fail(LimitIds.MaxXmlNameLength, _maxNameLength, name.Length);
        }
    }

    [DoesNotReturn]
    private void Fail(LimitId id, long configured, long observed)
    {
        bool hasLine = HasLineInfo();
        var location = new DiagnosticLocation(
            PartName: _partName,
            Line: hasLine ? LineNumber : null,
            Column: hasLine ? LinePosition : null);
        _diagnostics.ThrowLimitExceeded(id, configured, observed, location);
    }
}

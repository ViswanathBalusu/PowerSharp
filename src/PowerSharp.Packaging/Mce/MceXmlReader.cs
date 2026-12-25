// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Xml;
using PowerSharp.Packaging.Diagnostics;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Packaging.Mce;

/// <summary>
/// The markup-compatibility reader (ECMA-376-3:2015, spec 06 sections 3.4 and 6.7): an <see cref="XmlReader"/> that wraps the reader of
/// a part and presents the processed view, so that every XML format reader handles markup compatibility the same way (FR-PKG-243).
/// </summary>
/// <remarks>
/// <para>
/// <b>Contexts.</b> For each element the reader reads <c>mc:Ignorable</c>, <c>mc:ProcessContent</c>, <c>mc:MustUnderstand</c>,
/// <c>mc:PreserveElements</c> and <c>mc:PreserveAttributes</c> and resolves the prefixes in their values with the namespace declarations
/// in scope at that element, its own declarations included (FR-PKG-231). A prefix that is not declared, and a token that is not a prefix
/// or a qualified name, is reported with PS0650 and ignored; the other tokens of the value still count. A qualified name without a prefix
/// follows XML namespaces: an element name is in the default namespace, an attribute name in no namespace. The ignorable and
/// process-content sets are inherited by descendants and extended by each element's own attributes; leaving an element takes its
/// additions away (spec 06 section 6.7 step 1). Every value seen is recorded in <see cref="PartContext"/> (FR-PKG-240).
/// </para>
/// <para>
/// <b>The processed view.</b> Attributes in the MCE namespace are not shown: <see cref="AttributeCount"/>, the attribute accessors and
/// the attribute movements see only the others (spec 06 section 6.7 step 4). Namespace declarations stay, the one of the MCE prefix
/// included. Content in ignorable namespaces that the reader does not understand is left out or unwrapped (FR-PKG-232, FR-PKG-233); every
/// other node passes as it is read.
/// </para>
/// <para>
/// <b>xml:lang and xml:space.</b> <see cref="XmlLang"/> and <see cref="XmlSpace"/> come from the reader's own contexts, so they are the
/// values in scope in the input, also for content whose wrapper the processed view leaves out (FR-PKG-242).
/// </para>
/// <para>
/// <b>Depth.</b> Every element of the input is counted, also one that the processed view leaves out, against
/// <see cref="ResourceLimits.MaxXmlDepth"/> before its context is created; a deeper element reports PS0511 and fails with
/// <see cref="ResourceLimitExceededException"/> (FR-PKG-244). The wrapped reader need not be one of <c>SafeXml</c>'s for this to hold.
/// </para>
/// </remarks>
public sealed partial class MceXmlReader : XmlReader, IXmlLineInfo
{
    // The reader of the part, or of the selected branch of an mc:AlternateContent while the processed view shows it.
    private XmlReader _inner;

    // The reader of a scanned part below, when the part could be scanned.
    private readonly PlainXmlReader? _plain;

    // The one below the wrapped reader now, which reads the captured text of a branch while there is one.
    private PlainXmlReader? _active;

    // The same when its nodes are those that _inner gives, except for their depth: the elements in it that say nothing about compatibility take a shorter way.
    private PlainXmlReader? _quiet;

    // What the processed view reads outside a branch: the reader that was given to the constructor, or the scanned part below it when that one would change nothing.
    private readonly XmlReader _outer;
    private readonly XmlReader _given;
    private readonly bool _isBypassed;
    private readonly DiagnosticsReporter _diagnostics;
    private readonly string? _partName;
    private readonly int _maxDepth;
    private readonly MceContextStack _contexts = new();
    private readonly McePartContext _partContext = new();

    // The attributes of the current element in the processed view, when some are hidden: the wrapped reader's indexes of the shown ones,
    // and the hidden ones by name. They are valid while the wrapped reader is on that element or one of its attributes.
    private readonly List<int> _shownAttributes = [];
    private readonly List<HiddenAttribute> _hiddenAttributes = [];
    private bool _filtered;
    private int _attributeIndex = -1;
    private bool _popPending;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="inner">The reader of the part, positioned before its first node; this reader disposes it.</param>
    /// <param name="scope">The operation, which gives the limits and the diagnostics.</param>
    /// <param name="partName">The part name that diagnostics name, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="inner"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    internal MceXmlReader(XmlReader inner, OperationScope scope, string? partName = null)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(scope);
        _given = inner;
        _plain = inner as PlainXmlReader ?? (inner as NamespaceNormalizingReader)?.Plain;
        _isBypassed = _plain is { Document.HasStrictNamespaces: false } && !ReferenceEquals(_plain, inner);

        // Without a strict namespace the normalization changes nothing, so the scanned part is read directly.
        _outer = _isBypassed ? _plain! : inner;
        _inner = _outer;
        _active = _plain;
        _quiet = _outer as PlainXmlReader;
        _diagnostics = scope.Diagnostics;
        _partName = partName;
        _maxDepth = scope.Limits.MaxXmlDepth;
        _maxAlternateContentDepth = scope.Limits.MaxAlternateContentDepth;
    }

    /// <summary>Gets the markup-compatibility values seen in the part so far (FR-PKG-240).</summary>
    public McePartContext PartContext => _partContext;

    /// <summary>Gets the number of attributes of the current node in the processed view, without those in the MCE namespace.</summary>
    public override int AttributeCount => _filtered ? _shownAttributes.Count : _quiet is { } plain ? plain.AttributeCount : _inner.AttributeCount;

    /// <inheritdoc />
    public override string BaseURI => _inner.BaseURI;

    /// <inheritdoc />
    public override bool CanResolveEntity => _inner.CanResolveEntity;

    /// <inheritdoc />
    public override bool CanReadValueChunk => _inner.CanReadValueChunk;

    /// <summary>Gets the depth of the current node in the processed view, where lifted children stand at the depth of their wrapper.</summary>
    public override int Depth => _inner.Depth - _wrapperDepths.Count;

    /// <inheritdoc />
    public override bool EOF => _inner.EOF;

    /// <inheritdoc />
    public override bool HasValue => _quiet is { } plain ? plain.HasValue : _inner.HasValue;

    /// <inheritdoc />
    public override bool IsDefault => _inner.IsDefault;

    /// <inheritdoc />
    public override bool IsEmptyElement => _quiet is { } plain ? plain.IsEmptyElement : _inner.IsEmptyElement;

    /// <inheritdoc />
    public override string LocalName => _quiet is { } plain ? plain.LocalName : _inner.LocalName;

    /// <inheritdoc />
    public override string Name => _inner.Name;

    /// <inheritdoc />
    public override string NamespaceURI => _quiet is { } plain ? plain.NamespaceURI : _inner.NamespaceURI;

    /// <inheritdoc />
    public override XmlNameTable NameTable => _inner.NameTable;

    /// <inheritdoc />
    public override XmlNodeType NodeType => _quiet is { } plain ? plain.NodeType : _inner.NodeType;

    /// <inheritdoc />
    public override string Prefix => _quiet is { } plain ? plain.Prefix : _inner.Prefix;

    /// <inheritdoc />
    public override char QuoteChar => _inner.QuoteChar;

    /// <inheritdoc />
    public override ReadState ReadState => _inner.ReadState;

    /// <inheritdoc />
    public override XmlReaderSettings? Settings => _inner.Settings;

    /// <inheritdoc />
    public override string Value => _quiet is { } plain ? plain.Value : _inner.Value;

    /// <summary>Gets the <c>xml:lang</c> in scope in the input at the current node; the empty string when there is none.</summary>
    public override string XmlLang => _contexts.XmlLang;

    /// <summary>Gets the <c>xml:space</c> in scope in the input at the current node; <see cref="System.Xml.XmlSpace.None"/> when there is none.</summary>
    public override XmlSpace XmlSpace => _contexts.XmlSpace;

    /// <inheritdoc />
    public int LineNumber => _inner is IXmlLineInfo info ? info.LineNumber : 0;

    /// <inheritdoc />
    public int LinePosition => _inner is IXmlLineInfo info ? info.LinePosition : 0;

    /// <summary>Gets the markup-compatibility contexts of the open elements of the input.</summary>
    internal MceContextStack Contexts => _contexts;

    // Whether all attributes of the element that the wrapped reader is on are in no namespace, so that markup compatibility has nothing to do with them.
    private bool HasOnlyPlainAttributes => _active is { HasOnlyPlainAttributes: true };

    /// <inheritdoc />
    public bool HasLineInfo()
    {
        return _inner is IXmlLineInfo info && info.HasLineInfo();
    }

    /// <summary>Reads the next node and, at an element, opens its markup-compatibility context.</summary>
    /// <returns><see langword="true"/> when a node was read; <see langword="false"/> at the end of the input.</returns>
    /// <exception cref="ResourceLimitExceededException">The element is nested deeper than <see cref="ResourceLimits.MaxXmlDepth"/> (PS0511).</exception>
    public override bool Read()
    {
        ResetAttributeView();
        while (true)
        {
            if (_popPending)
            {
                _popPending = false;
                _contexts.Pop();
            }

            // The scanned part is asked directly where it can be, which the compiler turns into plain calls: the budget is a few nanoseconds for a node.
            PlainXmlReader? quiet = _quiet;
            if (!(quiet is not null && ReferenceEquals(quiet, _inner) ? quiet.Read() : _inner.Read()))
            {
                if (EndAlternateContentBranch())
                {
                    continue;
                }

                _contexts.Clear();
                return false;
            }

            if (quiet is not null && PassQuietNode(quiet))
            {
                return true;
            }

            switch (_inner.NodeType)
            {
                case XmlNodeType.Element:
                    bool suspended = EnterExtensionScope();
                    EnterElement(suspended);
                    _popPending = _inner.IsEmptyElement;
                    if ((!suspended && TakeAlternateContent()) || !PresentElement(suspended))
                    {
                        ResetAttributeView();
                        continue;
                    }

                    if (!suspended)
                    {
                        CheckUnknownContent();
                    }

                    break;
                case XmlNodeType.EndElement:
                    _popPending = true;
                    if (!PresentEndElement())
                    {
                        continue;
                    }

                    break;
                default:
                    break;
            }

            return true;
        }
    }

    /// <inheritdoc />
    public override void Close()
    {
        _inner.Close();
        if (_isBypassed)
        {
            _given.Close();
        }

        _contexts.Clear();
    }

    /// <inheritdoc />
    public override string GetAttribute(int i)
    {
        return _filtered ? _inner.GetAttribute(Shown(i)) : _inner.GetAttribute(i);
    }

    /// <inheritdoc />
    public override string? GetAttribute(string name)
    {
        return _filtered && IsHidden(name) ? null : _inner.GetAttribute(name);
    }

    /// <inheritdoc />
    public override string? GetAttribute(string name, string? namespaceURI)
    {
        return _filtered && IsHidden(name, namespaceURI) ? null : _inner.GetAttribute(name, namespaceURI);
    }

    /// <inheritdoc />
    public override string? LookupNamespace(string prefix)
    {
        return _inner.LookupNamespace(prefix);
    }

    /// <inheritdoc />
    public override void MoveToAttribute(int i)
    {
        if (!_filtered)
        {
            _inner.MoveToAttribute(i);
            return;
        }

        _inner.MoveToAttribute(Shown(i));
        _attributeIndex = i;
    }

    /// <inheritdoc />
    public override bool MoveToAttribute(string name)
    {
        if (!_filtered)
        {
            return _inner.MoveToAttribute(name);
        }

        if (IsHidden(name) || _inner.GetAttribute(name) is null)
        {
            return false;
        }

        for (int i = 0; i < _shownAttributes.Count; i++)
        {
            _inner.MoveToAttribute(_shownAttributes[i]);
            if (string.Equals(_inner.Name, name, StringComparison.Ordinal))
            {
                _attributeIndex = i;
                return true;
            }
        }

        // Not reached: a shown attribute has the name. Go back to where the reader was.
        RestoreAttributePosition();
        return false;
    }

    /// <inheritdoc />
    public override bool MoveToAttribute(string name, string? ns)
    {
        if (!_filtered)
        {
            return _inner.MoveToAttribute(name, ns);
        }

        if (IsHidden(name, ns) || _inner.GetAttribute(name, ns) is null)
        {
            return false;
        }

        string namespaceUri = ns ?? string.Empty;
        for (int i = 0; i < _shownAttributes.Count; i++)
        {
            _inner.MoveToAttribute(_shownAttributes[i]);
            if (string.Equals(_inner.LocalName, name, StringComparison.Ordinal)
                && string.Equals(_inner.NamespaceURI, namespaceUri, StringComparison.Ordinal))
            {
                _attributeIndex = i;
                return true;
            }
        }

        // Not reached: a shown attribute has the name. Go back to where the reader was.
        RestoreAttributePosition();
        return false;
    }

    /// <inheritdoc />
    public override bool MoveToElement()
    {
        _attributeIndex = -1;
        return _inner.MoveToElement();
    }

    /// <inheritdoc />
    public override bool MoveToFirstAttribute()
    {
        if (!_filtered)
        {
            return _inner.MoveToFirstAttribute();
        }

        if (_shownAttributes.Count == 0)
        {
            return false;
        }

        _inner.MoveToAttribute(_shownAttributes[0]);
        _attributeIndex = 0;
        return true;
    }

    /// <inheritdoc />
    public override bool MoveToNextAttribute()
    {
        if (!_filtered)
        {
            return _quiet is { } plain ? plain.MoveToNextAttribute() : _inner.MoveToNextAttribute();
        }

        int next = _attributeIndex + 1;
        if (next >= _shownAttributes.Count)
        {
            return false;
        }

        _inner.MoveToAttribute(_shownAttributes[next]);
        _attributeIndex = next;
        return true;
    }

    /// <inheritdoc />
    public override bool ReadAttributeValue()
    {
        return _inner.ReadAttributeValue();
    }

    /// <inheritdoc />
    public override int ReadValueChunk(char[] buffer, int index, int count)
    {
        return _inner.ReadValueChunk(buffer, index, count);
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
            if (_isBypassed)
            {
                _given.Dispose();
            }

            _contexts.Clear();
        }

        base.Dispose(disposing);
    }

    // Tells whether a name is a token of the kind: a prefix, or a qualified name whose local part may be the wildcard.
    private static bool TrySplitToken(string token, MceAttributeKind kind, out string prefix, out string localName)
    {
        prefix = string.Empty;
        localName = string.Empty;
        bool isPrefixKind = kind is MceAttributeKind.Ignorable or MceAttributeKind.MustUnderstand;
        int colon = token.IndexOf(':', StringComparison.Ordinal);
        if (isPrefixKind)
        {
            prefix = token;
            return colon < 0 && IsNcName(token);
        }

        if (colon < 0)
        {
            localName = token;
            return IsNcName(token);
        }

        prefix = token[..colon];
        localName = token[(colon + 1)..];
        return IsNcName(prefix)
            && (string.Equals(localName, MceNamespace.Wildcard, StringComparison.Ordinal) || IsNcName(localName));
    }

    private static bool IsNcName(string name)
    {
        if (name.Length == 0 || !XmlConvert.IsStartNCNameChar(name[0]))
        {
            return false;
        }

        for (int i = 1; i < name.Length; i++)
        {
            if (!XmlConvert.IsNCNameChar(name[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static XmlSpace? ParseXmlSpace(string value)
    {
        return value switch
        {
            "preserve" => System.Xml.XmlSpace.Preserve,
            "default" => System.Xml.XmlSpace.Default,
            _ => null,
        };
    }

    // Opens the context of the element the wrapped reader has just read (spec 06 section 6.7 step 1).
    private void EnterElement(bool suspended)
    {
        int depth = _contexts.Depth + 1;
        if (depth > _maxDepth)
        {
            Fail(LimitIds.MaxXmlDepth, _maxDepth, depth);
        }

        string? xmlLang = null;
        XmlSpace? xmlSpace = null;
        string? ignorable = null;
        string? processContent = null;
        string? mustUnderstand = null;
        string? preserveElements = null;
        string? preserveAttributes = null;
        int count = HasOnlyPlainAttributes ? 0 : _inner.AttributeCount;
        for (int i = 0; i < count; i++)
        {
            _inner.MoveToAttribute(i);
            string namespaceUri = _inner.NamespaceURI;
            if (!suspended && MceNamespace.IsMce(namespaceUri))
            {
                Hide(i);
                switch (_inner.LocalName)
                {
                    case MceNamespace.Ignorable:
                        ignorable = _inner.Value;
                        break;
                    case MceNamespace.ProcessContent:
                        processContent = _inner.Value;
                        break;
                    case MceNamespace.MustUnderstand:
                        mustUnderstand = _inner.Value;
                        break;
                    case MceNamespace.PreserveElements:
                        preserveElements = _inner.Value;
                        break;
                    case MceNamespace.PreserveAttributes:
                        preserveAttributes = _inner.Value;
                        break;
                    default:
                        break;
                }
            }
            else if (string.Equals(namespaceUri, MceNamespace.XmlUri, StringComparison.Ordinal))
            {
                if (string.Equals(_inner.LocalName, MceNamespace.XmlLang, StringComparison.Ordinal))
                {
                    xmlLang = _inner.Value;
                }
                else if (string.Equals(_inner.LocalName, MceNamespace.XmlSpace, StringComparison.Ordinal))
                {
                    xmlSpace = ParseXmlSpace(_inner.Value);
                }
            }
        }

        if (count > 0)
        {
            _ = _inner.MoveToElement();
        }

        // The prefixes resolve on the element itself, where its own declarations are in scope.
        _contexts.Push(xmlLang, xmlSpace);
        Resolve(MceAttributeKind.Ignorable, ignorable);
        Resolve(MceAttributeKind.ProcessContent, processContent);
        Resolve(MceAttributeKind.MustUnderstand, mustUnderstand);
        Resolve(MceAttributeKind.PreserveElements, preserveElements);
        Resolve(MceAttributeKind.PreserveAttributes, preserveAttributes);
        CheckMustUnderstand();
        if (_hiddenAttributes.Count > 0)
        {
            BuildAttributeView(count);
        }
    }

    // Resolves the tokens of one MCE attribute value in the scope of the current element, adds them to its context and to the part
    // context, and reports PS0650 for each token that does not resolve (FR-PKG-231).
    private void Resolve(MceAttributeKind kind, string? value)
    {
        if (value is null)
        {
            return;
        }

        int position = 0;
        while (position < value.Length)
        {
            while (position < value.Length && MceNamespace.IsXmlWhiteSpace(value[position]))
            {
                position++;
            }

            int start = position;
            while (position < value.Length && !MceNamespace.IsXmlWhiteSpace(value[position]))
            {
                position++;
            }

            if (position == start)
            {
                break;
            }

            string token = value[start..position];
            if (!TrySplitToken(token, kind, out string prefix, out string localName))
            {
                ReportUnresolved(kind, token);
                continue;
            }

            string? namespaceUri = prefix.Length == 0
                ? (kind == MceAttributeKind.PreserveAttributes ? string.Empty : _inner.LookupNamespace(string.Empty) ?? string.Empty)
                : _inner.LookupNamespace(prefix);
            if (namespaceUri is null)
            {
                ReportUnresolved(kind, token);
                continue;
            }

            _contexts.Add(kind, new MceName(token, namespaceUri, localName));
            _partContext.Add(kind, token, namespaceUri);
        }
    }

    private void ReportUnresolved(MceAttributeKind kind, string token)
    {
        DiagnosticLocation location = CurrentLocation();
        string key = string.Create(CultureInfo.InvariantCulture, $"{location.Line}:{location.Column}:{kind}:{token}");
        _diagnostics.Report(DiagnosticDescriptors.UndeclaredMcePrefix, location, deduplicationKey: key);
    }

    private void Hide(int index)
    {
        _hiddenAttributes.Add(new HiddenAttribute(index, _inner.Name, _inner.LocalName, _inner.NamespaceURI));
    }

    // Lists the shown attributes of the current element: every index that is not hidden, in order.
    private void BuildAttributeView(int count)
    {
        int hidden = 0;
        for (int i = 0; i < count; i++)
        {
            if (hidden < _hiddenAttributes.Count && _hiddenAttributes[hidden].Index == i)
            {
                hidden++;
                continue;
            }

            _shownAttributes.Add(i);
        }

        _filtered = true;
        _attributeIndex = -1;
    }

    private void ResetAttributeView()
    {
        if (_filtered || _hiddenAttributes.Count > 0)
        {
            _filtered = false;
            _attributeIndex = -1;
            _shownAttributes.Clear();
            _hiddenAttributes.Clear();
        }
    }

    private int Shown(int i)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(i);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(i, _shownAttributes.Count);
        return _shownAttributes[i];
    }

    private bool IsHidden(string name)
    {
        foreach (HiddenAttribute attribute in _hiddenAttributes)
        {
            if (string.Equals(attribute.Name, name, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private bool IsHidden(string localName, string? namespaceUri)
    {
        string ns = namespaceUri ?? string.Empty;
        foreach (HiddenAttribute attribute in _hiddenAttributes)
        {
            if (string.Equals(attribute.LocalName, localName, StringComparison.Ordinal)
                && string.Equals(attribute.NamespaceUri, ns, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private void RestoreAttributePosition()
    {
        if (_attributeIndex < 0)
        {
            _ = _inner.MoveToElement();
        }
        else
        {
            _inner.MoveToAttribute(_shownAttributes[_attributeIndex]);
        }
    }

    private DiagnosticLocation CurrentLocation()
    {
        bool hasLine = HasLineInfo();
        return new DiagnosticLocation(
            PartName: _partName,
            Line: hasLine ? LineNumber : null,
            Column: hasLine ? LinePosition : null);
    }

    [DoesNotReturn]
    private void Fail(LimitId id, long configured, long observed)
    {
        _diagnostics.ThrowLimitExceeded(id, configured, observed, CurrentLocation());
    }

    // An attribute of the current element that the processed view does not show, by its index in the wrapped reader and its names.
    private readonly record struct HiddenAttribute(int Index, string Name, string LocalName, string NamespaceUri);
}

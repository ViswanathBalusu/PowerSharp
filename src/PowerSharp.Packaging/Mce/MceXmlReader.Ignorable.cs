// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Packaging.Mce;

/// <summary>
/// <c>mc:Ignorable</c> and <c>mc:ProcessContent</c> in the processed view (ECMA-376-3:2015 sections 10.1.1 and 10.1.2, spec 06 section 6.7
/// steps 3 and 4, FR-PKG-232, FR-PKG-233).
/// </summary>
/// <remarks>
/// <para>
/// <b>Ignored.</b> A namespace is ignored at a node when an <c>mc:Ignorable</c> in scope there names it (the node's own element included)
/// and the reader does not understand it. The MCE namespace, the XML namespace, the namespace of namespace declarations and no namespace are
/// never ignored. A reader created without an understood set understands <see cref="UnderstoodNamespaces.Default"/>.
/// </para>
/// <para>
/// <b>Elements.</b> An element in an ignored namespace is left out of the processed view with all its content, and the sink receives it
/// as raw XML with its child index (<see cref="IMcePreservationSink.OnIgnoredElement"/>). When an <c>mc:ProcessContent</c> in scope names
/// the element, by qualified name or by <c>prefix:*</c>, only the element itself is left out: its children are shown as children of its
/// parent, at the depth of the element, and the sink receives its start tag (<see cref="IMcePreservationSink.OnProcessContentWrapper"/>).
/// Wrappers nest: a lifted child can itself be a wrapper or ignored. The markup-compatibility attributes, <c>xml:lang</c> and
/// <c>xml:space</c> of a wrapper stay in scope for the children it lifts. Every element of the input is counted against
/// <see cref="ResourceLimits.MaxXmlDepth"/>, those inside ignored content included (FR-PKG-244).
/// </para>
/// <para>
/// <b>Attributes.</b> On an element that the processed view shows, an attribute in an ignored namespace is not shown, like the MCE
/// attributes, and the sink receives it (<see cref="IMcePreservationSink.OnIgnoredAttribute"/>) before the element is returned. The
/// attributes of a left-out element are part of the raw XML that the sink receives.
/// </para>
/// </remarks>
public sealed partial class MceXmlReader
{
    private const string XmlnsUri = "http://www.w3.org/2000/xmlns/";

    // Tells whether the reader understands a namespace; the default set until a constructor gives another (FR-PKG-260).
    private readonly Func<string, bool> _isUnderstood = UnderstoodNamespaces.Default.IsUnderstood;

    // The number of elements shown as children of each open shown element, the document first.
    private int[] _childCounts = new int[16];
    private int _openElements;

    // The input depths of the open mc:ProcessContent wrappers, innermost last.
    private readonly List<int> _wrapperDepths = [];

    private IMcePreservationSink? _sink;

    /// <summary>Initializes a new instance that processes <c>mc:Ignorable</c> and <c>mc:ProcessContent</c>.</summary>
    /// <param name="inner">The reader of the part, positioned before its first node; this reader disposes it.</param>
    /// <param name="scope">The operation, which gives the limits and the diagnostics.</param>
    /// <param name="isUnderstood">
    /// Tells whether a namespace is understood; content in a namespace that is ignorable and not understood is left out of the processed
    /// view. The MCE and XML namespaces are understood whatever it answers.
    /// </param>
    /// <param name="sink">The sink of the content that is left out, or <see langword="null"/>.</param>
    /// <param name="partName">The part name that diagnostics name, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="inner"/>, <paramref name="scope"/> or <paramref name="isUnderstood"/> is <see langword="null"/>.</exception>
    internal MceXmlReader(XmlReader inner, OperationScope scope, Func<string, bool> isUnderstood, IMcePreservationSink? sink, string? partName = null)
        : this(inner, scope, partName)
    {
        ArgumentNullException.ThrowIfNull(isUnderstood);
        _isUnderstood = isUnderstood;
        _sink = sink;
    }

    /// <summary>Sets the sink that receives the content left out of the processed view from the next node on.</summary>
    /// <param name="sink">The sink, or <see langword="null"/> to stop delivering.</param>
    /// <remarks>Format readers switch sinks as they move from one model node to the next.</remarks>
    public void SetPreservationSink(IMcePreservationSink? sink)
    {
        _sink = sink;
    }

    // The settings of the writer of raw XML: deterministic, a fragment, and no failure on characters that the wrapped reader let through.
    private static XmlWriterSettings CreateRawSettings()
    {
        XmlWriterSettings settings = SafeXml.CreateWriterSettings();
        settings.ConformanceLevel = ConformanceLevel.Fragment;
        settings.CheckCharacters = false;
        settings.WriteEndDocumentOnClose = false;
        return settings;
    }

    // Decides the fate of the element the wrapped reader has just read and whose context is open (spec 06 section 6.7 step 3). Returns
    // true when the processed view shows it; otherwise the element is consumed and the caller reads on.
    private bool PresentElement(bool suspended)
    {
        string namespaceUri = _inner.NamespaceURI;
        if (!suspended && IsIgnored(namespaceUri))
        {
            int childIndex = _childCounts[_openElements];
            if (_contexts.IsProcessContent(namespaceUri, _inner.LocalName))
            {
                Unwrap(childIndex);
            }
            else
            {
                Leave(childIndex);
            }

            return false;
        }

        if (!suspended)
        {
            HideIgnoredAttributes();
        }

        CountChild(_inner.IsEmptyElement);

        return true;
    }

    // Returns true when the processed view shows the end tag the wrapped reader has just read, false when it closes a wrapper.
    private bool PresentEndElement()
    {
        if (_wrapperDepths.Count > 0 && _wrapperDepths[^1] == _contexts.Depth)
        {
            _wrapperDepths.RemoveAt(_wrapperDepths.Count - 1);
            return false;
        }

        EndChildren();
        return true;
    }

    // Counts an element that is shown, and opens the count of its children unless it has no end tag.
    private void CountChild(bool isEmpty)
    {
        int[] counts = _childCounts;
        int open = _openElements;
        counts[open]++;
        if (isEmpty)
        {
            return;
        }

        if (++open == counts.Length)
        {
            Array.Resize(ref _childCounts, 2 * open);
            counts = _childCounts;
        }

        counts[open] = 0;
        _openElements = open;
    }

    // Goes back to the count of the element around the one whose end tag is shown.
    private void EndChildren()
    {
        if (_openElements > 0)
        {
            _openElements--;
        }
    }

    private bool IsIgnored(string namespaceUri)
    {
        return namespaceUri.Length != 0
            && _contexts.IsIgnorable(namespaceUri)
            && !MceNamespace.IsMce(namespaceUri)
            && !string.Equals(namespaceUri, MceNamespace.XmlUri, StringComparison.Ordinal)
            && !string.Equals(namespaceUri, XmlnsUri, StringComparison.Ordinal)
            && !_isUnderstood(namespaceUri);
    }

    // Leaves out an mc:ProcessContent wrapper: its end tag is left out when it comes, and its children are shown at its depth (FR-PKG-233).
    private void Unwrap(int childIndex)
    {
        if (_sink is not null)
        {
            DeliverWrapper(_sink, CopyStartTag(), childIndex);
        }

        if (!_inner.IsEmptyElement)
        {
            _wrapperDepths.Add(_contexts.Depth);
        }
    }

    // Leaves out an ignored element with its content, which the sink receives as raw XML (FR-PKG-232). The wrapped reader ends on the
    // element's end tag, or on the element when it is empty, so the element's context closes on the next read.
    private void Leave(int childIndex)
    {
        if (_sink is null)
        {
            Consume(writer: null);
        }
        else if (TryCopyPlain(out PlainXmlCopier copy))
        {
            string raw = Encoding.UTF8.GetString(copy.Written);
            copy.Dispose();
            DeliverIgnoredElement(_sink, raw, childIndex);
        }
        else
        {
            var builder = new StringBuilder();
            using (var text = new StringWriter(builder, CultureInfo.InvariantCulture))
            using (var writer = XmlWriter.Create(text, CreateRawSettings()))
            {
                Consume(writer);
            }

            DeliverIgnoredElement(_sink, builder.ToString(), childIndex);
        }

        _popPending = true;
    }

    // Reads to the end of the element the wrapped reader is on, copying its nodes to the writer when there is one, and counts the depth of
    // every element inside it against MaxXmlDepth.
    private void Consume(XmlWriter? writer)
    {
        int baseDepth = _contexts.Depth;
        int innerDepth = _inner.Depth;
        CopyElementStart(writer);
        if (_inner.IsEmptyElement)
        {
            writer?.WriteEndElement();
            return;
        }

        while (_inner.Read())
        {
            switch (_inner.NodeType)
            {
                case XmlNodeType.Element:
                    int depth = baseDepth + (_inner.Depth - innerDepth);
                    if (depth > _maxDepth)
                    {
                        Fail(LimitIds.MaxXmlDepth, _maxDepth, depth);
                    }

                    CopyElementStart(writer);
                    if (_inner.IsEmptyElement)
                    {
                        writer?.WriteEndElement();
                    }

                    break;
                case XmlNodeType.EndElement:
                    writer?.WriteFullEndElement();
                    if (_inner.Depth == innerDepth)
                    {
                        return;
                    }

                    break;
                case XmlNodeType.Text:
                    writer?.WriteString(_inner.Value);
                    break;
                case XmlNodeType.CDATA:
                    writer?.WriteCData(_inner.Value);
                    break;
                case XmlNodeType.Whitespace:
                case XmlNodeType.SignificantWhitespace:
                    writer?.WriteWhitespace(_inner.Value);
                    break;
                case XmlNodeType.Comment:
                    writer?.WriteComment(_inner.Value);
                    break;
                case XmlNodeType.ProcessingInstruction:
                    writer?.WriteProcessingInstruction(_inner.Name, _inner.Value);
                    break;
                default:
                    break;
            }
        }
    }

    // The start tag of the element the wrapped reader is on, with its attributes and the declarations its names need.
    private string CopyStartTag()
    {
        var builder = new StringBuilder();
        using var text = new StringWriter(builder, CultureInfo.InvariantCulture);
        using var writer = XmlWriter.Create(text, CreateRawSettings());
        CopyElementStart(writer);

        // Empty text ends the start tag with '>'; the end tag the writer adds when it is disposed is not taken.
        writer.WriteString(string.Empty);
        writer.Flush();
        return builder.ToString();
    }

    private void CopyElementStart(XmlWriter? writer)
    {
        if (writer is null)
        {
            return;
        }

        try
        {
            writer.WriteStartElement(_inner.Prefix, _inner.LocalName, _inner.NamespaceURI);
            if (_inner.AttributeCount > 0)
            {
                CopyAttributes(writer);
                _ = _inner.MoveToElement();
            }
        }
        catch (Exception exception) when (UnwritableXml.IsRefusal(exception))
        {
            // The wrapped reader accepts names that XML reserves (an element named xmlns:x), and the writer that copies the element for the
            // sink refuses them: damaged input is a corrupt document, never a raw framework exception.
            UnwritableXml.Throw(_diagnostics, CurrentLocation(), exception, "markup compatibility content that is kept as raw XML");
        }
    }

    // Hides the attributes in ignored namespaces of the element the processed view is about to show and gives them to the sink, in
    // document order (spec 06 section 6.7 step 4).
    private void HideIgnoredAttributes()
    {
        if (_contexts.InScope(MceAttributeKind.Ignorable).IsEmpty || HasOnlyPlainAttributes)
        {
            return;
        }

        int count = _inner.AttributeCount;
        bool hidden = false;
        for (int i = 0; i < count; i++)
        {
            _inner.MoveToAttribute(i);
            string namespaceUri = _inner.NamespaceURI;
            if (!IsIgnored(namespaceUri))
            {
                continue;
            }

            InsertHidden(new HiddenAttribute(i, _inner.Name, _inner.LocalName, namespaceUri));
            hidden = true;
            _sink?.OnIgnoredAttribute(namespaceUri, _inner.LocalName, _inner.Prefix, _inner.Value);
        }

        if (count > 0)
        {
            _ = _inner.MoveToElement();
        }

        if (hidden)
        {
            _shownAttributes.Clear();
            BuildAttributeView(count);
        }
    }

    // Adds a hidden attribute where its index keeps the list in order, which the attribute view needs.
    private void InsertHidden(HiddenAttribute attribute)
    {
        int position = _hiddenAttributes.Count;
        while (position > 0 && _hiddenAttributes[position - 1].Index > attribute.Index)
        {
            position--;
        }

        _hiddenAttributes.Insert(position, attribute);
    }

}

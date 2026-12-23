// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;

namespace PowerSharp.Packaging.Mce;

/// <summary>
/// Raw reading of an element that the processed view shows, for a format reader that preserves an element it does not model (spec 06 section 6.7,
/// FR-ARC-020).
/// </summary>
public sealed partial class MceXmlReader
{
    // Longer texts are rare, and their buffer is not worth keeping.
    private const int MaxKeptRawText = 64 * 1024;

    private StringBuilder? _rawText;
    private XmlWriter? _rawWriter;

    /// <summary>
    /// Reads the element that the processed view is on, with all its content, as the raw XML of the input, and leaves the reader at its end: the
    /// way an ignored element reaches the sink (<see cref="IMcePreservationSink.OnIgnoredElement"/>), for an element that the processed view
    /// shows but the format reader does not model and keeps as it is.
    /// </summary>
    /// <param name="scope">
    /// The markup-compatibility values in scope where the element goes back, as <see cref="GetPreservationScope"/> gives them while the sink
    /// receives an element: those of the parent, and the element's own <c>mc:MustUnderstand</c> in <see cref="MceScope.MustUnderstand"/>.
    /// </param>
    /// <returns>
    /// The element as XML, written as <see cref="IMcePreservationSink"/> describes raw XML: every attribute of the input, those that the processed
    /// view hides included (the markup-compatibility attributes and the attributes in ignored namespaces), and the content unprocessed, so that
    /// ignored content, <c>mc:ProcessContent</c> wrappers and <c>mc:AlternateContent</c> blocks inside it stay where they are and the sink
    /// receives none of them.
    /// </returns>
    /// <remarks>
    /// <para>
    /// After the call the reader is on the end tag of the element, or still on the element when it is empty, at the element's depth, and the next
    /// <see cref="Read"/> moves to the node that follows the element. The attributes of the element in ignored namespaces reached the sink when
    /// the reader moved to the element; they are in the returned XML as well. Every element inside is counted against
    /// <see cref="PowerSharp.Primitives.Limits.ResourceLimits.MaxXmlDepth"/> (FR-PKG-244).
    /// </para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">The reader is not on an element, or on an attribute of one.</exception>
    public string ReadRawElement(out MceScope scope)
    {
        _ = MoveToElement();
        if (_inner.NodeType != XmlNodeType.Element)
        {
            throw new InvalidOperationException("The reader must be on the start tag of an element to read it as raw XML.");
        }

        _deliveringElement = true;
        try
        {
            scope = GetPreservationScope();
        }
        finally
        {
            _deliveringElement = false;
        }

        bool empty = _inner.IsEmptyElement;

        // A page has several such elements, each of a few characters, while a writer brings large buffers: one writer serves them all. An exception leaves it in the middle
        // of an element, so it is only put back after success.
        StringBuilder builder = _rawText ?? new StringBuilder();
        XmlWriter writer = _rawWriter ?? XmlWriter.Create(new StringWriter(builder, CultureInfo.InvariantCulture), CreateRawSettings());
        _rawText = null;
        _rawWriter = null;
        Consume(writer);
        writer.Flush();
        string raw = builder.ToString();
        if (builder.Capacity <= MaxKeptRawText)
        {
            _ = builder.Clear();
            _rawText = builder;
            _rawWriter = writer;
        }

        if (!empty)
        {
            // The reader is on the end tag, which the processed view shows: what PresentEndElement does for an end tag it shows.
            ResetAttributeView();
            if (_childCounts.Count > 1)
            {
                _childCounts.RemoveAt(_childCounts.Count - 1);
            }
        }

        _popPending = true;
        return raw;
    }
}

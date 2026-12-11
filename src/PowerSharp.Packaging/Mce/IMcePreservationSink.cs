// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Packaging.Mce;

/// <summary>
/// Receives the content that the <see cref="MceXmlReader"/> leaves out of the processed view, so that it can be preserved and written back
/// (spec 06 sections 3.4 and 6.7, FR-PKG-232, FR-PKG-233).
/// </summary>
/// <remarks>
/// <para>
/// The reader calls the sink while it reads, in document order, before it returns the node that follows the content in the processed
/// view. A child index counts the elements that the processed view has shown as children of the same parent before the content, lifted
/// children of <c>mc:ProcessContent</c> wrappers included; the content goes back in front of the child with that index, or after the last
/// child when there is none. At the top level of the part the parent is the document.
/// </para>
/// <para>
/// Raw XML is written by an <see cref="System.Xml.XmlWriter"/> from the nodes as read, without indentation; the writer declares each
/// namespace that an element or attribute name of the fragment uses. Line feeds and tabs in attribute values and carriage returns are
/// written as character references, so that a reader gets the values back unchanged.
/// </para>
/// </remarks>
public interface IMcePreservationSink
{
    /// <summary>Receives an element in an ignorable, not understood namespace that the processed view leaves out, with its content.</summary>
    /// <param name="rawXml">The whole element as XML.</param>
    /// <param name="childIndex">Where the element stood among the children of its parent in the processed view.</param>
    void OnIgnoredElement(string rawXml, int childIndex);

    /// <summary>
    /// Receives an attribute in an ignorable, not understood namespace that the processed view leaves out of the element it is about to
    /// show.
    /// </summary>
    /// <param name="namespaceUri">The attribute's namespace.</param>
    /// <param name="localName">The attribute's local name.</param>
    /// <param name="prefix">The prefix the attribute was written with.</param>
    /// <param name="value">The attribute's value.</param>
    void OnIgnoredAttribute(string namespaceUri, string localName, string prefix, string value);

    /// <summary>
    /// Receives the start tag of an element named in <c>mc:ProcessContent</c> that the processed view leaves out while it shows the
    /// element's children as children of its parent.
    /// </summary>
    /// <param name="rawStartTag">The start tag with its attributes, as XML.</param>
    /// <param name="childIndex">The child index of the first lifted child.</param>
    void OnProcessContentWrapper(string rawStartTag, int childIndex);
}

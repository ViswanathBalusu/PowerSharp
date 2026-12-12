// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Packaging.Mce;

/// <summary>
/// A whole <c>mc:AlternateContent</c> element as the <see cref="MceXmlReader"/> read it, with the branch it selected, which the reader
/// delivers to <see cref="IMcePreservationSink.OnAlternateContent"/> so that the block can be written back (spec 06 sections 3.4 and 6.7,
/// FR-PKG-236, FR-PKG-281).
/// </summary>
/// <param name="RawXml">
/// The whole <c>mc:AlternateContent</c> element, every branch included, as XML that reads on its own: its start tag carries, after its own
/// attributes, the declarations of <paramref name="NamespaceContext"/> and, when <c>xml:space="preserve"</c> was in scope and the element
/// does not set <c>xml:space</c> itself, <c>xml:space="preserve"</c>.
/// </param>
/// <param name="SelectedChoice">
/// The index of the selected <c>mc:Choice</c> among the <c>mc:Choice</c> children of the block, in document order and malformed ones
/// included; -1 when the <c>mc:Fallback</c> was selected; -2 when nothing was (FR-PKG-235, FR-PKG-237).
/// </param>
/// <param name="NamespaceContext">
/// The namespace declarations in scope at the block that were made outside it, by prefix in ordinal order, the default namespace as the
/// empty prefix first: what <paramref name="RawXml"/> repeats on its start tag so that every prefix in it, those in attribute values such
/// as <c>Requires</c> and <c>mc:Ignorable</c> included, resolves as in the input.
/// </param>
public sealed record AlternateContentRecord(
    string RawXml,
    int SelectedChoice,
    IReadOnlyList<KeyValuePair<string, string>> NamespaceContext);

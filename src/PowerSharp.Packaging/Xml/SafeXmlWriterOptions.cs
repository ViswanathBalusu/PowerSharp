// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;

namespace PowerSharp.Packaging.Xml;

/// <summary>The options of the safe XML writer factory (spec 06 section 3.6, FR-PKG-446).</summary>
/// <param name="WriteDeclaration">
/// Whether the writer starts with the XML declaration and CRLF. Off for XML that is embedded in another document, such as the
/// <c>pkg:xmlData</c> content of a flat OPC file.
/// </param>
/// <param name="Standalone">
/// Whether the declaration carries <c>standalone="yes"</c>, as OOXML parts do; when <see langword="false"/> the pseudo-attribute is
/// left out.
/// </param>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed record SafeXmlWriterOptions(bool WriteDeclaration = true, bool Standalone = true)
{
    /// <summary>Gets the default options: the declaration with <c>standalone="yes"</c>, as every OOXML part has it.</summary>
    public static SafeXmlWriterOptions Default { get; } = new();
}

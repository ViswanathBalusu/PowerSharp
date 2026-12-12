// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// A conformance class of an Office Open XML presentation (ECMA-376 Part 1 clause 2, ISO/IEC 29500; spec 21 sections 3.4 and 4.7). It is the
/// class a package was read in (<c>PresentationInfo.Conformance</c>, FR-PPTX-181) and the class a save writes (<c>PptxSaveOptions.Conformance</c>,
/// FR-PPTX-182).
/// </summary>
/// <remarks>
/// The names and values are stable: they appear in the JSON of agent views and in test expectations. A class that was read from a file is never
/// <see cref="AsLoaded"/>, which only tells a save to keep the class of the source.
/// </remarks>
public enum OoxmlConformance
{
    /// <summary>Write the class the presentation was loaded in, and Transitional for a presentation made by <c>Create</c> (a save option only).</summary>
    AsLoaded = 0,

    /// <summary>Transitional: the Transitional namespaces, which Office reads and writes by default.</summary>
    Transitional = 1,

    /// <summary>Strict: the Strict namespaces (<c>http://purl.oclc.org/ooxml/…</c>) and <c>conformance="strict"</c> (FR-PPTX-183).</summary>
    Strict = 2,

    /// <summary>Transitional as ECMA-376 1st edition wrote it: no <c>conformance</c> attribute and integer forms only ([MS-OE376], FR-PPTX-185).</summary>
    Ecma376First = 3,
}

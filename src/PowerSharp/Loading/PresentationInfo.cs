// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// What <see cref="Presentation.Inspect(string, InspectOptions?)"/> learns about a document without loading it
/// (spec 01 section 5, spec 07 section 3.4).
/// </summary>
/// <remarks>
/// This is the minimal type of the entry points (T01.09.02): it reports the <see cref="Format"/> only. The encryption,
/// protection, macro, signature, slide-count, slide-size and content members of spec 07 section 3.4, and
/// <c>ReadProperties</c>, follow with the per-format inspectors of T07.15.04 (FR-DOM-305 to FR-DOM-309).
/// </remarks>
public sealed class PresentationInfo
{
    /// <summary>Initializes the information of a document of <paramref name="format"/>.</summary>
    /// <param name="format">The native format of the document.</param>
    internal PresentationInfo(DocumentFormat format)
    {
        Format = format;
    }

    /// <summary>Gets the native format of the document; never <see cref="DocumentFormat.Unknown"/>.</summary>
    public DocumentFormat Format { get; }
}

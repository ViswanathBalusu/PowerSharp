// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Text;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Export.Xps.Writer;

/// <summary>
/// The document properties that an XPS package carries as core properties (spec 28 FR-XPS-017, SR-XPS-003). The exporter does not read the
/// document model; the caller fills this record from it. A property that is <see langword="null"/> is missing.
/// </summary>
internal sealed record XpsDocumentProperties
{
    /// <summary>Gets the title of the document (<c>dc:title</c>).</summary>
    public string? Title { get; init; }

    /// <summary>Gets the author (<c>dc:creator</c>).</summary>
    public string? Author { get; init; }

    /// <summary>Gets the subject (<c>dc:subject</c>).</summary>
    public string? Subject { get; init; }

    /// <summary>Gets the keywords (<c>cp:keywords</c>).</summary>
    public string? Keywords { get; init; }

    /// <summary>Gets the comments (<c>dc:description</c>).</summary>
    public string? Comments { get; init; }

    /// <summary>Gets the category (<c>cp:category</c>).</summary>
    public string? Category { get; init; }

    /// <summary>Gets the language of the document (<c>dc:language</c>), for example <c>en-US</c>.</summary>
    public string? Language { get; init; }

    /// <summary>Gets the date of creation (<c>dcterms:created</c>).</summary>
    public DateTimeOffset? Created { get; init; }

    /// <summary>Gets the date of the last modification (<c>dcterms:modified</c>).</summary>
    public DateTimeOffset? Modified { get; init; }
}

/// <summary>
/// Writes the core properties part of an XPS package, <c>/docProps/core.xml</c> (spec 28 FR-XPS-017, SR-XPS-003), with the core properties codec
/// of <c>PowerSharp.Packaging</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Mapping (SR-XPS-003).</b> Title to <c>dc:title</c>, author to <c>dc:creator</c>, subject to <c>dc:subject</c>, keywords to
/// <c>cp:keywords</c>, comments to <c>dc:description</c>, category to <c>cp:category</c>, language to <c>dc:language</c>, created to
/// <c>dcterms:created</c> and modified to <c>dcterms:modified</c>. The codec decides the element order and the namespace prefixes. The two
/// dates are written as UTC W3CDTF to the second (<c>2024-03-05T10:00:00Z</c>): the instant is converted by its own offset, never by the host
/// time zone, and a fraction of a second is dropped.
/// </para>
/// <para>
/// <b>Missing values.</b> A value that is <see langword="null"/>, empty, or empty once the characters that XML 1.0 forbids (control characters
/// other than tab, line feed and carriage return, U+FFFE, U+FFFF, an unpaired surrogate) are removed has no element. Nothing is ever filled in:
/// the writer reads no clock, so a document without a creation or modification date has none in the package, and the output depends on the
/// properties alone. Whether a package without any value has the part at all is the caller's choice (<see cref="HasValues"/>); an empty part is
/// valid.
/// </para>
/// </remarks>
internal static class CorePropertiesWriter
{
    /// <summary>Tells whether any property has a value, so that a caller that leaves out a part with nothing in it can decide.</summary>
    /// <param name="properties">The properties, or <see langword="null"/> for none.</param>
    /// <returns><see langword="true"/> when at least one element would be written.</returns>
    public static bool HasValues(XpsDocumentProperties? properties)
    {
        if (properties is null)
        {
            return false;
        }

        CorePropertiesData data = Map(properties);
        return data.Title is not null
            || data.Creator is not null
            || data.Subject is not null
            || data.Keywords is not null
            || data.Description is not null
            || data.Category is not null
            || data.Language is not null
            || data.Created is not null
            || data.Modified is not null;
    }

    /// <summary>Maps document properties to core properties (SR-XPS-003), leaving out what is missing.</summary>
    /// <param name="properties">The properties.</param>
    /// <returns>The core properties, with <see langword="null"/> for each element that is not to be written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="properties"/> is <see langword="null"/>.</exception>
    public static CorePropertiesData Map(XpsDocumentProperties properties)
    {
        ArgumentNullException.ThrowIfNull(properties);
        return new CorePropertiesData
        {
            Title = Clean(properties.Title),
            Creator = Clean(properties.Author),
            Subject = Clean(properties.Subject),
            Keywords = Clean(properties.Keywords),
            Description = Clean(properties.Comments),
            Category = Clean(properties.Category),
            Language = Clean(properties.Language),
            Created = properties.Created is { } created ? W3cDateTime.FromUtc(created) : null,
            Modified = properties.Modified is { } modified ? W3cDateTime.FromUtc(modified) : null,
        };
    }

    /// <summary>Writes the core properties part.</summary>
    /// <param name="properties">The properties; <see langword="null"/> writes a part without elements.</param>
    /// <param name="output">The stream that receives the part, for example from <c>XpsPackageWriter.BeginCoreProperties</c>; the method does not close it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="output"/> cannot be written.</exception>
    public static void Write(XpsDocumentProperties? properties, Stream output)
    {
        ArgumentNullException.ThrowIfNull(output);
        CorePropertiesCodec.Write(properties is null ? new CorePropertiesData() : Map(properties), output);
    }

    // null for a missing value; otherwise the text without the characters that XML cannot hold.
    private static string? Clean(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        StringBuilder? builder = null;
        for (int index = 0; index < value.Length; index++)
        {
            char c = value[index];
            if (char.IsHighSurrogate(c) && index + 1 < value.Length && char.IsLowSurrogate(value[index + 1]))
            {
                builder?.Append(c).Append(value[index + 1]);
                index++;
                continue;
            }

            bool valid = c is '\t' or '\n' or '\r' or (>= ' ' and <= '\uD7FF') or (>= '\uE000' and <= '\uFFFD');
            if (valid)
            {
                builder?.Append(c);
            }
            else
            {
                builder ??= new StringBuilder(value.Length).Append(value, 0, index);
            }
        }

        string cleaned = builder is null ? value : builder.ToString();
        return cleaned.Length == 0 ? null : cleaned;
    }
}

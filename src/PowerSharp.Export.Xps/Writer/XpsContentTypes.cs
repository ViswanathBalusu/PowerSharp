// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Packaging.Opc;

namespace PowerSharp.Export.Xps.Writer;

/// <summary>
/// The content types of an XPS package (spec 28 FR-XPS-013, SR-XPS-001): the media type of each kind of part and the content-types stream
/// <c>/[Content_Types].xml</c> that declares them.
/// </summary>
/// <remarks>
/// <para>
/// <b>Defaults.</b> The extensions <c>rels</c>, <c>png</c>, <c>jpg</c>, <c>odttf</c>, <c>ttf</c>, <c>dict</c> and <c>struct</c> are always
/// declared with a <c>Default</c>, whether or not the package has a part with the extension, so that the stream does not depend on what the
/// pages happen to use. A JPEG thumbnail (<c>.jpeg</c>) adds a <c>Default</c> for <c>jpeg</c>. The stream writer of the packaging layer adds
/// the <c>xml</c> default that every OPC package gets (FR-PKG-138).
/// </para>
/// <para>
/// <b>Overrides.</b> The FixedDocumentSequence, the FixedDocument, every FixedPage and, when present, the core properties part have an
/// <c>Override</c>, because their extensions (<c>fdseq</c>, <c>fdoc</c>, <c>fpage</c>) carry no default and <c>xml</c> is not the type of the
/// core properties. Resource dictionaries and the document structure are declared through their extensions. The order is that of the
/// packaging layer: defaults sorted by extension, ordinally, then overrides sorted by part name.
/// </para>
/// </remarks>
internal static class XpsContentTypes
{
    /// <summary>The media type of the FixedDocumentSequence part.</summary>
    public const string FixedDocumentSequence = "application/vnd.ms-package.xps-fixeddocumentsequence+xml";

    /// <summary>The media type of the FixedDocument part.</summary>
    public const string FixedDocument = "application/vnd.ms-package.xps-fixeddocument+xml";

    /// <summary>The media type of a FixedPage part.</summary>
    public const string FixedPage = "application/vnd.ms-package.xps-fixedpage+xml";

    /// <summary>The media type of a resource dictionary part.</summary>
    public const string ResourceDictionary = "application/vnd.ms-package.xps-resourcedictionary+xml";

    /// <summary>The media type of the document structure part.</summary>
    public const string DocumentStructure = "application/vnd.ms-package.xps-documentstructure+xml";

    /// <summary>The media type of a plain (not obfuscated) font part.</summary>
    public const string Font = "application/vnd.ms-opentype";

    /// <summary>The media type of an obfuscated font part.</summary>
    public const string ObfuscatedFont = "application/vnd.ms-package.obfuscated-opentype";

    /// <summary>The media type of a PNG image part.</summary>
    public const string Png = "image/png";

    /// <summary>The media type of a JPEG image part.</summary>
    public const string Jpeg = "image/jpeg";

    /// <summary>The media type of the core properties part.</summary>
    public const string CoreProperties = CorePropertiesCodec.PartContentType;

    /// <summary>The media type of a relationships part.</summary>
    public const string Relationships = "application/vnd.openxmlformats-package.relationships+xml";

    /// <summary>Gets the media type of an image part or thumbnail.</summary>
    /// <param name="format">The encoding.</param>
    /// <returns><c>image/png</c> or <c>image/jpeg</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> is not a defined format.</exception>
    public static string Image(XpsImageFormat format)
    {
        return format switch
        {
            XpsImageFormat.Png => Png,
            XpsImageFormat.Jpeg => Jpeg,
            _ => throw new ArgumentOutOfRangeException(nameof(format)),
        };
    }

    /// <summary>Gets the <c>Default</c> entries of a package: extension (lowercase, no dot) to media type, sorted by extension, ordinally.</summary>
    /// <param name="thumbnail">The encoding of the thumbnail part, or <see langword="null"/> when the package has none.</param>
    /// <returns>The entries; <c>jpeg</c> is among them only for a JPEG thumbnail.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="thumbnail"/> is not a defined format.</exception>
    public static IReadOnlyList<KeyValuePair<string, string>> Defaults(XpsImageFormat? thumbnail)
    {
        var defaults = new List<KeyValuePair<string, string>>
        {
            new("dict", ResourceDictionary),
            new("jpg", Jpeg),
            new("odttf", ObfuscatedFont),
            new("png", Png),
            new("rels", Relationships),
            new("struct", DocumentStructure),
            new("ttf", Font),
        };
        if (thumbnail is { } format)
        {
            _ = Image(format);
            if (format == XpsImageFormat.Jpeg)
            {
                defaults.Add(new KeyValuePair<string, string>("jpeg", Jpeg));
                defaults.Sort(static (left, right) => string.CompareOrdinal(left.Key, right.Key));
            }
        }

        return defaults;
    }

    /// <summary>Gets the <c>Override</c> entries of a package: the parts whose media type no <c>Default</c> gives (FR-XPS-013), in part-name order.</summary>
    /// <param name="pageCount">The number of pages; the pages are <c>/Documents/1/Pages/1.fpage</c> to <c>…/&lt;pageCount&gt;.fpage</c>.</param>
    /// <param name="coreProperties"><see langword="true"/> when the package has the core properties part.</param>
    /// <returns>The entries.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pageCount"/> is below 1: a package has at least one page.</exception>
    public static IReadOnlyList<KeyValuePair<PartName, string>> Overrides(int pageCount, bool coreProperties)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pageCount, 1);
        var overrides = new List<KeyValuePair<PartName, string>>(pageCount + 3)
        {
            new(PartName.Parse(XpsPartNames.FixedDocumentSequence), FixedDocumentSequence),
            new(PartName.Parse(XpsPartNames.FixedDocument), FixedDocument),
        };
        for (int number = 1; number <= pageCount; number++)
        {
            overrides.Add(new KeyValuePair<PartName, string>(PartName.Parse(XpsPartNames.Page(number)), FixedPage));
        }

        if (coreProperties)
        {
            overrides.Add(new KeyValuePair<PartName, string>(PartName.Parse(XpsPartNames.CoreProperties), CoreProperties));
        }

        overrides.Sort(static (left, right) => left.Key.CompareTo(right.Key));
        return overrides;
    }

    /// <summary>Writes the content-types stream <c>/[Content_Types].xml</c> of an XPS package.</summary>
    /// <param name="pageCount">The number of pages, at least 1.</param>
    /// <param name="coreProperties"><see langword="true"/> when the package has the core properties part.</param>
    /// <param name="thumbnail">The encoding of the thumbnail part, or <see langword="null"/> when the package has none.</param>
    /// <param name="output">The stream that receives the part; the method does not close it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pageCount"/> is below 1, or <paramref name="thumbnail"/> is not a defined format.</exception>
    public static void Write(int pageCount, bool coreProperties, XpsImageFormat? thumbnail, Stream output)
    {
        ArgumentNullException.ThrowIfNull(output);
        ContentTypesWriter.Write(Defaults(thumbnail), Overrides(pageCount, coreProperties), output);
    }
}

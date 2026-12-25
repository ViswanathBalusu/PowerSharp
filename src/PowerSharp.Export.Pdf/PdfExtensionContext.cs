// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Export.Pdf.Diagnostics;
using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Pdf;

/// <summary>An associated file that an export extension asked for; the associated-file writer (T27.19.01) turns it into a file specification and an embedded file stream.</summary>
/// <param name="FileName">The name of the file, without a directory.</param>
/// <param name="MediaType">The media type, <c>type/subtype</c>.</param>
/// <param name="Data">The bytes of the file, a private copy.</param>
/// <param name="Relationship">The <c>/AFRelationship</c>.</param>
/// <param name="Description">The description for <c>/Desc</c>, or <see langword="null"/>.</param>
internal sealed record PdfAssociatedFileRequest(string FileName, string MediaType, byte[] Data, PdfAfRelationship Relationship, string? Description)
{
    /// <summary>Gets the <c>/AFRelationship</c> of a file that stands for a place in the PDF, or <see langword="null"/> for any other file.</summary>
    public string? ReservedRelationship { get; init; }
}

/// <summary>What the profile of the export allows an extension to add (spec 27 FR-PDF-286).</summary>
internal sealed record PdfExtensionPolicy
{
    /// <summary>Gets a policy that allows everything.</summary>
    public static PdfExtensionPolicy Unrestricted { get; } = new();

    /// <summary>Gets a value that tells whether associated files are allowed: not under PDF/A-1, PDF/A-2 and PDF/A-4 without <c>f</c>.</summary>
    public bool AllowAssociatedFiles { get; init; } = true;

    /// <summary>Gets a value that tells whether XMP properties are allowed: only when the export writes an XMP packet.</summary>
    public bool AllowXmpProperties { get; init; } = true;

    /// <summary>Gets the name of the profile for messages, for example <c>PDF/A-2b</c>.</summary>
    public string Profile { get; init; } = "the export profile";

    /// <summary>Derives the policy from the identification that the XMP packet carries.</summary>
    /// <param name="identification">The PDF/A and PDF/UA identification, or <see langword="null"/> for none.</param>
    /// <param name="xmpWritten">Whether the export writes an XMP packet.</param>
    /// <returns>The policy: associated files are forbidden for PDF/A parts 1 and 2 and for part 4 unless its conformance is <c>F</c>.</returns>
    public static PdfExtensionPolicy For(XmpIdentification? identification, bool xmpWritten)
    {
        int part = identification?.PdfAPart ?? 0;
        string? conformance = identification?.PdfAConformance;
        bool filesAllowed = part switch
        {
            1 or 2 => false,
            4 => string.Equals(conformance, "F", StringComparison.Ordinal),
            _ => true,
        };
        string profile = part == 0
            ? "the export profile"
            : "PDF/A-" + part.ToString(CultureInfo.InvariantCulture) + (conformance is null ? string.Empty : conformance.ToLowerInvariant());
        return new PdfExtensionPolicy { AllowAssociatedFiles = filesAllowed, AllowXmpProperties = xmpWritten, Profile = profile };
    }
}

/// <summary>
/// What an <see cref="IPdfExportExtension"/> can do while the export finishes (spec 27 FR-PDF-286): add associated files and XMP
/// properties, and read the SHA-256 digest of the bytes written so far. The context is valid during the call of
/// <see cref="IPdfExportExtension.OnFinishDocument"/> only; afterwards its methods throw <see cref="InvalidOperationException"/>.
/// </summary>
/// <remarks>
/// <para>
/// An addition that the profile forbids fails the export with <c>PS2726</c> (<see cref="PdfExportException"/>) when it is made: associated
/// files under PDF/A-1, PDF/A-2 and PDF/A-4 without <c>f</c>, and XMP properties when the export writes no XMP packet.
/// </para>
/// <para>
/// An XMP property goes into a schema of its own: the prefix and the namespace must not belong to a schema that the exporter fills itself
/// (<c>dc</c>, <c>pdf</c>, <c>xmp</c>, <c>xmpMM</c>, <c>xmpTPg</c>, the PDF/A, PDF/UA and PDF Declarations identification, the extension
/// schema container, and the PowerSharp custom-properties schema). For PDF/A-1, 2 and 3 the exporter declares the schema in the extension
/// schema container, with every property as external <c>Text</c> (FR-PDF-299).
/// </para>
/// </remarks>
public sealed class PdfExtensionContext
{
    private readonly PdfExtensionPolicy _policy;
    private readonly byte[] _digest;
    private readonly DiagnosticsReporter? _reporter;
    private readonly List<PdfAssociatedFileRequest> _files = [];
    private readonly List<XmpProperty> _properties = [];
    private readonly HashSet<string> _propertyKeys = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _prefixes = new(StringComparer.Ordinal);
    private bool _closed;

    internal PdfExtensionContext(PdfExtensionPolicy policy, ReadOnlySpan<byte> contentDigestSha256, DiagnosticsReporter? reporter)
    {
        ArgumentNullException.ThrowIfNull(policy);
        _policy = policy;
        _digest = contentDigestSha256.ToArray();
        _reporter = reporter;
    }

    /// <summary>Gets the SHA-256 digest, 32 bytes, over the bytes of the file written so far: the header, the pages and every object that precedes the metadata.</summary>
    public ReadOnlySpan<byte> ContentDigestSha256 => _digest;

    internal IReadOnlyList<PdfAssociatedFileRequest> AssociatedFiles => _files;

    internal IReadOnlyList<XmpProperty> XmpProperties => _properties;

    /// <summary>Asks for an associated file: it is embedded in the PDF and listed in the catalog's <c>/AF</c> with its relationship.</summary>
    /// <param name="fileName">The name of the file without a directory; not empty, at most 255 characters, without control characters, <c>/</c> and <c>\</c>.</param>
    /// <param name="mediaType">The media type, <c>type/subtype</c>, for example <c>application/json</c>.</param>
    /// <param name="data">The bytes of the file; they are copied.</param>
    /// <param name="relationship">How the file relates to the document.</param>
    /// <param name="description">A description, or <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentException">An argument is not valid.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="relationship"/> is not a defined value.</exception>
    /// <exception cref="InvalidOperationException">The call of the hook is over.</exception>
    /// <exception cref="PdfExportException">The profile forbids associated files (<c>PS2726</c>).</exception>
    public void AddAssociatedFile(string fileName, string mediaType, ReadOnlyMemory<byte> data, PdfAfRelationship relationship, string? description = null)
    {
        RequireOpen();
        ValidateFileName(fileName);
        ValidateMediaType(mediaType);
        if (!Enum.IsDefined(relationship))
        {
            throw new ArgumentOutOfRangeException(nameof(relationship), relationship, "The relationship is not a defined value.");
        }

        if (!_policy.AllowAssociatedFiles)
        {
            PdfExportException.Throw(
                _reporter,
                DiagnosticDescriptors.ExtensionAddedContentProfileForbids,
                "The extension added the associated file '" + MessageText.Sanitize(fileName) + "', which " + _policy.Profile + " forbids.");
        }

        _files.Add(new PdfAssociatedFileRequest(fileName, mediaType, data.ToArray(), relationship, description));
    }

    /// <summary>Gets a value that tells whether the profile allows associated files.</summary>
    internal bool AllowsAssociatedFiles => _policy.AllowAssociatedFiles;

    /// <summary>
    /// Reserves a place for an associated file whose bytes come when the PDF is complete, such as a signed manifest over the other bytes (spec 40 FR-ENH-161). The placeholder is in the
    /// PDF as it is given, without a filter and without a checksum, so that it can be found and written over.
    /// </summary>
    /// <param name="fileName">The name of the file, as in <see cref="AddAssociatedFile"/>.</param>
    /// <param name="mediaType">The media type.</param>
    /// <param name="placeholder">Bytes of the size of the file; they are copied.</param>
    /// <param name="relationship">The <c>/AFRelationship</c>, a name of another standard (ISO 32000-2 Table 43 allows second-class names).</param>
    /// <param name="description">The description.</param>
    /// <exception cref="InvalidOperationException">The call of the hook is over.</exception>
    /// <exception cref="PdfExportException">The profile forbids associated files (<c>PS2726</c>).</exception>
    internal void ReserveAssociatedFile(string fileName, string mediaType, ReadOnlyMemory<byte> placeholder, string relationship, string description)
    {
        AddAssociatedFile(fileName, mediaType, placeholder, PdfAfRelationship.Unspecified, description);
        _files[^1] = _files[^1] with { ReservedRelationship = relationship };
    }

    /// <summary>Asks for a simple text property in an XMP schema of the extension's own.</summary>
    /// <param name="namespaceUri">The namespace URI of the schema; not empty.</param>
    /// <param name="prefix">The prefix; an XML name without a colon that does not start with <c>xml</c>.</param>
    /// <param name="name">The local name of the property; an XML name without a colon.</param>
    /// <param name="value">The text value; characters that XML 1.0 does not allow are removed and <c>PS2725</c> is reported.</param>
    /// <exception cref="ArgumentException">A name is not valid, the prefix or the namespace belongs to a schema that the exporter fills itself, the prefix is bound to another namespace, or the property was added already.</exception>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The call of the hook is over.</exception>
    /// <exception cref="PdfExportException">The export writes no XMP packet (<c>PS2726</c>).</exception>
    public void AddXmpProperty(string namespaceUri, string prefix, string name, string value)
    {
        RequireOpen();
        ArgumentNullException.ThrowIfNull(namespaceUri);
        ArgumentNullException.ThrowIfNull(prefix);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(value);
        XmpProperty property = new(namespaceUri, prefix, name, value);
        XmpWriter.ValidateProperty(property);
        if (string.Equals(prefix, CustomPropertyWriter.SchemaPrefix, StringComparison.Ordinal)
            || string.Equals(namespaceUri, CustomPropertyWriter.SchemaNamespace, StringComparison.Ordinal))
        {
            throw new ArgumentException("The prefix or the namespace belongs to the schema of the custom document properties.", nameof(prefix));
        }

        if (_prefixes.TryGetValue(prefix, out string? bound) && !string.Equals(bound, namespaceUri, StringComparison.Ordinal))
        {
            throw new ArgumentException("The prefix '" + prefix + "' is bound to another namespace.", nameof(prefix));
        }

        if (!_policy.AllowXmpProperties)
        {
            PdfExportException.Throw(
                _reporter,
                DiagnosticDescriptors.ExtensionAddedContentProfileForbids,
                "The extension added an XMP property, but this export writes no XMP packet.");
        }

        if (!_propertyKeys.Add(namespaceUri + "\n" + name))
        {
            throw new ArgumentException("The property '" + prefix + ":" + name + "' was added already.", nameof(name));
        }

        _prefixes[prefix] = namespaceUri;
        _properties.Add(property);
    }

    internal void Close()
    {
        _closed = true;
    }

    private void RequireOpen()
    {
        if (_closed)
        {
            throw new InvalidOperationException("The extension context is valid during OnFinishDocument only.");
        }
    }

    private static void ValidateFileName(string fileName)
    {
        ArgumentException.ThrowIfNullOrEmpty(fileName);
        if (fileName.Length > 255)
        {
            throw new ArgumentException("A file name has at most 255 characters.", nameof(fileName));
        }

        foreach (char c in fileName)
        {
            if (char.IsControl(c) || c is '/' or '\\')
            {
                throw new ArgumentException("A file name has no control characters, '/' or '\\'.", nameof(fileName));
            }
        }
    }

    // type "/" subtype, each of one or more characters of RFC 6838 section 4.2 (restricted-name-chars).
    private static void ValidateMediaType(string mediaType)
    {
        ArgumentException.ThrowIfNullOrEmpty(mediaType);
        int slash = mediaType.IndexOf('/', StringComparison.Ordinal);
        bool valid = slash > 0 && slash < mediaType.Length - 1 && mediaType.IndexOf('/', slash + 1) < 0;
        if (valid)
        {
            foreach (char c in mediaType)
            {
                if (c != '/' && !(char.IsAsciiLetterOrDigit(c) || c is '!' or '#' or '$' or '&' or '-' or '^' or '_' or '.' or '+'))
                {
                    valid = false;
                    break;
                }
            }
        }

        if (!valid)
        {
            throw new ArgumentException("A media type is 'type/subtype' with letters, digits and !#$&-^_.+ only.", nameof(mediaType));
        }
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Manifest;
using PowerSharp.Packaging.Xml;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Odf;

/// <summary>Where the media type of an ODF package was read from (FR-ODP-002).</summary>
internal enum OdfMediaTypeSource
{
    /// <summary>The <c>mimetype</c> entry.</summary>
    MimetypeEntry,

    /// <summary>The media type of the root <c>manifest:file-entry</c> of <c>META-INF/manifest.xml</c>, because the <c>mimetype</c> entry was missing or unusable.</summary>
    Manifest,
}

/// <summary>One of the core XML parts of an ODF package: its name in the package and its entry in the ZIP archive.</summary>
/// <param name="Name">The entry name, as ODF spells it (<c>content.xml</c>, with no leading slash).</param>
/// <param name="Entry">The entry of the central directory; always a readable one.</param>
internal sealed record OdfPart(string Name, ZipPackageEntry Entry);

/// <summary>
/// An ODP or OTP package that is open for reading: the ZIP archive, what the package is, and where its core XML parts are (OASIS ODF 1.4
/// Part 2, packages; FR-ODP-001, FR-ODP-002, FR-ODP-005).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Open"/> reads the central directory of the ZIP archive with the reader of the packaging layer (<see cref="ZipPackageReader"/>),
/// so the archive limits, the overlap and name checks and the CRC checks of that layer apply to every entry. It then establishes what the
/// package is:
/// </para>
/// <list type="number">
/// <item><description>
/// The <c>mimetype</c> entry names the media type. A <c>mimetype</c> entry that is not the first entry of the archive, is compressed, or has
/// an extra field in its local header is accepted, and PS2301 is reported once.
/// </description></item>
/// <item><description>
/// A missing <c>mimetype</c> entry, or one whose content is not a media type (it is empty, has unprintable bytes or is longer than
/// <see cref="OdfFormatDetection.MaxMimetypeBytes"/>), is reported with PS2301 too, and the media type of the root entry of
/// <c>META-INF/manifest.xml</c> decides. Without a usable manifest root the package is not recognized.
/// </description></item>
/// <item><description>
/// Only presentation and presentation-template media types are accepted: other OpenDocument types, OpenOffice.org 1.x types and anything
/// else raise <see cref="UnsupportedFormatException"/>.
/// </description></item>
/// <item><description>
/// <c>content.xml</c> must exist, or the package is corrupt (<see cref="CorruptDocumentException"/>, FR-ODP-453). <c>styles.xml</c>,
/// <c>meta.xml</c> and <c>settings.xml</c> are optional and are simply absent from <see cref="CoreParts"/> when the package has no readable
/// entry of that name.
/// </description></item>
/// </list>
/// <para>
/// The package does not own the source stream and does not close it. Its XML parts are read through <see cref="CreateXmlReader"/>, which
/// is the safe reader of the packaging layer with DTDs ignored (ODF allows a document type declaration; nothing it names is fetched) and
/// without the non-UTF-encoding warning of OOXML parts.
/// </para>
/// </remarks>
internal sealed class OdfPackage : IDisposable
{
    private const string ContentName = "content.xml";

    /// <summary>The names of the core XML parts in the order in which they are read (FR-ODP-005): styles first, because content refers to them.</summary>
    private static readonly string[] s_coreNames = ["styles.xml", ContentName, "meta.xml", "settings.xml"];

    private static readonly SafeXmlReaderOptions s_xmlOptions = new(XmlDtdPolicy.Ignore) { ReportNonUtfEncoding = false };

    private readonly OperationScope _scope;
    private OdfManifestParse? _manifestParse;
    private OdfManifest? _manifest;

    private OdfPackage(
        ZipPackageReader zip,
        OperationScope scope,
        DocumentFormat format,
        string mediaType,
        OdfMediaTypeSource mediaTypeSource,
        ImmutableArray<OdfPart> coreParts,
        OdfManifestParse? manifestParse)
    {
        Zip = zip;
        _scope = scope;
        _manifestParse = manifestParse;
        Format = format;
        MediaType = mediaType;
        MediaTypeSource = mediaTypeSource;
        CoreParts = coreParts;
    }

    /// <summary>Gets the reader of the archive: its entries and their streams.</summary>
    public ZipPackageReader Zip { get; }

    /// <summary>Gets the format of the package: <see cref="DocumentFormat.Odp"/> or <see cref="DocumentFormat.Otp"/>.</summary>
    public DocumentFormat Format { get; }

    /// <summary>Gets a value indicating whether the package is a presentation template (OTP).</summary>
    public bool IsTemplate => Format == DocumentFormat.Otp;

    /// <summary>Gets the media type of the package as written by the producer (its letter case is kept).</summary>
    public string MediaType { get; }

    /// <summary>Gets where <see cref="MediaType"/> was read from.</summary>
    public OdfMediaTypeSource MediaTypeSource { get; }

    /// <summary>
    /// Gets the core XML parts that the package has, in the order in which they are read: <c>styles.xml</c>, <c>content.xml</c>,
    /// <c>meta.xml</c>, <c>settings.xml</c>. <c>content.xml</c> is always there.
    /// </summary>
    public ImmutableArray<OdfPart> CoreParts { get; }

    /// <summary>Gets <c>styles.xml</c>, or <see langword="null"/> when the package has none.</summary>
    public OdfPart? Styles => Find("styles.xml");

    /// <summary>Gets <c>content.xml</c>.</summary>
    public OdfPart Content => Find(ContentName)!;

    /// <summary>Gets <c>meta.xml</c>, or <see langword="null"/> when the package has none.</summary>
    public OdfPart? Meta => Find("meta.xml");

    /// <summary>Gets <c>settings.xml</c>, or <see langword="null"/> when the package has none.</summary>
    public OdfPart? Settings => Find("settings.xml");

    /// <summary>
    /// Reads <c>META-INF/manifest.xml</c> and compares it with the archive (FR-ODP-003, FR-ODP-004, FR-ODP-007), once: later calls return the same
    /// manifest. A missing or damaged manifest is reconstructed with PS2302, and a listed file that the archive lacks or an archive file that the
    /// manifest does not list is reported with PS2303, at the first call. The call is not thread-safe, like the package.
    /// </summary>
    /// <returns>The manifest to use for the package.</returns>
    /// <exception cref="ResourceLimitExceededException">The manifest or a document read to infer a media type exceeds a limit (PS0511).</exception>
    public OdfManifest GetManifest()
    {
        if (_manifest is null)
        {
            _manifestParse ??= ManifestReader.Parse(Zip, _scope);
            _manifest = ManifestReader.Reconcile(Zip, _scope, _manifestParse, MediaType);
        }

        return _manifest;
    }

    /// <summary>
    /// Opens a package from a seekable source and establishes what it is and where its core parts are.
    /// </summary>
    /// <param name="seekableSource">The ZIP archive, readable and seekable. The package does not close it, and nothing else may read it while the package is in use.</param>
    /// <param name="scope">The operation scope: limits, diagnostics, cancellation.</param>
    /// <returns>The open package; dispose it when done.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="seekableSource"/> cannot be read or sought.</exception>
    /// <exception cref="CorruptDocumentException">The source is not a readable ZIP archive (PS0610), or it has no readable <c>content.xml</c>.</exception>
    /// <exception cref="UnsupportedFormatException">The package is not an ODP or OTP package, or it uses the OpenOffice.org 1.x format.</exception>
    /// <exception cref="ResourceLimitExceededException">The archive exceeds a limit of the packaging layer (PS0511).</exception>
    public static OdfPackage Open(Stream seekableSource, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(seekableSource);
        ArgumentNullException.ThrowIfNull(scope);

        var zip = ZipPackageReader.Open(seekableSource, scope);
        try
        {
            return Create(zip, scope);
        }
        catch
        {
            zip.Dispose();
            throw;
        }
    }

    /// <summary>Finds a readable entry by its exact name (ODF names are case-sensitive and have no leading slash).</summary>
    /// <param name="name">The entry name, for example <c>Pictures/image1.png</c>.</param>
    /// <param name="entry">The entry when found.</param>
    /// <returns><see langword="true"/> when the archive has a readable entry with this name.</returns>
    public bool TryGetEntry(string name, [NotNullWhen(true)] out ZipPackageEntry? entry)
    {
        return Zip.TryGetEntry(name, out entry);
    }

    /// <summary>Opens the decompressed, monitored and CRC-checked bytes of a part.</summary>
    /// <param name="part">A part of this package.</param>
    /// <returns>A forward-only stream; dispose it when done.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="part"/> is <see langword="null"/>.</exception>
    public Stream OpenPart(OdfPart part)
    {
        ArgumentNullException.ThrowIfNull(part);
        return Zip.OpenEntry(part.Entry);
    }

    /// <summary>
    /// Creates the safe XML reader of a part: DTDs ignored, no resolver, entity expansion off, the XML limits of the operation, and invalid
    /// characters recovered with PS0692. Disposing the reader closes the part.
    /// </summary>
    /// <param name="part">A part of this package.</param>
    /// <returns>A reader positioned before the first node.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="part"/> is <see langword="null"/>.</exception>
    public XmlReader CreateXmlReader(OdfPart part)
    {
        ArgumentNullException.ThrowIfNull(part);
        return Zip.CreateXmlReader(part.Entry, s_xmlOptions, part.Name);
    }

    /// <summary>Ends the package: later opens of entries fail. The source stream stays open.</summary>
    public void Dispose()
    {
        Zip.Dispose();
    }

    private static OdfPackage Create(ZipPackageReader zip, OperationScope scope)
    {
        (string? mediaType, OdfMediaTypeSource mediaTypeSource, OdfManifestParse? manifestParse) = ReadMediaType(zip, scope);
        OdfMediaKind kind = OdfFormatDetection.Classify(mediaType);
        DocumentFormat format = OdfFormatDetection.ToFormat(kind) ?? ThrowNotPresentation(scope, kind, mediaType);

        ImmutableArray<OdfPart>.Builder parts = ImmutableArray.CreateBuilder<OdfPart>(s_coreNames.Length);
        foreach (string name in s_coreNames)
        {
            if (zip.TryGetEntry(name, out ZipPackageEntry? entry))
            {
                parts.Add(new OdfPart(name, entry));
            }
        }

        if (!zip.TryGetEntry(ContentName, out _))
        {
            ThrowMissingContent(scope);
        }

        return new OdfPackage(zip, scope, format, mediaType!, mediaTypeSource, parts.ToImmutable(), manifestParse);
    }

    // The media type of the package: the mimetype entry when it is usable, else the root entry of the manifest. PS2301 is reported once when
    // the mimetype entry is missing, unusable, misplaced, compressed or has an extra field.
    private static (string? MediaType, OdfMediaTypeSource Source, OdfManifestParse? Manifest) ReadMediaType(ZipPackageReader zip, OperationScope scope)
    {
        string? mediaType = null;
        OdfManifestParse? manifestParse = null;
        bool irregular;
        long? offset = null;
        if (zip.TryGetEntry(OdfFormatDetection.MimetypeEntryName, out ZipPackageEntry? mimetype))
        {
            offset = mimetype.LocalHeaderOffset;
            irregular = IsMisplaced(zip, mimetype) || mimetype.Method != 0 || zip.GetLocalExtraFieldLength(mimetype) > 0;
            mediaType = ReadMimetype(zip, mimetype);
            irregular |= mediaType is null;
        }
        else
        {
            irregular = true;
        }

        OdfMediaTypeSource mediaTypeSource = OdfMediaTypeSource.MimetypeEntry;
        if (mediaType is null)
        {
            mediaTypeSource = OdfMediaTypeSource.Manifest;
            manifestParse = ManifestReader.Parse(zip, scope);
            mediaType = manifestParse.RootMediaType;
        }

        if (irregular)
        {
            var location = new DiagnosticLocation(PartName: OdfFormatDetection.MimetypeEntryName, ByteOffset: offset);
            scope.Diagnostics.Report(DiagnosticDescriptors.MimetypeEntryMisplacedCompressedOrMissing, location);
        }

        return (mediaType, mediaTypeSource, manifestParse);
    }

    // The mimetype entry has to be the first entry of the archive: the one whose local header comes first, not the first of the directory.
    private static bool IsMisplaced(ZipPackageReader zip, ZipPackageEntry mimetype)
    {
        foreach (ZipPackageEntry entry in zip.Entries)
        {
            if (entry.LocalHeaderOffset < mimetype.LocalHeaderOffset)
            {
                return true;
            }
        }

        return false;
    }

    // At most MaxMimetypeBytes + 1 bytes are read, so an entry that expands to something huge costs nothing.
    private static string? ReadMimetype(ZipPackageReader zip, ZipPackageEntry mimetype)
    {
        Span<byte> buffer = stackalloc byte[OdfFormatDetection.MaxMimetypeBytes + 1];
        int length = 0;
        using (Stream stream = zip.OpenEntry(mimetype))
        {
            while (length < buffer.Length)
            {
                int read = stream.Read(buffer[length..]);
                if (read <= 0)
                {
                    break;
                }

                length += read;
            }
        }

        return OdfFormatDetection.DecodeMimetype(buffer[..length]);
    }

    private OdfPart? Find(string name)
    {
        foreach (OdfPart part in CoreParts)
        {
            if (string.Equals(part.Name, name, StringComparison.Ordinal))
            {
                return part;
            }
        }

        return null;
    }

    [DoesNotReturn]
    private static DocumentFormat ThrowNotPresentation(OperationScope scope, OdfMediaKind kind, string? mediaType)
    {
        string message;
        if (mediaType is null)
        {
            message = "The package has no usable mimetype entry and no media type in the root entry of its manifest, so it is not an OpenDocument presentation.";
        }
        else
        {
            string shown = MessageText.Sanitize(mediaType);
            message = kind switch
            {
                OdfMediaKind.LegacyOpenOffice => "The package uses the OpenOffice.org 1.x format (media type " + shown + "), which PowerSharp does not read.",
                OdfMediaKind.OtherOdf => "The package is an OpenDocument document that is not a presentation (media type " + shown + ").",
                _ => "The package is not an OpenDocument presentation (media type " + shown + ").",
            };
        }

        var location = new DiagnosticLocation(PartName: OdfFormatDetection.MimetypeEntryName);
        var exception = new UnsupportedFormatException(FormatErrorCodes.Read, message, location);
        var diagnostic = new Diagnostic
        {
            Code = FormatErrorCodes.Read,
            Severity = DiagnosticSeverity.Error,
            Category = DiagnosticCategory.Compatibility,
            Message = message,
            Location = location,
        };
        scope.Diagnostics.ReportAndThrow(diagnostic, exception);
        return default;
    }

    [DoesNotReturn]
    private static void ThrowMissingContent(OperationScope scope)
    {
        // The registry has no code for a package without content.xml (FR-ODP-453 names none). PS0610, the corrupt-package code of the
        // packaging layer, is the closest registered one; its descriptor lives in that assembly, so the code is parsed here.
        var code = DiagnosticCode.Parse("PS0610", CultureInfo.InvariantCulture);
        string message = "The ODF package has no readable content.xml.";
        var location = new DiagnosticLocation(PartName: ContentName);
        var exception = new CorruptDocumentException(code, message, location, null);
        var diagnostic = new Diagnostic
        {
            Code = code,
            Severity = DiagnosticSeverity.Error,
            Category = DiagnosticCategory.SourceCorruption,
            Message = message,
            Location = location,
        };
        scope.Diagnostics.ReportAndThrow(diagnostic, exception);
    }
}

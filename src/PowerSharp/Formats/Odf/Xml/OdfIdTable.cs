// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Odf.Xml;

/// <summary>The attribute that gave an element its identifier (FR-ODP-035).</summary>
internal enum OdfIdKind
{
    /// <summary><c>xml:id</c>, the identifier of the XML ID specification.</summary>
    XmlId,

    /// <summary><c>draw:id</c>, the identifier that drawing shapes and pages carry.</summary>
    DrawId,
}

/// <summary>
/// The identifiers of the elements of an ODF document and the references to them (FR-ODP-035), and the <c>meta:generator</c> of the document
/// (FR-ODP-036).
/// </summary>
/// <typeparam name="TElement">What an identifier resolves to: the model node, or the record of the element, that the reader built.</typeparam>
/// <remarks>
/// <para>
/// <c>xml:id</c> and <c>draw:id</c> are two separate identifier spaces: producers write the same value in both attributes of one element, which
/// is not a duplicate. Within a space a repeated identifier keeps the first element and is reported with PS2306, once for each identifier.
/// </para>
/// <para>
/// A reference can come before the element it names (a connector before the shape it ends on, an animation before its target). Readers register
/// each reference with <see cref="AddReference(OdfIdKind?, string, DiagnosticLocation?)"/>, which says whether the target is known yet, and at the
/// end of the part <see cref="ReportUnresolved"/> reports the references that never found an element (PS2306) and returns what they are. Lookups
/// with <see cref="TryResolve(OdfIdKind, string, out TElement)"/> stay valid at any time, so a reader can also resolve everything after the
/// pass. An identifier is compared exactly, after white space around it is removed; an empty one is not an identifier.
/// </para>
/// </remarks>
internal sealed class OdfIdTable<TElement>
    where TElement : class
{
    private const string XmlIdName = "xml:id";
    private const string DrawIdName = "draw:id";

    private readonly OperationScope _scope;
    private readonly Dictionary<string, TElement> _xmlIds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TElement> _drawIds = new(StringComparer.Ordinal);
    private readonly List<OdfIdReference> _references = [];
    private OdfGenerator _generator = OdfGenerator.Unknown;
    private bool _generatorRecorded;

    /// <summary>Initializes a new instance of the <see cref="OdfIdTable{TElement}"/> class.</summary>
    /// <param name="scope">The operation scope that receives the diagnostics.</param>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    public OdfIdTable(OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        _scope = scope;
    }

    /// <summary>Gets the number of identifiers registered, in both spaces.</summary>
    public int Count => _xmlIds.Count + _drawIds.Count;

    /// <summary>Gets the producer that wrote the document, <see cref="OdfGenerator.Unknown"/> until <see cref="RecordGenerator"/> is called.</summary>
    public OdfGenerator Generator => _generator;

    /// <summary>Registers an identifier. The first element of an identifier keeps it; a repeat is dropped and reported with PS2306.</summary>
    /// <param name="kind">The space of the identifier.</param>
    /// <param name="id">The identifier. A <see langword="null"/> or white-space-only value registers nothing.</param>
    /// <param name="element">What the identifier resolves to.</param>
    /// <param name="location">Where the attribute is, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the identifier is new, <see langword="false"/> when it was empty or already registered.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="element"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a member of <see cref="OdfIdKind"/>.</exception>
    public bool Register(OdfIdKind kind, string? id, TElement element, DiagnosticLocation? location = null)
    {
        ArgumentNullException.ThrowIfNull(element);
        Dictionary<string, TElement> space = Space(kind);
        string? key = Normalize(id);
        if (key is null)
        {
            return false;
        }

        if (space.TryAdd(key, element))
        {
            return true;
        }

        _scope.Diagnostics.Report(
            DiagnosticDescriptors.UnresolvedOrDuplicateReference,
            location,
            deduplicationKey: "duplicate:" + NameOf(kind) + ":" + key);
        return false;
    }

    /// <summary>
    /// Registers the <c>xml:id</c> and the <c>draw:id</c> of the element the reader is on, whatever prefixes the document gave the namespaces.
    /// </summary>
    /// <param name="reader">The reader, on an element. It is not moved.</param>
    /// <param name="element">What the identifiers resolve to.</param>
    /// <param name="partName">The part name for diagnostics, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when no identifier of the element was a duplicate.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> or <paramref name="element"/> is <see langword="null"/>.</exception>
    public bool RegisterAttributes(XmlReader reader, TElement element, string? partName = null)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(element);
        if (reader.NodeType != XmlNodeType.Element || !reader.HasAttributes)
        {
            return true;
        }

        string? xmlId = OdfNamespaces.GetAttribute(reader, OdfNamespace.Xml, "id");
        string? drawId = OdfNamespaces.GetAttribute(reader, OdfNamespace.Draw, "id");
        if (xmlId is null && drawId is null)
        {
            return true;
        }

        DiagnosticLocation? location = Locate(reader, partName);
        bool clean = true;
        if (Normalize(xmlId) is not null && !Register(OdfIdKind.XmlId, xmlId, element, location))
        {
            clean = false;
        }

        if (Normalize(drawId) is not null && !Register(OdfIdKind.DrawId, drawId, element, location))
        {
            clean = false;
        }

        return clean;
    }

    /// <summary>Looks an identifier up in one space.</summary>
    /// <param name="kind">The space.</param>
    /// <param name="id">The identifier.</param>
    /// <param name="element">The first element that registered it, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the identifier is registered.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a member of <see cref="OdfIdKind"/>.</exception>
    public bool TryResolve(OdfIdKind kind, string? id, out TElement element)
    {
        Dictionary<string, TElement> space = Space(kind);
        string? key = Normalize(id);
        if (key is not null && space.TryGetValue(key, out TElement? found))
        {
            element = found;
            return true;
        }

        element = default!;
        return false;
    }

    /// <summary>Looks an identifier up in both spaces, <c>xml:id</c> first: the form of a reference that does not say which attribute it names.</summary>
    /// <param name="id">The identifier.</param>
    /// <param name="element">The element, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the identifier is registered in either space.</returns>
    public bool TryResolve(string? id, out TElement element)
    {
        return TryResolve(OdfIdKind.XmlId, id, out element) || TryResolve(OdfIdKind.DrawId, id, out element);
    }

    /// <summary>
    /// Notes a reference to an identifier. A reference to an element that is read later is not an error; it is checked by
    /// <see cref="ReportUnresolved"/>.
    /// </summary>
    /// <param name="kind">The space the reference names, or <see langword="null"/> for either.</param>
    /// <param name="id">The identifier the reference holds.</param>
    /// <param name="location">Where the reference is, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the identifier is registered already.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is <see langword="null"/>.</exception>
    public bool AddReference(OdfIdKind? kind, string id, DiagnosticLocation? location = null)
    {
        ArgumentNullException.ThrowIfNull(id);
        bool known = kind is { } space ? TryResolve(space, id, out _) : TryResolve(id, out _);
        _references.Add(new OdfIdReference(kind, id, location));
        return known;
    }

    /// <summary>
    /// Reports with PS2306 every reference noted by <see cref="AddReference(OdfIdKind?, string, DiagnosticLocation?)"/> whose identifier is still
    /// not registered, and forgets all references. Call it when the part is read.
    /// </summary>
    /// <returns>The references that found no element, in the order they were noted.</returns>
    public IReadOnlyList<OdfIdReference> ReportUnresolved()
    {
        var unresolved = new List<OdfIdReference>();
        foreach (OdfIdReference reference in _references)
        {
            _scope.Cancellation.ThrowIfCancellationRequested();
            bool known = reference.Kind is { } space ? TryResolve(space, reference.Id, out _) : TryResolve(reference.Id, out _);
            if (known)
            {
                continue;
            }

            unresolved.Add(reference);
            string key = "unresolved:" + (reference.Kind is { } kind ? NameOf(kind) : "id") + ":" + reference.Id;
            _scope.Diagnostics.Report(DiagnosticDescriptors.UnresolvedOrDuplicateReference, reference.Location, deduplicationKey: key);
        }

        _references.Clear();
        return unresolved;
    }

    /// <summary>Records the <c>meta:generator</c> of the document. The first non-empty value is kept; a later one (a subdocument's) is ignored.</summary>
    /// <param name="value">The text of the element, or <see langword="null"/>.</param>
    /// <returns>The producer now recorded.</returns>
    public OdfGenerator RecordGenerator(string? value)
    {
        if (!_generatorRecorded)
        {
            var parsed = OdfGenerator.Parse(value);
            if (parsed.Raw.Length > 0)
            {
                _generator = parsed;
                _generatorRecorded = true;
            }
        }

        return _generator;
    }

    private Dictionary<string, TElement> Space(OdfIdKind kind)
    {
        return kind switch
        {
            OdfIdKind.XmlId => _xmlIds,
            OdfIdKind.DrawId => _drawIds,
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
    }

    private static string NameOf(OdfIdKind kind)
    {
        return kind == OdfIdKind.XmlId ? XmlIdName : DrawIdName;
    }

    private static string? Normalize(string? id)
    {
        if (id is null)
        {
            return null;
        }

        ReadOnlySpan<char> trimmed = id.AsSpan().Trim();
        if (trimmed.IsEmpty)
        {
            return null;
        }

        return trimmed.Length == id.Length ? id : trimmed.ToString();
    }

    private static DiagnosticLocation? Locate(XmlReader reader, string? partName)
    {
        if (reader is IXmlLineInfo info && info.HasLineInfo())
        {
            return new DiagnosticLocation(PartName: partName, Line: info.LineNumber, Column: info.LinePosition);
        }

        return partName is null ? null : new DiagnosticLocation(PartName: partName);
    }
}

/// <summary>A reference to an identifier, as noted by a reader (FR-ODP-035).</summary>
/// <param name="Kind">The space the reference names, or <see langword="null"/> when it names either.</param>
/// <param name="Id">The identifier the reference holds, as written.</param>
/// <param name="Location">Where the reference is, or <see langword="null"/>.</param>
internal readonly record struct OdfIdReference(OdfIdKind? Kind, string Id, DiagnosticLocation? Location);

/// <summary>The application family that wrote a document, from <c>meta:generator</c> (FR-ODP-036).</summary>
internal enum OdfProducer
{
    /// <summary>No generator, or one that PowerSharp has no rules for.</summary>
    Unknown,

    /// <summary>OpenOffice.org, Apache OpenOffice, StarOffice, StarSuite or NeoOffice.</summary>
    OpenOffice,

    /// <summary>LibreOffice, or a product built on it such as Collabora Office.</summary>
    LibreOffice,

    /// <summary>Calligra (Stage) or its predecessor KOffice.</summary>
    Calligra,

    /// <summary>PowerPoint, or another application that names itself Microsoft Office.</summary>
    MicrosoftOffice,

    /// <summary>PowerSharp itself (<c>PowerSharp/&lt;version&gt;</c>, FR-ODP-389).</summary>
    PowerSharp,
}

/// <summary>
/// The <c>meta:generator</c> string of a document split into the producer, its version and its build (FR-ODP-036), the input of the producer
/// rules such as the unitless gradient angles of FR-ODP-171.
/// </summary>
/// <remarks>
/// <para>
/// ODF leaves the form of the string to the producer. The one that matters most is that of the OpenOffice.org lineage:
/// <c>Product/version$platform Product_project/build</c>, for example <c>LibreOffice/7.6.4.1$Windows_X86_64 LibreOffice_project/e19e193</c> or
/// <c>OpenOffice.org/3.2$Win32 OpenOffice.org_project/320m12$Build-9483</c>. The text before the first <c>/</c> is the product name, the number
/// after it up to a space or <c>$</c> the version, the text after <c>$</c> up to a space the platform, and what follows the <c>/</c> of the rest
/// the build. Any part may be missing. A string without a <c>/</c> is a product name alone. The product is classified by name, ignoring case,
/// without looking at the culture.
/// </para>
/// <para>Parsing never fails: a string that is not understood is <see cref="OdfProducer.Unknown"/> with the text kept in <see cref="Raw"/>.</para>
/// </remarks>
/// <param name="Raw">The generator string as written, with white space around it removed; empty when the document has none.</param>
/// <param name="Producer">The application family.</param>
/// <param name="ProductName">The product name as written, or empty.</param>
/// <param name="Version">The version of the product (two to four numbers, a single number read as <c>n.0</c>), or <see langword="null"/>.</param>
/// <param name="Platform">The platform text after <c>$</c>, or empty.</param>
/// <param name="Build">The build text, or empty.</param>
internal readonly record struct OdfGenerator(string Raw, OdfProducer Producer, string ProductName, Version? Version, string Platform, string Build)
{
    // A generator longer than this is not a product string; the excess is dropped so that a damaged document costs nothing.
    private const int MaxLength = 512;
    private const int MaxVersionComponents = 4;
    private const int MaxVersionDigits = 9;

    /// <summary>Gets the generator of a document that names none.</summary>
    public static OdfGenerator Unknown { get; } = new(string.Empty, OdfProducer.Unknown, string.Empty, null, string.Empty, string.Empty);

    /// <summary>
    /// Gets a value indicating whether the producer is of the OpenOffice.org or the LibreOffice lineage: the producers that write unitless
    /// gradient and hatch angles in tenths of a degree (FR-ODP-171, open question 1 of chapter 23).
    /// </summary>
    public bool IsOpenOfficeLineage => Producer is OdfProducer.OpenOffice or OdfProducer.LibreOffice;

    /// <summary>Splits a <c>meta:generator</c> string.</summary>
    /// <param name="value">The text, or <see langword="null"/> when the document has no generator.</param>
    /// <returns>The parts; <see cref="Unknown"/> for a missing or empty string.</returns>
    public static OdfGenerator Parse(string? value)
    {
        if (value is null)
        {
            return Unknown;
        }

        ReadOnlySpan<char> text = value.AsSpan().Trim();
        if (text.IsEmpty)
        {
            return Unknown;
        }

        if (text.Length > MaxLength)
        {
            text = text[..MaxLength];
        }

        int slash = text.IndexOf('/');
        ReadOnlySpan<char> product = (slash < 0 ? text : text[..slash]).Trim();
        ReadOnlySpan<char> rest = slash < 0 ? default : text[(slash + 1)..];

        int versionEnd = rest.IndexOfAny('$', ' ', '\t');
        if (versionEnd < 0)
        {
            versionEnd = rest.Length;
        }

        ReadOnlySpan<char> versionText = rest[..versionEnd];
        ReadOnlySpan<char> afterVersion = rest[versionEnd..];
        ReadOnlySpan<char> platform = default;
        if (!afterVersion.IsEmpty && afterVersion[0] == '$')
        {
            afterVersion = afterVersion[1..];
            int platformEnd = afterVersion.IndexOfAny(' ', '\t');
            if (platformEnd < 0)
            {
                platformEnd = afterVersion.Length;
            }

            platform = afterVersion[..platformEnd];
            afterVersion = afterVersion[platformEnd..];
        }

        ReadOnlySpan<char> build = afterVersion.Trim();
        int buildSlash = build.IndexOf('/');
        if (buildSlash >= 0)
        {
            build = build[(buildSlash + 1)..];
        }

        string raw = text.ToString();
        return new OdfGenerator(raw, Classify(product), product.ToString(), ParseVersion(versionText), platform.ToString(), build.Trim().ToString());
    }

    private static OdfProducer Classify(ReadOnlySpan<char> product)
    {
        if (product.StartsWith("PowerSharp", StringComparison.OrdinalIgnoreCase))
        {
            return OdfProducer.PowerSharp;
        }

        if (product.StartsWith("LibreOffice", StringComparison.OrdinalIgnoreCase) || product.StartsWith("Collabora", StringComparison.OrdinalIgnoreCase))
        {
            return OdfProducer.LibreOffice;
        }

        if (product.Contains("OpenOffice", StringComparison.OrdinalIgnoreCase)
            || product.StartsWith("StarOffice", StringComparison.OrdinalIgnoreCase)
            || product.StartsWith("StarSuite", StringComparison.OrdinalIgnoreCase)
            || product.StartsWith("NeoOffice", StringComparison.OrdinalIgnoreCase))
        {
            return OdfProducer.OpenOffice;
        }

        if (product.StartsWith("Calligra", StringComparison.OrdinalIgnoreCase) || product.StartsWith("KOffice", StringComparison.OrdinalIgnoreCase))
        {
            return OdfProducer.Calligra;
        }

        if (product.Contains("PowerPoint", StringComparison.OrdinalIgnoreCase) || product.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase))
        {
            return OdfProducer.MicrosoftOffice;
        }

        return OdfProducer.Unknown;
    }

    // The leading run of numbers separated by dots: "7.6.4.1" is 7.6.4.1, "3.2m1" is 3.2, "4" is 4.0. Anything else has no version.
    private static Version? ParseVersion(ReadOnlySpan<char> text)
    {
        Span<int> parts = stackalloc int[MaxVersionComponents];
        int count = 0;
        ReadOnlySpan<char> rest = text;
        while (count < MaxVersionComponents)
        {
            int digits = 0;
            while (digits < rest.Length && rest[digits] is >= '0' and <= '9')
            {
                digits++;
            }

            if (digits == 0 || digits > MaxVersionDigits)
            {
                break;
            }

            parts[count++] = int.Parse(rest[..digits], NumberStyles.None, CultureInfo.InvariantCulture);
            rest = rest[digits..];
            if (rest.IsEmpty || rest[0] != '.')
            {
                break;
            }

            rest = rest[1..];
        }

        return count switch
        {
            0 => null,
            1 => new Version(parts[0], 0),
            2 => new Version(parts[0], parts[1]),
            3 => new Version(parts[0], parts[1], parts[2]),
            _ => new Version(parts[0], parts[1], parts[2], parts[3]),
        };
    }
}

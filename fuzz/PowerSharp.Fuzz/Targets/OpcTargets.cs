// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml;
using PowerSharp.Fuzz.Mutators;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// Part names (T06.13.02, FR-PKG-100 to FR-PKG-110, TR-PKG-016): the input is two lines of text, a candidate part name and a second text that is used as
/// another part name and as a relative reference. The target parses the first with both overloads of <see cref="PartName.TryParse(string?, out PartName, out PartNameError)"/>
/// and with <see cref="PartName.Parse(string)"/>, and when the text is a part name it checks the promises of the canonical form (ASCII, a leading slash, no
/// trailing slash, at most 1,024 characters, parsing it again changes nothing), the ZIP item name, the relationships part and its source, and the
/// relative reference that leads from one name to another. A text that is no part name is an outcome that names the first rule that it breaks.
/// </summary>
internal sealed class OpcPartNameTarget : IFuzzTarget
{
    private const string BaseName = "/ppt/slides/slide1.xml";
    private const int MaxLength = 1024;

    /// <inheritdoc />
    public string Name => "opc-part-names";

    /// <inheritdoc />
    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    /// <inheritdoc />
    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        "/ppt/slides/slide1.xml\n../media/image1.png",
        "/_rels/.rels\n/ppt/presentation.xml",
        "/ppt/slides/_rels/slide1.xml.rels\n../slideLayouts/slideLayout1.xml#top",
        "/docProps/caf\u00E9.xml\nslide2.xml",
        "/ppt/media/image%C3%A9.png\n./image2.png",
        "/a/b.xml\n/a/c/d.xml",
        "/A%2fB.xml\nhttp://example.com/x",
        "/a//b.xml\n..",
        "/a/b/\n/a/./b.xml",
        "ppt/slides/slide1.xml\n../../../x.xml",
        "/a b.xml\n?q=1",
        "/a%41.xml\n%2e%2e/x.xml",
        "/",
        "\n");

    /// <inheritdoc />
    public IReadOnlyList<string> Dictionary { get; } =
    [
        "/ppt/slides/slide1.xml", "/_rels/.rels", "/_rels/", "_rels/", ".rels", "/ppt/", "../", "./", "//", "..", "/.", "#", "#frag", "?q=1",
        "%2F", "%2f", "%5C", "%41", "%7E", "%C3%A9", "%E0%A4%A8", "%", "%G0", "\\", "\u00E9", "\U0001F600", "\uE000", "http://", "mailto:", "a:b", "\t",
    ];

    /// <inheritdoc />
    public bool CheckDeterminism => true;

    /// <inheritdoc />
    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        string text = TextInput.Decode(input);
        string[] lines = text.Split('\n', 3);
        string first = lines[0];
        string second = lines.Length > 1 ? lines[1] : string.Empty;
        var digest = new StringBuilder();

        bool parsed = PartName.TryParse(first, out PartName name, out PartNameError error);
        bool parsedSpan = PartName.TryParse(first.AsSpan(), out PartName nameFromSpan, out PartNameError errorFromSpan);
        if (parsed != parsedSpan || error != errorFromSpan || name != nameFromSpan || !string.Equals(name.Value, nameFromSpan.Value, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(ZipFuzz.Invariant($"The two overloads of TryParse disagree: {parsed}/{error} and {parsedSpan}/{errorFromSpan}."));
        }

        JudgeParse(first, parsed, name, error);
        _ = digest.Append(CultureInfo.InvariantCulture, $"{parsed}|{error}|{name.Value}\n");
        int segments = 0;
        if (parsed)
        {
            segments = JudgeName(name, digest);
        }

        // The second text as a part name: the reference from the first name to it resolves back to it.
        bool secondParsed = PartName.TryParse(second, out PartName other, out PartNameError secondError);
        _ = digest.Append(CultureInfo.InvariantCulture, $"{secondParsed}|{secondError}|{other.Value}\n");
        if (parsed && secondParsed)
        {
            string relative = name.MakeRelative(other);
            if (!name.TryResolve(relative, out PartName back) || back != other)
            {
                throw new InvalidOperationException(ZipFuzz.Invariant($"The reference '{relative}' from '{name.Value}' does not resolve to '{other.Value}'."));
            }

            _ = digest.Append(relative).Append('\n');
        }

        // The second text as a relative reference, resolved from the first name and from a fixed one.
        if (parsed)
        {
            JudgeResolve(name, second, digest);
        }

        JudgeResolve(PartName.Parse(BaseName), second, digest);
        if (PartName.TryFromZipItemName(first, out PartName fromItem, out PartNameError itemError))
        {
            if (!ZipItemRoundTrips(fromItem))
            {
                throw new InvalidOperationException("The ZIP item name of a part name does not lead back to the part name.");
            }

            _ = digest.Append(CultureInfo.InvariantCulture, $"item|{fromItem.Value}\n");
        }
        else
        {
            _ = digest.Append(CultureInfo.InvariantCulture, $"item|{itemError}\n");
        }

        string outcome = parsed ? TextInput.Ok : string.Concat("invalid-", error.ToString());
        return new FuzzRunResult(segments, outcome, ZipFuzz.HashOf(digest.ToString()));
    }

    private static void JudgeParse(string text, bool parsed, PartName name, PartNameError error)
    {
        bool threw = false;
        PartName viaParse = default;
        try
        {
            viaParse = PartName.Parse(text);
        }
        catch (FormatException)
        {
            threw = true;
        }

        if (threw == parsed)
        {
            throw new InvalidOperationException(ZipFuzz.Invariant($"Parse and TryParse disagree about '{text}': TryParse says {parsed} ({error})."));
        }

        if (parsed != (error == PartNameError.None) || (parsed && viaParse != name))
        {
            throw new InvalidOperationException("TryParse returned a result that does not fit its error value or Parse.");
        }

        if (!parsed && (name != default || name.Value.Length != 0))
        {
            throw new InvalidOperationException("TryParse returned a name for a text that is no part name.");
        }
    }

    private static int JudgeName(PartName name, StringBuilder digest)
    {
        string value = name.Value;
        if (value.Length is < 2 or > MaxLength || value[0] != '/' || value[^1] == '/')
        {
            throw new InvalidOperationException(ZipFuzz.Invariant($"The canonical form '{value}' breaks the shape of a part name."));
        }

        foreach (char c in value)
        {
            if (c is <= ' ' or >= '\u007F')
            {
                throw new InvalidOperationException(ZipFuzz.Invariant($"The canonical form '{value}' has a character that is not printable ASCII."));
            }
        }

        if (!PartName.TryParse(value, out PartName again, out _) || !string.Equals(again.Value, value, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(ZipFuzz.Invariant($"Parsing the canonical form '{value}' again changed it."));
        }

        string extension = name.Extension;
        int dot = value.LastIndexOf('.');
        string expected = dot < 0 || dot < value.LastIndexOf('/') ? string.Empty : ZipFuzz.AsciiLower(value[(dot + 1)..]);
        if (!string.Equals(extension, expected, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(ZipFuzz.Invariant($"The extension of '{value}' is '{extension}', not '{expected}'."));
        }

        if (!string.Equals(name.ToZipItemName(), value[1..], StringComparison.Ordinal))
        {
            throw new InvalidOperationException(ZipFuzz.Invariant($"The ZIP item name of '{value}' is not the name without its slash."));
        }

        if (name.TryGetRelationshipsPartName(out PartName relationships))
        {
            if (!relationships.IsRelationshipsPart || relationships != name.GetRelationshipsPartName())
            {
                throw new InvalidOperationException(ZipFuzz.Invariant($"The relationships part '{relationships.Value}' of '{value}' is not a relationships part."));
            }

            if (relationships.GetSourcePartName() is not { } source || !string.Equals(source.Value, value, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(ZipFuzz.Invariant($"The source of '{relationships.Value}' is not '{value}'."));
            }

            _ = digest.Append(relationships.Value).Append('\n');
        }
        else if (value.Length + 11 <= MaxLength)
        {
            throw new InvalidOperationException(ZipFuzz.Invariant($"'{value}' has no relationships part name although it is short enough."));
        }

        if (name.IsRelationshipsPart)
        {
            _ = digest.Append(name.GetSourcePartName()?.Value ?? "package").Append('\n');
        }
        else if (name.GetSourcePartName() is not null)
        {
            throw new InvalidOperationException(ZipFuzz.Invariant($"'{value}' is no relationships part but has a source."));
        }

        return value.Count(static c => c == '/');
    }

    private static void JudgeResolve(PartName from, string reference, StringBuilder digest)
    {
        bool resolved = from.TryResolve(reference, out PartName target);
        bool withFragment = from.TryResolve(reference, out PartName targetWithFragment, out string? fragment);
        if (resolved != withFragment || target != targetWithFragment)
        {
            throw new InvalidOperationException(ZipFuzz.Invariant($"The two overloads of TryResolve disagree about '{reference}' from '{from.Value}'."));
        }

        if (!resolved)
        {
            if (target != default || fragment is not null)
            {
                throw new InvalidOperationException(ZipFuzz.Invariant($"A reference that does not resolve left a result: '{reference}' from '{from.Value}'."));
            }

            _ = digest.Append("unresolved\n");
            return;
        }

        string value = target.Value;
        if (!PartName.TryParse(value, out PartName again, out _) || !string.Equals(again.Value, value, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(ZipFuzz.Invariant($"The reference '{reference}' from '{from.Value}' resolved to '{value}', which is no canonical part name."));
        }

        if ((fragment is not null) != reference.Contains('#', StringComparison.Ordinal))
        {
            throw new InvalidOperationException(ZipFuzz.Invariant($"The fragment of '{reference}' is wrong: {fragment ?? "null"}."));
        }

        _ = digest.Append(value).Append('|').Append(fragment ?? "-").Append('\n');
    }

    private static bool ZipItemRoundTrips(PartName name)
    {
        return PartName.TryFromZipItemName(name.ToZipItemName(), out PartName back, out _) && back == name;
    }
}

/// <summary>
/// The content types stream (T06.13.02, FR-PKG-130 to FR-PKG-139, FR-PKG-390, TR-PKG-016): the input is the <c>[Content_Types].xml</c> item of a small
/// package of fixed parts (XML parts, images with their signatures, a part without an extension, an extension in capitals), which is opened with
/// <see cref="OpcPackage.Open(Stream, PackageReadOptions, OperationScope)"/> under one of the three recovery modes. The target judges the resulting map:
/// every default extension is normalized, every override names a part of the package, and every content type is a media type, whatever the stream said,
/// including the parts that the stream does not cover and got an inferred type.
/// </summary>
internal sealed class OpcContentTypesTarget : IFuzzTarget
{
    private static readonly Lazy<(string Name, byte[] Data)[]> s_parts = new(CreateParts);

    // The relationships parts of the package that the input is the content types of: they are not parts of the model, but an override may name them.
    private static readonly HashSet<string> s_relationshipsParts = new(StringComparer.OrdinalIgnoreCase) { "/_rels/.rels", "/ppt/slides/_rels/slide1.xml.rels" };

    /// <inheritdoc />
    public string Name => "opc-content-types";

    /// <inheritdoc />
    public FuzzInputFormat InputFormat => FuzzInputFormat.Xml;

    /// <inheritdoc />
    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        ZipFuzz.ContentTypesText,
        "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"PNG\" ContentType=\"image/png\"/><Default Extension=\".jpeg\" ContentType=\"image/jpeg\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Override PartName=\"/docProps/core.xml\" ContentType=\"application/vnd.openxmlformats-package.core-properties+xml\"/></Types>",
        "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"xml\" ContentType=\"application/xml\"/><Default Extension=\"XML\" ContentType=\"text/xml\"/><Override PartName=\"/ppt/presentation.xml\" ContentType=\"text/plain; charset=&quot;utf-8&quot;\"/><Override PartName=\"/ppt/PRESENTATION.xml\" ContentType=\"text/html\"/><Override PartName=\"/missing.xml\" ContentType=\"text/plain\"/></Types>",
        "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"png\" ContentType=\"application/xml\"/><Default Extension=\"jpeg\" ContentType=\"image/png\"/><Default Extension=\"bin\"/><Default ContentType=\"a/b\"/><Override ContentType=\"a/b\"/><Override PartName=\"ppt/x.xml\" ContentType=\"a/b\"/><Override PartName=\"/ppt/slides/slide1.xml\" ContentType=\"not a media type\"/></Types>",
        "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"/>",
        "<Types xmlns=\"urn:other\"><Default Extension=\"xml\" ContentType=\"a/b\"/></Types>",
        "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"xml\" ContentType=\"a/b\"></Types>",
        "<!DOCTYPE Types [<!ENTITY e \"a/b\">]><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"xml\" ContentType=\"&e;\"/></Types>");

    /// <inheritdoc />
    public IReadOnlyList<string> Dictionary { get; } =
    [
        "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">", "</Types>", "<Default Extension=\"", "<Override PartName=\"",
        "\" ContentType=\"", "application/xml", "application/octet-stream", "image/png", "text/plain; charset=utf-8", "/ppt/presentation.xml",
        "/ppt/media/image1.png", "/docProps/core.xml", "/customXml/item1", ".png", "PNG", "/>",
    ];

    /// <inheritdoc />
    public bool CheckDeterminism => true;

    /// <inheritdoc />
    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        (string Name, byte[] Data)[] parts = s_parts.Value;
        var model = new ZipModel();
        model.Entries.Add(ZipEntryModel.CreateStored("[Content_Types].xml"u8.ToArray(), input.ToArray()));
        model.Entries.Add(ZipFuzz.Stored("_rels/.rels", ZipFuzz.PackageRelationshipsText));
        foreach ((string name, byte[] data) in parts)
        {
            model.Entries.Add(ZipFuzz.StoredBytes(name, data));
        }

        model.Renumber();
        byte[] archive = model.Write();
        var recovery = (ZipRecoveryMode)(ZipFuzz.Fnv(input) % 3);
        using var stream = new MemoryStream(archive, writable: false);
        using var package = OpcPackage.Open(stream, new PackageReadOptions { Recovery = recovery }, scope);
        return Judge(package, recovery);
    }

    private static FuzzRunResult Judge(OpcPackage package, ZipRecoveryMode recovery)
    {
        ContentTypeMap map = package.ContentTypes;
        var digest = new StringBuilder();
        _ = digest.Append(CultureInfo.InvariantCulture, $"{recovery}|{package.WasRecovered}\n");
        foreach (KeyValuePair<string, string> pair in map.Defaults.OrderBy(static p => p.Key, StringComparer.Ordinal))
        {
            if (pair.Key.Length == 0 || pair.Key[0] == '.' || pair.Key.Any(static c => char.IsAsciiLetterUpper(c)))
            {
                throw new InvalidOperationException(ZipFuzz.Invariant($"The default extension '{pair.Key}' is not normalized."));
            }

            RequireMediaType(pair.Value, "default " + pair.Key);
            _ = digest.Append(CultureInfo.InvariantCulture, $"D|{pair.Key}|{pair.Value}\n");
        }

        HashSet<PartName> names = [.. package.Parts.Select(static part => part.Name)];
        foreach (KeyValuePair<PartName, string> pair in map.Overrides.OrderBy(static p => p.Key.Value, StringComparer.Ordinal))
        {
            if (!names.Contains(pair.Key) && !(pair.Key.IsRelationshipsPart && s_relationshipsParts.Contains(pair.Key.Value)))
            {
                throw new InvalidOperationException(ZipFuzz.Invariant($"The override of '{pair.Key.Value}' names no part of the package."));
            }

            RequireMediaType(pair.Value, "override " + pair.Key.Value);
            _ = digest.Append(CultureInfo.InvariantCulture, $"O|{pair.Key.Value}|{pair.Value}\n");
        }

        foreach (OpcPart part in package.Parts.OrderBy(static p => p.Name.Value, StringComparer.Ordinal))
        {
            RequireMediaType(part.ContentType, "part " + part.Name.Value);
            string? declared = map.GetContentType(part.Name);
            if (declared is null)
            {
                throw new InvalidOperationException(ZipFuzz.Invariant($"The part '{part.Name.Value}' has no content type in the map."));
            }

            _ = digest.Append(CultureInfo.InvariantCulture, $"P|{part.Name.Value}|{part.ContentType}|{declared}\n");
        }

        return new FuzzRunResult(map.Defaults.Count + map.Overrides.Count, TextInput.Ok, ZipFuzz.HashOf(digest.ToString()));
    }

    private static void RequireMediaType(string value, string what)
    {
        if (!ContentType.TryParse(value, out _))
        {
            throw new InvalidOperationException(ZipFuzz.Invariant($"The content type of {what} is not a media type: '{value}'."));
        }
    }

    private static (string Name, byte[] Data)[] CreateParts()
    {
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D, 0x49, 0x48, 0x44, 0x52, 0, 0, 0, 1, 0, 0, 0, 1];
        byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10, 0x4A, 0x46, 0x49, 0x46, 0, 1, 1, 0, 0, 1, 0, 1, 0, 0];
        byte[] binary = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16];
        byte[] xml = Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?><r/>");
        return
        [
            ("ppt/presentation.xml", Encoding.UTF8.GetBytes(ZipFuzz.PresentationText)),
            ("ppt/slides/slide1.xml", xml),
            ("ppt/slides/_rels/slide1.xml.rels", Encoding.UTF8.GetBytes("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"/>")),
            ("ppt/media/image1.png", png),
            ("ppt/media/Image2.PNG", png),
            ("ppt/media/image3.jpeg", jpeg),
            ("ppt/media/image4.png", jpeg),
            ("ppt/media/data.bin", binary),
            ("docProps/core.xml", xml),
            ("customXml/item1", binary),
        ];
    }
}

/// <summary>
/// Relationships parts (T06.13.02, FR-PKG-150 to FR-PKG-163, TR-PKG-016): the input is read as the relationships of the package and as the relationships
/// of a slide, with options that the content of the input chooses (lenient or strict type spelling, Strict types normalized, a part-exists check, a known
/// type list). The target judges the collection: identifiers are unique names, internal targets are resolved against the source with the rule of
/// <see cref="PartName.TryResolve(string, out PartName, out string?)"/>, external targets are not resolved, and a collection that is written and read again
/// stays the same.
/// </summary>
internal sealed class OpcRelationshipsTarget : IFuzzTarget
{
    private const string SlideRelationships = "/ppt/slides/_rels/slide1.xml.rels";
    private const string ResolveBase = "/x";
    private const string RelationshipsNamespace = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string SlideType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide";
    private const string OfficeDocumentType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";

    private static readonly string[] s_knownTypes = [SlideType, OfficeDocumentType, "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image"];

    /// <inheritdoc />
    public string Name => "opc-relationships";

    /// <inheritdoc />
    public FuzzInputFormat InputFormat => FuzzInputFormat.Xml;

    /// <inheritdoc />
    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        ZipFuzz.PackageRelationshipsText,
        "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideLayout\" Target=\"../slideLayouts/slideLayout1.xml\"/><Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/image\" Target=\"../media/image1.png#frag\"/><Relationship Id=\"rId3\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink\" Target=\"https://example.com/a?b=c\" TargetMode=\"External\"/></Relationships>",
        "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://purl.oclc.org/ooxml/officeDocument/relationships/slide\" Target=\"/ppt/slides/slide2.xml\"/><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide\" Target=\"duplicate.xml\"/><Relationship Id=\"1bad\" Type=\"t\" Target=\"x.xml\"/><Relationship Type=\"t\" Target=\"no-id.xml\"/></Relationships>",
        "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"a\" Type=\"HTTP://SCHEMAS.OPENXMLFORMATS.ORG/OFFICEDOCUMENT/2006/RELATIONSHIPS/SLIDE\" Target=\"../../escape.xml\" TargetMode=\"internal\"/><Relationship Id=\"b\" Type=\"t\" Target=\"%2e%2e/x.xml\" TargetMode=\"External\"/><Relationship Id=\"c\" Type=\"t\" Target=\"\"/><Relationship Id=\"d\" Type=\"t\" Target=\"a b.xml\"/></Relationships>",
        "<Relationships xmlns=\"urn:other\"><Relationship Id=\"a\" Type=\"t\" Target=\"x.xml\"/></Relationships>",
        "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"/>",
        "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"a\" Type=\"t\" Target=\"x.xml\">");

    /// <inheritdoc />
    public IReadOnlyList<string> Dictionary { get; } =
    [
        "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">", "</Relationships>", "<Relationship ", " Id=\"rId1\"",
        " Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide\"", " Target=\"slides/slide1.xml\"", " TargetMode=\"External\"",
        " TargetMode=\"Internal\"", "../", "/ppt/", "#", "http://purl.oclc.org/ooxml/officeDocument/relationships/", "%2e", "/>",
    ];

    /// <inheritdoc />
    public bool CheckDeterminism => true;

    /// <inheritdoc />
    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        uint choice = ZipFuzz.Fnv(input);
        var digest = new StringBuilder();
        int count = 0;
        try
        {
            RelationshipCollection package = Read(input, PartName.PackageRelationships, scope, options: null);
            count += Judge(package, PartName.PackageRelationships.GetSourcePartName(), options: null, digest, scope);
            RelationshipsReadOptions options = ChooseOptions(choice);
            var slideRelationships = PartName.Parse(SlideRelationships);
            RelationshipCollection slide = Read(input, slideRelationships, scope, options);
            count += Judge(slide, slideRelationships.GetSourcePartName(), options, digest, scope);

            // A relationships part that belongs to a relationships part is not read (FR-PKG-157).
            RelationshipCollection ignored = Read(input, PartName.Parse("/ppt/_rels/_rels/presentation.xml.rels.rels"), scope, options: null);
            if (ignored.Count != 0)
            {
                throw new InvalidOperationException("The relationships of a relationships part were read.");
            }
        }
        catch (XmlException)
        {
            return new FuzzRunResult(count, "xml-error");
        }

        return new FuzzRunResult(count, TextInput.Ok, ZipFuzz.HashOf(digest.ToString()));
    }

    private static RelationshipCollection Read(ReadOnlySpan<byte> input, PartName part, OperationScope scope, RelationshipsReadOptions? options)
    {
        using var stream = new MemoryStream(input.ToArray(), writable: false);
        return RelationshipsReader.Read(stream, part, scope, options);
    }

    private static RelationshipsReadOptions ChooseOptions(uint choice)
    {
        return new RelationshipsReadOptions
        {
            Lenient = (choice & 1) == 0,
            NormalizeStrictTypes = (choice & 2) != 0,
            PartExists = (choice & 4) != 0 ? static part => (part.Value.Length & 1) == 0 : null,
            KnownTypes = (choice & 8) != 0 ? s_knownTypes : null,
        };
    }

    // An NCName by the rules of the fifth edition of XML 1.0 (names may hold the characters of the planes above U+FFFF, which XmlConvert.VerifyNCName
    // refuses, and which ADR-0008 makes normative): the first character is a letter, "_" or one of the ranges of NameStartChar, the others may also
    // be "-", ".", digits, U+00B7 and the combining ranges. There is no ":".
    private static bool IsNcName(string value)
    {
        if (value.Length == 0)
        {
            return false;
        }

        bool first = true;
        for (int i = 0; i < value.Length; i++)
        {
            int c = value[i];
            if (char.IsHighSurrogate(value[i]) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
            {
                c = char.ConvertToUtf32(value[i], value[i + 1]);
                i++;
            }

            bool start = c is (>= 'A' and <= 'Z') or '_' or (>= 'a' and <= 'z') or (>= 0xC0 and <= 0xD6) or (>= 0xD8 and <= 0xF6) or (>= 0xF8 and <= 0x2FF)
                or (>= 0x370 and <= 0x37D) or (>= 0x37F and <= 0x1FFF) or (>= 0x200C and <= 0x200D) or (>= 0x2070 and <= 0x218F) or (>= 0x2C00 and <= 0x2FEF)
                or (>= 0x3001 and <= 0xD7FF) or (>= 0xF900 and <= 0xFDCF) or (>= 0xFDF0 and <= 0xFFFD) or (>= 0x10000 and <= 0xEFFFF);
            bool other = start || c is '-' or '.' or (>= '0' and <= '9') or 0xB7 or (>= 0x300 and <= 0x36F) or (>= 0x203F and <= 0x2040);
            if (!(first ? start : other))
            {
                return false;
            }

            first = false;
        }

        return true;
    }
    private static int Judge(RelationshipCollection collection, PartName? source, RelationshipsReadOptions? options, StringBuilder digest, OperationScope scope)
    {
        if (collection.Source != source)
        {
            throw new InvalidOperationException("The collection has another source than the part that it was read from.");
        }

        PartName resolveFrom = source ?? PartName.Parse(ResolveBase);
        HashSet<string> ids = new(StringComparer.Ordinal);
        foreach (Relationship relationship in collection)
        {
            if (relationship.Id.Length == 0 || !ids.Add(relationship.Id))
            {
                throw new InvalidOperationException(ZipFuzz.Invariant($"The identifier '{relationship.Id}' is empty or used twice."));
            }

            if (!IsNcName(relationship.Id))
            {
                throw new InvalidOperationException(ZipFuzz.Invariant($"The identifier '{relationship.Id}' is not an xsd:ID."));
            }

            if (relationship.TargetMode == TargetMode.Internal)
            {
                // The package is not a part, so a target of a package relationship without a path ("" or "#fragment") denotes nothing (FR-PKG-153).
                PartName target = default;
                string? fragment = null;
                bool resolves = !(source is null && (relationship.Target.Length == 0 || relationship.Target[0] == '#'))
                    && resolveFrom.TryResolve(relationship.Target, out target, out fragment);
                if (resolves != relationship.ResolvedTarget.HasValue
                    || (resolves && (relationship.ResolvedTarget!.Value != target || !string.Equals(relationship.ResolvedTarget.Value.Value, target.Value, StringComparison.Ordinal)))
                    || !string.Equals(relationship.Fragment, resolves ? fragment : null, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(ZipFuzz.Invariant($"The target '{relationship.Target}' of '{relationship.Id}' is not resolved as TryResolve does."));
                }
            }
            else if (relationship.ResolvedTarget is not null || relationship.Fragment is not null)
            {
                throw new InvalidOperationException(ZipFuzz.Invariant($"The external target of '{relationship.Id}' was resolved."));
            }

            if (relationship.OriginalType is not null && (options?.NormalizeStrictTypes != true || string.Equals(relationship.OriginalType, relationship.Type, StringComparison.Ordinal)))
            {
                throw new InvalidOperationException(ZipFuzz.Invariant($"The relationship '{relationship.Id}' reports an original type that was not changed."));
            }

            _ = digest.Append(CultureInfo.InvariantCulture, $"{relationship.Id}|{relationship.Type}|{relationship.Target}|{relationship.TargetMode}|{relationship.ResolvedTarget?.Value}|{relationship.Fragment}|{relationship.OriginalType}\n");
        }

        if (collection.Count > 0 && collection.GetById(collection[0].Id) is null)
        {
            throw new InvalidOperationException("A relationship of the collection is not found by its identifier.");
        }

        JudgeRoundTrip(collection, source, scope);
        return collection.Count;
    }

    private static void JudgeRoundTrip(RelationshipCollection collection, PartName? source, OperationScope scope)
    {
        using var output = new MemoryStream();
        if (!RelationshipsWriter.Write(collection, output))
        {
            if (collection.Count != 0)
            {
                throw new InvalidOperationException("The writer wrote nothing for a collection that has relationships.");
            }

            return;
        }

        output.Position = 0;
        PartName part = source is { } owner ? owner.GetRelationshipsPartName() : PartName.PackageRelationships;
        RelationshipCollection again = RelationshipsReader.Read(output, part, scope);
        if (again.Count != collection.Count)
        {
            throw new InvalidOperationException(ZipFuzz.Invariant($"The collection had {collection.Count} relationships and {again.Count} after it was written and read again ({RelationshipsNamespace})."));
        }

        for (int i = 0; i < collection.Count; i++)
        {
            Relationship before = collection[i];
            Relationship after = again[i];
            if (before.Id != after.Id || before.Type != after.Type || before.Target != after.Target || before.TargetMode != after.TargetMode
                || before.ResolvedTarget != after.ResolvedTarget || before.Fragment != after.Fragment)
            {
                throw new InvalidOperationException(ZipFuzz.Invariant($"The relationship '{before.Id}' changed when it was written and read again."));
            }
        }
    }
}

/// <summary>
/// The core properties part (T06.13.02, FR-PKG-200 to FR-PKG-205, TR-PKG-016): <see cref="CorePropertiesCodec.Read(Stream, OperationScope, PartName?)"/> of
/// the input, from a seekable stream or from one that can only be read forward (which the codec copies, to look at the part twice). What it read must
/// be writable (a value that was read has no character that XML forbids, and a preserved element is well-formed), and writing it, reading the result and
/// writing that again gives the same bytes.
/// </summary>
internal sealed class OpcCorePropertiesTarget : IFuzzTarget
{
    private const string PartText = "/docProps/core.xml";

    /// <inheritdoc />
    public string Name => "opc-core-properties";

    /// <inheritdoc />
    public FuzzInputFormat InputFormat => FuzzInputFormat.Xml;

    /// <inheritdoc />
    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\" xmlns:dcterms=\"http://purl.org/dc/terms/\" xmlns:dcmitype=\"http://purl.org/dc/dcmitype/\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\"><dc:title xml:lang=\"en-US\">Quarterly review</dc:title><dc:creator>A. Author</dc:creator><cp:keywords>a, b</cp:keywords><dc:description>Notes</dc:description><cp:lastModifiedBy>B. Editor</cp:lastModifiedBy><cp:revision>3</cp:revision><dcterms:created xsi:type=\"dcterms:W3CDTF\">2024-03-01T09:30:00Z</dcterms:created><dcterms:modified xsi:type=\"dcterms:W3CDTF\">2024-03-02T10:15:30.123+02:00</dcterms:modified><cp:lastPrinted>2024-03-02T11:00:00Z</cp:lastPrinted><cp:category>Reports</cp:category><cp:contentStatus>Draft</cp:contentStatus><dc:language>en-US</dc:language><cp:version>1.0</cp:version></cp:coreProperties>",
        "<cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\"><dc:title>a</dc:title><dc:title>second title is ignored</dc:title><dc:identifier/><x:custom xmlns:x=\"urn:x\" a=\"1\"><x:child>text</x:child></x:custom></cp:coreProperties>",
        "<cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\" xmlns:dcterms=\"http://purl.org/dc/terms/\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" mc:Ignorable=\"x\"><dcterms:created xsi:type=\"dcterms:W3CDTF\">not a date</dcterms:created><dcterms:modified>2024-01-01T00:00:00.123456789Z</dcterms:modified><mc:AlternateContent><mc:Fallback/></mc:AlternateContent></cp:coreProperties>",
        "<!DOCTYPE cp:coreProperties [<!ENTITY e \"x\">]><cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\"><dc:title>&e;</dc:title></cp:coreProperties>",
        "<cp:coreProperties xmlns:cp=\"urn:other\"><cp:title>x</cp:title></cp:coreProperties>",
        "<cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\"/>",
        "<cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\"><cp:keywords>unterminated");

    /// <inheritdoc />
    public IReadOnlyList<string> Dictionary { get; } =
    [
        "<cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\">", "</cp:coreProperties>",
        "xmlns:dc=\"http://purl.org/dc/elements/1.1/\"", "xmlns:dcterms=\"http://purl.org/dc/terms/\"", "xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\"",
        "xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\"", "<dc:title>", "</dc:title>", "<dcterms:created xsi:type=\"dcterms:W3CDTF\">",
        "</dcterms:created>", "2024-03-01T09:30:00Z", "2024-02-30", "xml:lang=\"en\"", "<cp:revision>", "<![CDATA[", "]]>", "<!--", "-->", "<!DOCTYPE",
    ];

    /// <inheritdoc />
    public bool CheckDeterminism => true;

    /// <inheritdoc />
    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var part = PartName.Parse(PartText);
        byte[] bytes = input.ToArray();
        CorePropertiesData data;
        try
        {
            if ((ZipFuzz.Fnv(input) & 1) == 0)
            {
                using var seekable = new MemoryStream(bytes, writable: false);
                data = CorePropertiesCodec.Read(seekable, scope, part);
            }
            else
            {
                using var forward = new CorePropertiesForwardStream(bytes);
                data = CorePropertiesCodec.Read(forward, scope, part);
            }
        }
        catch (XmlException)
        {
            return new FuzzRunResult(0, "xml-error");
        }
        catch (ArgumentException exception) when (ZipFuzz.IsReservedPrefixDefect(exception))
        {
            return new FuzzRunResult(0, ZipFuzz.KnownDefect);
        }

        using var written = new MemoryStream();
        CorePropertiesCodec.Write(data, written);
        byte[] first = written.ToArray();
        using var reread = new MemoryStream(first, writable: false);
        CorePropertiesData again = CorePropertiesCodec.Read(reread, scope, part);
        using var rewritten = new MemoryStream();
        CorePropertiesCodec.Write(again, rewritten);
        if (!first.AsSpan().SequenceEqual(rewritten.ToArray()))
        {
            throw new InvalidOperationException("Writing the core properties that were read from the written part gives other bytes than the first write.");
        }

        int fields = CountFields(data);
        return new FuzzRunResult(fields + data.PreservedElements.Count, TextInput.Ok, ZipFuzz.HashOf(Convert.ToHexString(first)));
    }

    private static int CountFields(CorePropertiesData data)
    {
        string?[] texts = [data.Title, data.Subject, data.Creator, data.Keywords, data.Description, data.LastModifiedBy, data.Revision, data.Category, data.ContentStatus, data.Identifier, data.Language, data.Version];
        return texts.Count(static text => text is not null) + new object?[] { data.LastPrinted, data.Created, data.Modified }.Count(static value => value is not null);
    }
}

/// <summary>A readable stream that cannot seek and does not report a length, as a stream of a network or a pipe: the codecs that look at a part twice have to copy it.</summary>
internal sealed class CorePropertiesForwardStream : Stream
{
    private readonly MemoryStream _inner;

    public CorePropertiesForwardStream(byte[] bytes)
    {
        _inner = new MemoryStream(bytes, writable: false);
    }

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override void Flush()
    {
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        return _inner.Read(buffer, offset, count);
    }

    public override int Read(Span<byte> buffer)
    {
        return _inner.Read(buffer);
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        throw new NotSupportedException();
    }

    public override void SetLength(long value)
    {
        throw new NotSupportedException();
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _inner.Dispose();
        }

        base.Dispose(disposing);
    }
}

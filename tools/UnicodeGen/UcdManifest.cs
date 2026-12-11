// The UCD input set of tools/UnicodeGen (T12.07.01, FR-LYT-100): which files chapter 12 section 6.3 needs, the pinned
// versions in eng/unicode/versions.json, SHA-256 verification and loading of the verified files into property maps.
//
// Like UcdParsers.cs this file does no network access; the test project links both as source files.
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PowerSharp.UnicodeGen;

/// <summary>How a catalog file is parsed.</summary>
internal enum UcdFormat
{
    /// <summary>UnicodeData.txt.</summary>
    UnicodeData,

    /// <summary>PropertyValueAliases.txt.</summary>
    PropertyValueAliases,

    /// <summary>"code point(s) ; value" with one property per file.</summary>
    Values,

    /// <summary>"code point(s) ; Property [; value]" with several properties per file.</summary>
    NamedProperties,

    /// <summary>BidiMirroring.txt.</summary>
    BidiMirroring,

    /// <summary>BidiBrackets.txt.</summary>
    BidiBrackets,

    /// <summary>SpecialCasing.txt.</summary>
    SpecialCasing,

    /// <summary>emoji-zwj-sequences.txt.</summary>
    EmojiSequences,

    /// <summary>CaseFolding.txt.</summary>
    CaseFolding,

    /// <summary>
    /// A conformance test file or another input of the test projects (BidiTest.txt, NormalizationTest.txt, emoji-test.txt and so on).
    /// It is fetched and pinned like the others but the generator never parses it.
    /// </summary>
    TestData,
}

/// <summary>A file of the UCD input set.</summary>
/// <param name="Name">File name; also the name in eng/unicode/&lt;version&gt;/.</param>
/// <param name="RelativePath">Path below https://www.unicode.org/Public/&lt;version&gt;/.</param>
/// <param name="Format">How to parse it.</param>
/// <param name="Property">The property a <see cref="UcdFormat.Values"/> file defines; <see langword="null"/> for the other formats.</param>
internal sealed record UcdFileSpec(string Name, string RelativePath, UcdFormat Format, string? Property);

/// <summary>The files of chapter 12 section 6.3, followed by the pinned conformance test inputs (<see cref="UcdFormat.TestData"/>).</summary>
internal static class UcdCatalog
{
    /// <summary>The only host the tool downloads from.</summary>
    public const string Host = "www.unicode.org";

    /// <summary>Gets the files the generator reads, in the order of the manifest.</summary>
    public static IReadOnlyList<UcdFileSpec> Files { get; } =
    [
        new("UnicodeData.txt", "ucd/UnicodeData.txt", UcdFormat.UnicodeData, null),
        new("PropertyValueAliases.txt", "ucd/PropertyValueAliases.txt", UcdFormat.PropertyValueAliases, null),
        new("Blocks.txt", "ucd/Blocks.txt", UcdFormat.Values, "Block"),
        new("Scripts.txt", "ucd/Scripts.txt", UcdFormat.Values, "Script"),
        new("ScriptExtensions.txt", "ucd/ScriptExtensions.txt", UcdFormat.Values, "Script_Extensions"),
        new("LineBreak.txt", "ucd/LineBreak.txt", UcdFormat.Values, "Line_Break"),
        new("EastAsianWidth.txt", "ucd/EastAsianWidth.txt", UcdFormat.Values, "East_Asian_Width"),
        new("GraphemeBreakProperty.txt", "ucd/auxiliary/GraphemeBreakProperty.txt", UcdFormat.Values, "Grapheme_Cluster_Break"),
        new("WordBreakProperty.txt", "ucd/auxiliary/WordBreakProperty.txt", UcdFormat.Values, "Word_Break"),
        new("DerivedBidiClass.txt", "ucd/extracted/DerivedBidiClass.txt", UcdFormat.Values, "Bidi_Class"),
        new("DerivedJoiningType.txt", "ucd/extracted/DerivedJoiningType.txt", UcdFormat.Values, "Joining_Type"),
        new("DerivedJoiningGroup.txt", "ucd/extracted/DerivedJoiningGroup.txt", UcdFormat.Values, "Joining_Group"),
        new("VerticalOrientation.txt", "ucd/VerticalOrientation.txt", UcdFormat.Values, "Vertical_Orientation"),
        new("HangulSyllableType.txt", "ucd/HangulSyllableType.txt", UcdFormat.Values, "Hangul_Syllable_Type"),
        new("IndicSyllabicCategory.txt", "ucd/IndicSyllabicCategory.txt", UcdFormat.Values, "Indic_Syllabic_Category"),
        new("IndicPositionalCategory.txt", "ucd/IndicPositionalCategory.txt", UcdFormat.Values, "Indic_Positional_Category"),
        new("PropList.txt", "ucd/PropList.txt", UcdFormat.NamedProperties, null),
        new("DerivedCoreProperties.txt", "ucd/DerivedCoreProperties.txt", UcdFormat.NamedProperties, null),
        new("DerivedNormalizationProps.txt", "ucd/DerivedNormalizationProps.txt", UcdFormat.NamedProperties, null),
        new("emoji-data.txt", "ucd/emoji/emoji-data.txt", UcdFormat.NamedProperties, null),
        new("BidiMirroring.txt", "ucd/BidiMirroring.txt", UcdFormat.BidiMirroring, null),
        new("BidiBrackets.txt", "ucd/BidiBrackets.txt", UcdFormat.BidiBrackets, null),
        new("SpecialCasing.txt", "ucd/SpecialCasing.txt", UcdFormat.SpecialCasing, null),
        new("emoji-zwj-sequences.txt", "emoji/emoji-zwj-sequences.txt", UcdFormat.EmojiSequences, null),
        new("CaseFolding.txt", "ucd/CaseFolding.txt", UcdFormat.CaseFolding, null),

        // Conformance inputs of the test projects (spec 12 section 1, spec 36 section 3): pinned and verified, never parsed by the generator.
        new("BidiTest.txt", "ucd/BidiTest.txt", UcdFormat.TestData, null),
        new("BidiCharacterTest.txt", "ucd/BidiCharacterTest.txt", UcdFormat.TestData, null),
        new("NormalizationTest.txt", "ucd/NormalizationTest.txt", UcdFormat.TestData, null),
        new("LineBreakTest.txt", "ucd/auxiliary/LineBreakTest.txt", UcdFormat.TestData, null),
        new("GraphemeBreakTest.txt", "ucd/auxiliary/GraphemeBreakTest.txt", UcdFormat.TestData, null),
        new("WordBreakTest.txt", "ucd/auxiliary/WordBreakTest.txt", UcdFormat.TestData, null),
        new("SentenceBreakTest.txt", "ucd/auxiliary/SentenceBreakTest.txt", UcdFormat.TestData, null),
        new("SentenceBreakProperty.txt", "ucd/auxiliary/SentenceBreakProperty.txt", UcdFormat.TestData, null),
        new("emoji-test.txt", "emoji/emoji-test.txt", UcdFormat.TestData, null),
    ];

    /// <summary>Gets the download URL of a file of a Unicode version.</summary>
    /// <param name="version">Version such as "17.0.0".</param>
    /// <param name="spec">The file.</param>
    /// <returns>The URL.</returns>
    public static string UrlFor(string version, UcdFileSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return $"https://{Host}/Public/{version}/{spec.RelativePath}";
    }
}

/// <summary>A pinned file: name, source and SHA-256.</summary>
/// <param name="Name">File name.</param>
/// <param name="Url">Where the file was fetched from.</param>
/// <param name="Sha256">Lower-case hexadecimal SHA-256 of the file's bytes.</param>
internal sealed record UcdFileEntry(string Name, string Url, string Sha256);

/// <summary>The pinned files of one Unicode version.</summary>
/// <param name="Version">Version such as "17.0.0".</param>
/// <param name="Files">The files.</param>
internal sealed record UcdVersionEntry(string Version, IReadOnlyList<UcdFileEntry> Files);

/// <summary>The content of eng/unicode/versions.json.</summary>
internal sealed class UcdManifest
{
    private const int SchemaVersion = 1;

    private static readonly Regex s_version = new(@"^\d+\.\d+\.\d+$", RegexOptions.CultureInvariant);
    private static readonly Regex s_fileName = new(@"^[A-Za-z0-9][A-Za-z0-9._\-]*$", RegexOptions.CultureInvariant);
    private static readonly Regex s_hash = new("^[0-9a-f]{64}$", RegexOptions.CultureInvariant);

    /// <summary>Initializes a new instance of the <see cref="UcdManifest"/> class.</summary>
    /// <param name="current">The version the generator uses by default.</param>
    /// <param name="versions">The pinned versions.</param>
    public UcdManifest(string current, IReadOnlyList<UcdVersionEntry> versions)
    {
        Current = current;
        Versions = versions;
    }

    /// <summary>Gets the version the generator uses when none is named.</summary>
    public string Current { get; }

    /// <summary>Gets the pinned versions in ascending order.</summary>
    public IReadOnlyList<UcdVersionEntry> Versions { get; }

    /// <summary>Reads the manifest.</summary>
    /// <param name="json">File content.</param>
    /// <returns>The manifest.</returns>
    /// <exception cref="InvalidDataException">The JSON is malformed or breaks a rule of the format (version syntax, file names, https URLs on www.unicode.org, 64 hexadecimal digits, no duplicates).</exception>
    public static UcdManifest Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || RequireProperty(root, "schemaVersion").GetInt32() != SchemaVersion)
            {
                throw new InvalidDataException($"versions.json must be an object with schemaVersion {SchemaVersion}");
            }

            string current = RequireProperty(root, "current").GetString() ?? string.Empty;
            List<UcdVersionEntry> versions = [];
            foreach (JsonElement versionElement in RequireProperty(root, "versions").EnumerateArray())
            {
                string version = RequireProperty(versionElement, "version").GetString() ?? string.Empty;
                CheckVersion(version);
                if (versions.Any(v => v.Version == version))
                {
                    throw new InvalidDataException($"version {version} is listed twice");
                }

                List<UcdFileEntry> files = [];
                foreach (JsonElement fileElement in RequireProperty(versionElement, "files").EnumerateArray())
                {
                    string name = RequireProperty(fileElement, "name").GetString() ?? string.Empty;
                    string url = RequireProperty(fileElement, "url").GetString() ?? string.Empty;
                    string hash = RequireProperty(fileElement, "sha256").GetString() ?? string.Empty;
                    CheckFile(version, name, url, hash);
                    if (files.Any(f => f.Name == name))
                    {
                        throw new InvalidDataException($"{version}: file {name} is listed twice");
                    }

                    files.Add(new UcdFileEntry(name, url, hash));
                }

                versions.Add(new UcdVersionEntry(version, files));
            }

            CheckVersion(current);
            if (versions.All(v => v.Version != current))
            {
                throw new InvalidDataException($"current version {current} is not in the list of versions");
            }

            return new UcdManifest(current, versions);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("versions.json is not valid JSON: " + ex.Message, ex);
        }
        catch (InvalidOperationException ex)
        {
            throw new InvalidDataException("versions.json has a value of the wrong type: " + ex.Message, ex);
        }
        catch (FormatException ex)
        {
            throw new InvalidDataException("versions.json has a malformed value: " + ex.Message, ex);
        }
    }

    /// <summary>Finds a version.</summary>
    /// <param name="version">Version such as "17.0.0".</param>
    /// <returns>The entry or <see langword="null"/>.</returns>
    public UcdVersionEntry? Find(string version)
    {
        return Versions.FirstOrDefault(v => v.Version == version);
    }

    /// <summary>Returns a manifest in which the given version is added or replaced.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The new manifest; its current version is unchanged.</returns>
    public UcdManifest With(UcdVersionEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        List<UcdVersionEntry> versions = [.. Versions.Where(v => v.Version != entry.Version), entry];
        versions.Sort((a, b) => CompareVersions(a.Version, b.Version));
        return new UcdManifest(Current, versions);
    }

    /// <summary>Returns a manifest whose default version is the given one.</summary>
    /// <param name="version">A version of the manifest.</param>
    /// <returns>The new manifest.</returns>
    /// <exception cref="InvalidDataException">The version is not in the manifest.</exception>
    public UcdManifest WithCurrent(string version)
    {
        ArgumentNullException.ThrowIfNull(version);
        return Find(version) is null ? throw new InvalidDataException($"version {version} is not in the list of versions") : new UcdManifest(version, Versions);
    }

    /// <summary>Writes the manifest as indented JSON with LF line ends and a final newline.</summary>
    /// <returns>The JSON text; the same manifest always gives the same text.</returns>
    public string ToJson()
    {
        using MemoryStream stream = new();
        using (Utf8JsonWriter writer = new(stream, new JsonWriterOptions { Indented = true, IndentSize = 2, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", SchemaVersion);
            writer.WriteString("current", Current);
            writer.WriteStartArray("versions");
            foreach (UcdVersionEntry version in Versions)
            {
                writer.WriteStartObject();
                writer.WriteString("version", version.Version);
                writer.WriteStartArray("files");
                foreach (UcdFileEntry file in version.Files)
                {
                    writer.WriteStartObject();
                    writer.WriteString("name", file.Name);
                    writer.WriteString("url", file.Url);
                    writer.WriteString("sha256", file.Sha256);
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    /// <summary>Compares two versions numerically ("9.0.0" is below "17.0.0").</summary>
    /// <param name="a">First version.</param>
    /// <param name="b">Second version.</param>
    /// <returns>Negative, zero or positive.</returns>
    public static int CompareVersions(string a, string b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        return Version.Parse(a).CompareTo(Version.Parse(b));
    }

    private static JsonElement RequireProperty(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out JsonElement value))
        {
            throw new InvalidDataException($"versions.json lacks the property '{name}'");
        }

        return value;
    }

    private static void CheckVersion(string version)
    {
        if (!s_version.IsMatch(version))
        {
            throw new InvalidDataException($"'{version}' is not a Unicode version of the form 17.0.0");
        }
    }

    private static void CheckFile(string version, string name, string url, string hash)
    {
        if (!s_fileName.IsMatch(name))
        {
            throw new InvalidDataException($"{version}: '{name}' is not a plain file name");
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) || uri.Scheme != Uri.UriSchemeHttps || !string.Equals(uri.Host, UcdCatalog.Host, StringComparison.Ordinal))
        {
            throw new InvalidDataException($"{version}: the URL of {name} must be an https URL on {UcdCatalog.Host}");
        }

        if (!s_hash.IsMatch(hash))
        {
            throw new InvalidDataException($"{version}: the SHA-256 of {name} must be 64 lower-case hexadecimal digits");
        }
    }
}

/// <summary>Hash verification of the files in eng/unicode/&lt;version&gt;/.</summary>
internal static class UcdVerifier
{
    /// <summary>Computes the SHA-256 of a file.</summary>
    /// <param name="path">File path.</param>
    /// <returns>Lower-case hexadecimal digest.</returns>
    public static string ComputeSha256(string path)
    {
        using FileStream stream = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    /// <summary>Checks every pinned file and that every file of the catalog is pinned.</summary>
    /// <param name="directory">The folder eng/unicode/&lt;version&gt;.</param>
    /// <param name="version">The pinned version.</param>
    /// <returns>One message per problem; empty when everything matches.</returns>
    public static List<string> Verify(string directory, UcdVersionEntry version)
    {
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(version);
        List<string> problems = [];
        foreach (UcdFileSpec spec in UcdCatalog.Files)
        {
            if (version.Files.All(f => f.Name != spec.Name))
            {
                problems.Add($"{spec.Name}: not pinned in versions.json for {version.Version}");
            }
        }

        foreach (UcdFileEntry file in version.Files)
        {
            string path = Path.Combine(directory, file.Name);
            if (!File.Exists(path))
            {
                problems.Add($"{file.Name}: missing (run the fetch command)");
                continue;
            }

            string actual = ComputeSha256(path);
            if (!string.Equals(actual, file.Sha256, StringComparison.Ordinal))
            {
                problems.Add($"{file.Name}: SHA-256 mismatch, expected {file.Sha256} but the file has {actual}");
            }
        }

        return problems;
    }
}

/// <summary>The UCD files cannot be used: a hash does not match or a file is missing.</summary>
internal sealed class UcdVerificationException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="UcdVerificationException"/> class.</summary>
    /// <param name="problems">The problems.</param>
    public UcdVerificationException(IReadOnlyList<string> problems)
        : base("The UCD input does not match versions.json:" + Environment.NewLine + "  " + string.Join(Environment.NewLine + "  ", problems ?? throw new ArgumentNullException(nameof(problems))))
    {
        Problems = problems;
    }

    /// <summary>Gets the problems.</summary>
    public IReadOnlyList<string> Problems { get; }
}

/// <summary>Every property map and table that the generator reads from one verified UCD version.</summary>
internal sealed class UcdDataSet
{
    // Data lines and @missing lines of one file spell values differently (DerivedBidiClass.txt: "BN" and "Left_To_Right"), so the
    // enumerated properties are rewritten to the long names of PropertyValueAliases.txt: property name, short key of that file.
    private static readonly (string Property, string Key)[] s_enumeratedProperties =
    [
        ("General_Category", "gc"),
        ("Block", "blk"),
        ("Script", "sc"),
        ("Line_Break", "lb"),
        ("East_Asian_Width", "ea"),
        ("Grapheme_Cluster_Break", "GCB"),
        ("Word_Break", "WB"),
        ("Bidi_Class", "bc"),
        ("Joining_Type", "jt"),
        ("Joining_Group", "jg"),
        ("Vertical_Orientation", "vo"),
        ("Hangul_Syllable_Type", "hst"),
        ("Indic_Syllabic_Category", "InSC"),
        ("Indic_Positional_Category", "InPC"),
        ("InCB", "InCB"),
        ("NFD_QC", "NFD_QC"),
        ("NFC_QC", "NFC_QC"),
        ("NFKD_QC", "NFKD_QC"),
        ("NFKC_QC", "NFKC_QC"),
    ];

    private UcdDataSet()
    {
    }
    /// <summary>Gets the Unicode version, for example "17.0.0".</summary>
    public required string Version { get; init; }

    /// <summary>Gets UnicodeData.txt.</summary>
    public required UnicodeDataTable UnicodeData { get; init; }

    /// <summary>Gets PropertyValueAliases.txt.</summary>
    public required PropertyValueAliases Aliases { get; init; }

    /// <summary>
    /// Gets every enumerated and binary property by name: General_Category, Canonical_Combining_Class, Bidi_Mirrored,
    /// the Values files, and the properties of the multi-property files. Binary properties map to <see cref="UcdParsers.Yes"/>.
    /// </summary>
    public required SortedDictionary<string, RangeMap<string>> Properties { get; init; }

    /// <summary>Gets Bidi_Mirroring_Glyph.</summary>
    public required SortedDictionary<int, int> BidiMirroringGlyphs { get; init; }

    /// <summary>Gets Bidi_Paired_Bracket and Bidi_Paired_Bracket_Type.</summary>
    public required SortedDictionary<int, BidiBracket> BidiBrackets { get; init; }

    /// <summary>Gets the lines of SpecialCasing.txt.</summary>
    public required IReadOnlyList<SpecialCasingEntry> SpecialCasing { get; init; }

    /// <summary>Gets the sequences of emoji-zwj-sequences.txt.</summary>
    public required IReadOnlyList<EmojiSequence> EmojiZwjSequences { get; init; }

    /// <summary>Gets the lines of CaseFolding.txt.</summary>
    public required IReadOnlyList<CaseFoldingEntry> CaseFolding { get; init; }

    /// <summary>Gets the header of each file by file name.</summary>
    public required SortedDictionary<string, UcdHeader> Headers { get; init; }

    /// <summary>Verifies the hashes of the files in a folder and parses all of them.</summary>
    /// <param name="directory">The folder eng/unicode/&lt;version&gt;.</param>
    /// <param name="version">The pinned version.</param>
    /// <returns>The data.</returns>
    /// <exception cref="UcdVerificationException">A file is missing or does not match its SHA-256; nothing is parsed then.</exception>
    /// <exception cref="InvalidDataException">A file carries another Unicode version than the pinned one, or two files define the same property.</exception>
    /// <exception cref="InvalidDataException">A file is malformed; the message names the file and the line (the inner exception is the <see cref="UcdFormatException"/>).</exception>
    public static UcdDataSet Load(string directory, UcdVersionEntry version)
    {
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(version);
        List<string> problems = UcdVerifier.Verify(directory, version);
        if (problems.Count > 0)
        {
            throw new UcdVerificationException(problems);
        }

        SortedDictionary<string, RangeMap<string>> properties = new(StringComparer.Ordinal);
        SortedDictionary<string, UcdHeader> headers = new(StringComparer.Ordinal);
        UnicodeDataTable? unicodeData = null;
        PropertyValueAliases? aliases = null;
        SortedDictionary<int, int> mirroring = [];
        SortedDictionary<int, BidiBracket> brackets = [];
        IReadOnlyList<SpecialCasingEntry> special = [];
        IReadOnlyList<EmojiSequence> zwj = [];
        IReadOnlyList<CaseFoldingEntry> folding = [];

        foreach (UcdFileSpec spec in UcdCatalog.Files)
        {
            if (spec.Format == UcdFormat.TestData)
            {
                continue;
            }

            string text = File.ReadAllText(Path.Combine(directory, spec.Name), Encoding.UTF8);
            try
            {
                if (spec.Format == UcdFormat.UnicodeData)
                {
                    unicodeData = UcdParsers.ParseUnicodeData(text);
                    continue;
                }

                UcdDocument document = UcdReader.Read(text);
                headers.Add(spec.Name, document.Header);
                if (document.Header.Version is not null && document.Header.Version != version.Version)
                {
                    throw new InvalidDataException($"{spec.Name} is for Unicode {document.Header.Version} but versions.json pins {version.Version}");
                }

                switch (spec.Format)
                {
                    case UcdFormat.PropertyValueAliases:
                        aliases = UcdParsers.ParsePropertyValueAliases(document);
                        break;
                    case UcdFormat.Values:
                        AddProperty(properties, spec.Property ?? throw new InvalidOperationException("catalog entry without property"), UcdParsers.ParseValueMap(document), spec.Name);
                        break;
                    case UcdFormat.NamedProperties:
                        foreach ((string name, RangeMap<string> map) in UcdParsers.ParseNamedProperties(document))
                        {
                            AddProperty(properties, name, map, spec.Name);
                        }

                        break;
                    case UcdFormat.BidiMirroring:
                        mirroring = UcdParsers.ParseBidiMirroring(document);
                        break;
                    case UcdFormat.BidiBrackets:
                        brackets = UcdParsers.ParseBidiBrackets(document);
                        break;
                    case UcdFormat.SpecialCasing:
                        special = UcdParsers.ParseSpecialCasing(document);
                        break;
                    case UcdFormat.EmojiSequences:
                        zwj = UcdParsers.ParseEmojiSequences(document);
                        break;
                    case UcdFormat.CaseFolding:
                        folding = UcdParsers.ParseCaseFolding(document);
                        break;
                    default:
                        throw new InvalidOperationException($"unhandled format {spec.Format}");
                }
            }
            catch (UcdFormatException ex)
            {
                throw new InvalidDataException($"{spec.Name}: {ex.Message}", ex);
            }
        }

        UnicodeDataTable table = unicodeData ?? throw new InvalidOperationException("the catalog has no UnicodeData.txt");
        PropertyValueAliases valueAliases = aliases ?? throw new InvalidOperationException("the catalog has no PropertyValueAliases.txt");
        AddProperty(properties, "General_Category", table.GeneralCategory, "UnicodeData.txt");
        AddProperty(properties, "Bidi_Mirrored", table.BidiMirrored, "UnicodeData.txt");
        foreach ((string property, string key) in s_enumeratedProperties)
        {
            properties[property] = Canonicalize(properties[property], valueAliases, property, key);
        }

        return new UcdDataSet
        {
            Version = version.Version,
            UnicodeData = table,
            Aliases = valueAliases,
            Properties = properties,
            BidiMirroringGlyphs = mirroring,
            BidiBrackets = brackets,
            SpecialCasing = special,
            EmojiZwjSequences = zwj,
            CaseFolding = folding,
            Headers = headers,
        };
    }

    /// <summary>Checks the maps against each other.</summary>
    /// <returns>One message per inconsistency; empty when the data is consistent.</returns>
    public List<string> CrossCheck()
    {
        List<string> problems = [];

        // Every property of a Values file has a default for all of the code space.
        foreach (UcdFileSpec spec in UcdCatalog.Files.Where(s => s.Format == UcdFormat.Values))
        {
            RangeMap<string> map = Properties[spec.Property!];
            if (map.CodePointCount != CodePointRange.CodeSpaceSize)
            {
                problems.Add($"{spec.Property}: {spec.Name} covers {map.CodePointCount} of {CodePointRange.CodeSpaceSize} code points; the file has no @missing line for the rest");
            }
        }

        // Bidi_Class of UnicodeData.txt and of DerivedBidiClass.txt agree for every listed code point.
        RangeMap<string> derived = Properties["Bidi_Class"];
        foreach (UnicodeDataEntry entry in UnicodeData.Entries)
        {
            foreach (int codePoint in entry.Range.First == entry.Range.Last ? new[] { entry.Range.First } : new[] { entry.Range.First, entry.Range.Last })
            {
                Aliases.TryGetLongName("bc", entry.BidiClass, out string? expected);
                if (!derived.TryGetValue(codePoint, out string? value) || value != expected)
                {
                    problems.Add(string.Create(CultureInfo.InvariantCulture, $"Bidi_Class of U+{codePoint:X4}: UnicodeData.txt says {entry.BidiClass}, DerivedBidiClass.txt says {value ?? "nothing"}"));
                }
            }
        }

        // Every decomposition and mirroring mapping points at assigned code points.
        RangeMap<string> category = Properties["General_Category"];
        foreach ((int codePoint, UnicodeDecomposition decomposition) in UnicodeData.Decompositions)
        {
            foreach (int target in decomposition.CodePoints)
            {
                if (category.TryGetValue(target, out string? gc) && gc == "Cn")
                {
                    problems.Add(string.Create(CultureInfo.InvariantCulture, $"U+{codePoint:X4} decomposes to the unassigned U+{target:X4}"));
                }
            }
        }

        return problems;
    }

    /// <summary>Describes the loaded data, one line per property map and table.</summary>
    /// <returns>The lines.</returns>
    public List<string> Summary()
    {
        List<string> lines = [];
        lines.Add($"Unicode {Version}");
        lines.Add($"UnicodeData.txt: {UnicodeData.Entries.Count} entries ({UnicodeData.Entries.Count(e => e.Range.Count > 1)} ranges), {UnicodeData.Decompositions.Count} decompositions, {UnicodeData.SimpleUppercase.Count} uppercase, {UnicodeData.SimpleLowercase.Count} lowercase, {UnicodeData.SimpleTitlecase.Count} titlecase mappings");
        lines.Add($"PropertyValueAliases.txt: {Aliases.Count} values of {Aliases.Properties.Count()} properties");
        lines.Add($"BidiMirroring.txt: {BidiMirroringGlyphs.Count} mirroring glyphs");
        lines.Add($"BidiBrackets.txt: {BidiBrackets.Count} brackets");
        lines.Add($"SpecialCasing.txt: {SpecialCasing.Count} entries ({SpecialCasing.Count(e => e.Condition is not null)} conditional)");
        lines.Add($"emoji-zwj-sequences.txt: {EmojiZwjSequences.Count} sequences");
        lines.Add($"CaseFolding.txt: {CaseFolding.Count} entries");
        lines.Add($"Canonical_Combining_Class: {UnicodeData.CombiningClass.RangeCount} ranges");
        lines.Add($"{Properties.Count} property maps (ranges / code points with a value):");
        foreach ((string name, RangeMap<string> map) in Properties)
        {
            lines.Add($"  {name}: {map.RangeCount} / {map.CodePointCount}");
        }

        return lines;
    }

    private static RangeMap<string> Canonicalize(RangeMap<string> map, PropertyValueAliases aliases, string property, string key)
    {
        Dictionary<string, string> cache = new(StringComparer.Ordinal);
        return map.Select(value =>
        {
            if (cache.TryGetValue(value, out string? known))
            {
                return known;
            }

            if (!aliases.TryGetLongName(key, value, out string? longName))
            {
                throw new InvalidDataException($"{property}: '{value}' is not a value of the property '{key}' in PropertyValueAliases.txt");
            }

            cache.Add(value, longName);
            return longName;
        });
    }

    private static void AddProperty(SortedDictionary<string, RangeMap<string>> properties, string name, RangeMap<string> map, string fileName)
    {
        if (!properties.TryAdd(name, map))
        {
            throw new InvalidDataException($"{fileName} defines the property {name}, which another file already defines");
        }
    }
}

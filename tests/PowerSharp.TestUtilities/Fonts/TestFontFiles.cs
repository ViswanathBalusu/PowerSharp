// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json;
using PowerSharp.Testing.Corpus;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Testing.Fonts;

/// <summary>
/// The files of the bundled test font set (spec 36 FR-TST-023, FR-TST-040): open-licensed Noto fonts that cover Latin,
/// Greek, Cyrillic, CJK, Arabic, Hebrew, Devanagari, Thai and emoji. <c>corpus/fonts/test-font-set.json</c> describes the
/// set; the font files are corpus files of the group <c>public-web</c>, stored outside git in the content-addressed corpus
/// store and fetched into <c>corpus/.cache/</c> with the corpus tool.
/// </summary>
/// <example>
/// <code>
/// foreach (TestFontFile font in TestFontFiles.ForScript("arabic"))
/// {
///     byte[] bytes = File.ReadAllBytes(font.Path);
/// }
/// </code>
/// </example>
/// <remarks>
/// <para>
/// Reading the description never needs the font files. Asking for a <see cref="TestFontFile.Path"/> (or
/// <see cref="Paths"/>) does: when the file is not in the cache the test is marked inconclusive with the command that
/// fetches it, so a run without the store skips the tests that need fonts instead of failing; when the cached file has
/// another size or SHA-256 than the manifest says, the test fails (a file with a wrong hash is never used). Nothing here
/// touches the network or the system fonts (FR-TST-005).
/// </para>
/// <para>
/// This class only exposes files. <c>TestFonts.Provider</c> (T36.28.03) serves them to the font system.
/// </para>
/// </remarks>
public static class TestFontFiles
{
    /// <summary>The repository-relative path of the description of the set.</summary>
    public const string DescriptionRelativePath = "corpus/fonts/test-font-set.json";

    private static readonly Lazy<TestFontSet> s_default = new(
        () => TestFontSet.Open(CorpusCatalog.FindRepositoryRoot(AppContext.BaseDirectory)),
        LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Gets the font set of the repository the tests run in.</summary>
    /// <exception cref="CorpusException">The repository root cannot be found or the description or a manifest cannot be read.</exception>
    public static TestFontSet Default => s_default.Value;

    /// <summary>Gets the font files, in ordinal order of their corpus ids.</summary>
    public static IReadOnlyList<TestFontFile> Fonts => Default.Fonts;

    /// <summary>Gets the scripts the set must cover, with the code points that prove it.</summary>
    public static IReadOnlyList<TestFontScript> Scripts => Default.Scripts;

    /// <summary>Gets a value indicating whether every font file is in the cache. The hashes are checked when a path is asked for.</summary>
    public static bool IsFetched => Default.IsFetched;

    /// <summary>Gets the verified paths of all font files.</summary>
    /// <exception cref="AssertInconclusiveException">A font file is not in the cache: fetch the corpus and run the test again.</exception>
    /// <exception cref="AssertFailedException">A cached font file has another size or SHA-256 than the manifest.</exception>
    public static IReadOnlyList<string> Paths => Default.Paths;

    /// <summary>Gets a font by its family name or its corpus id.</summary>
    /// <param name="familyOrId">The family (<c>Noto Sans Arabic</c>) or the corpus id (<c>public-web/noto-sans-arabic-regular.ttf</c>).</param>
    /// <returns>The font.</returns>
    /// <exception cref="CorpusException">The set has no such font.</exception>
    public static TestFontFile Get(string familyOrId)
    {
        return Default.Get(familyOrId);
    }

    /// <summary>Gets the fonts that cover a script.</summary>
    /// <param name="script">The script name of <see cref="Scripts"/>, for example <c>cjk</c> or <c>emoji</c>.</param>
    /// <returns>The fonts, in ordinal order of their ids; empty when the set has no such script.</returns>
    public static IReadOnlyList<TestFontFile> ForScript(string script)
    {
        return Default.ForScript(script);
    }

    /// <summary>Opens the font set of another repository tree, which is how the tests of this class work on a fixture.</summary>
    /// <param name="repositoryRoot">The directory that holds <c>corpus/</c>.</param>
    /// <returns>The set.</returns>
    /// <exception cref="CorpusException">The description or a manifest cannot be read, or they disagree.</exception>
    public static TestFontSet Open(string repositoryRoot)
    {
        return TestFontSet.Open(repositoryRoot);
    }
}

/// <summary>The bundled test font set of one repository tree: its description in <c>corpus/fonts/test-font-set.json</c> joined with the corpus manifests and cache.</summary>
public sealed class TestFontSet
{
    private static readonly JsonDocumentOptions s_strictJson = new()
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
        AllowDuplicateProperties = false,
    };

    private readonly TestFontFile[] _fonts;
    private readonly TestFontScript[] _scripts;

    private TestFontSet(string repositoryRoot, TestFontFile[] fonts, TestFontScript[] scripts)
    {
        RepositoryRoot = repositoryRoot;
        _fonts = fonts;
        _scripts = scripts;
    }

    /// <summary>Gets the repository root, the directory that holds <c>corpus/</c>.</summary>
    public string RepositoryRoot { get; }

    /// <summary>Gets the font files, in ordinal order of their corpus ids.</summary>
    public IReadOnlyList<TestFontFile> Fonts => _fonts;

    /// <summary>Gets the scripts the set covers, in the order of the description.</summary>
    public IReadOnlyList<TestFontScript> Scripts => _scripts;

    /// <summary>Gets a value indicating whether every font file is in the cache. The hashes are checked when a path is asked for.</summary>
    public bool IsFetched => _fonts.All(static f => f.IsFetched);

    /// <summary>Gets the verified paths of all font files.</summary>
    /// <exception cref="AssertInconclusiveException">A font file is not in the cache.</exception>
    /// <exception cref="AssertFailedException">A cached font file has another size or SHA-256 than the manifest.</exception>
    public IReadOnlyList<string> Paths => [.. _fonts.Select(static f => f.Path)];

    /// <summary>Reads the description of a repository tree.</summary>
    /// <param name="repositoryRoot">The directory that holds <c>corpus/</c>.</param>
    /// <returns>The set.</returns>
    /// <exception cref="CorpusException">The description or a manifest cannot be read, a font or its license file is not an active corpus file, or the description and the manifest disagree on a hash or size.</exception>
    public static TestFontSet Open(string repositoryRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRoot);
        string root = Path.GetFullPath(repositoryRoot);
        string path = Path.Combine(root, "corpus", "fonts", "test-font-set.json");
        CorpusCatalog catalog = CorpusApi.Open(root);
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(File.ReadAllBytes(path), s_strictJson);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            throw new CorpusException(string.Create(CultureInfo.InvariantCulture, $"The font set description {TestFontFiles.DescriptionRelativePath} cannot be read: {ex.Message}"), ex);
        }

        using (document)
        {
            JsonElement top = document.RootElement;
            if (top.ValueKind != JsonValueKind.Object)
            {
                throw Unusable("is not a JSON object");
            }

            TestFontScript[] scripts = [.. ArrayOf(top, "scripts", "the top level").Select(ReadScript)];
            TestFontFile[] fonts = [.. ArrayOf(top, "fonts", "the top level").Select(element => ReadFont(element, catalog))];
            Array.Sort(fonts, static (a, b) => string.CompareOrdinal(a.Id, b.Id));
            for (int i = 1; i < fonts.Length; i++)
            {
                if (string.Equals(fonts[i - 1].Id, fonts[i].Id, StringComparison.Ordinal))
                {
                    throw Unusable(string.Create(CultureInfo.InvariantCulture, $"lists the font '{fonts[i].Id}' twice"));
                }
            }

            return new TestFontSet(root, fonts, scripts);
        }
    }

    /// <summary>Gets a font by its family name or its corpus id.</summary>
    /// <param name="familyOrId">The family or the corpus id.</param>
    /// <returns>The font.</returns>
    /// <exception cref="CorpusException">The set has no such font.</exception>
    public TestFontFile Get(string familyOrId)
    {
        ArgumentNullException.ThrowIfNull(familyOrId);
        TestFontFile? font = _fonts.FirstOrDefault(f => string.Equals(f.Id, familyOrId, StringComparison.Ordinal))
            ?? _fonts.FirstOrDefault(f => string.Equals(f.Family, familyOrId, StringComparison.Ordinal));
        return font ?? throw new CorpusException(string.Create(
            CultureInfo.InvariantCulture,
            $"The bundled test font set has no font '{familyOrId}'. Its families are: {string.Join(", ", _fonts.Select(static f => f.Family))}."));
    }

    /// <summary>Gets the fonts that cover a script.</summary>
    /// <param name="script">The script name, for example <c>cjk</c>.</param>
    /// <returns>The fonts, in ordinal order of their ids; empty when the set has no such script.</returns>
    public IReadOnlyList<TestFontFile> ForScript(string script)
    {
        ArgumentNullException.ThrowIfNull(script);
        return [.. _fonts.Where(f => f.Scripts.Contains(script, StringComparer.Ordinal))];
    }

    private static TestFontScript ReadScript(JsonElement element)
    {
        string name = RequiredString(element, "name", "a script");
        string where = string.Create(CultureInfo.InvariantCulture, $"the script '{name}'");
        List<int> codePoints = [];
        foreach (string text in StringArray(element, "codePoints", where))
        {
            if (!text.StartsWith("U+", StringComparison.Ordinal)
                || !int.TryParse(text.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int value)
                || value is < 0 or > 0x10FFFF)
            {
                throw Unusable(string.Create(CultureInfo.InvariantCulture, $"has a code point '{text}' of {where} that is not 'U+' and hexadecimal digits in the Unicode range"));
            }

            codePoints.Add(value);
        }

        return codePoints.Count == 0
            ? throw Unusable(string.Create(CultureInfo.InvariantCulture, $"has no code points for {where}"))
            : new TestFontScript(name, codePoints);
    }

    private static TestFontFile ReadFont(JsonElement element, CorpusCatalog catalog)
    {
        string id = RequiredString(element, "id", "a font");
        string where = string.Create(CultureInfo.InvariantCulture, $"the font '{id}'");
        JsonElement licenseElement = element.TryGetProperty("licenseFile", out JsonElement value) && value.ValueKind == JsonValueKind.Object
            ? value
            : throw Unusable(string.Create(CultureInfo.InvariantCulture, $"has no 'licenseFile' for {where}"));
        string licenseWhere = where + " license file";
        string licenseId = RequiredString(licenseElement, "id", licenseWhere);
        string licenseSha256 = RequiredString(licenseElement, "sha256", licenseWhere);
        long licenseSize = Size(licenseElement, licenseWhere);
        var license = new TestFontLicenseFile(
            licenseId,
            licenseSha256,
            licenseSize,
            RequiredString(licenseElement, "source", licenseWhere),
            Agree(catalog, licenseId, licenseSha256, licenseSize));
        string sha256 = RequiredString(element, "sha256", where);
        long size = Size(element, where);
        return new TestFontFile(
            id,
            RequiredString(element, "family", where),
            RequiredString(element, "style", where),
            RequiredString(element, "outlines", where),
            StringArray(element, "colorTables", where),
            StringArray(element, "scripts", where),
            sha256,
            size,
            RequiredString(element, "source", where),
            RequiredString(element, "license", where),
            RequiredString(element, "copyright", where),
            license,
            Agree(catalog, id, sha256, size));
    }

    private static CorpusFile Agree(CorpusCatalog catalog, string id, string sha256, long size)
    {
        CorpusFile file = catalog.Get(id);
        if (!string.Equals(file.Sha256, sha256, StringComparison.Ordinal) || file.Size != size)
        {
            throw Unusable(string.Create(
                CultureInfo.InvariantCulture,
                $"gives '{id}' the SHA-256 {sha256} and {size} bytes, but corpus/manifest says {file.Sha256} and {file.Size} bytes"));
        }

        return file;
    }

    private static long Size(JsonElement element, string where)
    {
        return element.TryGetProperty("size", out JsonElement value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long size) && size >= 0
            ? size
            : throw Unusable(string.Create(CultureInfo.InvariantCulture, $"has no valid 'size' for {where}"));
    }

    private static JsonElement[] ArrayOf(JsonElement element, string property, string where)
    {
        return element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.Array
            ? [.. value.EnumerateArray()]
            : throw Unusable(string.Create(CultureInfo.InvariantCulture, $"has no '{property}' array in {where}"));
    }

    private static string RequiredString(JsonElement element, string property, string where)
    {
        return element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrEmpty(value.GetString())
            ? value.GetString()!
            : throw Unusable(string.Create(CultureInfo.InvariantCulture, $"has no '{property}' for {where}"));
    }

    private static string[] StringArray(JsonElement element, string property, string where)
    {
        JsonElement[] items = ArrayOf(element, property, where);
        return [.. items.Select(item => item.ValueKind == JsonValueKind.String && !string.IsNullOrEmpty(item.GetString())
            ? item.GetString()!
            : throw Unusable(string.Create(CultureInfo.InvariantCulture, $"has an item of '{property}' for {where} that is not a non-empty string")))];
    }

    private static CorpusException Unusable(string problem)
    {
        return new CorpusException(string.Create(CultureInfo.InvariantCulture, $"The font set description {TestFontFiles.DescriptionRelativePath} {problem}."));
    }
}

/// <summary>A script the bundled test font set covers, with the code points that prove it (every one must be in the cmap of a font that declares the script).</summary>
/// <param name="Name">The script name: <c>latin</c>, <c>greek</c>, <c>cyrillic</c>, <c>cjk</c>, <c>arabic</c>, <c>hebrew</c>, <c>devanagari</c>, <c>thai</c> or <c>emoji</c>.</param>
/// <param name="CodePoints">The probe code points.</param>
public sealed record TestFontScript(string Name, IReadOnlyList<int> CodePoints);

/// <summary>One font file of the bundled test font set: its description and, through <see cref="Path"/>, its verified file in the corpus cache.</summary>
public sealed class TestFontFile
{
    private readonly CorpusFile _file;
    private readonly FrozenSet<string> _scripts;

    internal TestFontFile(
        string id,
        string family,
        string style,
        string outlines,
        IReadOnlyList<string> colorTables,
        IReadOnlyList<string> scripts,
        string sha256,
        long size,
        string source,
        string license,
        string copyright,
        TestFontLicenseFile licenseFile,
        CorpusFile file)
    {
        Id = id;
        Family = family;
        Style = style;
        Outlines = outlines;
        ColorTables = colorTables;
        Scripts = scripts;
        Sha256 = sha256;
        Size = size;
        Source = source;
        License = license;
        Copyright = copyright;
        LicenseFile = licenseFile;
        _file = file;
        _scripts = scripts.ToFrozenSet(StringComparer.Ordinal);
    }

    /// <summary>Gets the corpus id <c>public-web/&lt;name&gt;</c>.</summary>
    public string Id { get; }

    /// <summary>Gets the file name, the part of <see cref="Id"/> after the slash.</summary>
    public string FileName => Id[(Id.IndexOf('/', StringComparison.Ordinal) + 1)..];

    /// <summary>Gets the family name, for example <c>Noto Sans Arabic</c>.</summary>
    public string Family { get; }

    /// <summary>Gets the style name, for example <c>Regular</c>.</summary>
    public string Style { get; }

    /// <summary>Gets the outline format: <c>truetype</c> (glyf) or <c>cff</c>.</summary>
    public string Outlines { get; }

    /// <summary>Gets the color glyph tables of the font (<c>COLR</c>, <c>CPAL</c>, <c>SVG </c>, <c>CBDT</c>...); empty for a monochrome font.</summary>
    public IReadOnlyList<string> ColorTables { get; }

    /// <summary>Gets the scripts the font is bundled for, names of <see cref="TestFontSet.Scripts"/>.</summary>
    public IReadOnlyList<string> Scripts { get; }

    /// <summary>Gets the SHA-256 of the file: 64 lower-case hexadecimal digits, the key in the corpus store.</summary>
    public string Sha256 { get; }

    /// <summary>Gets the size of the file in bytes.</summary>
    public long Size { get; }

    /// <summary>Gets the URL the file was downloaded from.</summary>
    public string Source { get; }

    /// <summary>Gets the SPDX license expression, <c>OFL-1.1</c>.</summary>
    public string License { get; }

    /// <summary>Gets the copyright notice of the font file.</summary>
    public string Copyright { get; }

    /// <summary>Gets the license text published with the font.</summary>
    public TestFontLicenseFile LicenseFile { get; }

    /// <summary>Gets the absolute path in the cache where the file is, whether or not it is there yet.</summary>
    public string CachePath => _file.CachePath;

    /// <summary>Gets a value indicating whether the file is in the cache. The hash is checked when <see cref="Path"/> is read.</summary>
    public bool IsFetched => _file.IsCached;

    /// <summary>Gets the path of the verified file.</summary>
    /// <exception cref="AssertInconclusiveException">The file is not in the cache: fetch the corpus and run the test again.</exception>
    /// <exception cref="AssertFailedException">The cached file has another size or SHA-256 than the manifest.</exception>
    public string Path
    {
        get
        {
            using (_file.OpenRead())
            {
            }

            return _file.CachePath;
        }
    }

    /// <summary>Tells whether the font is bundled for a script.</summary>
    /// <param name="script">The script name.</param>
    /// <returns><see langword="true"/> when the description lists the script for this font.</returns>
    public bool HasScript(string script)
    {
        ArgumentNullException.ThrowIfNull(script);
        return _scripts.Contains(script);
    }

    /// <summary>Reads the whole verified file.</summary>
    /// <returns>The content.</returns>
    /// <exception cref="AssertInconclusiveException">The file is not in the cache.</exception>
    /// <exception cref="AssertFailedException">The cached file has another size or SHA-256 than the manifest.</exception>
    public byte[] ReadAllBytes()
    {
        return _file.ReadAllBytes();
    }

    /// <summary>Gets the corpus id, which is how a test report names the file.</summary>
    /// <returns>The <see cref="Id"/>.</returns>
    public override string ToString()
    {
        return Id;
    }
}

/// <summary>The license text published with a bundled test font, a corpus file of its own.</summary>
public sealed class TestFontLicenseFile
{
    private readonly CorpusFile _file;

    internal TestFontLicenseFile(string id, string sha256, long size, string source, CorpusFile file)
    {
        Id = id;
        Sha256 = sha256;
        Size = size;
        Source = source;
        _file = file;
    }

    /// <summary>Gets the corpus id <c>public-web/&lt;name&gt;.ofl.txt</c>.</summary>
    public string Id { get; }

    /// <summary>Gets the SHA-256 of the file.</summary>
    public string Sha256 { get; }

    /// <summary>Gets the size of the file in bytes.</summary>
    public long Size { get; }

    /// <summary>Gets the URL the file was downloaded from.</summary>
    public string Source { get; }

    /// <summary>Gets a value indicating whether the file is in the cache.</summary>
    public bool IsFetched => _file.IsCached;

    /// <summary>Gets the path of the verified file.</summary>
    /// <exception cref="AssertInconclusiveException">The file is not in the cache.</exception>
    /// <exception cref="AssertFailedException">The cached file has another size or SHA-256 than the manifest.</exception>
    public string Path
    {
        get
        {
            using (_file.OpenRead())
            {
            }

            return _file.CachePath;
        }
    }
}

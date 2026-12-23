// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Testing;

/// <summary>
/// The conformance-scene library (T03.12.01, TR-DLS-002): named display lists in PSDL text form under <c>tests/scenes</c>, listed in
/// <c>tests/scenes/scenes.json</c>, that every rasterizer, exporter and the native core read, so that all of them are judged on the same
/// pages. This class reads the manifest and loads the scenes; <c>tests/scenes/README.md</c> documents the library.
/// </summary>
/// <remarks>
/// <para>
/// <b>Manifest.</b> <c>scenes.json</c> is a JSON object with <c>format</c> (<see cref="FormatName"/>), <c>version</c> (<see cref="FormatVersion"/>),
/// <c>description</c> and <c>scenes</c>, an array of objects with <c>name</c>, <c>category</c>, <c>file</c>, <c>pageSize</c> (width and height in
/// points), <c>dpis</c> (optional, a non-empty ascending subset of <see cref="Dpis"/>; all of them when omitted), <c>tolerance</c>
/// (<c>parity</c> or <c>integer-exact</c>, see <see cref="ConformanceTolerance"/>) and <c>purpose</c>. The reader is strict: an unknown or a
/// missing property, a value of the wrong kind or a duplicate name throws <see cref="InvalidDataException"/> that names the property. A scene file is
/// always <c>&lt;category&gt;/&lt;name&gt;.dl.txt</c> with a lowercase, hyphenated name, so the name alone identifies the file, the golden
/// images (<c>golden/&lt;dpi&gt;/&lt;name&gt;.png</c>) and the report lines.
/// </para>
/// <para>
/// <b>Loading.</b> <see cref="Load(string)"/> reads the file with <see cref="DisplayListTextReader"/>. A face that the text defines is the
/// <see cref="BoxGlyphFontFace"/> with that family, weight, style and face index, provided that its identity equals the one in the text
/// (so the font hash in a scene file is the hash of that face and a scene cannot silently use another face). A blob reference
/// <c>@name</c> is the SHA-256 of the one file <c>assets/&lt;name&gt;.&lt;extension&gt;</c> next to the manifest; a digest
/// (<c>blob sha256:…</c>) must be that of a file in the same folder. The bytes of both are returned in <see cref="ConformanceScene.Assets"/>, and an image without a file is an error. The page size of the list must equal the manifest entry.
/// </para>
/// </remarks>
public static partial class ConformanceScenes
{
    /// <summary>The value of the <c>format</c> property of the manifest.</summary>
    public const string FormatName = "powersharp-conformance-scenes";

    /// <summary>The value of the <c>version</c> property that this reader understands.</summary>
    public const int FormatVersion = 1;

    /// <summary>The file name of the manifest.</summary>
    public const string ManifestFileName = "scenes.json";

    /// <summary>The extension of a scene file.</summary>
    public const string SceneExtension = ".dl.txt";

    /// <summary>The name of the folder, below the scene folder, that holds the images that scenes refer to with <c>@name</c>.</summary>
    public const string AssetsFolderName = "assets";

    /// <summary>The largest asset file that is read, in bytes: 16 MiB. A larger file is an error, so that a damaged tree is not read whole.</summary>
    public const int MaxAssetBytes = 16 * 1024 * 1024;

    private const string SolutionFile = "PowerSharp.slnx";

    // The tolerance with which the page size of a list is compared with the manifest: the quantum of the text form.
    private const float PageSizeTolerance = 1f / 4096f;

    private static readonly int[] s_dpis = [72, 96, 300];

    private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>Gets the resolutions at which scenes are rendered: 72, 96 and 300 dots per inch.</summary>
    public static IReadOnlyList<int> Dpis => s_dpis;

    /// <summary>Gets the folder that holds the library: <c>tests/scenes</c> below the repository root.</summary>
    /// <exception cref="DirectoryNotFoundException">The repository root is not above the test assembly, or the folder does not exist.</exception>
    public static string SceneDirectory
    {
        get
        {
            string? directory = AppContext.BaseDirectory;
            while (directory is not null && !File.Exists(Path.Combine(directory, SolutionFile)))
            {
                directory = Path.GetDirectoryName(directory);
            }

            if (directory is null)
            {
                throw new DirectoryNotFoundException($"The repository root ({SolutionFile}) was not found above '{AppContext.BaseDirectory}'.");
            }

            string scenes = Path.Combine(directory, "tests", "scenes");
            return Directory.Exists(scenes) ? scenes : throw new DirectoryNotFoundException($"The scene folder '{scenes}' does not exist.");
        }
    }

    /// <summary>Gets the manifest entries of the library, in manifest order.</summary>
    /// <exception cref="InvalidDataException">The manifest is not valid.</exception>
    /// <exception cref="DirectoryNotFoundException">The scene folder was not found.</exception>
    public static IReadOnlyList<ConformanceSceneInfo> All => ReadManifest(SceneDirectory);

    /// <summary>Reads the manifest of a scene folder.</summary>
    /// <param name="directory">The folder that holds <c>scenes.json</c>.</param>
    /// <returns>The entries in manifest order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="directory"/> is <see langword="null"/>.</exception>
    /// <exception cref="FileNotFoundException">The folder has no manifest.</exception>
    /// <exception cref="InvalidDataException">The manifest is not valid.</exception>
    public static IReadOnlyList<ConformanceSceneInfo> ReadManifest(string directory)
    {
        ArgumentNullException.ThrowIfNull(directory);
        string path = Path.Combine(directory, ManifestFileName);
        try
        {
            var options = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Disallow, AllowTrailingCommas = false };
            using var document = JsonDocument.Parse(File.ReadAllBytes(path), options);
            return ReadRoot(document.RootElement);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"{ManifestFileName}: {ex.Message}", ex);
        }
    }

    /// <summary>Gets the manifest entry of a scene of the library.</summary>
    /// <param name="name">The name of the scene.</param>
    /// <returns>The entry.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The library has no scene with this name.</exception>
    /// <exception cref="InvalidDataException">The manifest is not valid.</exception>
    public static ConformanceSceneInfo Find(string name)
    {
        return Find(SceneDirectory, name);
    }

    /// <summary>Gets the manifest entry of a scene of a scene folder.</summary>
    /// <param name="directory">The folder that holds <c>scenes.json</c>.</param>
    /// <param name="name">The name of the scene.</param>
    /// <returns>The entry.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="directory"/> or <paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The folder has no scene with this name.</exception>
    /// <exception cref="InvalidDataException">The manifest is not valid.</exception>
    public static ConformanceSceneInfo Find(string directory, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        foreach (ConformanceSceneInfo info in ReadManifest(directory))
        {
            if (string.Equals(info.Name, name, StringComparison.Ordinal))
            {
                return info;
            }
        }

        throw new ArgumentException($"The scene library has no scene named \"{name}\".", nameof(name));
    }

    /// <summary>Loads a scene of the library.</summary>
    /// <param name="name">The name of the scene, as listed in <c>scenes.json</c>.</param>
    /// <returns>The scene.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The library has no scene with this name.</exception>
    /// <exception cref="FileNotFoundException">The scene file does not exist.</exception>
    /// <exception cref="InvalidDataException">The manifest or the scene file is not valid, or the page size of the scene differs from the manifest.</exception>
    public static ConformanceScene Load(string name)
    {
        return Load(SceneDirectory, name);
    }

    /// <summary>Loads a scene of a scene folder.</summary>
    /// <param name="directory">The folder that holds <c>scenes.json</c>.</param>
    /// <param name="name">The name of the scene, as listed in the manifest.</param>
    /// <returns>The scene.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="directory"/> or <paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The folder has no scene with this name.</exception>
    /// <exception cref="FileNotFoundException">The scene file does not exist.</exception>
    /// <exception cref="InvalidDataException">The manifest or the scene file is not valid, or the page size of the scene differs from the manifest.</exception>
    public static ConformanceScene Load(string directory, string name)
    {
        ConformanceSceneInfo info = Find(directory, name);
        string path = GetScenePath(directory, info);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"The scene file '{info.File}' of the scene \"{info.Name}\" does not exist in '{directory}'.", path);
        }

        string text = File.ReadAllText(path, s_utf8);
        var assets = new Dictionary<BlobId, ReadOnlyMemory<byte>>();
        string assetDirectory = Path.Combine(directory, AssetsFolderName);
        DisplayList list;
        try
        {
            list = DisplayListTextReader.Read(text, new BoxGlyphFaceResolver(), assetName => LookUpAsset(assetDirectory, assetName, assets));
        }
        catch (DisplayListTextException ex)
        {
            throw new InvalidDataException($"{info.File}: {ex.Message}", ex);
        }

        SizeF page = list.PageSize;
        if (MathF.Abs(page.Width - info.PageWidth) > PageSizeTolerance || MathF.Abs(page.Height - info.PageHeight) > PageSizeTolerance)
        {
            throw new InvalidDataException($"{info.File}: the page of the scene is {page.Width} x {page.Height} points but the manifest says {info.PageWidth} x {info.PageHeight}.");
        }

        AddAssetsNamedByHash(info.File, text, assetDirectory, assets);
        return new ConformanceScene(info, list, assets);
    }

    /// <summary>Gets the path of the file of a scene.</summary>
    /// <param name="directory">The folder that holds <c>scenes.json</c>.</param>
    /// <param name="scene">The manifest entry.</param>
    /// <returns>The path of the scene file; the file may not exist.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="directory"/> or <paramref name="scene"/> is <see langword="null"/>.</exception>
    public static string GetScenePath(string directory, ConformanceSceneInfo scene)
    {
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(scene);
        return Path.Combine(directory, scene.File.Replace('/', Path.DirectorySeparatorChar));
    }

    /// <summary>Finds the scene files that the manifest does not list.</summary>
    /// <param name="directory">The folder that holds <c>scenes.json</c>.</param>
    /// <returns>
    /// The paths below <paramref name="directory"/>, with <c>/</c> separators and in ordinal order, of every file whose name ends with
    /// <c>.dl.txt</c> (in any folder, the folder of the assets and left-over <c>.received.dl.txt</c> files included) that no manifest entry names.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="directory"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidDataException">The manifest is not valid.</exception>
    public static IReadOnlyList<string> FindUnlistedFiles(string directory)
    {
        ArgumentNullException.ThrowIfNull(directory);
        var listed = new HashSet<string>(StringComparer.Ordinal);
        foreach (ConformanceSceneInfo info in ReadManifest(directory))
        {
            _ = listed.Add(info.File);
        }

        var unlisted = new List<string>();
        foreach (string file in Directory.EnumerateFiles(directory, "*" + SceneExtension, SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(directory, file).Replace(Path.DirectorySeparatorChar, '/');
            if (!listed.Contains(relative))
            {
                unlisted.Add(relative);
            }
        }

        unlisted.Sort(StringComparer.Ordinal);
        return unlisted;
    }

    // Reports whether a manifest name (a scene name or a category) is lowercase words of letters and digits that are joined by single hyphens.
    private static bool IsName(string value)
    {
        bool wordStart = true;
        foreach (char c in value)
        {
            if (c == '-')
            {
                if (wordStart)
                {
                    return false;
                }

                wordStart = true;
            }
            else if (c is (>= 'a' and <= 'z') or (>= '0' and <= '9'))
            {
                wordStart = false;
            }
            else
            {
                return false;
            }
        }

        return !wordStart;
    }

    // Finds assets/<name>.<extension>: exactly one file whose name without extension is the name, matched case-sensitively on every platform.
    private static BlobId? LookUpAsset(string assetDirectory, string name, Dictionary<BlobId, ReadOnlyMemory<byte>> assets)
    {
        foreach (char c in name)
        {
            if (!(c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '_'))
            {
                return null;
            }
        }

        if (name.Length == 0 || !Directory.Exists(assetDirectory))
        {
            return null;
        }

        string? found = null;
        foreach (string file in Directory.EnumerateFiles(assetDirectory, name + ".*"))
        {
            if (!string.Equals(Path.GetFileNameWithoutExtension(file), name, StringComparison.Ordinal))
            {
                continue;
            }

            if (found is not null)
            {
                throw new InvalidDataException($"The blob name @{name} is ambiguous: both '{Path.GetFileName(found)}' and '{Path.GetFileName(file)}' are in the assets folder.");
            }

            found = file;
        }

        if (found is null)
        {
            return null;
        }

        if (new FileInfo(found).Length > MaxAssetBytes)
        {
            throw new InvalidDataException($"The asset '{Path.GetFileName(found)}' is larger than {MaxAssetBytes} bytes.");
        }

        byte[] bytes = File.ReadAllBytes(found);
        var id = BlobId.Compute(bytes);
        assets[id] = bytes;
        return id;
    }

    // A digest in a scene names an asset as @name does. An image without a file would be drawn as a placeholder, and nobody would see that in a golden, so it is an error.
    private static void AddAssetsNamedByHash(string sceneFile, string text, string assetDirectory, Dictionary<BlobId, ReadOnlyMemory<byte>> assets)
    {
        Dictionary<BlobId, string>? files = null;
        foreach (Match match in BlobDigest().Matches(text))
        {
            var id = BlobId.Parse(match.Groups[1].ValueSpan, null);
            if (assets.ContainsKey(id))
            {
                continue;
            }

            files ??= HashAssets(assetDirectory);
            if (!files.TryGetValue(id, out string? file))
            {
                throw new InvalidDataException($"{sceneFile}: no file in the folder '{AssetsFolderName}' has the digest sha256:{match.Groups[1].Value}, so the image would be drawn as a placeholder.");
            }

            assets[id] = File.ReadAllBytes(file);
        }
    }

    private static Dictionary<BlobId, string> HashAssets(string assetDirectory)
    {
        var files = new Dictionary<BlobId, string>();
        if (Directory.Exists(assetDirectory))
        {
            foreach (string file in Directory.EnumerateFiles(assetDirectory))
            {
                if (new FileInfo(file).Length <= MaxAssetBytes)
                {
                    files[BlobId.Compute(File.ReadAllBytes(file))] = file;
                }
            }
        }

        return files;
    }

    [GeneratedRegex("\\bblob sha256:([0-9a-f]{64})\\b", RegexOptions.CultureInvariant)]
    private static partial Regex BlobDigest();

    private static List<ConformanceSceneInfo> ReadRoot(JsonElement root)
    {
        string where = ManifestFileName;
        Keys(root, where, "format", "version", "description", "scenes");
        if (!string.Equals(Text(root, "format", where), FormatName, StringComparison.Ordinal))
        {
            throw Fail(where, "format", $"must be \"{FormatName}\"");
        }

        if (Int(root, "version", where) != FormatVersion)
        {
            throw Fail(where, "version", $"must be {FormatVersion}");
        }

        _ = Text(root, "description", where);
        var scenes = new List<ConformanceSceneInfo>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonElement element in ArrayOf(root, "scenes", where).EnumerateArray())
        {
            ConformanceSceneInfo info = ReadScene(element);
            if (!names.Add(info.Name))
            {
                throw Fail(where, "scenes", $"has the scene name \"{info.Name}\" twice");
            }

            scenes.Add(info);
        }

        return scenes;
    }

    private static ConformanceSceneInfo ReadScene(JsonElement element)
    {
        string name = Text(element, "name", ManifestFileName);
        string where = $"{ManifestFileName} scene \"{name}\"";
        Keys(element, where, "name", "category", "file", "pageSize", "dpis", "tolerance", "purpose");
        if (!IsName(name))
        {
            throw Fail(where, "name", "must be lowercase words of letters and digits joined by single hyphens");
        }

        string category = Text(element, "category", where);
        if (!IsName(category))
        {
            throw Fail(where, "category", "must be lowercase words of letters and digits joined by single hyphens");
        }

        string file = Text(element, "file", where);
        string expected = category + "/" + name + SceneExtension;
        if (!string.Equals(file, expected, StringComparison.Ordinal))
        {
            throw Fail(where, "file", $"must be \"{expected}\" (category, then name)");
        }

        JsonElement size = ArrayOf(element, "pageSize", where);
        if (size.GetArrayLength() != 2)
        {
            throw Fail(where, "pageSize", "must be an array of the width and the height in points");
        }

        float[] pageSize = new float[2];
        int index = 0;
        foreach (JsonElement item in size.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Number || !float.IsFinite(item.GetSingle()) || item.GetSingle() <= 0f)
            {
                throw Fail(where, "pageSize", "must hold two positive numbers");
            }

            pageSize[index++] = item.GetSingle();
        }

        string purpose = Text(element, "purpose", where);
        if (string.IsNullOrWhiteSpace(purpose))
        {
            throw Fail(where, "purpose", "must not be empty");
        }

        return new ConformanceSceneInfo(name, category, file, pageSize[0], pageSize[1], ReadDpis(element, where), ReadTolerance(element, where), purpose);
    }

    private static int[] ReadDpis(JsonElement element, string where)
    {
        if (!element.TryGetProperty("dpis", out JsonElement array))
        {
            return s_dpis;
        }

        if (array.ValueKind != JsonValueKind.Array || array.GetArrayLength() == 0)
        {
            throw Fail(where, "dpis", "must be a non-empty array of 72, 96 and 300 in ascending order");
        }

        var dpis = new List<int>();
        foreach (JsonElement item in array.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Number || !item.TryGetInt32(out int dpi) || Array.IndexOf(s_dpis, dpi) < 0
                || (dpis.Count > 0 && dpi <= dpis[^1]))
            {
                throw Fail(where, "dpis", "must be a non-empty array of 72, 96 and 300 in ascending order");
            }

            dpis.Add(dpi);
        }

        return dpis.ToArray();
    }

    private static ConformanceTolerance ReadTolerance(JsonElement element, string where)
    {
        return Text(element, "tolerance", where) switch
        {
            "parity" => ConformanceTolerance.Parity,
            "integer-exact" => ConformanceTolerance.IntegerExact,
            _ => throw Fail(where, "tolerance", "must be \"parity\" or \"integer-exact\""),
        };
    }

    private static JsonElement Property(JsonElement element, string name, string where)
    {
        return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out JsonElement value) ? value : throw Fail(where, name, "is missing");
    }

    private static JsonElement ArrayOf(JsonElement element, string name, string where)
    {
        JsonElement value = Property(element, name, where);
        return value.ValueKind == JsonValueKind.Array ? value : throw Fail(where, name, "must be an array");
    }

    private static string Text(JsonElement element, string name, string where)
    {
        JsonElement value = Property(element, name, where);
        return value.ValueKind == JsonValueKind.String ? value.GetString()! : throw Fail(where, name, "must be a string");
    }

    private static int Int(JsonElement element, string name, string where)
    {
        JsonElement value = Property(element, name, where);
        return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number) ? number : throw Fail(where, name, "must be an integer");
    }

    private static void Keys(JsonElement element, string where, params string[] allowed)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw Fail(where, "(value)", "must be an object");
        }

        foreach (JsonProperty property in element.EnumerateObject())
        {
            if (Array.IndexOf(allowed, property.Name) < 0)
            {
                throw Fail(where, property.Name, "is not a known property");
            }
        }
    }

    private static InvalidDataException Fail(string where, string property, string problem)
    {
        return new InvalidDataException($"{where}: \"{property}\" {problem}.");
    }

    // Resolves a face that the text of a scene defines to the box-glyph face with the same family, weight, style and face index, if its identity is
    // the one that the text gives; the box-glyph face has the normal stretch only.
    private sealed class BoxGlyphFaceResolver : IFontFaceResolver
    {
        public IFontFaceRef? Resolve(FontFaceIdentity identity)
        {
            if (identity.Stretch != FontFaceStretch.Normal)
            {
                return null;
            }

            var face = new BoxGlyphFontFace(identity.Family, identity.Weight, identity.Style, identity.FaceIndex);
            return face.Identity.Equals(identity) ? face : null;
        }
    }
}

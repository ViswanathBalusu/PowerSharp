// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Rendering.Tests.Raster.Islands;

/// <summary>
/// The determinism of raster islands (T25.06.05, FR-RAS-264, RR-RAS-012). The islands of every effect, blend-mode, soft-mask, sweep-gradient and composite-operator
/// conformance scene (the whole page, and every layer that has a bounds hint, within that hint grown by a margin, with the backdrop of a blend mode) are rendered at 150 and 300 DPI, and the SHA-256 of the pixel bytes of each is compared with the value in
/// <c>tests/fixtures/raster/island-hashes.json</c>. The same hashes must come out with the compositing kernels forced to scalar and to
/// 128 bits, and a second and third render in the same process (on the same backend and on a new one) must be byte-identical. The hash
/// file is written only when <c>POWERSHARP_UPDATE_SNAPSHOTS=1</c> is set. The file holds one set of values for every runtime
/// identifier: the CI legs of the Tier 1 identifiers run this test against the same file, so a rounding difference between two of them
/// fails the leg that differs.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Determinism)]
[Requirement("FR-RAS-264")]
[Requirement("RR-RAS-012")]
public sealed class IslandDeterminismTests
{
    private const string FormatName = "powersharp-island-hashes";
    private const int FormatVersion = 1;
    private const string HashFile = "island-hashes.json";
    private const string PageIsland = "page";
    private const float EffectMargin = 64f;

    private static readonly float[] s_dpis = [150f, 300f];
    private static readonly int[] s_forcedWidths = [0, 128];

    // The conformance scenes of the effects, the blend modes, the soft masks, the sweep gradients and the composite operators (T25.21.04), in the order of the hash file.
    private static readonly string[] s_scenes =
    [
        "effects-blur",
        "effects-fill-overlay",
        "effects-glow",
        "effects-inner-shadow",
        "effects-outer-shadow",
        "effects-reflection",
        "effects-soft-edge",
        "effects-stack",
        "composite-blend-modes",
        "composite-groups-isolation",
        "composite-soft-mask-alpha",
        "composite-soft-mask-luminosity",
        "paint-sweep-extend-modes",
        "paint-sweep-full-range",
        "paint-sweep-partial-range",
        "paint-sweep-equal-angles",
        "paint-sweep-transform",
        "paint-sweep-center-position",
        "composite-operator-source-over",
        "composite-operator-clear",
        "composite-operator-copy",
        "composite-operator-destination",
        "composite-operator-destination-over",
        "composite-operator-source-in",
        "composite-operator-destination-in",
        "composite-operator-source-out",
        "composite-operator-destination-out",
        "composite-operator-source-atop",
        "composite-operator-destination-atop",
        "composite-operator-xor",
        "composite-operator-plus-lighter",
    ];

    private static readonly Lock s_fileLock = new();

    // One island of a scene and the hash of its pixels.
    private sealed record IslandHash(string Scene, string Island, float Dpi, int Width, int Height, string Sha256)
    {
        internal string Key => string.Create(CultureInfo.InvariantCulture, $"{Scene}/{Island}@{Dpi}");

        // The order of the file: scene, then the page and the layers by command index, then the resolution.
        internal long Order => (Array.IndexOf(s_scenes, Scene) * 1_000_000_000_000L)
            + ((Island == PageIsland ? 0L : 1L + long.Parse(Island.AsSpan(6), CultureInfo.InvariantCulture)) * 10_000L)
            + (long)Dpi;
    }

    // What one island renders: the request and the name of the island.
    private sealed record Spec(string Island, IslandRequest Request);

    public static IEnumerable<object[]> Scenes => s_scenes.Select(static s => new object[] { s });

    public static IEnumerable<object[]> ScenesAndResolutions => s_scenes.SelectMany(static s => s_dpis.Select(dpi => new object[] { s, dpi }));

    public static IEnumerable<object[]> ScenesAndWidths => s_scenes.SelectMany(static s => s_forcedWidths.Select(w => new object[] { s, w }));

    // ------------------------------------------------------------------ the tests

    [TestMethod]
    [DynamicData(nameof(Scenes))]
    public void IslandHashes_AtTheDefaultKernels_EqualTheCommittedValues(string scene)
    {
        List<IslandHash> actual = RenderScene(scene, forcedWidth: null);

        if (SnapshotMode.IsUpdateMode())
        {
            UpdateFile(scene, actual);
            return;
        }

        AssertEqual(Expected(scene), actual, $"{scene} at the default kernels");
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)] // Without vector instructions.
    [Timeout(TestTimeouts.Slow)]
    [DynamicData(nameof(ScenesAndWidths))]
    public void IslandHashes_WithTheKernelsForcedToAWidth_EqualTheCommittedValues(string scene, int width)
    {
        List<IslandHash> actual = RenderScene(scene, width);

        // In update mode the file is being rewritten, so the reference is what the default kernels give.
        List<IslandHash> expected = SnapshotMode.IsUpdateMode() ? RenderScene(scene, forcedWidth: null) : Expected(scene);
        AssertEqual(expected, actual, $"{scene} with the kernels forced to {width} bits");
    }

    [TestMethod]
    [DynamicData(nameof(ScenesAndResolutions))]
    public void RepeatedRenders_InOneProcess_AreByteIdentical(string scene, float dpi)
    {
        DisplayList page = ConformanceScenes.Load(scene).List;
        var warm = new ManagedRasterBackend(new RasterBackendOptions());
        var fresh = new ManagedRasterBackend(new RasterBackendOptions());
        foreach (Spec spec in Specs(page, dpi))
        {
            using RasterIsland first = Render(warm, spec.Request);
            byte[] expected = Tight(first);
            using RasterIsland again = Render(warm, spec.Request);
            Assert.IsTrue(SameBytes(expected, again), $"{scene}/{spec.Island} at {dpi} dpi: the second render on the same backend differs.");

            // A new backend starts with empty caches; one resolution is enough to show that the pixels do not depend on them.
            if (dpi == s_dpis[0])
            {
                using RasterIsland other = Render(fresh, spec.Request);
                Assert.IsTrue(SameBytes(expected, other), $"{scene}/{spec.Island} at {dpi} dpi: the render on a new backend differs.");
            }

            Assert.AreEqual(first.Placement, again.Placement, $"{scene}/{spec.Island} at {dpi} dpi: the placement.");
        }
    }

    [TestMethod]
    public void HashFile_ListsTheScenesOfTheTestAndNoOther()
    {
        if (SnapshotMode.IsUpdateMode())
        {
            return;
        }

        IReadOnlyList<IslandHash> all = ReadFile();
        CollectionAssert.AreEqual(
            s_scenes,
            all.Select(static h => h.Scene).Distinct(StringComparer.Ordinal).ToArray(),
            "The scenes of the hash file, in order.");
        CollectionAssert.AreEqual(all.OrderBy(static h => h.Order).Select(static h => h.Key).ToArray(), all.Select(static h => h.Key).ToArray(), "The order of the entries.");
        Assert.AreEqual(all.Count, all.Select(static h => h.Key).Distinct(StringComparer.Ordinal).Count(), "A key is listed twice.");
        foreach (IslandHash hash in all)
        {
            Assert.AreEqual(64, hash.Sha256.Length, hash.Key);
            Assert.IsTrue(hash.Sha256.All(static c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f')), $"{hash.Key}: the hash is lowercase hexadecimal.");
        }
    }

    [TestMethod]
    [DataRow("effects-blur")]
    [DataRow("composite-blend-modes")]
    [DataRow("composite-soft-mask-luminosity")]
    public void IslandHash_OfAChangedPixel_Differs(string scene)
    {
        // The hash is sensitive to a single byte: a file that cannot fail would prove nothing.
        DisplayList page = ConformanceScenes.Load(scene).List;
        var backend = new ManagedRasterBackend(new RasterBackendOptions());
        using RasterIsland island = Render(backend, Specs(page, 150f)[0].Request);
        byte[] bytes = Tight(island);
        string before = Hex(SHA256.HashData(bytes));
        bytes[bytes.Length / 2] ^= 1;

        Assert.AreEqual(Hash(island), before);
        Assert.AreNotEqual(Hex(SHA256.HashData(bytes)), before);
    }

    // ------------------------------------------------------------------ rendering

    private static List<IslandHash> RenderScene(string scene, int? forcedWidth)
    {
        DisplayList page = ConformanceScenes.Load(scene).List;
        var backend = new ManagedRasterBackend(new RasterBackendOptions { ForcedSimdWidth = forcedWidth });
        var hashes = new List<IslandHash>();
        int empty = 0;
        foreach (float dpi in s_dpis)
        {
            foreach (Spec spec in Specs(page, dpi))
            {
                using RasterIsland island = Render(backend, spec.Request);
                bool hasPixels = HasPixels(island);
                Assert.IsTrue(hasPixels || spec.Island != PageIsland, $"{scene} at {dpi} dpi: the island of the page is empty, so its hash proves nothing.");
                empty += hasPixels ? 0 : 1;
                hashes.Add(new IslandHash(scene, spec.Island, dpi, island.PixelSize.Width, island.PixelSize.Height, Hash(island)));
            }
        }

        // The soft edge of a large radius removes a whole layer on purpose, but most islands of a scene must show something.
        Assert.IsTrue(empty * 2 <= hashes.Count, $"{scene}: {empty} of {hashes.Count} islands are empty.");
        return hashes;
    }

    private static RasterIsland Render(ManagedRasterBackend backend, IslandRequest request)
    {
        return ((IRasterIslandRenderer)backend).Render(request, CancellationToken.None);
    }

    // The whole page, then every layer that has a bounds hint. The hint of the scene layers is in the space of the layer, so the bounds
    // of the island are the hint under the transforms that are open around the layer, grown by a margin that holds the effects of the
    // scenes (the largest reach is a shadow with a distance of 60 points), and cut to the page. A layer in front of a blend mode has
    // its backdrop in the island. The stored bounds of the page (IslandBounds) are not used, because they apply the hint in page space.
    private static List<Spec> Specs(DisplayList page, float dpi)
    {
        var pageBounds = new RectangleF(0f, 0f, page.PageSize.Width, page.PageSize.Height);
        var specs = new List<Spec> { new(PageIsland, IslandRequest.ForPage(page, pageBounds, dpi)) };
        var saved = new Stack<Matrix3x2>();
        Matrix3x2 current = Matrix3x2.Identity;
        ReadOnlySpan<Command> commands = page.Commands;
        for (int i = 0; i < commands.Length; i++)
        {
            switch (commands[i].Opcode)
            {
                case Opcode.PushTransform:
                    saved.Push(current);
                    current = commands[i].AsPushTransform(page.Payloads).Transform * current;
                    break;
                case Opcode.PopTransform:
                    current = saved.Pop();
                    break;
                case Opcode.PushLayer:
                    LayerParams layer = commands[i].AsPushLayer(page.Payloads).Parameters;
                    if (layer.Bounds is { } hint && IslandRectangle(hint, current, pageBounds) is { } bounds)
                    {
                        IslandBackground background = layer.Blend != BlendMode.Normal ? IslandBackground.Backdrop : IslandBackground.Transparent;
                        string name = string.Create(CultureInfo.InvariantCulture, $"layer-{i}");
                        specs.Add(new Spec(name, IslandRequest.ForCommandRange(page, i, ScopeLength(commands, i), bounds, dpi, background)));
                    }

                    break;
                default:
                    break;
            }
        }

        return specs;
    }

    // The page-space box of a rectangle of the layer space, grown by the margin and cut to the page; null when nothing is left.
    private static RectangleF? IslandRectangle(RectangleF hint, Matrix3x2 transform, RectangleF page)
    {
        Vector2[] corners =
        [
            Vector2.Transform(new Vector2(hint.Left, hint.Top), transform),
            Vector2.Transform(new Vector2(hint.Right, hint.Top), transform),
            Vector2.Transform(new Vector2(hint.Right, hint.Bottom), transform),
            Vector2.Transform(new Vector2(hint.Left, hint.Bottom), transform),
        ];
        float left = corners.Min(static c => c.X) - EffectMargin;
        float top = corners.Min(static c => c.Y) - EffectMargin;
        float right = corners.Max(static c => c.X) + EffectMargin;
        float bottom = corners.Max(static c => c.Y) + EffectMargin;
        return RectangleF.Intersect(RectangleF.FromEdges(left, top, right, bottom), page);
    }

    // The number of commands from the opening command of a layer to its closing command.
    private static int ScopeLength(ReadOnlySpan<Command> commands, int first)
    {
        int depth = 0;
        for (int i = first; i < commands.Length; i++)
        {
            if (commands[i].Opcode == Opcode.PushLayer)
            {
                depth++;
            }
            else if (commands[i].Opcode == Opcode.PopLayer && --depth == 0)
            {
                return i - first + 1;
            }
        }

        throw new InvalidOperationException("The layer is not closed.");
    }
    // The pixel bytes of an island, row by row without the padding of the stride.
    private static byte[] Tight(RasterIsland island)
    {
        int rowBytes = island.PixelSize.Width * 4;
        byte[] bytes = new byte[rowBytes * island.PixelSize.Height];
        for (int y = 0; y < island.PixelSize.Height; y++)
        {
            island.Image.Pixels.Slice(y * island.Image.Stride, rowBytes).CopyTo(bytes.AsSpan(y * rowBytes, rowBytes));
        }

        return bytes;
    }

    private static bool HasPixels(RasterIsland island)
    {
        for (int y = 0; y < island.PixelSize.Height; y++)
        {
            if (island.Image.Pixels.Slice(y * island.Image.Stride, island.PixelSize.Width * 4).IndexOfAnyExcept((byte)0) >= 0)
            {
                return true;
            }
        }

        return false;
    }

    private static bool SameBytes(byte[] expected, RasterIsland island)
    {
        int rowBytes = island.PixelSize.Width * 4;
        if (expected.Length != rowBytes * island.PixelSize.Height)
        {
            return false;
        }

        for (int y = 0; y < island.PixelSize.Height; y++)
        {
            if (!island.Image.Pixels.Slice(y * island.Image.Stride, rowBytes).SequenceEqual(expected.AsSpan(y * rowBytes, rowBytes)))
            {
                return false;
            }
        }

        return true;
    }

    private static string Hash(RasterIsland island)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        int rowBytes = island.PixelSize.Width * 4;
        for (int y = 0; y < island.PixelSize.Height; y++)
        {
            hash.AppendData(island.Image.Pixels.Slice(y * island.Image.Stride, rowBytes));
        }

        return Hex(hash.GetHashAndReset());
    }

    private static string Hex(byte[] bytes)
    {
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    // ------------------------------------------------------------------ the hash file

    private static void AssertEqual(List<IslandHash> expected, List<IslandHash> actual, string what)
    {
        var differences = new List<string>();
        var byKey = expected.ToDictionary(static h => h.Key, StringComparer.Ordinal);
        foreach (IslandHash hash in actual)
        {
            if (!byKey.Remove(hash.Key, out IslandHash? want))
            {
                differences.Add($"{hash.Key}: not in the file");
            }
            else if (want != hash)
            {
                differences.Add($"{hash.Key}: expected {want.Width}x{want.Height} {want.Sha256}, got {hash.Width}x{hash.Height} {hash.Sha256}");
            }
        }

        differences.AddRange(byKey.Keys.Select(static k => $"{k}: in the file but not rendered"));
        Assert.AreEqual(0, differences.Count, $"{what}: {differences.Count} of {actual.Count} islands differ. Regenerate on purpose with POWERSHARP_UPDATE_SNAPSHOTS=1.{Environment.NewLine}{string.Join(Environment.NewLine, differences.Take(20))}");
    }

    private static List<IslandHash> Expected(string scene)
    {
        var entries = ReadFile().Where(h => h.Scene == scene).ToList();
        Assert.AreNotEqual(0, entries.Count, $"{HashFile} has no entry for {scene}. Generate it with POWERSHARP_UPDATE_SNAPSHOTS=1.");
        return entries;
    }

    private static string FilePath()
    {
        string? directory = AppContext.BaseDirectory;
        while (directory is not null && !File.Exists(System.IO.Path.Combine(directory, "PowerSharp.slnx")))
        {
            directory = System.IO.Path.GetDirectoryName(directory);
        }

        Assert.IsNotNull(directory, "The repository root (PowerSharp.slnx) was not found above the test assembly.");
        return System.IO.Path.Combine(directory, "tests", "fixtures", "raster", HashFile);
    }

    private static List<IslandHash> ReadFile()
    {
        string path = FilePath();
        if (!File.Exists(path))
        {
            Assert.Fail($"{path} does not exist. Generate it with POWERSHARP_UPDATE_SNAPSHOTS=1.");
        }

        using var document = JsonDocument.Parse(File.ReadAllBytes(path));
        JsonElement root = document.RootElement;
        Assert.AreEqual(FormatName, root.GetProperty("format").GetString());
        Assert.AreEqual(FormatVersion, root.GetProperty("version").GetInt32());
        var all = new List<IslandHash>();
        foreach (JsonElement item in root.GetProperty("islands").EnumerateArray())
        {
            string key = item.GetProperty("island").GetString()!;
            int slash = key.IndexOf('/', StringComparison.Ordinal);
            all.Add(new IslandHash(
                key[..slash],
                key[(slash + 1)..],
                item.GetProperty("dpi").GetSingle(),
                item.GetProperty("width").GetInt32(),
                item.GetProperty("height").GetInt32(),
                item.GetProperty("sha256").GetString()!));
        }

        return all;
    }

    // Replaces the entries of one scene and writes the file again; the tests of the scenes run one after the other or at the same time.
    private static void UpdateFile(string scene, List<IslandHash> hashes)
    {
        lock (s_fileLock)
        {
            string path = FilePath();
            List<IslandHash> all = File.Exists(path) ? ReadFile() : [];
            all.RemoveAll(h => h.Scene == scene || Array.IndexOf(s_scenes, h.Scene) < 0);
            all.AddRange(hashes);
            all.Sort(static (a, b) => a.Order.CompareTo(b.Order));

            var text = new StringBuilder();
            text.Append("{\n");
            text.Append(CultureInfo.InvariantCulture, $"  \"format\": \"{FormatName}\",\n");
            text.Append(CultureInfo.InvariantCulture, $"  \"version\": {FormatVersion},\n");
            text.Append("  \"description\": \"SHA-256 of the pixel bytes (premultiplied sRGB RGBA8, rows from the top, no padding) of the raster islands of the effect, blend-mode, soft-mask, sweep-gradient and composite-operator conformance scenes at 150 and 300 DPI (T25.06.05, T25.21.04, FR-RAS-264). The values are the same on every runtime identifier and at every SIMD width. Regenerate only with POWERSHARP_UPDATE_SNAPSHOTS=1 and review the change.\",\n");
            text.Append("  \"islands\": [\n");
            for (int i = 0; i < all.Count; i++)
            {
                IslandHash h = all[i];
                text.Append(CultureInfo.InvariantCulture, $"    {{ \"island\": \"{h.Scene}/{h.Island}\", \"dpi\": {h.Dpi}, \"width\": {h.Width}, \"height\": {h.Height}, \"sha256\": \"{h.Sha256}\" }}");
                text.Append(i + 1 < all.Count ? ",\n" : "\n");
            }

            text.Append("  ]\n}\n");
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
    }
}

#!/usr/bin/env dotnet
// RegenerateRasterGoldens: writes the golden raster images of the conformance scenes (T25.13.01, spec 25 RR-RAS-014, TR-RAS-009).
//
//   dotnet run tools/RegenerateRasterGoldens/RegenerateRasterGoldens.cs -- [--check] [--root <dir>]
//
// Every scene of tests/scenes/scenes.json is rendered with the managed backend at each of its resolutions (RasterBackground.Page,
// Rgba32, the default PNG settings) to tests/scenes/golden/<dpi>/<scene>.png, and the SHA-256 of the premultiplied surface of each
// render is written to tests/scenes/golden/hashes.json. Nothing runs this tool but a person: see tests/scenes/golden/README.md for
// when a regeneration is right.
//
// Options:
//   --check        write and delete nothing; exit 1 when a committed file differs from a regeneration, is missing or is stale
//   --root <dir>   repository root (default: the nearest ancestor of the current directory that holds PowerSharp.slnx)
//
// Exit codes: 0 success (or --check and nothing differs), 1 --check found a difference, 2 usage or input error.
// The tool reads local files only and never uses the network.
#:property PublishAot=false
#:property InvariantGlobalization=true
#:project ../../src/PowerSharp.Rendering/PowerSharp.Rendering.csproj
#:project ../../tests/PowerSharp.Graphics.Testing/PowerSharp.Graphics.Testing.csproj
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Graphics.Testing;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Backends;

return RasterGoldenTool.Run(args, Console.Out, Console.Error);

/// <summary>Command line of the tool.</summary>
internal static class RasterGoldenTool
{
    public static int Run(string[] args, TextWriter output, TextWriter error)
    {
        bool check = false;
        string? root = null;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--check":
                    check = true;
                    break;
                case "--root" when i + 1 < args.Length:
                    root = args[++i];
                    break;
                case "-h" or "--help" or "help":
                    output.WriteLine("usage: dotnet run tools/RegenerateRasterGoldens/RegenerateRasterGoldens.cs -- [--check] [--root <dir>]");
                    return 0;
                default:
                    error.WriteLine(string.Create(CultureInfo.InvariantCulture, $"RegenerateRasterGoldens: unknown or incomplete argument '{args[i]}'. Use --help."));
                    return 2;
            }
        }

        DirectoryInfo? folder = new(root ?? Environment.CurrentDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "PowerSharp.slnx")))
        {
            folder = folder.Parent;
        }

        if (folder is null)
        {
            error.WriteLine("RegenerateRasterGoldens: the repository root was not found. Use --root.");
            return 2;
        }

        return Execute(Path.Combine(folder.FullName, "tests", "scenes"), check, output);
    }

    private static int Execute(string scenes, bool check, TextWriter output)
    {
        string golden = Path.Combine(scenes, "golden");
        var files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        var hashes = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (ConformanceSceneInfo info in ConformanceScenes.ReadManifest(scenes))
        {
            ConformanceScene scene = ConformanceScenes.Load(scenes, info.Name);
            using var blobs = new BlobStore();
            foreach (ReadOnlyMemory<byte> asset in scene.Assets.Values)
            {
                _ = blobs.Add(asset.Span);
            }

            var vectors = new ManagedRasterBackend();
            var images = new RequiredImages(new ImageMaterializer(new ImageMaterializerOptions { Blobs = blobs, Rasterizer = vectors, PlaceholderForUndecodable = false }));
            var backend = new RasterBackendOptions { ImageMaterializer = images };
            foreach (int dpi in info.Dpis)
            {
                var raster = new RasterOptions
                {
                    Dpi = dpi,
                    Background = RasterBackground.Page,
                    PixelFormat = RasterPixelFormat.Rgba32,
                    Format = RasterFormat.Png,
                    BackendOptions = backend,
                };
                using RasterParityResult result = RasterParityRenderer.RenderBoth(scene.List, new RasterParityOptions { Raster = raster }, null);
                string name = string.Create(CultureInfo.InvariantCulture, $"{dpi}/{info.Name}");
                images.ThrowIfAnyFailed(name);
                files.Add(name + ".png", result.Managed.Encode(RasterFormat.Png).ToArray());
                hashes.Add(name, Hash(result.ManagedSurface));
            }
        }

        var json = new StringBuilder("{\n  \"format\": \"powersharp-raster-goldens\",\n  \"version\": 1,\n  \"surfaces\": {\n");
        _ = json.AppendJoin(",\n", hashes.Select(static pair => $"    \"{pair.Key}\": \"{pair.Value}\""));
        _ = json.Append("\n  }\n}\n");
        files.Add("hashes.json", Encoding.UTF8.GetBytes(json.ToString()));
        return Apply(golden, files, check, output);
    }

    private static string Hash(RasterImage surface)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (int y = 0; y < surface.Height; y++)
        {
            sha.AppendData(surface.GetRowSpan(y));
        }

        return Convert.ToHexStringLower(sha.GetHashAndReset());
    }

    private static int Apply(string golden, SortedDictionary<string, byte[]> files, bool check, TextWriter output)
    {
        int changed = 0;
        foreach ((string name, byte[] bytes) in files)
        {
            string path = Path.Combine(golden, name);
            if (File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes))
            {
                continue;
            }

            changed++;
            output.WriteLine((check ? "differs " : "wrote ") + name);
            if (!check)
            {
                _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, bytes);
            }
        }

        foreach (string path in Directory.Exists(golden) ? Directory.GetFiles(golden, "*.png", SearchOption.AllDirectories) : [])
        {
            string name = Path.GetRelativePath(golden, path).Replace('\\', '/');
            if (!files.ContainsKey(name))
            {
                changed++;
                output.WriteLine((check ? "stale " : "deleted ") + name);
                if (!check)
                {
                    File.Delete(path);
                }
            }
        }

        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{files.Count - 1} images, {files.Values.Sum(static bytes => (long)bytes.Length)} bytes, {changed} changed."));
        return check && changed > 0 ? 1 : 0;
    }
}

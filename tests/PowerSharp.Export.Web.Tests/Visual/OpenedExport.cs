// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json.Nodes;
using PowerSharp.Export.Svg.Tests.Visual;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;
using PowerSharp.Testing.Suites;

namespace PowerSharp.Export.Web.Tests.Visual;

/// <summary>An export as files in a folder that is gone after the test, and the browsers that open it (T30.27.02).</summary>
internal sealed class OpenedExport : IDisposable
{
    private readonly TestTempDirectory _folder = new();

    private OpenedExport(IReadOnlyList<string> files)
    {
        Files = files;
    }

    /// <summary>Gets the names of the files, in their order.</summary>
    public IReadOnlyList<string> Files { get; }

    /// <summary>Gets the names of the pages.</summary>
    public IEnumerable<string> Pages => Files.Where(static file => file.EndsWith(".html", StringComparison.Ordinal));

    /// <summary>Writes the files of an export.</summary>
    public static OpenedExport Write(Func<IExportOutput, WebExportResult> export)
    {
        var output = new MemoryExportOutput();
        _ = export(output);
        return Write(output.Files.ToDictionary(static file => file.Key, static file => file.Value.ToArray()));
    }

    /// <summary>Writes files.</summary>
    public static OpenedExport Write(IReadOnlyDictionary<string, byte[]> files)
    {
        var opened = new OpenedExport([.. files.Keys.Order(StringComparer.Ordinal)]);
        foreach ((string name, byte[] content) in files)
        {
            string path = opened.PathOf(name);
            _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, content);
        }

        return opened;
    }

    /// <summary>Gets the address of a file.</summary>
    public string AddressOf(string file)
    {
        return new Uri(PathOf(file)).AbsoluteUri;
    }

    public void Dispose()
    {
        _folder.Dispose();
    }

    /// <summary>Starts a browser of an engine. The test is inconclusive when there is none.</summary>
    public static async Task<BrowserRenderer> StartAsync(BrowserEngine engine, CancellationToken ct)
    {
        string? program = BrowserRenderer.Find(engine);
        if (program is null)
        {
            Assert.Inconclusive($"{engine} is not installed. Set POWERSHARP_BROWSER to a program of this engine, or PLAYWRIGHT_BROWSERS_PATH to the browsers of Playwright.");
        }

        return await BrowserRenderer.StartAsync(engine, program!, ct);
    }

    /// <summary>Reads the script of axe-core, a development package of apps/web, whose lock file pins it (spec 02 section 2.4). The test is inconclusive when nobody installed it.</summary>
    public static async Task<string> ReadAxeAsync(CancellationToken ct)
    {
        const string Variable = "POWERSHARP_AXE";
        string path = Environment.GetEnvironmentVariable(Variable) is { Length: > 0 } named
            ? named
            : Path.Combine(ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory), "apps", "web", "node_modules", "axe-core", "axe.min.js");
        if (!File.Exists(path))
        {
            Assert.Inconclusive("axe-core is not installed. Run npm ci --ignore-scripts in apps/web, or set " + Variable + " to its axe.min.js.");
        }

        return await File.ReadAllTextAsync(path, ct);
    }

    /// <summary>Gets the texts of a JSON array.</summary>
    public static string[] Texts(string json)
    {
        return [.. JsonNode.Parse(json)!.AsArray().Select(static item => item!.GetValue<string>())];
    }

    private string PathOf(string file)
    {
        return Path.Combine(_folder.Path, file.Replace('/', Path.DirectorySeparatorChar));
    }
}

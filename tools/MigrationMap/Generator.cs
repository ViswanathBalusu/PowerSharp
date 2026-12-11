using System.Text.Json;

namespace PowerSharp.MigrationMap;

/// <summary>The paths the generator reads and writes.</summary>
/// <param name="Root">Repository root; findings name files relative to it.</param>
/// <param name="CatalogPath">The research catalog <c>api-surface.json</c>.</param>
/// <param name="SpecDirectory">The spec directory <c>docs/spec</c>.</param>
/// <param name="FacadeScopePath"><c>docs/migration/facade-scope.md</c>; may not exist.</param>
/// <param name="SchemaPath"><c>schemas/compat/api-map.schema.json</c>.</param>
/// <param name="OutputDirectory"><c>docs/migration/aspose-slides</c>.</param>
internal sealed record GeneratorOptions(
    string Root,
    string CatalogPath,
    string SpecDirectory,
    string FacadeScopePath,
    string SchemaPath,
    string OutputDirectory)
{
    /// <summary>Builds the standard layout under a repository root.</summary>
    /// <param name="root">Repository root.</param>
    /// <returns>The options with every path at its standard place.</returns>
    public static GeneratorOptions ForRoot(string root)
    {
        string full = Path.GetFullPath(root);
        return new GeneratorOptions(
            full,
            Path.Combine(full, "docs", "research", "aspose-slides-inspection", "api-surface.json"),
            Path.Combine(full, "docs", "spec"),
            Path.Combine(full, "docs", "migration", "facade-scope.md"),
            Path.Combine(full, "schemas", "compat", "api-map.schema.json"),
            Path.Combine(full, "docs", "migration", "aspose-slides"));
    }
}

/// <summary>The outcome of a generator run.</summary>
/// <param name="Findings">Findings in deterministic order; any finding means no output is valid.</param>
/// <param name="Map">The joined map, or <see langword="null"/> when reading failed.</param>
/// <param name="Files">The generated files (empty when there are findings).</param>
internal sealed record GenerationResult(IReadOnlyList<Finding> Findings, MapResult? Map, IReadOnlyList<GeneratedFile> Files);

/// <summary>Runs the pipeline of spec 37 section 6.1: read, join, derive, write and validate.</summary>
internal static class Generator
{
    /// <summary>The name of the generated JSON file.</summary>
    public const string ApiMapFileName = "api-map.json";

    /// <summary>Builds every output in memory. Nothing is written.</summary>
    /// <param name="options">Input and output locations.</param>
    /// <returns>The result; <see cref="GenerationResult.Files"/> is empty when there are findings.</returns>
    public static GenerationResult Generate(GeneratorOptions options)
    {
        FindingBag findings = new();
        string catalogRelative = Relative(options.Root, options.CatalogPath);
        IReadOnlyList<CatalogType> catalog = CatalogReader.Read(options.CatalogPath, catalogRelative, findings);
        IReadOnlyList<CoverageRow> rows = CoverageReader.ReadDirectory(options.SpecDirectory, options.Root, findings);
        IReadOnlySet<string> facade = FacadeScopeReader.Read(options.FacadeScopePath, catalog);
        MapResult map = MapBuilder.Build(catalog, rows, facade, catalogRelative, findings);
        if (findings.Count > 0)
        {
            return new GenerationResult(findings.Sorted(), map, []);
        }

        byte[] json = MapWriter.Render(map);
        ValidateAgainstSchema(options, json, findings);
        if (findings.Count > 0)
        {
            return new GenerationResult(findings.Sorted(), map, []);
        }

        List<GeneratedFile> files = [new GeneratedFile(ApiMapFileName, json), .. PageWriter.Render(map)];
        return new GenerationResult([], map, files);
    }

    /// <summary>Writes the generated files and removes generated pages that no longer have a namespace.</summary>
    /// <param name="options">Input and output locations.</param>
    /// <param name="files">The files of a successful <see cref="Generate"/>.</param>
    public static void Write(GeneratorOptions options, IReadOnlyList<GeneratedFile> files)
    {
        foreach (GeneratedFile file in files)
        {
            MapWriter.WriteFile(Path.Combine(options.OutputDirectory, file.Path), file.Content);
        }

        foreach (string stale in StalePages(options, files))
        {
            File.Delete(stale);
        }
    }

    /// <summary>Compares the generated files with the files on disk.</summary>
    /// <param name="options">Input and output locations.</param>
    /// <param name="files">The files of a successful <see cref="Generate"/>.</param>
    /// <returns>One finding per missing, differing or stale file; empty when the output is up to date.</returns>
    public static IReadOnlyList<Finding> CheckDrift(GeneratorOptions options, IReadOnlyList<GeneratedFile> files)
    {
        FindingBag findings = new();
        foreach (GeneratedFile file in files)
        {
            string path = Path.Combine(options.OutputDirectory, file.Path);
            string relative = Relative(options.Root, path);
            if (!File.Exists(path))
            {
                findings.Add("MM040", relative, 0, "the generated file is missing; run 'powersharp-migration-map generate'");
            }
            else if (!File.ReadAllBytes(path).AsSpan().SequenceEqual(file.Content))
            {
                findings.Add("MM040", relative, 0, "the generated file is out of date; run 'powersharp-migration-map generate'");
            }
        }

        foreach (string stale in StalePages(options, files))
        {
            findings.Add("MM041", Relative(options.Root, stale), 0, "the generated page no longer has a namespace; run 'powersharp-migration-map generate'");
        }

        return findings.Sorted();
    }

    private static List<string> StalePages(GeneratorOptions options, IReadOnlyList<GeneratedFile> files)
    {
        List<string> stale = [];
        if (!Directory.Exists(options.OutputDirectory))
        {
            return stale;
        }

        HashSet<string> current = new(files.Select(f => f.Path), StringComparer.Ordinal);
        foreach (string path in Directory.GetFiles(options.OutputDirectory, "*.md").Order(StringComparer.Ordinal))
        {
            if (current.Contains(Path.GetFileName(path)))
            {
                continue;
            }

            using StreamReader reader = new(path);
            string? first = reader.ReadLine();
            if (first is not null && first.StartsWith(Notice.GeneratedMarker, StringComparison.Ordinal))
            {
                stale.Add(path);
            }
        }

        return stale;
    }

    private static void ValidateAgainstSchema(GeneratorOptions options, byte[] json, FindingBag findings)
    {
        string schemaRelative = Relative(options.Root, options.SchemaPath);
        JsonDocument schema;
        try
        {
            schema = JsonDocument.Parse(File.ReadAllBytes(options.SchemaPath));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            findings.Add("MM030", schemaRelative, 0, "the schema cannot be read: " + exception.Message);
            return;
        }

        using (schema)
        using (var instance = JsonDocument.Parse(json))
        {
            try
            {
                foreach (string error in SchemaValidator.Validate(schema.RootElement, instance.RootElement))
                {
                    findings.Add("MM031", ApiMapFileName, 0, "the generated map violates its schema: " + error);
                }
            }
            catch (NotSupportedException exception)
            {
                findings.Add("MM030", schemaRelative, 0, exception.Message);
            }
        }
    }

    private static string Relative(string root, string path)
    {
        return Path.GetRelativePath(root, path).Replace('\\', '/');
    }
}

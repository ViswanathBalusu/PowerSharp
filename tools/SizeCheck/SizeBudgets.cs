// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PowerSharp.Tools.Sizes;

/// <summary>One entry of <c>artifacts</c> in <c>eng/size-budgets.json</c>.</summary>
/// <param name="Name">The name for <c>--check</c>.</param>
/// <param name="Requirement">The row that sets the budget.</param>
/// <param name="Measure"><c>file</c>: each file by itself; <c>resources</c>: the embedded resources of all assemblies together, each compressed.</param>
/// <param name="Paths">The files, below the root; <c>*</c> stands for a part of a name and <c>**</c> for folders.</param>
/// <param name="Except">Files that another entry has.</param>
/// <param name="MaxBytes">The budget.</param>
internal sealed record SizeBudget(string Name, string Requirement, string Measure, IReadOnlyList<string> Paths, IReadOnlyList<string> Except, long MaxBytes);

/// <summary>What was measured for a budget.</summary>
/// <param name="Budget">The budget.</param>
/// <param name="Item">The file, or how many assemblies.</param>
/// <param name="Bytes">The size.</param>
internal readonly record struct SizeResult(SizeBudget Budget, string Item, long Bytes)
{
    public bool IsWithin => Bytes <= Budget.MaxBytes;
}

/// <summary>The size check of T35.08.05.</summary>
internal static class SizeBudgets
{
    public const string FilePath = "eng/size-budgets.json";

    private const string Usage = "usage: dotnet run tools/SizeCheck/SizeCheck.cs -- (--check <name>[,<name>...] | --all) [--root <dir>] [--out <file>]";

    /// <summary>The command.</summary>
    public static int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        string root = Directory.GetCurrentDirectory();
        string? file = null;
        string[]? names = null;
        bool isAll = false;
        for (int i = 0; i < args.Count; i++)
        {
            string? value = i + 1 < args.Count ? args[i + 1] : null;
            switch (args[i])
            {
                case "--all":
                    isAll = true;
                    continue;
                case "--check" when value is not null:
                    names = value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    break;
                case "--root" when value is not null:
                    root = Path.GetFullPath(value);
                    break;
                case "--out" when value is not null:
                    file = value;
                    break;
                default:
                    error.WriteLine(Usage);
                    return 2;
            }

            i++;
        }

        if (isAll == names is { Length: > 0 })
        {
            error.WriteLine(Usage);
            return 2;
        }

        IReadOnlyList<SizeBudget> budgets;
        try
        {
            budgets = Read(File.ReadAllText(Path.Combine(root, FilePath), Encoding.UTF8));
        }
        catch (Exception exception) when (exception is IOException or JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            error.WriteLine(FilePath + ": " + exception.Message);
            return 2;
        }

        foreach (string name in names ?? [])
        {
            if (!budgets.Any(budget => budget.Name == name))
            {
                error.WriteLine(FilePath + " has no budget '" + name + "'. It has: " + string.Join(", ", budgets.Select(static budget => budget.Name)));
                return 2;
            }
        }

        var table = new StringBuilder("| Budget | Requirement | Measured | Size | Limit | |\n|---|---|---|---:|---:|---|\n");
        int failures = 0;
        foreach (SizeBudget budget in budgets.Where(budget => isAll || names!.Contains(budget.Name, StringComparer.Ordinal)))
        {
            IReadOnlyList<SizeResult> results = Measure(root, budget);
            if (results.Count == 0)
            {
                _ = table.Append(CultureInfo.InvariantCulture, $"| {budget.Name} | {budget.Requirement} | {string.Join(", ", budget.Paths)} | | {Size(budget.MaxBytes)} | {(isAll ? "not built" : "MISSING")} |\n");
                if (!isAll)
                {
                    failures++;
                    error.WriteLine(budget.Name + ": no file matches " + string.Join(", ", budget.Paths) + ".");
                }
            }

            foreach (SizeResult result in results)
            {
                _ = table.Append(CultureInfo.InvariantCulture, $"| {budget.Name} | {budget.Requirement} | {result.Item} | {Size(result.Bytes)} | {Size(budget.MaxBytes)} | {(result.IsWithin ? "ok" : "ABOVE")} |\n");
                if (!result.IsWithin)
                {
                    failures++;
                    error.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{budget.Name} ({budget.Requirement}): {result.Item} has {result.Bytes} bytes, {result.Bytes - budget.MaxBytes} above the budget of {budget.MaxBytes}."));
                }
            }
        }

        output.Write(table);
        if (file is not null)
        {
            _ = Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
            File.WriteAllText(file, table.ToString(), new UTF8Encoding(false));
        }

        return failures == 0 ? 0 : 1;
    }

    /// <summary>Reads <c>artifacts</c> of the budget file.</summary>
    public static IReadOnlyList<SizeBudget> Read(string json)
    {
        using var document = JsonDocument.Parse(json);
        var budgets = new List<SizeBudget>();
        foreach (JsonElement entry in document.RootElement.GetProperty("artifacts").EnumerateArray())
        {
            string measure = entry.GetProperty("measure").GetString()!;
            if (measure is not ("file" or "resources"))
            {
                throw new FormatException("The measure '" + measure + "' is not known.");
            }

            long limit = entry.GetProperty("maxBytes").GetInt64();
            if (limit <= 0)
            {
                throw new FormatException("A budget has to be above zero.");
            }

            budgets.Add(new SizeBudget(entry.GetProperty("name").GetString()!, entry.GetProperty("requirement").GetString()!, measure, Texts(entry, "paths"), Texts(entry, "except"), limit));
        }

        return budgets;
    }

    /// <summary>Measures the files of a budget; none are no result.</summary>
    public static IReadOnlyList<SizeResult> Measure(string root, SizeBudget budget)
    {
        string[] files = [.. budget.Paths.SelectMany(path => Find(root, path)).Except(budget.Except.SelectMany(path => Find(root, path)), StringComparer.Ordinal).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        if (files.Length == 0)
        {
            return [];
        }

        if (budget.Measure == "file")
        {
            return [.. files.Select(file => new SizeResult(budget, file, new FileInfo(Path.Combine(root, file)).Length))];
        }

        // An assembly lies beside each program that uses it, too.
        files = [.. files.DistinctBy(static file => Path.GetFileName(file), StringComparer.Ordinal)];
        long total = files.Sum(file => Resources(Path.Combine(root, file)).Sum(static resource => resource.Compressed));
        return [new SizeResult(budget, string.Create(CultureInfo.InvariantCulture, $"resources of {files.Length} assemblies"), total)];
    }

    /// <summary>Gets the resources that are embedded in an assembly, and what each takes when it is compressed. One that is compressed already does not get smaller.</summary>
    public static IReadOnlyList<(string Name, long Bytes, long Compressed)> Resources(string assembly)
    {
        using var reader = new PEReader(File.OpenRead(assembly));
        MetadataReader metadata = reader.GetMetadataReader();
        var resources = new List<(string, long, long)>();
        int start = reader.PEHeaders.CorHeader!.ResourcesDirectory.RelativeVirtualAddress;
        foreach (ManifestResourceHandle handle in metadata.ManifestResources)
        {
            ManifestResource resource = metadata.GetManifestResource(handle);
            if (!resource.Implementation.IsNil)
            {
                continue;
            }

            BlobReader blob = reader.GetSectionData(start + (int)resource.Offset).GetReader();
            byte[] data = blob.ReadBytes(blob.ReadInt32());
            using var compressed = new MemoryStream();
            using (var stream = new BrotliStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
            {
                stream.Write(data);
            }

            resources.Add((metadata.GetString(resource.Name), data.Length, Math.Min(data.Length, compressed.Length)));
        }

        return resources;
    }

    private static IEnumerable<string> Find(string root, string pattern)
    {
        // The folders before the first star are fixed; below them every file is compared with the whole pattern.
        int star = pattern.IndexOf('*', StringComparison.Ordinal);
        if (star < 0)
        {
            return File.Exists(Path.Combine(root, pattern)) ? [pattern] : [];
        }

        int slash = pattern.LastIndexOf('/', star);
        string folder = Path.Combine(root, slash < 0 ? string.Empty : pattern[..slash]);
        if (!Directory.Exists(folder))
        {
            return [];
        }

        var expression = new Regex("^" + Regex.Escape(pattern).Replace(@"\*\*/", "(?:.*/)?", StringComparison.Ordinal).Replace(@"\*", "[^/]*", StringComparison.Ordinal) + "$", RegexOptions.CultureInvariant);
        return Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(root, file).Replace('\\', '/')).Where(file => expression.IsMatch(file));
    }

    private static string[] Texts(JsonElement entry, string name)
    {
        return entry.TryGetProperty(name, out JsonElement texts) ? [.. texts.EnumerateArray().Select(static text => text.GetString()!)] : [];
    }

    private static string Size(long bytes)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{bytes / (1024d * 1024d):F2} MB");
    }
}

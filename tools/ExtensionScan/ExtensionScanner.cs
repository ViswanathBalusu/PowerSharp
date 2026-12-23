// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// The scan of tools/ExtensionScan (T21.17.03, TR-PPTX-008). It lives in its own file so that ExtensionScan.cs, the file-based app with the command line, and
// tests/PowerSharp.Tests/Formats/Pptx/ExtensionScannerTests.cs compile the same code (the pattern of tools/PptDump).

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Namespaces;

namespace PowerSharp.Tools;

/// <summary>Collects the extensions of PPTX packages and compares them with <see cref="PptxExtensionTable"/>.</summary>
internal sealed class ExtensionScanner
{
    private const string Usage = "Usage: dotnet run tools/ExtensionScan/ExtensionScan.cs -- [--root <dir>] [--input <deck>]... [--output <file>]";

    private static readonly string[] s_family = ["pptx", "pptm", "potx", "potm", "ppsx", "ppsm"];

    private static readonly string[] s_states = ["mapped", "listed", "other parent", "unknown"];

    private static readonly Dictionary<string, string> s_prefixes = new(StringComparer.Ordinal)
    {
        ["http://schemas.openxmlformats.org/presentationml/2006/main"] = "p:",
        ["http://schemas.openxmlformats.org/drawingml/2006/main"] = "a:",
        ["http://schemas.openxmlformats.org/drawingml/2006/chart"] = "c:",
        ["http://schemas.openxmlformats.org/drawingml/2006/diagram"] = "dgm:",
        ["http://schemas.microsoft.com/office/drawing/2008/diagram"] = "dsp:",
        ["http://schemas.microsoft.com/office/powerpoint/2010/main"] = "p14:",
        ["http://schemas.microsoft.com/office/drawing/2014/chartex"] = "cx:",
        ["http://schemas.microsoft.com/office/powerpoint/2018/8/main"] = "p188:",
    };

    private readonly SortedDictionary<(string Parent, string Uri), Row> _rows = new(Comparer<(string Parent, string Uri)>.Create(static (left, right) =>
    {
        int order = string.CompareOrdinal(left.Parent, right.Parent);
        return order != 0 ? order : string.CompareOrdinal(left.Uri, right.Uri);
    }));

    private int _files;

    /// <summary>Runs the command line.</summary>
    /// <param name="args">The arguments.</param>
    /// <param name="output">Where the report goes without <c>--output</c>.</param>
    /// <param name="error">Where errors go.</param>
    /// <returns>0 when the report was written, 1 when a file could not be read, 2 for a usage error.</returns>
    public static int Run(string[] args, TextWriter output, TextWriter error)
    {
        string? root = null;
        string? target = null;
        var inputs = new List<(string Name, string Path)>();
        for (int i = 0; i < args.Length; i += 2)
        {
            string? value = i + 1 < args.Length ? args[i + 1] : null;
            switch (value is null ? string.Empty : args[i])
            {
                case "--root":
                    root = value;
                    break;
                case "--input":
                    inputs.Add((Path.GetFileName(value!), value!));
                    break;
                case "--output":
                    target = value;
                    break;
                default:
                    error.WriteLine(Usage);
                    return 2;
            }
        }

        int missing = 0;
        if (root is not null || inputs.Count == 0)
        {
            if (FindRoot(root ?? Directory.GetCurrentDirectory()) is not { } repository)
            {
                error.WriteLine("No PowerSharp.slnx in or above the folder; give --root.");
                return 2;
            }

            missing = AddCorpus(repository, inputs);
        }

        var scanner = new ExtensionScanner();
        int exit = 0;
        foreach ((string name, string path) in inputs)
        {
            try
            {
                using FileStream stream = File.OpenRead(path);
                scanner.Scan(name, stream);
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or XmlException or UnauthorizedAccessException)
            {
                error.WriteLine($"{name}: {exception.GetType().Name}");
                exit = 1;
            }
        }

        string report = scanner.ToMarkdown(missing);
        if (target is null)
        {
            output.Write(report);
        }
        else
        {
            _ = Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(target))!);
            File.WriteAllText(target, report);
        }

        return exit;
    }

    /// <summary>Adds the extensions of a package.</summary>
    /// <param name="name">The name of the file in the report.</param>
    /// <param name="package">The package.</param>
    /// <exception cref="InvalidDataException">The file is not a ZIP package.</exception>
    /// <exception cref="XmlException">A part is not well formed.</exception>
    public void Scan(string name, Stream package)
    {
        using var zip = new ZipArchive(package, ZipArchiveMode.Read, leaveOpen: true);
        foreach (ZipArchiveEntry entry in zip.Entries.Where(static e => e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)))
        {
            using Stream stream = entry.Open();
            using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            ScanPart(name, reader);
        }

        _files++;
    }

    /// <summary>Writes the report.</summary>
    /// <param name="missing">How many files of the corpus are not in the cache.</param>
    /// <returns>The report in Markdown, with LF line ends.</returns>
    public string ToMarkdown(int missing)
    {
        var text = new StringBuilder();
        _ = text.Append("# Extensions of the corpus\n\n")
            .Append(CultureInfo.InvariantCulture, $"{_files} files read, {missing} files of the corpus not in the cache. {_rows.Count} pairs of parent and URI: ")
            .Append(string.Join(", ", s_states.Select(state => string.Create(CultureInfo.InvariantCulture, $"{_rows.Values.Count(row => StateOf(row) == state)} {state}"))))
            .Append(".\n\n| Parent | URI | Holds | Table | Count | Files | For example |\n|---|---|---|---|---:|---:|---|\n");
        foreach (((string parent, string uri), Row row) in _rows)
        {
            string children = row.Children.Count == 0 ? "nothing" : string.Join(' ', row.Children.Select(static child => "`" + child + "`"));
            _ = text.Append(CultureInfo.InvariantCulture, $"| `{parent}` | `{uri}` | {children} | {StateOf(row)} | {row.Count} | {row.Files.Count} | {row.Files.Min} |\n");
        }

        return text.ToString();
    }

    private static string StateOf(Row row)
    {
        if (PptxExtensions.Default.TryGet(row.ParentNamespace, row.ParentName, row.Uri, out PptxExtensionRow? found))
        {
            return found.IsRegistered ? "mapped" : "listed";
        }

        return PptxExtensions.Default.Rows.Any(candidate => PptxExtensionTable.AreSameUri(candidate.Uri, row.Uri)) ? "other parent" : "unknown";
    }

    private static string? FindRoot(string start)
    {
        string? folder = Path.GetFullPath(start);
        while (folder is not null && !File.Exists(Path.Combine(folder, "PowerSharp.slnx")))
        {
            folder = Path.GetDirectoryName(folder);
        }

        return folder;
    }

    private static int AddCorpus(string root, List<(string Name, string Path)> inputs)
    {
        int missing = 0;
        foreach (string manifest in Directory.EnumerateFiles(Path.Combine(root, "corpus", "manifest"), "*.json").Order(StringComparer.Ordinal))
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(manifest));
            foreach (JsonElement entry in document.RootElement.GetProperty("entries").EnumerateArray())
            {
                IEnumerable<string?> tags = entry.GetProperty("tags").EnumerateArray().Concat(entry.GetProperty("manualTags").EnumerateArray()).Select(static tag => tag.GetString());
                if (!s_family.Contains(entry.GetProperty("format").GetString()!, StringComparer.Ordinal) || tags.Any(static tag => tag is "hostile" or "malformed"))
                {
                    continue;
                }

                string hash = entry.GetProperty("sha256").GetString()!;
                string cached = Path.Combine(root, "corpus", ".cache", hash[..2], hash);
                if (File.Exists(cached))
                {
                    inputs.Add((entry.GetProperty("id").GetString()!, cached));
                }
                else
                {
                    missing++;
                }
            }
        }

        return missing;
    }

    private static string Prefix(string namespaceUri, string written)
    {
        return s_prefixes.TryGetValue(namespaceUri, out string? prefix) ? prefix : written.Length > 0 ? written + ":" : "{" + namespaceUri + "}";
    }

    private void ScanPart(string file, XmlReader reader)
    {
        // The open elements: an extension has its list above it, and the owner of the list above that.
        var open = new List<(string Namespace, string Prefix, string Name, Row? Extension)>();
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement)
            {
                open.RemoveAt(open.Count - 1);
                continue;
            }

            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            // An element of a Strict part is the same element as that of a Transitional one.
            string namespaceUri = OoxmlNamespaces.ToTransitional(reader.NamespaceURI);
            if (open.Count > 0 && open[^1].Extension is { } holder)
            {
                _ = holder.Children.Add(Prefix(namespaceUri, reader.Prefix) + reader.LocalName);
            }

            Row? extension = null;
            if (reader.LocalName == "ext" && open.Count > 1 && open[^1].Name == "extLst" && reader.GetAttribute("uri") is { } uri)
            {
                (string ownerNamespace, string ownerPrefix, string ownerName, _) = open[^2];
                (string, string) key = (Prefix(ownerNamespace, ownerPrefix) + ownerName, Guid.TryParse(uri, out _) ? PptxExtensionTable.ToCanonicalUri(uri) : uri);
                if (!_rows.TryGetValue(key, out extension))
                {
                    extension = new Row(ownerNamespace, ownerName, uri);
                    _rows.Add(key, extension);
                }

                extension.Count++;
                _ = extension.Files.Add(file);
            }

            if (!reader.IsEmptyElement)
            {
                open.Add((namespaceUri, reader.Prefix, reader.LocalName, extension));
            }
        }
    }

    private sealed class Row(string parentNamespace, string parentName, string uri)
    {
        public string ParentNamespace { get; } = parentNamespace;

        public string ParentName { get; } = parentName;

        public string Uri { get; } = uri;

        public int Count { get; set; }

        public SortedSet<string> Files { get; } = new(StringComparer.Ordinal);

        public SortedSet<string> Children { get; } = new(StringComparer.Ordinal);
    }
}

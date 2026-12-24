// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Xml.Linq;
using PowerSharp.Eng.Sbom;

namespace PowerSharp.Eng.Commands;

/// <summary>
/// <c>powersharp-eng sbom-convert &lt;folder|package...&gt; --output &lt;dir&gt; [--skip &lt;packageId&gt;]</c>: for every <c>.nupkg</c> writes the embedded SPDX
/// manifest as <c>&lt;package&gt;.spdx.json</c> and the CycloneDX 1.6 SBOM derived from it as <c>&lt;package&gt;.cdx.json</c>, and
/// validates both against the pinned JSON schemas (FR-PLT-044, T02.06.04). Exit code 1 when a package has no manifest or a document
/// is invalid.
/// </summary>
internal sealed class SbomConvertCommand : Command
{
    private const string ManifestEntry = "_manifest/spdx_2.2/manifest.spdx.json";

    public override string Name => "sbom-convert";

    public override string Summary => "convert an SPDX SBOM to CycloneDX";

    public override int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        List<string> inputs = [];
        string? destination = null;
        string? packageFolder = null;
        List<string> skipped = [];
        for (int i = 0; i < args.Count; i++)
        {
            string? value = i + 1 < args.Count ? args[i + 1] : null;
            switch (args[i])
            {
                case "--help" or "-h":
                    WriteUsage(output);
                    return ExitOk;
                case "--output" when value is not null:
                    destination = value;
                    i++;
                    break;
                case "--nuget-packages" when value is not null:
                    packageFolder = value;
                    i++;
                    break;
                case "--skip" when value is not null:
                    skipped.Add(value);
                    i++;
                    break;
                case var option when option.StartsWith("--", StringComparison.Ordinal):
                    error.WriteLine($"powersharp-eng sbom-convert: unknown option or missing value '{option}'");
                    return ExitUsage;
                default:
                    inputs.Add(args[i]);
                    break;
            }
        }

        if (inputs.Count == 0 || destination is null)
        {
            error.WriteLine("powersharp-eng sbom-convert: expected packages or folders and --output");
            WriteUsage(error);
            return ExitUsage;
        }

        packageFolder ??= Environment.GetEnvironmentVariable("NUGET_PACKAGES") is { Length: > 0 } configured
            ? configured
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");

        try
        {
            List<string> packages = [];
            foreach (string input in inputs)
            {
                packages.AddRange(Directory.Exists(input) ? Directory.EnumerateFiles(input, "*.nupkg").Order(StringComparer.Ordinal) : [input]);
            }

            // A package that is never published carries no SBOM (eng/package-layouts.json, "unpublished").
            foreach (string id in skipped)
            {
                foreach (string package in packages.Where(path => IsPackageOf(path, id)).ToArray())
                {
                    output.WriteLine($"note: {Path.GetFileName(package)} is skipped");
                    packages.Remove(package);
                }
            }

            if (packages.Count == 0)
            {
                error.WriteLine("powersharp-eng sbom-convert: no .nupkg files found");
                return ExitUsage;
            }

            Directory.CreateDirectory(destination);
            SpdxToCycloneDx converter = new(Directory.Exists(packageFolder) ? packageFolder : null);
            int findings = 0;
            foreach (string package in packages)
            {
                AddSibling(converter, package);
            }

            foreach (string package in packages)
            {
                findings += ConvertPackage(converter, package, destination, output);
            }

            output.WriteLine($"sbom-convert: {packages.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)} package(s), {findings.ToString(System.Globalization.CultureInfo.InvariantCulture)} finding(s)");
            return findings == 0 ? ExitOk : ExitFindings;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or FormatException or System.Xml.XmlException)
        {
            error.WriteLine($"powersharp-eng sbom-convert: {exception.Message}");
            return ExitUsage;
        }
    }

    // "<id>.<version>.nupkg": the version starts with a digit, so PowerSharp does not match PowerSharp.Cli.
    private static bool IsPackageOf(string path, string id)
    {
        string name = Path.GetFileName(path);
        return name.Length > id.Length + 1 && name.StartsWith(id + ".", StringComparison.OrdinalIgnoreCase) && char.IsAsciiDigit(name[id.Length + 1]);
    }

    private static int ConvertPackage(SpdxToCycloneDx converter, string package, string destination, TextWriter output)
    {
        string name = Path.GetFileNameWithoutExtension(package);
        byte[] manifest;
        NuspecInfo? nuspec;
        List<PackageDependency> bundled;
        using (ZipArchive zip = ZipFile.OpenRead(package))
        {
            ZipArchiveEntry? entry = zip.GetEntry(ManifestEntry);
            if (entry is null)
            {
                output.WriteLine($"{name}: no {ManifestEntry}");
                return 1;
            }

            using MemoryStream copy = new();
            using (Stream stream = entry.Open())
            {
                stream.CopyTo(copy);
            }

            manifest = copy.ToArray();
            nuspec = ReadNuspec(zip);
            bundled = ReadBundled(zip);
        }

        string hash = Sha256(package);
        using var spdx = JsonDocument.Parse(manifest);
        byte[] cycloneDx = converter.Convert(spdx.RootElement, nuspec, hash, bundled);
        File.WriteAllBytes(Path.Combine(destination, name + ".spdx.json"), manifest);
        File.WriteAllBytes(Path.Combine(destination, name + ".cdx.json"), cycloneDx);

        using var derived = JsonDocument.Parse(cycloneDx);
        List<string> findings =
        [
            .. SbomSchemas.Validate(SbomSchemas.Spdx22, spdx.RootElement).Select(f => $"{name}.spdx.json{f}"),
            .. SbomSchemas.Validate(SbomSchemas.CycloneDx16, derived.RootElement).Select(f => $"{name}.cdx.json{f}"),
        ];
        foreach (string finding in findings)
        {
            output.WriteLine(finding);
        }

        return findings.Count;
    }

    private static void AddSibling(SpdxToCycloneDx converter, string package)
    {
        using ZipArchive zip = ZipFile.OpenRead(package);
        ZipArchiveEntry? entry = NuspecEntry(zip);
        if (entry is null)
        {
            return;
        }

        using Stream stream = entry.Open();
        XElement metadata = XDocument.Load(stream).Root!.Elements().First(static e => e.Name.LocalName == "metadata");
        string Value(string name)
        {
            return metadata.Elements().FirstOrDefault(e => e.Name.LocalName == name)?.Value.Trim() ?? string.Empty;
        }

        converter.AddSibling(Value("id"), Value("version"), ReadNuspec(zip)!, Sha256(package));
    }

    private static string Sha256(string path)
    {
        using FileStream stream = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    private static ZipArchiveEntry? NuspecEntry(ZipArchive zip)
    {
        return zip.Entries.FirstOrDefault(static e => !e.FullName.Contains('/', StringComparison.Ordinal) && e.FullName.EndsWith(".nuspec", StringComparison.Ordinal));
    }

    private static NuspecInfo? ReadNuspec(ZipArchive zip)
    {
        ZipArchiveEntry? entry = NuspecEntry(zip);
        if (entry is null)
        {
            return null;
        }

        using Stream stream = entry.Open();
        return NuspecInfo.Read(stream);
    }

    // A tool package carries its dependencies as files; only its .deps.json names them.
    private static List<PackageDependency> ReadBundled(ZipArchive zip)
    {
        List<PackageDependency> bundled = [];
        foreach (ZipArchiveEntry entry in zip.Entries.Where(static e => e.FullName.StartsWith("tools/", StringComparison.Ordinal) && e.FullName.EndsWith(".deps.json", StringComparison.Ordinal)))
        {
            using Stream stream = entry.Open();
            using var document = JsonDocument.Parse(stream);
            string self = Path.GetFileName(entry.FullName)[..^".deps.json".Length];
            foreach (JsonProperty library in document.RootElement.GetProperty("libraries").EnumerateObject())
            {
                string[] parts = library.Name.Split('/');
                string? type = library.Value.GetProperty("type").GetString();
                if (parts.Length == 2 && type is "package" or "project" && !parts[0].Equals(self, StringComparison.OrdinalIgnoreCase))
                {
                    bundled.Add(new PackageDependency(parts[0], parts[1]));
                }
            }
        }

        return bundled;
    }

    private static void WriteUsage(TextWriter output)
    {
        output.WriteLine("usage: powersharp-eng sbom-convert <folder|package...> --output <dir> [--nuget-packages <dir>]");
        output.WriteLine("  Writes <package>.spdx.json (the embedded manifest) and <package>.cdx.json (CycloneDX 1.6) and validates both.");
        output.WriteLine("  Licenses and hashes of dependencies are read from the NuGet packages folder (NUGET_PACKAGES or ~/.nuget/packages).");
        output.WriteLine("  Exit codes: 0 success, 1 missing manifest or invalid document, 2 usage error.");
    }
}

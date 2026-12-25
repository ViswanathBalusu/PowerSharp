// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// Inline task of eng/Packaging.targets (RoslynCodeTaskFactory, so C# that compiles against netstandard2.0 only; no System.Text.Json).

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

/// <summary>
/// Adds the SPDX manifest that the SBOM tool wrote to a package, in a reproducible form (FR-PLT-043, FR-PLT-044, T02.06.04). The tool
/// lists files, packages and relationships in the order its parallel workers finish, stamps the current time and draws two random
/// identifiers (the document namespace and the SWID tag). This task orders the lists, takes the creation time from the commit and derives
/// both identifiers from the content, then writes the manifest and its SHA-256 file into the package. For a program that is no package
/// (eng/McpBinaries.targets) it writes the manifest into a file instead.
/// </summary>
public sealed class PowerSharpEmbedSbom : Task
{
    private const string Manifest = "_manifest/spdx_2.2/manifest.spdx.json";

    /// <summary>The package that receives the manifest, unless <see cref="OutputPath"/> is set.</summary>
    public string PackagePath { get; set; }

    /// <summary>The file that receives the manifest. There is no SHA-256 file then.</summary>
    public string OutputPath { get; set; }

    /// <summary>The folder the tool ran on; it holds the manifest below _manifest/.</summary>
    [Required]
    public string ManifestFolder { get; set; }

    /// <summary>Seconds since 1970 (SOURCE_DATE_EPOCH or the commit time). Empty keeps the time that the tool wrote.</summary>
    public string Timestamp { get; set; }

    public override bool Execute()
    {
        string source = Path.Combine(ManifestFolder, Manifest);
        if (!File.Exists(source))
        {
            Log.LogError(null, "PSPACK004", null, null, 0, 0, 0, 0, "{0}: the SBOM tool wrote no {1} (FR-PLT-044).", PackagePath ?? OutputPath, Manifest);
            return false;
        }

        XElement document;
        using (Stream stream = File.OpenRead(source))
        using (XmlDictionaryReader reader = JsonReaderWriterFactory.CreateJsonReader(stream, XmlDictionaryReaderQuotas.Max))
        {
            document = XElement.Load(reader);
        }

        Normalize(document);
        byte[] bytes = Write(document);
        if (!string.IsNullOrEmpty(OutputPath))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(OutputPath));
            File.WriteAllBytes(OutputPath, bytes);
            return !Log.HasLoggedErrors;
        }

        using (ZipArchive zip = ZipFile.Open(PackagePath, ZipArchiveMode.Update))
        {
            Replace(zip, Manifest, bytes);
            Replace(zip, Manifest + ".sha256", Encoding.ASCII.GetBytes(Hex(bytes)));
        }

        return !Log.HasLoggedErrors;
    }

    private static string Value(XElement parent, string name)
    {
        XElement child = parent.Element(name);
        return child == null ? string.Empty : child.Value;
    }

    private static void Sort(XElement array, Func<XElement, string> key)
    {
        if (array != null)
        {
            array.ReplaceNodes(array.Elements().OrderBy(key, StringComparer.Ordinal).ToArray());
        }
    }

    private static string Hex(byte[] content)
    {
        using (SHA256 sha = SHA256.Create())
        {
            return string.Concat(sha.ComputeHash(content).Select(static b => b.ToString("x2", CultureInfo.InvariantCulture)));
        }
    }

    private static byte[] Write(XElement document)
    {
        // The reader gives a null an empty text node, which the writer refuses.
        foreach (XElement element in document.DescendantsAndSelf().Where(static e => (string)e.Attribute("type") == "null"))
        {
            element.RemoveNodes();
        }

        using (MemoryStream stream = new MemoryStream())
        {
            using (XmlDictionaryWriter writer = JsonReaderWriterFactory.CreateJsonWriter(stream, new UTF8Encoding(false), false, true))
            {
                document.WriteTo(writer);
            }

            // The writer escapes every '/', which JSON does not require.
            return Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(stream.ToArray()).Replace("\\/", "/"));
        }
    }

    private static void Replace(ZipArchive zip, string name, byte[] content)
    {
        ZipArchiveEntry old = zip.GetEntry(name);
        if (old != null)
        {
            old.Delete();
        }

        using (Stream stream = zip.CreateEntry(name, CompressionLevel.Optimal).Open())
        {
            stream.Write(content, 0, content.Length);
        }
    }

    private void Normalize(XElement document)
    {
        XElement files = document.Element("files");
        XElement packages = document.Element("packages");
        Sort(files, static f => Value(f, "fileName"));
        Sort(packages, static p => Value(p, "SPDXID"));
        Sort(document.Element("relationships"), static r => Value(r, "spdxElementId") + " " + Value(r, "relationshipType") + " " + Value(r, "relatedSpdxElement"));
        if (files != null)
        {
            foreach (XElement file in files.Elements())
            {
                Sort(file.Element("checksums"), static c => Value(c, "algorithm"));
            }
        }

        if (packages != null)
        {
            foreach (XElement package in packages.Elements())
            {
                Sort(package.Element("hasFiles"), static f => f.Value);
            }
        }

        XElement creation = document.Element("creationInfo");
        long seconds;
        if (creation != null && long.TryParse(Timestamp, NumberStyles.None, CultureInfo.InvariantCulture, out seconds))
        {
            creation.SetElementValue("created", DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
        }

        // Blank the two random values first, so that the identifiers depend on the content alone.
        XElement space = document.Element("documentNamespace");
        List<XElement> tags = document.Descendants("referenceLocator").Where(static r => r.Value.StartsWith("pkg:swid/", StringComparison.Ordinal)).ToList();
        if (space != null)
        {
            space.Value = space.Value.Substring(0, space.Value.LastIndexOf('/') + 1);
        }

        foreach (XElement tag in tags)
        {
            tag.Value = Regex.Replace(tag.Value, "tag_id=[^&#]*", "tag_id=");
        }

        string hash = Hex(Write(new XElement(document)));
        if (space != null)
        {
            space.Value += hash.Substring(0, 32);
        }

        foreach (XElement tag in tags)
        {
            tag.Value = tag.Value.Replace("tag_id=", "tag_id=" + new Guid(hash.Substring(32, 32)).ToString("D"));
        }
    }
}

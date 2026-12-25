// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml;

namespace PowerSharp.Generators.Reading;

/// <summary>
/// Reads the names, types and placeholders of the layouts of a <c>.pptx</c> or <c>.potx</c> file, and nothing else of it (T40.29.02). The reader follows the relationships from the package to the presentation, its
/// masters and their layouts. It runs in the compiler, so it uses no library, and a hostile file costs little: documents with a DTD, too many entries, and parts that are too long or grow too much are refused.
/// Names of parts are only looked up in the list of the package and never used as paths of files.
/// </summary>
internal static class TemplateReader
{
    internal const int MaxLayouts = 2_000;

    private const string RelationshipsNamespace = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string CompatibilityNamespace = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    // Both the transitional and the strict edition of the standard.
    private static readonly string[] s_presentationNamespaces = ["http://schemas.openxmlformats.org/presentationml/2006/main", "http://purl.oclc.org/ooxml/presentationml/main"];
    private static readonly string[] s_officeRelationshipNamespaces = ["http://schemas.openxmlformats.org/officeDocument/2006/relationships", "http://purl.oclc.org/ooxml/officeDocument/relationships"];

    // A slide gets none of these from its layout, or only when the layout says so.
    private static readonly HashSet<string> s_notOnSlides = new(StringComparer.Ordinal) { "dt", "ftr", "sldNum", "hdr", "sldImg" };

    /// <summary>Reads a template.</summary>
    /// <param name="content">The bytes of the file.</param>
    /// <param name="limits">What is accepted, or <see langword="null"/> for the usual limits.</param>
    /// <returns>The layouts, or the reason why the file cannot be read. The method does not throw for any content.</returns>
    public static TemplateInfo Read(byte[] content, TemplateLimits? limits = null)
    {
        limits ??= TemplateLimits.Default;

        // Before the archive makes an object of every entry.
        if (HasMoreEntriesThan(content, limits.Entries))
        {
            return TemplateInfo.Failed(TemplateError.Unreadable);
        }

        try
        {
            using var stream = new CountingStream(content);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
            return new TemplateInfo(TemplateError.None, new ValueList<LayoutInfo>(new Package(archive, stream, limits).ReadLayouts()));
        }
        catch (Exception exception) when (exception is InvalidDataException or XmlException or IOException or NotSupportedException or ArgumentException or UriFormatException or OverflowException)
        {
            return TemplateInfo.Failed(TemplateError.Unreadable);
        }
    }

    // Every entry of the directory begins with this signature, whatever number of entries the file claims. Signatures in the data of parts count too, which can only refuse more.
    private static bool HasMoreEntriesThan(byte[] content, int most)
    {
        int count = 0;
        for (int i = 0; i + 3 < content.Length; i++)
        {
            if (content[i] == 'P' && content[i + 1] == 'K' && content[i + 2] == 1 && content[i + 3] == 2 && ++count > most)
            {
                return true;
            }
        }

        return false;
    }

    private static bool Is(XmlReader reader, string name)
    {
        return reader.LocalName == name && s_presentationNamespaces.Contains(reader.NamespaceURI);
    }

    private sealed class Package
    {
        private readonly Dictionary<string, ZipArchiveEntry> _entries = new(StringComparer.OrdinalIgnoreCase);
        private readonly CountingStream _file;
        private readonly TemplateLimits _limits;
        private long _read;

        public Package(ZipArchive archive, CountingStream file, TemplateLimits limits)
        {
            _file = file;
            _limits = limits;
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                _entries[entry.FullName.Replace('\\', '/').TrimStart('/')] = entry;
            }
        }

        public List<LayoutInfo> ReadLayouts()
        {
            string presentation = Relationships(string.Empty).Where(static item => IsType(item, "officeDocument")).Select(static item => item.Target).FirstOrDefault()
                ?? throw new InvalidDataException("The package has no presentation.");
            var layouts = new List<LayoutInfo>();
            foreach (string master in Listed(presentation, "sldMasterId", "slideMaster"))
            {
                foreach (string layout in Listed(master, "sldLayoutId", "slideLayout"))
                {
                    if (layouts.Count == MaxLayouts)
                    {
                        throw new InvalidDataException("The template has too many layouts.");
                    }

                    layouts.Add(ReadLayout(layout));
                }
            }

            return layouts;
        }

        // The parts that a list in a part names, in the order of the list.
        private List<string> Listed(string part, string element, string type)
        {
            Dictionary<string, string> targets = [];
            foreach (Relationship item in Relationships(part).Where(item => IsType(item, type)))
            {
                targets[item.Id] = item.Target;
            }

            var result = new List<string>();
            using XmlReader reader = Open(part);
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element && Is(reader, element)
                    && s_officeRelationshipNamespaces.Select(space => reader.GetAttribute("id", space)).FirstOrDefault(static id => id is not null) is { } id
                    && targets.TryGetValue(id, out string? target))
                {
                    result.Add(target);
                }
            }

            return result;
        }

        private LayoutInfo ReadLayout(string part)
        {
            string name = string.Empty;
            string type = "cust";
            string shape = string.Empty;
            bool seen = false;
            var placeholders = new List<PlaceholderInfo>();
            using XmlReader reader = Open(part);
            _ = reader.Read();
            while (!reader.EOF)
            {
                if (reader.NodeType == XmlNodeType.Element)
                {
                    if (reader.LocalName == "Fallback" && reader.NamespaceURI == CompatibilityNamespace)
                    {
                        // What a reader shows that does not know the choice before it.
                        reader.Skip();
                        continue;
                    }

                    if (Is(reader, "sldLayout"))
                    {
                        seen = true;
                        type = reader.GetAttribute("type") ?? type;
                    }
                    else if (Is(reader, "cSld"))
                    {
                        name = reader.GetAttribute("name") ?? name;
                    }
                    else if (Is(reader, "cNvPr"))
                    {
                        shape = reader.GetAttribute("name") ?? string.Empty;
                    }
                    else if (Is(reader, "ph"))
                    {
                        string token = reader.GetAttribute("type") ?? "obj";
                        if (!s_notOnSlides.Contains(token))
                        {
                            placeholders.Add(new PlaceholderInfo(shape, token, IndexOf(reader.GetAttribute("idx"))));
                        }
                    }
                }

                _ = reader.Read();
            }

            return seen ? new LayoutInfo(name, type, new ValueList<PlaceholderInfo>(placeholders)) : throw new InvalidDataException("A layout part holds no layout.");
        }

        private static uint IndexOf(string? text)
        {
            return uint.TryParse(text, NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out uint index) ? index : 0;
        }

        private static bool IsType(Relationship item, string name)
        {
            return s_officeRelationshipNamespaces.Any(space => item.Type == space + "/" + name);
        }

        private List<Relationship> Relationships(string part)
        {
            int slash = part.LastIndexOf('/');
            string folder = part.Substring(0, slash + 1);
            string path = folder + "_rels/" + part.Substring(slash + 1) + ".rels";
            var result = new List<Relationship>();
            using XmlReader reader = Open(path);
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "Relationship" && reader.NamespaceURI == RelationshipsNamespace
                    && reader.GetAttribute("TargetMode") != "External"
                    && reader.GetAttribute("Id") is { } id && reader.GetAttribute("Type") is { } type && reader.GetAttribute("Target") is { } target)
                {
                    result.Add(new Relationship(id, type, Resolve(folder, target)));
                }
            }

            return result;
        }

        private static string Resolve(string folder, string target)
        {
            var resolved = new Uri(new Uri("pack://package/" + folder, UriKind.Absolute), target);
            return Uri.UnescapeDataString(resolved.AbsolutePath).TrimStart('/');
        }

        private XmlReader Open(string part)
        {
            if (!_entries.TryGetValue(part, out ZipArchiveEntry? entry))
            {
                throw new InvalidDataException("A part of the template is missing.");
            }

            // The lengths in the directory of the file can be wrong, so the bytes are counted while they are read, on both sides.
            using Stream source = entry.Open();
            long start = _file.BytesRead;
            var buffer = new MemoryStream();
            byte[] block = new byte[81920];
            int count;
            while ((count = source.Read(block, 0, block.Length)) > 0)
            {
                _read += count;
                long length = buffer.Length + count;
                if (length > _limits.PartBytes || _read > _limits.TotalBytes
                    || (length > TemplateLimits.RatioGraceBytes && length / (double)Math.Max(_file.BytesRead - start, 1) > _limits.CompressionRatio))
                {
                    throw new InvalidDataException("A part of the template is too large.");
                }

                buffer.Write(block, 0, count);
            }

            buffer.Position = 0;
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, CloseInput = true, IgnoreComments = true, IgnoreProcessingInstructions = true };
            return XmlReader.Create(buffer, settings);
        }

        private sealed record Relationship(string Id, string Type, string Target);
    }
}

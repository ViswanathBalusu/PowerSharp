using System.IO.Compression;
using System.Text;
using System.Xml;

namespace PowerSharp.CorpusTool;

/// <summary>
/// Scans an OpenDocument file (FR-TST-044): a package (ODP, OTP) or a flat XML file (FODP, FOTP). The tag scheme is
/// documented on <see cref="Scanner"/>.
/// </summary>
internal static class OdfScanner
{
    private const string OfficeNamespace = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    private const string ManifestNamespace = "urn:oasis:names:tc:opendocument:xmlns:manifest:1.0";
    private const string DrawNamespace = "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0";
    private const string OpenOfficeNamespace = "http://openoffice.org/2004/office";
    private const string MimeTypePrefix = "application/vnd.oasis.opendocument.";
    private const string ManifestPart = "META-INF/manifest.xml";
    private const int MaxMimeTypeBytes = 256;

    private static readonly Dictionary<string, string> s_packageFormats = new(StringComparer.OrdinalIgnoreCase)
    {
        [MimeTypePrefix + "presentation"] = "odp",
        [MimeTypePrefix + "presentation-template"] = "otp",
    };

    private static readonly Dictionary<string, string> s_flatFormats = new(StringComparer.OrdinalIgnoreCase)
    {
        [MimeTypePrefix + "presentation"] = "fodp",
        [MimeTypePrefix + "presentation-template"] = "fotp",
    };

    /// <summary>Scans an ODF package.</summary>
    /// <param name="package">The ZIP entries.</param>
    /// <param name="context">The scan.</param>
    /// <returns>The format: <c>odp</c>, <c>otp</c> or <c>unknown</c>.</returns>
    public static string ScanPackage(ZipPackage package, ScanContext context)
    {
        TagSet tags = context.Tags;
        string? mimeType = ReadMimeType(package, context);
        if (mimeType is not null)
        {
            tags.Add("mimetype:", mimeType);
        }

        // The manifest: media types, encryption, embedded objects, version.
        ManifestInfo manifest = new();
        ZipArchiveEntry? manifestEntry = package.Find(ManifestPart);
        if (manifestEntry is not null)
        {
            context.Guard(() =>
            {
                using Stream stream = context.OpenLimited(manifestEntry, context.Limits.MaxPartBytes);
                XmlRoot? root = XmlFeatures.Collect(stream, context, manifest.Handle);
                manifest.Version = root?.Get(ManifestNamespace, "version");
            });
        }

        if (manifest.HasEncryption)
        {
            tags.Add("encrypted:odf");
        }

        foreach ((string path, string mediaType) in manifest.Entries)
        {
            if (path == "/")
            {
                mimeType ??= mediaType;
                continue;
            }

            if (mediaType.Length > 0)
            {
                tags.Add("ct:", mediaType);
            }

            if (path.EndsWith('/') && mediaType.StartsWith(MimeTypePrefix, StringComparison.OrdinalIgnoreCase))
            {
                tags.Add("embedded:odf-object");
            }
            else if (mediaType.Equals("application/vnd.sun.star.oleobject", StringComparison.OrdinalIgnoreCase))
            {
                tags.Add("embedded:ole");
            }
        }

        foreach (string name in package.Directories)
        {
            AddScriptTags(name, tags);
        }

        string? contentVersion = null;
        foreach (ZipArchiveEntry entry in package.Entries)
        {
            string name = entry.FullName;
            tags.Add("part:", Scanner.NormalizePartName(name));
            AddScriptTags(name, tags);
            if (!name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) || name == ManifestPart || manifest.IsEncrypted(name))
            {
                continue;
            }

            context.Guard(() =>
            {
                using Stream stream = context.OpenLimited(entry, context.Limits.MaxPartBytes);
                XmlRoot? root = XmlFeatures.Collect(stream, context, reader => HandleContentElement(reader, tags));
                if (name == "content.xml")
                {
                    contentVersion = root?.Get(OfficeNamespace, "version");
                }
            });
        }

        tags.Add("conformance:" + OdfConformance(manifest.Version ?? contentVersion));
        return mimeType is not null && s_packageFormats.TryGetValue(mimeType, out string? format) ? format : "unknown";
    }

    /// <summary>Scans a flat ODF XML file.</summary>
    /// <param name="stream">The stream positioned at its start.</param>
    /// <param name="context">The scan.</param>
    /// <returns>The format: <c>fodp</c>, <c>fotp</c> or <c>unknown</c>.</returns>
    public static string ScanFlat(Stream stream, ScanContext context)
    {
        TagSet tags = context.Tags;
        tags.Add("container:xml");
        XmlRoot? root = null;
        context.Guard(() =>
        {
            using LimitedReadStream limited = new(stream, context, context.Limits.MaxPartBytes, "part-bytes", leaveOpen: true);
            root = XmlFeatures.Collect(limited, context, reader => HandleContentElement(reader, tags));
        });

        if (root is null || root.Namespace != OfficeNamespace || root.LocalName != "document")
        {
            return "unknown";
        }

        tags.Add("conformance:" + OdfConformance(root.Get(OfficeNamespace, "version")));
        string? mimeType = root.Get(OfficeNamespace, "mimetype");
        if (mimeType is not null)
        {
            tags.Add("mimetype:", mimeType);
        }

        return mimeType is not null && s_flatFormats.TryGetValue(mimeType, out string? format) ? format : "unknown";
    }

    private static string? ReadMimeType(ZipPackage package, ScanContext context)
    {
        ZipArchiveEntry? entry = package.Find("mimetype");
        if (entry is null)
        {
            return null;
        }

        string? result = null;
        context.Guard(() =>
        {
            using Stream stream = context.OpenLimited(entry, MaxMimeTypeBytes);
            using StreamReader reader = new(stream, Encoding.ASCII, detectEncodingFromByteOrderMarks: false);
            string text = reader.ReadToEnd().Trim();
            result = text.Length > 0 ? text : null;
        });
        return result;
    }

    private static string OdfConformance(string? version)
    {
        return version is { Length: > 0 and <= 16 } ? "odf-" + TagSet.Encode(version) : "odf-unknown";
    }

    private static void AddScriptTags(string name, TagSet tags)
    {
        if (name.StartsWith("Basic/", StringComparison.Ordinal) || name.StartsWith("Dialogs/", StringComparison.Ordinal))
        {
            tags.Add("macro:basic");
        }
        else if (name.StartsWith("Scripts/", StringComparison.Ordinal))
        {
            tags.Add("macro:script");
        }
    }

    private static void HandleContentElement(XmlReader reader, TagSet tags)
    {
        switch (reader.NamespaceURI)
        {
            case DrawNamespace when reader.LocalName == "object-ole":
                tags.Add("embedded:ole");
                break;
            case DrawNamespace when reader.LocalName == "object":
                tags.Add("embedded:odf-object");
                break;
            case OpenOfficeNamespace when reader.LocalName == "libraries":
                tags.Add("macro:basic");
                break;
            default:
                break;
        }
    }

    /// <summary>The media types, encryption and version found in <c>META-INF/manifest.xml</c>.</summary>
    private sealed class ManifestInfo
    {
        private readonly HashSet<string> _encrypted = new(StringComparer.Ordinal);
        private string _current = string.Empty;

        /// <summary>Gets the file entries: normalized full path and media type, in document order.</summary>
        public List<(string Path, string MediaType)> Entries { get; } = [];

        /// <summary>Gets a value indicating whether any file entry has encryption data.</summary>
        public bool HasEncryption => _encrypted.Count > 0;

        /// <summary>Gets or sets the version of the manifest root.</summary>
        public string? Version { get; set; }

        /// <summary>Tests whether a ZIP entry has encryption data.</summary>
        /// <param name="entryName">The ZIP entry name.</param>
        /// <returns><see langword="true"/> when it does.</returns>
        public bool IsEncrypted(string entryName)
        {
            return _encrypted.Contains(entryName);
        }

        /// <summary>Handles one start tag.</summary>
        /// <param name="reader">The reader on the element.</param>
        public void Handle(XmlReader reader)
        {
            if (reader.NamespaceURI != ManifestNamespace)
            {
                return;
            }

            if (reader.LocalName == "file-entry")
            {
                string path = reader.GetAttribute("full-path", ManifestNamespace) ?? string.Empty;
                _current = path;
                Entries.Add((path, reader.GetAttribute("media-type", ManifestNamespace) ?? string.Empty));
            }
            else if (reader.LocalName == "encryption-data")
            {
                _encrypted.Add(_current);
            }
        }
    }
}

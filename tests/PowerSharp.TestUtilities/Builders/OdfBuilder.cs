// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;

namespace PowerSharp.Testing.Builders;

/// <summary>
/// One file (or directory, when the path ends in a slash) of an ODF package for <see cref="OdfBuilder"/>: a path, a media
/// type and content, plus switches that omit or corrupt the manifest entry that describes it.
/// </summary>
public sealed class OdfFile
{
    /// <summary>Initializes a file whose content is literal XML, stored as UTF-8 without a byte order mark exactly as given.</summary>
    /// <param name="fullPath">The package path without a leading slash, for example <c>content.xml</c>.</param>
    /// <param name="mediaType">The media type of the manifest entry, for example <c>text/xml</c>.</param>
    /// <param name="xml">The XML text.</param>
    public OdfFile(string fullPath, string mediaType, string xml)
        : this(fullPath, mediaType, PackageXml.Utf8.GetBytes(xml ?? throw new ArgumentNullException(nameof(xml))))
    {
    }

    /// <summary>Initializes a file whose content is bytes.</summary>
    /// <param name="fullPath">The package path without a leading slash; a trailing slash makes it a directory.</param>
    /// <param name="mediaType">The media type of the manifest entry.</param>
    /// <param name="data">The content.</param>
    public OdfFile(string fullPath, string mediaType, byte[] data)
    {
        FullPath = fullPath ?? throw new ArgumentNullException(nameof(fullPath));
        MediaType = mediaType ?? throw new ArgumentNullException(nameof(mediaType));
        Data = data ?? throw new ArgumentNullException(nameof(data));
    }

    /// <summary>Gets or sets the package path (the ZIP item name and the <c>manifest:full-path</c>).</summary>
    public string FullPath { get; set; }

    /// <summary>Gets or sets the media type of the file.</summary>
    public string MediaType { get; set; }

    /// <summary>Gets the content bytes.</summary>
    public byte[] Data { get; }

    /// <summary>Gets whether the path ends in a slash, so the entry describes a directory (media type empty, no content).</summary>
    public bool IsDirectory => FullPath.EndsWith('/');

    /// <summary>Gets or sets a media type written in the manifest instead of <see cref="MediaType"/>, to build a wrong entry.</summary>
    public string? DeclaredMediaType { get; set; }

    /// <summary>Gets or sets whether the manifest entry has no <c>manifest:media-type</c> attribute.</summary>
    public bool OmitManifestMediaType { get; set; }

    /// <summary>Gets or sets whether the file has no manifest entry.</summary>
    public bool OmitManifestEntry { get; set; }

    /// <summary>Gets or sets whether the file is left out of the ZIP archive while its manifest entry remains, which dangles the entry.</summary>
    public bool OmitFromPackage { get; set; }

    /// <summary>Gets or sets a <c>manifest:full-path</c> written instead of <see cref="FullPath"/>.</summary>
    public string? ManifestPathOverride { get; set; }

    /// <summary>Gets or sets whether a directory also gets an empty Stored ZIP entry named like the directory; ordinary files ignore it.</summary>
    public bool WriteDirectoryEntry { get; set; }
}

/// <summary>
/// Builds ODF packages (OASIS ODF Part 2, packages) byte by byte on top of <see cref="ZipBuilder"/>: a first entry named
/// <c>mimetype</c> that is Stored, has no extra field and no data descriptor, files from literal XML and bytes, and
/// <c>META-INF/manifest.xml</c> with a root <c>manifest:file-entry</c> for <c>/</c> and one entry per file with its media type and
/// version attributes, independently of any PowerSharp writer (FR-TST-320). Defaults produce a valid package; every
/// property and <see cref="OdfFile"/> switch omits or corrupts exactly one structural element. Output is deterministic:
/// <c>mimetype</c>, the files in insertion order, then the manifest, with 1980-01-01 timestamps.
/// </summary>
/// <remarks>
/// The default <see cref="Version"/> is 1.3, the edition spec 23 treats as normative until ODF 1.4 is an OASIS Standard;
/// set <see cref="Version14"/> to build 1.4 packages (the manifest namespace is unchanged).
/// </remarks>
public sealed class OdfBuilder
{
    /// <summary>The media type of an ODF presentation.</summary>
    public const string PresentationMediaType = "application/vnd.oasis.opendocument.presentation";

    /// <summary>The media type of an ODF presentation template.</summary>
    public const string PresentationTemplateMediaType = "application/vnd.oasis.opendocument.presentation-template";

    /// <summary>The ODF version 1.3.</summary>
    public const string Version13 = "1.3";

    /// <summary>The ODF version 1.4.</summary>
    public const string Version14 = "1.4";

    /// <summary>The namespace of the manifest (<c>manifest</c> prefix), unchanged since ODF 1.0.</summary>
    public const string ManifestNamespace = "urn:oasis:names:tc:opendocument:xmlns:manifest:1.0";

    private readonly List<OdfFile> _files = [];

    /// <summary>Gets the files, in the order they are written to the archive and listed in the manifest.</summary>
    public IList<OdfFile> Files => _files;

    /// <summary>Gets or sets the document media type, used by <c>mimetype</c> and the root manifest entry.</summary>
    public string MediaType { get; set; } = PresentationMediaType;

    /// <summary>Gets or sets the ODF version written to <c>manifest:version</c> of the manifest and of the root entry.</summary>
    public string Version { get; set; } = Version13;

    /// <summary>Gets or sets the ZIP item name of the media type entry (default <c>mimetype</c>).</summary>
    public string MimetypeItemName { get; set; } = "mimetype";

    /// <summary>Gets or sets the content of <c>mimetype</c> when it differs from <see cref="MediaType"/> (a wrong media type, a trailing newline).</summary>
    public string? MimetypeContent { get; set; }

    /// <summary>Gets or sets whether <c>mimetype</c> is left out.</summary>
    public bool OmitMimetype { get; set; }

    /// <summary>Gets or sets whether <c>mimetype</c> is written last instead of first.</summary>
    public bool MimetypeNotFirst { get; set; }

    /// <summary>Gets or sets whether <c>mimetype</c> uses Deflate (method 8, in uncompressed blocks so the bytes stay fixed) instead of Stored.</summary>
    public bool MimetypeCompressed { get; set; }

    /// <summary>Gets or sets an extra field added to the local and central headers of <c>mimetype</c>.</summary>
    public ZipExtraField? MimetypeExtraField { get; set; }

    /// <summary>Gets or sets whether <c>mimetype</c> is followed by a data descriptor (flag bit 3, zero sizes in the local header).</summary>
    public bool MimetypeDataDescriptor { get; set; }

    /// <summary>Gets or sets the ZIP item name of the manifest (default <c>META-INF/manifest.xml</c>).</summary>
    public string ManifestItemName { get; set; } = "META-INF/manifest.xml";

    /// <summary>Gets or sets whether the manifest is left out.</summary>
    public bool OmitManifest { get; set; }

    /// <summary>Gets or sets the namespace of the manifest elements; <see cref="ManifestNamespace"/> by default.</summary>
    public string ManifestNamespaceOverride { get; set; } = ManifestNamespace;

    /// <summary>Gets or sets the <c>manifest:version</c> of the manifest element when it differs from <see cref="Version"/>.</summary>
    public string? ManifestVersion { get; set; }

    /// <summary>Gets or sets whether the manifest element has no <c>manifest:version</c>.</summary>
    public bool OmitManifestVersion { get; set; }

    /// <summary>Gets or sets whether the manifest has no root entry for <c>/</c>.</summary>
    public bool OmitRootEntry { get; set; }

    /// <summary>Gets or sets the media type of the root entry when it differs from <see cref="MediaType"/>.</summary>
    public string? RootMediaType { get; set; }

    /// <summary>Gets or sets whether the root entry has no <c>manifest:media-type</c>.</summary>
    public bool OmitRootMediaType { get; set; }

    /// <summary>Gets or sets the <c>manifest:version</c> of the root entry when it differs from <see cref="Version"/>.</summary>
    public string? RootEntryVersion { get; set; }

    /// <summary>Gets or sets whether the root entry has no <c>manifest:version</c>.</summary>
    public bool OmitRootEntryVersion { get; set; }

    /// <summary>Gets or sets an action that changes the ZIP archive spec after all entries are added.</summary>
    public Action<ZipBuilder>? ConfigureZip { get; set; }

    /// <summary>Gets or sets an action that changes each ZIP entry spec before it is added; tell entries apart by <see cref="ZipEntrySpec.NameBytes"/>.</summary>
    public Action<ZipEntrySpec>? ConfigureEntry { get; set; }

    /// <summary>Adds a file.</summary>
    /// <param name="file">The file; keep a reference to set its switches before building.</param>
    /// <returns>This builder.</returns>
    public OdfBuilder AddFile(OdfFile file)
    {
        _files.Add(file ?? throw new ArgumentNullException(nameof(file)));
        return this;
    }

    /// <summary>Adds an XML file from literal text.</summary>
    /// <param name="fullPath">The package path, for example <c>content.xml</c>.</param>
    /// <param name="mediaType">The media type of the manifest entry.</param>
    /// <param name="xml">The XML text.</param>
    /// <returns>This builder.</returns>
    public OdfBuilder AddFile(string fullPath, string mediaType, string xml)
    {
        return AddFile(new OdfFile(fullPath, mediaType, xml));
    }

    /// <summary>Adds a file from bytes.</summary>
    /// <param name="fullPath">The package path.</param>
    /// <param name="mediaType">The media type of the manifest entry.</param>
    /// <param name="data">The content.</param>
    /// <returns>This builder.</returns>
    public OdfBuilder AddFile(string fullPath, string mediaType, byte[] data)
    {
        return AddFile(new OdfFile(fullPath, mediaType, data));
    }

    /// <summary>Adds a directory: a manifest entry with an empty media type and, with <see cref="OdfFile.WriteDirectoryEntry"/>, an empty ZIP entry.</summary>
    /// <param name="fullPath">The directory path with a trailing slash, for example <c>Pictures/</c>.</param>
    /// <returns>This builder.</returns>
    public OdfBuilder AddDirectory(string fullPath)
    {
        ArgumentNullException.ThrowIfNull(fullPath);
        if (!fullPath.EndsWith('/'))
        {
            throw new ArgumentException("A directory path ends in a slash.", nameof(fullPath));
        }

        return AddFile(new OdfFile(fullPath, string.Empty, []));
    }

    /// <summary>Builds the ZIP spec, so a test can patch it further before writing the bytes.</summary>
    /// <returns>The configured <see cref="ZipBuilder"/>.</returns>
    public ZipBuilder ToZipBuilder()
    {
        ZipBuilder zip = new();
        if (!OmitMimetype && !MimetypeNotFirst)
        {
            AddEntry(zip, CreateMimetype());
        }

        foreach (OdfFile file in _files)
        {
            if (file.OmitFromPackage || (file.IsDirectory && !file.WriteDirectoryEntry))
            {
                continue;
            }

            AddEntry(zip, new ZipEntrySpec(file.FullPath, file.Data));
        }

        if (!OmitManifest)
        {
            AddEntry(zip, new ZipEntrySpec(ManifestItemName, BuildManifest()));
        }

        if (!OmitMimetype && MimetypeNotFirst)
        {
            AddEntry(zip, CreateMimetype());
        }

        ConfigureZip?.Invoke(zip);
        return zip;
    }

    /// <summary>Builds the package.</summary>
    /// <returns>The bytes of the ZIP archive.</returns>
    public byte[] Build()
    {
        return ToZipBuilder().Build();
    }

    /// <summary>Builds the package and reports the offsets of its ZIP structures.</summary>
    /// <returns>The bytes and the layout.</returns>
    public ZipLayout BuildLayout()
    {
        return ToZipBuilder().BuildLayout();
    }

    private void AddEntry(ZipBuilder zip, ZipEntrySpec entry)
    {
        ConfigureEntry?.Invoke(entry);
        zip.Add(entry);
    }

    private ZipEntrySpec CreateMimetype()
    {
        ZipEntrySpec entry = new(MimetypeItemName, Encoding.ASCII.GetBytes(MimetypeContent ?? MediaType));
        if (MimetypeCompressed)
        {
            entry.Method = ZipEntrySpec.MethodDeflate;
            entry.DeflateMode = ZipDeflateMode.StoredBlocks;
        }

        if (MimetypeExtraField is { } extra)
        {
            entry.LocalExtraFields.Add(extra);
            entry.CentralExtraFields.Add(extra);
        }

        entry.DataDescriptor = MimetypeDataDescriptor;
        return entry;
    }

    private byte[] BuildManifest()
    {
        string ns = ManifestNamespaceOverride;
        return PackageXml.Write("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n", writer =>
        {
            writer.WriteStartElement("manifest", "manifest", ns);
            if (!OmitManifestVersion)
            {
                writer.WriteAttributeString("manifest", "version", ns, ManifestVersion ?? Version);
            }

            if (!OmitRootEntry)
            {
                writer.WriteWhitespace("\n ");
                writer.WriteStartElement("manifest", "file-entry", ns);
                writer.WriteAttributeString("manifest", "full-path", ns, "/");
                if (!OmitRootEntryVersion)
                {
                    writer.WriteAttributeString("manifest", "version", ns, RootEntryVersion ?? Version);
                }

                if (!OmitRootMediaType)
                {
                    writer.WriteAttributeString("manifest", "media-type", ns, RootMediaType ?? MediaType);
                }

                writer.WriteEndElement();
            }

            foreach (OdfFile file in _files)
            {
                if (file.OmitManifestEntry)
                {
                    continue;
                }

                writer.WriteWhitespace("\n ");
                writer.WriteStartElement("manifest", "file-entry", ns);
                writer.WriteAttributeString("manifest", "full-path", ns, file.ManifestPathOverride ?? file.FullPath);
                if (!file.OmitManifestMediaType)
                {
                    writer.WriteAttributeString("manifest", "media-type", ns, file.DeclaredMediaType ?? file.MediaType);
                }

                writer.WriteEndElement();
            }

            writer.WriteWhitespace("\n");
            writer.WriteEndElement();
        });
    }
}

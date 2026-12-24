// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Manifest;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Packaging;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;

namespace PowerSharp.Formats.Odf.Scripts;

/// <summary>One file of the macros of a package, kept byte for byte.</summary>
/// <param name="Path">The path in the package.</param>
/// <param name="MediaType">The media type of its manifest entry, or the empty text.</param>
/// <param name="Content">The id of its content in the blob store.</param>
internal sealed record OdfMacroFile(string Path, string MediaType, BlobId Content);

/// <summary>
/// The macros of an ODF document as data (FR-ODP-362, FR-ODP-364): the files of <c>Basic/</c>, <c>Dialogs/</c> and <c>Scripts/</c>, the
/// <c>office:scripts</c> element of the content and the macro signatures. Nothing here runs or interprets them.
/// </summary>
internal sealed class OdfMacros
{
    private readonly ImmutableArray<OdfMacroFile> _signed;

    internal OdfMacros(
        ImmutableArray<OdfMacroFile> files,
        ImmutableArray<ManifestEntry> directories,
        ImmutableArray<OdfMacroFile> signatures,
        BlobId? scriptsElement,
        ImmutableArray<string> libraries)
        : this(files, directories, signatures, scriptsElement, libraries, files)
    {
    }

    private OdfMacros(
        ImmutableArray<OdfMacroFile> files,
        ImmutableArray<ManifestEntry> directories,
        ImmutableArray<OdfMacroFile> signatures,
        BlobId? scriptsElement,
        ImmutableArray<string> libraries,
        ImmutableArray<OdfMacroFile> signed)
    {
        Files = files;
        Directories = directories;
        Signatures = signatures;
        ScriptsElement = scriptsElement;
        Libraries = libraries;
        _signed = signed;
    }

    /// <summary>Gets the macros of a document without any.</summary>
    internal static OdfMacros Empty { get; } = new([], [], [], null, []);

    /// <summary>Gets the files, in the order of the archive.</summary>
    internal ImmutableArray<OdfMacroFile> Files { get; }

    /// <summary>Gets the manifest entries of the directories of the macros, which have no content of their own.</summary>
    internal ImmutableArray<ManifestEntry> Directories { get; }

    /// <summary>Gets the macro signatures (<c>META-INF/macrosignatures.xml</c>).</summary>
    internal ImmutableArray<OdfMacroFile> Signatures { get; }

    /// <summary>Gets the content id of the <c>office:scripts</c> element with content, as UTF-8 XML, or <see langword="null"/>.</summary>
    internal BlobId? ScriptsElement { get; }

    /// <summary>Gets the names of the macro libraries, distinct and in ordinal order, for <c>DeckView</c>: Basic libraries by name, scripts as <c>language/library</c>.</summary>
    internal ImmutableArray<string> Libraries { get; }

    /// <summary>Gets whether the document has macros: code, a script element or a signature of macros.</summary>
    internal bool IsPresent => !Files.IsEmpty || !Signatures.IsEmpty || ScriptsElement is not null;

    /// <summary>Gets whether every file is the one that was read, so that the signatures still sign them.</summary>
    internal bool IsUnchanged => Files.SequenceEqual(_signed);

    /// <summary>Gives the macros with other files; the signatures of the original files are then not written any more (FR-ODP-362).</summary>
    /// <param name="files">The files.</param>
    /// <returns>The changed macros.</returns>
    internal OdfMacros WithFiles(ImmutableArray<OdfMacroFile> files)
    {
        return new OdfMacros(files, Directories, Signatures, ScriptsElement, Libraries, _signed);
    }
}

/// <summary>
/// Keeps the macros of an ODF document for a save to ODF and reports their loss for a save to another format (FR-ODP-362, FR-ODP-364).
/// </summary>
/// <remarks>
/// <para>
/// The bytes are copied and never executed; no path or link of a library is followed. The only parts that are parsed are the library lists
/// (<c>script-lc.xml</c>), for the names, and the macro signatures, for the files that they sign; a list that is not well-formed gives no names, and the
/// directory of a library names it all the same.
/// </para>
/// <para>
/// Macro signatures are written only when every file is unchanged and each signature refers to nothing but files that are written byte for byte here. One
/// that also signs something that a save makes anew (such as the manifest), or that cannot be read, is left out with PS2334, because the result would hold
/// a signature that is broken. This says nothing about whether a signature was valid before.
/// </para>
/// </remarks>
internal static class OdfMacroPreserver
{
    /// <summary>The path of the macro signatures.</summary>
    internal const string SignaturePath = "META-INF/macrosignatures.xml";

    /// <summary>The most library names that are listed; a document with more keeps all its files.</summary>
    internal const int MaxLibraries = 4_096;

    private const string BasicPrefix = "Basic/";
    private const string DialogsPrefix = "Dialogs/";
    private const string ScriptsPrefix = "Scripts/";
    private const string LibraryListName = "script-lc.xml";
    private const string LibraryNamespace = "http://openoffice.org/2000/library";
    private const string OfficeExtensionNamespace = "http://openoffice.org/2004/office";
    private const string XmlDsigNamespace = "http://www.w3.org/2000/09/xmldsig#";

    private static readonly string[] s_prefixes = [BasicPrefix, DialogsPrefix, ScriptsPrefix];

    /// <summary>Reads the macros of a document.</summary>
    /// <param name="registry">The files of the document, or <see langword="null"/> for a flat document, which has its macros in the scripts element.</param>
    /// <param name="blobs">The store that keeps the content.</param>
    /// <param name="scope">The operation of the load.</param>
    /// <param name="content">A reader before or on the root element of the content (or of a flat document), or <see langword="null"/>; it is left at the end of the scripts or on the first element after them.</param>
    /// <param name="read">Gives the content of a file, for a package whose entries are encrypted; <see langword="null"/> takes it from the registry.</param>
    /// <returns>The macros; <see cref="OdfMacros.Empty"/> when there are none.</returns>
    /// <exception cref="InvalidOperationException">A file is encrypted and <paramref name="read"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A file or the XML exceeds a limit.</exception>
    internal static OdfMacros Read(OdfResourceRegistry? registry, BlobStore blobs, OperationScope scope, XmlReader? content, Func<OdfResource, BlobId>? read = null)
    {
        ArgumentNullException.ThrowIfNull(blobs);
        ArgumentNullException.ThrowIfNull(scope);
        read ??= resource => registry!.GetBlobId(resource);
        ImmutableArray<OdfMacroFile>.Builder files = ImmutableArray.CreateBuilder<OdfMacroFile>();
        ImmutableArray<OdfMacroFile>.Builder signatures = ImmutableArray.CreateBuilder<OdfMacroFile>();
        var libraries = new SortedSet<string>(StringComparer.Ordinal);
        foreach (OdfResource resource in registry?.PreservedFiles ?? [])
        {
            bool isSignature = string.Equals(resource.Path, SignaturePath, StringComparison.Ordinal);
            if (!isSignature && PrefixOf(resource.Path) is null)
            {
                continue;
            }

            scope.Cancellation.ThrowIfCancellationRequested();
            var file = new OdfMacroFile(resource.Path, resource.MediaType, read(resource));
            (isSignature ? signatures : files).Add(file);
            if (!isSignature)
            {
                NameLibraries(file, blobs, scope, libraries);
            }
        }

        ImmutableArray<ManifestEntry> directories = [.. (registry?.PreservedDirectories ?? []).Where(static entry => PrefixOf(entry.FullPath) is not null)];
        BlobId? scripts = content is null ? null : ReadScriptsElement(content, blobs, scope, libraries);
        return files.Count == 0 && signatures.Count == 0 && directories.IsEmpty && scripts is null
            ? OdfMacros.Empty
            : new OdfMacros(files.ToImmutable(), directories, signatures.ToImmutable(), scripts, [.. libraries]);
    }

    /// <summary>Adds the macros to a package (FR-ODP-364) and their signatures when these still hold (FR-ODP-362).</summary>
    /// <param name="macros">The macros.</param>
    /// <param name="writer">The package.</param>
    /// <param name="blobs">The store that has the content.</param>
    /// <param name="scope">The operation of the save, for PS2334.</param>
    /// <returns>Whether the document keeps all the macro signatures that it had.</returns>
    internal static bool Write(OdfMacros macros, OdfPackageWriter writer, BlobStore blobs, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(scope);
        return Write(macros, (path, mediaType, source) => writer.AddFile(path, mediaType, source), writer.AddDirectory, ReportSignature, blobs, scope);

        void ReportSignature(string path)
        {
            scope.Diagnostics.Report(DiagnosticDescriptors.DocumentSignaturesRemovedBecauseContentChanged, new DiagnosticLocation(PartName: path), deduplicationKey: path);
        }
    }

    /// <summary>Adds the macros to the files of a document, as the other overload does.</summary>
    /// <param name="macros">The macros.</param>
    /// <param name="addFile">Adds a file: its path, its media type and its content.</param>
    /// <param name="addDirectory">Adds a directory: its path and its media type.</param>
    /// <param name="reportSignature">Receives the path of each macro signature that is left out.</param>
    /// <param name="blobs">The store that has the content.</param>
    /// <param name="scope">The operation of the save.</param>
    /// <param name="keepsSignatures">Whether the files are written as they were signed. An encrypted document and a flat one do not have them so.</param>
    /// <returns>Whether the document keeps all the macro signatures that it had.</returns>
    internal static bool Write(
        OdfMacros macros,
        Action<string, string, IBlobSource> addFile,
        Action<string, string> addDirectory,
        Action<string> reportSignature,
        BlobStore blobs,
        OperationScope scope,
        bool keepsSignatures = true)
    {
        ArgumentNullException.ThrowIfNull(macros);
        ArgumentNullException.ThrowIfNull(addFile);
        ArgumentNullException.ThrowIfNull(addDirectory);
        ArgumentNullException.ThrowIfNull(reportSignature);
        ArgumentNullException.ThrowIfNull(blobs);
        ArgumentNullException.ThrowIfNull(scope);
        var written = new HashSet<string>(StringComparer.Ordinal);
        foreach (OdfMacroFile file in macros.Files)
        {
            addFile(file.Path, file.MediaType, blobs.Get(file.Content));
            _ = written.Add(file.Path);
        }

        foreach (ManifestEntry directory in macros.Directories)
        {
            addDirectory(directory.FullPath, directory.MediaType);
        }

        bool isKept = true;
        foreach (OdfMacroFile signature in macros.Signatures)
        {
            if (keepsSignatures && macros.IsUnchanged && SignsOnly(signature, written, blobs, scope))
            {
                addFile(signature.Path, signature.MediaType, blobs.Get(signature.Content));
                continue;
            }

            isKept = false;
            reportSignature(signature.Path);
        }

        return isKept;
    }

    /// <summary>Writes the <c>office:scripts</c> element, the first child of the content (or the place of it in a flat document); nothing when there is none.</summary>
    /// <param name="macros">The macros.</param>
    /// <param name="writer">The writer, inside the root element.</param>
    /// <param name="blobs">The store that has the content.</param>
    /// <param name="scope">The operation of the save.</param>
    internal static void WriteScriptsElement(OdfMacros macros, XmlWriter writer, BlobStore blobs, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(macros);
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(blobs);
        if (macros.ScriptsElement is not { } id)
        {
            return;
        }

        using Stream stream = blobs.Get(id).OpenRead();
        using XmlReader reader = OdfXmlReaderFactory.Create(stream, scope, "content.xml");
        _ = reader.MoveToContent();
        writer.WriteNode(reader, defattr: false);
    }

    /// <summary>Reports that a save to a format other than ODF drops the macros: PS0102 once for each kind that the document has (FR-ODP-364, FR-ARC-021).</summary>
    /// <param name="macros">The macros.</param>
    /// <param name="diagnostics">The diagnostics of the save.</param>
    internal static void ReportDropped(OdfMacros macros, DiagnosticsReporter diagnostics)
    {
        ArgumentNullException.ThrowIfNull(macros);
        ArgumentNullException.ThrowIfNull(diagnostics);
        foreach (string prefix in s_prefixes)
        {
            if (macros.Files.Any(file => file.Path.StartsWith(prefix, StringComparison.Ordinal)))
            {
                Report(prefix);
            }
        }

        if (macros.ScriptsElement is not null)
        {
            Report("office:scripts");
        }

        if (!macros.Signatures.IsEmpty)
        {
            Report(SignaturePath);
        }

        void Report(string name)
        {
            diagnostics.Report(
                DiagnosticDescriptors.ContentNotConvertible, null, [new("kind", "Macro"), new("name", name)], deduplicationKey: "odf.macro:" + name);
        }
    }

    /// <summary>Tells whether a file or directory belongs to the macros: <see cref="Read"/> takes it, and nothing else keeps it.</summary>
    /// <param name="path">The path in the package.</param>
    /// <returns>Whether it does.</returns>
    internal static bool IsMacroPath(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return PrefixOf(path) is not null || string.Equals(path, SignaturePath, StringComparison.Ordinal);
    }

    private static string? PrefixOf(string path)
    {
        return Array.Find(s_prefixes, prefix => path.StartsWith(prefix, StringComparison.Ordinal));
    }

    // Basic/<library>/<module>.xml and Scripts/<language>/<library>/<file>; a file directly in its folder names no library.
    private static void NameLibraries(OdfMacroFile file, BlobStore blobs, OperationScope scope, SortedSet<string> libraries)
    {
        string prefix = PrefixOf(file.Path)!;
        string[] segments = file.Path[prefix.Length..].Split('/');
        if (prefix == ScriptsPrefix)
        {
            if (segments.Length > 1)
            {
                Add(libraries, segments[0] + "/" + segments[1]);
            }

            return;
        }

        if (segments.Length > 1)
        {
            Add(libraries, segments[0]);
        }
        else if (string.Equals(segments[0], LibraryListName, StringComparison.Ordinal))
        {
            ReadLibraryList(file, blobs, scope, libraries);
        }
    }

    private static void ReadLibraryList(OdfMacroFile file, BlobStore blobs, OperationScope scope, SortedSet<string> libraries)
    {
        try
        {
            using Stream stream = blobs.Get(file.Content).OpenRead();
            using XmlReader reader = OdfXmlReaderFactory.Create(stream, scope, file.Path);
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element
                    && string.Equals(reader.LocalName, "library", StringComparison.Ordinal)
                    && string.Equals(reader.NamespaceURI, LibraryNamespace, StringComparison.Ordinal))
                {
                    Add(libraries, reader.GetAttribute("name", LibraryNamespace));
                }
            }
        }
        catch (Exception exception) when (exception is XmlException or CorruptDocumentException)
        {
            // The list only names libraries: the file is kept as it is, and the loss of names is said.
            scope.Diagnostics.Report(
                DiagnosticDescriptors.ForeignOrUnmappedContentPreserved, new DiagnosticLocation(PartName: file.Path), deduplicationKey: "odf.macro.list:" + file.Path);
        }
    }

    private static void Add(SortedSet<string> libraries, string? name)
    {
        if (!string.IsNullOrEmpty(name) && libraries.Count < MaxLibraries)
        {
            _ = libraries.Add(name);
        }
    }

    // office:scripts comes before the styles and the body, so a content without it is given up at the first of those.
    private static BlobId? ReadScriptsElement(XmlReader reader, BlobStore blobs, OperationScope scope, SortedSet<string> libraries)
    {
        if (reader.MoveToContent() != XmlNodeType.Element || reader.IsEmptyElement)
        {
            return null;
        }

        int depth = reader.Depth;
        _ = reader.Read();
        while (reader.Depth > depth)
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                _ = reader.Read();
                continue;
            }

            if (OdfNamespaces.IsElement(reader, OdfNamespace.Office, "scripts"))
            {
                return reader.IsEmptyElement ? null : CopyElement(reader, blobs, scope, libraries);
            }

            if (OdfNamespaces.IsElement(reader, OdfNamespace.Office, "automatic-styles") || OdfNamespaces.IsElement(reader, OdfNamespace.Office, "body"))
            {
                return null;
            }

            reader.Skip();
        }

        return null;
    }

    // The size and the depth are bounded by the XML limits that the reader enforces.
    private static BlobId CopyElement(XmlReader reader, BlobStore blobs, OperationScope scope, SortedSet<string> libraries)
    {
        using var buffer = new MemoryStream();
        using (XmlReader element = reader.ReadSubtree())
        using (var writer = XmlWriter.Create(buffer, new XmlWriterSettings { Encoding = new UTF8Encoding(false), OmitXmlDeclaration = true }))
        {
            writer.WriteNode(element, defattr: false);
        }

        BlobId id = blobs.Add(buffer.GetBuffer().AsSpan(0, checked((int)buffer.Length)));
        buffer.Position = 0;
        using (XmlReader names = OdfXmlReaderFactory.Create(buffer, scope, "content.xml"))
        {
            while (names.Read())
            {
                if (names.NodeType == XmlNodeType.Element
                    && names.LocalName is "library-embedded" or "library-linked"
                    && string.Equals(names.NamespaceURI, OfficeExtensionNamespace, StringComparison.Ordinal))
                {
                    Add(libraries, names.GetAttribute("name", OfficeExtensionNamespace));
                }
            }
        }

        return id;
    }

    private static bool SignsOnly(OdfMacroFile signature, HashSet<string> written, BlobStore blobs, OperationScope scope)
    {
        IBlobSource source = blobs.Get(signature.Content);
        if (source.Length > SecurityLimits.MaxSignaturePartBytes)
        {
            return false;
        }

        try
        {
            using Stream stream = source.OpenRead();
            using XmlReader reader = OdfXmlReaderFactory.Create(stream, scope, signature.Path);
            int references = 0;
            bool signsFile = false;
            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element
                    || !string.Equals(reader.LocalName, "Reference", StringComparison.Ordinal)
                    || !string.Equals(reader.NamespaceURI, XmlDsigNamespace, StringComparison.Ordinal))
                {
                    continue;
                }

                if (++references > SecurityLimits.MaxReferencesPerSignature || reader.GetAttribute("URI") is not { Length: > 0 } uri)
                {
                    return false;
                }

                if (uri[0] == '#')
                {
                    continue;
                }

                if (!written.Contains(Uri.UnescapeDataString(uri)))
                {
                    return false;
                }

                signsFile = true;
            }

            return signsFile;
        }
        catch (Exception exception) when (exception is XmlException or CorruptDocumentException)
        {
            return false;
        }
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>
/// Writes a flat OpenDocument presentation (<c>.fodp</c>): one <c>office:document</c> with the content of the four core parts, the binary files
/// inline as base64 and the subdocuments inline as <c>office:document</c> (OASIS ODF 1.4 Part 3 section 3.1; FR-ODP-023, FR-ODP-394).
/// </summary>
/// <remarks>
/// <para>
/// <b>Same input as the package.</b> A flat writer takes exactly what <see cref="OdfPackageWriter"/> takes: the callbacks of the four core parts
/// (<see cref="SetPart"/>), the files (<see cref="AddFile"/>) and the directories of subdocuments (<see cref="AddDirectory"/>), with the same paths, so
/// the code that maps a deck fills either writer and the content of the two outputs is the same. The callbacks are filtered by the
/// <see cref="OdfTargetProfile"/> (the extensions and the edition), and each part is written through <see cref="OdfXmlPartWriter"/>, so its
/// namespaces and its <c>office:version</c> are those of the package part.
/// </para>
/// <para>
/// <b>Layout.</b> The root has the namespaces that the parts use, <c>office:version</c> and <c>office:mimetype</c> (the media type of the presentation
/// or template), then the children of the parts in the order of the schema: <c>office:meta</c>, <c>office:settings</c>, <c>office:scripts</c>,
/// <c>office:font-face-decls</c>, <c>office:styles</c>, <c>office:automatic-styles</c>, <c>office:master-styles</c> and <c>office:body</c>. A flat
/// document has one font-face list and one list of automatic styles where a package has two files: the entries of <c>styles.xml</c> come first, then
/// those of <c>content.xml</c>; a font face that both declare is written once. A package scopes automatic style names to their file and a flat document
/// has one scope, so a name that both files of the presentation use for the same kind of style (the same element and family) is refused with
/// <see cref="InvalidOperationException"/>: the table of <c>styles.xml</c> takes a name prefix for that (<see cref="AutomaticStyleTable"/>). The files of a
/// subdocument come from anywhere. There a style that both files have alike is written once, which is so for every subdocument of a flat file that was read
/// (<see cref="Flat.FlatOdfDocument"/>), and a style of <c>styles.xml</c> that differs from the one of <c>content.xml</c> with its name gets another name, in
/// <c>styles.xml</c> and in all that refers to it there.
/// </para>
/// <para>
/// <b>Binaries and subdocuments.</b> An element that is a picture, a fill image, an OLE object, a font face URI, a list-level image or a background
/// image (<c>draw:image</c>, <c>draw:fill-image</c>, <c>draw:object-ole</c>, <c>svg:font-face-uri</c>, <c>text:list-level-style-image</c>,
/// <c>style:background-image</c>) and whose <c>xlink:href</c> names a file that was added loses <c>xlink:href</c>, <c>xlink:type</c>,
/// <c>xlink:show</c> and <c>xlink:actuate</c> and gets <c>office:binary-data</c> as its first child: the base64 text of the file in lines of 76
/// characters, separated by a line feed, so the file is streamed and never held whole. A <c>draw:object</c> whose <c>xlink:href</c> (with or without a
/// leading <c>./</c> and a trailing slash) names a directory that holds <c>content.xml</c> gets the subdocument as <c>office:document</c>; its parts,
/// and the files below the directory, are used the same way, at most to the depth of <c>MaxSubdocumentDepth</c>. A flat file has no place for the
/// other files (media, thumbnail, preserved folders, signatures): files that no element refers to are left out and reported through the profile as
/// <c>odf.flat.unreferencedFile</c>, except those of <c>META-INF/</c> and <c>Thumbnails/</c>, which the format does not have.
/// </para>
/// <para>The output is that of <see cref="SafeXml.CreateWriter"/>: UTF-8 without a byte order mark, no indentation, so equal input gives equal bytes. The writer is for one save and is not thread-safe.</para>
/// </remarks>
internal sealed class FlatOdfWriter
{
    private const int LineBytes = 57;
    private const int LineChars = 76;
    private const int LinesPerChunk = 256;
    private const string AutomaticStyles = "automatic-styles";
    private const string UnreferencedFeature = "odf.flat.unreferencedFile";
    private const string XmlnsNamespace = "http://www.w3.org/2000/xmlns/";

    private static readonly OdfRootKind[] s_coreOrder = [OdfRootKind.Content, OdfRootKind.Styles, OdfRootKind.Meta, OdfRootKind.Settings];
    private static readonly SafeXmlWriterOptions s_options = new(WriteDeclaration: true, Standalone: false);

    private readonly OdfTargetProfile _profile;
    private readonly OperationScope _scope;
    private readonly OdpLimits _odp;
    private readonly PartSource?[] _parts = new PartSource?[s_coreOrder.Length];
    private readonly List<PackageFile> _files = [];
    private readonly HashSet<string> _paths = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(string Prefix, string LocalName, string Namespace, string Value)> _attributes = [];

    // The new names of the automatic styles of the styles.xml that is being copied, and whether the next element is one of them.
    private Dictionary<string, string>? _renames;
    private bool _isRenamedStyle;

    /// <summary>Initializes a writer for one flat document.</summary>
    /// <param name="profile">What to write: the edition, the extensions and the media type.</param>
    /// <param name="scope">The operation scope: limits, diagnostics, cancellation, buffers.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public FlatOdfWriter(OdfTargetProfile profile, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(scope);
        _profile = profile;
        _scope = scope;
        _odp = OdpLimits.From(scope.Limits);
        _ = _paths.Add(OdfFormatDetection.MimetypeEntryName);
        _ = _paths.Add(OdfFormatDetection.ManifestEntryName);
        foreach (OdfRootKind kind in s_coreOrder)
        {
            _ = _paths.Add(OdfXmlPartWriter.PartName(kind));
        }
    }

    /// <summary>Gets the profile that the writer follows.</summary>
    public OdfTargetProfile Profile => _profile;

    /// <summary>Sets one of the four core parts. A second call for the same kind replaces the first.</summary>
    /// <param name="kind">The part.</param>
    /// <param name="writeChildren">Writes the children of the root element of the part (see <see cref="OdfXmlPartWriter.Write"/>); it is called once, by <see cref="Write"/>, with a writer that the profile filters.</param>
    /// <param name="alsoDeclare">Namespaces to declare although no element or attribute name uses them, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writeChildren"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a member of <see cref="OdfRootKind"/>.</exception>
    public void SetPart(OdfRootKind kind, Action<XmlWriter> writeChildren, IReadOnlyCollection<OdfNamespace>? alsoDeclare = null)
    {
        ArgumentNullException.ThrowIfNull(writeChildren);
        _ = OdfXmlPartWriter.PartName(kind);
        _parts[(int)kind] = new PartSource(_profile.Filter(writeChildren), alsoDeclare);
    }

    /// <summary>Adds a file of the package form: a picture, font, OLE object, or a file of a subdocument; it is written inline where an element refers to it.</summary>
    /// <param name="path">The path in the package, as an element refers to it: no leading slash, <c>/</c> as separator, no empty, <c>.</c> or <c>..</c> segment, no control character.</param>
    /// <param name="mediaType">The media type, or empty when it is not known.</param>
    /// <param name="source">The content; it is read when <see cref="Write"/> runs and must stay readable until then.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The path is not valid, is reserved (<c>mimetype</c>, the manifest, a core part) or repeats one, ignoring the case of ASCII letters.</exception>
    public void AddFile(string path, string mediaType, IBlobSource source)
    {
        ArgumentNullException.ThrowIfNull(mediaType);
        ArgumentNullException.ThrowIfNull(source);
        CheckPath(path, directory: false);
        if (!_paths.Add(path))
        {
            throw new ArgumentException("The document already has an entry named " + path + ".", nameof(path));
        }

        _files.Add(new PackageFile(path, mediaType, source));
    }

    /// <summary>Adds a directory of the package form; a directory that holds <c>content.xml</c> is a subdocument, written inline where a <c>draw:object</c> refers to it.</summary>
    /// <param name="path">The path with its trailing slash, under the same rules as the path of a file.</param>
    /// <param name="mediaType">The media type of the subdocument (the <c>office:mimetype</c> of the inline document), or empty.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The path is not valid or repeats one.</exception>
    public void AddDirectory(string path, string mediaType)
    {
        ArgumentNullException.ThrowIfNull(mediaType);
        CheckPath(path, directory: true);
        if (!_paths.Add(path))
        {
            throw new ArgumentException("The document already has an entry named " + path + ".", nameof(path));
        }

        _files.Add(new PackageFile(path, mediaType, null));
    }

    /// <summary>Writes the flat document from the current position of the stream. The stream is neither closed nor flushed beyond the document.</summary>
    /// <param name="output">The writable stream.</param>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="output"/> is not writable.</exception>
    /// <exception cref="InvalidOperationException">A core part was not set, or the two files of the document name an automatic style of one kind alike.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">A part exceeds an XML limit, or the subdocuments are nested deeper than the limit (PS0511).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public void Write(Stream output)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (!output.CanWrite)
        {
            throw new ArgumentException("The stream is not writable.", nameof(output));
        }

        var root = new DocumentSource(_profile.MediaType);
        foreach (OdfRootKind kind in s_coreOrder)
        {
            PartSource part = _parts[(int)kind] ?? throw new InvalidOperationException("The core part " + OdfXmlPartWriter.PartName(kind) + " was not set.");
            using var buffer = new MemoryStream();
            OdfXmlPartWriter.Write(buffer, kind, _profile.Version, part.WriteChildren, _scope, part.AlsoDeclare);
            byte[] bytes = buffer.ToArray();
            root.Parts[(int)kind] = () => new MemoryStream(bytes, writable: false);
        }

        Populate(root, string.Empty);
        using XmlWriter xml = SafeXml.CreateWriter(output, s_options);
        WriteDocument(xml, root, 0);
        xml.Flush();
        ReportUnreferenced(root);
    }

    private static void CheckPath(string path, bool directory)
    {
        ArgumentNullException.ThrowIfNull(path);
        string what = directory ? "directory" : "file";
        if (path.Length == 0 || path[0] == '/' || path.Contains('\\', StringComparison.Ordinal))
        {
            throw new ArgumentException("The " + what + " path must be relative, with / as separator.", nameof(path));
        }

        if (directory != path.EndsWith('/'))
        {
            throw new ArgumentException(directory ? "A directory path ends with a slash." : "A file path does not end with a slash.", nameof(path));
        }

        string trimmed = directory ? path[..^1] : path;
        foreach (char c in trimmed)
        {
            if (c is < ' ' or '\u007F')
            {
                throw new ArgumentException("The " + what + " path has a control character.", nameof(path));
            }
        }

        foreach (string segment in trimmed.Split('/'))
        {
            if (segment.Length == 0 || segment is "." or "..")
            {
                throw new ArgumentException("The " + what + " path has an empty, '.' or '..' segment.", nameof(path));
            }
        }
    }

    private static bool IsOffice(XmlReader reader, string localName)
    {
        return reader.NamespaceURI == OdfNamespaces.OfficeUri && reader.LocalName == localName;
    }

    // The elements whose content can be inline binary data or a subdocument, as the schema allows it.
    private static bool IsInlineParent(OdfNamespace ns, string localName)
    {
        return (ns, localName) switch
        {
            (OdfNamespace.Draw, "image" or "fill-image" or "object-ole" or "object") => true,
            (OdfNamespace.Svg, "font-face-uri") => true,
            (OdfNamespace.Text, "list-level-style-image") => true,
            (OdfNamespace.Style, "background-image") => true,
            _ => false,
        };
    }

    private static string NormalizeLink(string href)
    {
        ReadOnlySpan<char> link = href.AsSpan();
        if (link.StartsWith("./", StringComparison.Ordinal))
        {
            link = link[2..];
        }

        return link.TrimEnd('/').ToString();
    }

    // Distributes the added files over the document at a directory: the files of its own, and the subdocuments below it.
    private void Populate(DocumentSource doc, string prefix)
    {
        var subdocumentDirectories = new List<PackageFile>();
        foreach (PackageFile file in _files)
        {
            if (file.Source is null && IsDirectChild(file.Path, prefix) && Has(file.Path + "content.xml"))
            {
                subdocumentDirectories.Add(file);
            }
        }

        foreach (PackageFile file in _files)
        {
            if (file.Source is null || !file.Path.StartsWith(prefix, StringComparison.Ordinal) || file.Path.Length == prefix.Length)
            {
                continue;
            }

            bool inSubdocument = false;
            foreach (PackageFile directory in subdocumentDirectories)
            {
                if (file.Path.StartsWith(directory.Path, StringComparison.Ordinal))
                {
                    inSubdocument = true;
                    break;
                }
            }

            if (inSubdocument)
            {
                continue;
            }

            string relative = file.Path[prefix.Length..];
            if (prefix.Length > 0 && IndexOfPart(relative) is { } kind)
            {
                IBlobSource source = file.Source;
                doc.Parts[(int)kind] = source.OpenRead;
            }
            else
            {
                doc.Files[relative] = file;
            }
        }

        foreach (PackageFile directory in subdocumentDirectories)
        {
            var sub = new DocumentSource(directory.MediaType);
            Populate(sub, directory.Path);
            doc.Subdocuments[directory.Path[prefix.Length..^1]] = sub;
        }
    }

    private bool Has(string path)
    {
        foreach (PackageFile file in _files)
        {
            if (file.Source is not null && string.Equals(file.Path, path, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    // A directory that is a direct child of the prefix: one more segment, ending with the slash.
    private static bool IsDirectChild(string path, string prefix)
    {
        return path.StartsWith(prefix, StringComparison.Ordinal) && path.Length > prefix.Length && path.IndexOf('/', prefix.Length) == path.Length - 1;
    }

    private static OdfRootKind? IndexOfPart(string relative)
    {
        foreach (OdfRootKind kind in s_coreOrder)
        {
            if (string.Equals(relative, OdfXmlPartWriter.PartName(kind), StringComparison.Ordinal))
            {
                return kind;
            }
        }

        return null;
    }

    private void WriteDocument(XmlWriter xml, DocumentSource doc, int level)
    {
        OdpReader.CheckSubdocument(_scope);
        _odp.RequireSubdocumentDepth(_scope.Diagnostics, level);
        xml.WriteStartElement("office", "document", OdfNamespaces.OfficeUri);
        WriteRootDeclarations(xml, doc);
        xml.WriteAttributeString("office", "version", OdfNamespaces.OfficeUri, _profile.VersionText);
        if (doc.MediaType.Length > 0)
        {
            xml.WriteAttributeString("office", "mimetype", OdfNamespaces.OfficeUri, doc.MediaType);
        }

        doc.Renames = level > 0 ? FindRenames(doc) : null;
        CopySection(xml, doc, OdfRootKind.Meta, "meta", level);
        CopySection(xml, doc, OdfRootKind.Settings, "settings", level);
        CopySection(xml, doc, OdfRootKind.Content, "scripts", level);
        CopyMergedSection(xml, doc, "font-face-decls", level);
        CopySection(xml, doc, OdfRootKind.Styles, "styles", level);
        CopyMergedSection(xml, doc, AutomaticStyles, level);
        CopySection(xml, doc, OdfRootKind.Styles, "master-styles", level);
        CopySection(xml, doc, OdfRootKind.Content, "body", level);
        xml.WriteEndElement();
    }

    // The namespaces that the parts declare on their roots, in the order of the table of namespaces, as a package part has them.
    private void WriteRootDeclarations(XmlWriter xml, DocumentSource doc)
    {
        var prefixes = new List<string>();
        foreach (OdfNamespace ns in Enum.GetValues<OdfNamespace>())
        {
            if (ns != OdfNamespace.Xml && OdfNamespaces.PrefixOf(ns) is { } prefix)
            {
                prefixes.Add(prefix);
            }
        }

        var declarations = new NamespaceDeclarations(prefixes);
        foreach (OdfRootKind kind in s_coreOrder)
        {
            if (doc.Parts[(int)kind] is not { } open)
            {
                continue;
            }

            using Stream stream = open();
            using XmlReader reader = OdfXmlReaderFactory.Create(stream, _scope, OdfXmlPartWriter.PartName(kind));
            if (reader.MoveToContent() != XmlNodeType.Element || !reader.MoveToFirstAttribute())
            {
                continue;
            }

            do
            {
                if (reader.Prefix == "xmlns" && reader.Value.Length > 0
                    && !(declarations.TryGetNamespace(reader.LocalName, out string? bound) && bound != reader.Value))
                {
                    _ = declarations.Add(reader.LocalName, reader.Value);
                }
            }
            while (reader.MoveToNextAttribute());
        }

        declarations.WriteTo(xml);
    }

    // Finds the child of the root of a part that is an office: element of a name and copies it whole.
    private void CopySection(XmlWriter xml, DocumentSource doc, OdfRootKind kind, string localName, int level)
    {
        _ = WithSection(doc, kind, localName, reader => CopyRenamed(reader, xml, doc, level, kind, isStyle: false));
    }

    // Copies an element of a part with the new names of the styles of that part.
    private void CopyRenamed(XmlReader reader, XmlWriter xml, DocumentSource doc, int level, OdfRootKind kind, bool isStyle)
    {
        Dictionary<string, string>? outer = _renames;
        _renames = kind == OdfRootKind.Styles ? doc.Renames : null;
        _isRenamedStyle = isStyle && _renames is not null;
        CopyElement(reader, xml, doc, level);
        _renames = outer;
    }

    // The automatic styles that styles.xml and content.xml of a subdocument name alike and that are not the same: those of styles.xml get another name.
    private Dictionary<string, string>? FindRenames(DocumentSource doc)
    {
        var styles = new Dictionary<string, string>(StringComparer.Ordinal);
        var names = new HashSet<string>(StringComparer.Ordinal);
        ReadStyles(doc, OdfRootKind.Styles, (key, name, xml) =>
        {
            _ = styles.TryAdd(key, xml);
            _ = names.Add(name);
        });
        if (styles.Count == 0)
        {
            return null;
        }

        var repeated = new List<string>();
        ReadStyles(doc, OdfRootKind.Content, (key, name, xml) =>
        {
            _ = names.Add(name);
            if (styles.TryGetValue(key, out string? other) && other != xml)
            {
                repeated.Add(name);
            }
        });
        Dictionary<string, string>? renames = null;
        foreach (string name in repeated)
        {
            renames ??= new Dictionary<string, string>(StringComparer.Ordinal);
            if (!renames.ContainsKey(name))
            {
                string renamed = name;
                do
                {
                    renamed += "s";
                }
                while (!names.Add(renamed));
                renames.Add(name, renamed);
            }
        }

        return renames;
    }

    // Calls a function with the key, the name and the XML of each automatic style of a part.
    private void ReadStyles(DocumentSource doc, OdfRootKind kind, Action<string, string, string> found)
    {
        _ = WithSection(doc, kind, AutomaticStyles, reader =>
        {
            if (reader.IsEmptyElement)
            {
                return;
            }

            int depth = reader.Depth;
            reader.Read();
            while (reader.Depth > depth)
            {
                if (reader.NodeType != XmlNodeType.Element)
                {
                    reader.Read();
                }
                else if (StyleKey(reader, AutomaticStyles, out _) is { } key)
                {
                    found(key, reader.GetAttribute("name", OdfNamespaces.StyleUri)!, reader.ReadOuterXml());
                }
                else
                {
                    reader.Skip();
                }
            }
        });
    }

    // The attributes that name an automatic style. A parent and a next style are always common ones.
    private static bool IsStyleReference(string localName)
    {
        return localName is "page-layout-name" or "style-name" || (localName.EndsWith("-style-name", StringComparison.Ordinal) && localName is not ("parent-style-name" or "next-style-name"));
    }

    // The section of a name in styles.xml and then content.xml as one element: the children of both, the font faces once, and the automatic styles that must not repeat.
    private void CopyMergedSection(XmlWriter xml, DocumentSource doc, string localName, int level)
    {
        bool started = false;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (OdfRootKind kind in new[] { OdfRootKind.Styles, OdfRootKind.Content })
        {
            _ = WithSection(doc, kind, localName, reader =>
            {
                if (reader.IsEmptyElement)
                {
                    return;
                }

                int depth = reader.Depth;
                reader.Read();
                while (reader.Depth > depth)
                {
                    if (reader.NodeType != XmlNodeType.Element)
                    {
                        reader.Read();
                        continue;
                    }

                    string? key = StyleKey(reader, localName, out bool repeatedIsError);
                    bool isRenamed = kind == OdfRootKind.Styles && repeatedIsError && reader.GetAttribute("name", OdfNamespaces.StyleUri) is { } name && doc.Renames?.ContainsKey(name) == true;
                    if (key is not null && !isRenamed && !seen.Add(key))
                    {
                        if (repeatedIsError && level == 0)
                        {
                            throw new InvalidOperationException("Both styles.xml and content.xml of a flat document name the automatic style " + reader.GetAttribute("name", OdfNamespaces.StyleUri) + " alike; give the automatic styles of styles.xml another name prefix.");
                        }

                        reader.Skip();
                        continue;
                    }

                    if (!started)
                    {
                        xml.WriteStartElement("office", localName, OdfNamespaces.OfficeUri);
                        started = true;
                    }

                    CopyRenamed(reader, xml, doc, level, kind, isStyle: repeatedIsError);
                    reader.Read();
                }
            });
        }

        if (started)
        {
            xml.WriteEndElement();
        }
    }

    // The key by which a repeated child of a merged section is found: font faces by name; automatic styles by element, family and name.
    private static string? StyleKey(XmlReader reader, string section, out bool repeatedIsError)
    {
        string? name = reader.GetAttribute("name", OdfNamespaces.StyleUri);
        repeatedIsError = section != "font-face-decls";
        if (name is null)
        {
            return null;
        }

        return section == "font-face-decls"
            ? "font-face|" + name
            : reader.NamespaceURI + "|" + reader.LocalName + "|" + reader.GetAttribute("family", OdfNamespaces.StyleUri) + "|" + name;
    }

    // Opens a part, finds its first root child that is the office: element of a name, and calls the action with the reader on it.
    private bool WithSection(DocumentSource doc, OdfRootKind kind, string localName, Action<XmlReader> found)
    {
        if (doc.Parts[(int)kind] is not { } open)
        {
            return false;
        }

        using Stream stream = open();
        using XmlReader reader = OdfXmlReaderFactory.Create(stream, _scope, OdfXmlPartWriter.PartName(kind));
        if (reader.MoveToContent() != XmlNodeType.Element || reader.IsEmptyElement)
        {
            return false;
        }

        int depth = reader.Depth;
        reader.Read();
        while (reader.Depth > depth)
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                reader.Read();
            }
            else if (IsOffice(reader, localName))
            {
                found(reader);
                return true;
            }
            else
            {
                reader.Skip();
            }
        }

        return false;
    }

    // Copies the element the reader is on with everything below it; the reader ends on its end element (or on the empty element itself). Elements that
    // refer to a file or a subdocument that was added are written with its content inline.
    private void CopyElement(XmlReader reader, XmlWriter xml, DocumentSource doc, int level)
    {
        int depth = reader.Depth;
        do
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                    bool empty = reader.IsEmptyElement;
                    WriteStartTag(reader, xml, doc, level);
                    if (empty)
                    {
                        xml.WriteEndElement();
                    }

                    break;
                case XmlNodeType.EndElement:
                    xml.WriteEndElement();
                    break;
                case XmlNodeType.Text:
                    xml.WriteString(reader.Value);
                    break;
                case XmlNodeType.CDATA:
                    xml.WriteCData(reader.Value);
                    break;
                case XmlNodeType.Whitespace:
                case XmlNodeType.SignificantWhitespace:
                    xml.WriteWhitespace(reader.Value);
                    break;
                default:
                    break;
            }

            if (reader.Depth == depth && (reader.NodeType == XmlNodeType.EndElement || (reader.NodeType == XmlNodeType.Element && reader.IsEmptyElement)))
            {
                return;
            }
        }
        while (reader.Read());
    }

    private void WriteStartTag(XmlReader reader, XmlWriter xml, DocumentSource doc, int level)
    {
        string prefix = reader.Prefix;
        string localName = reader.LocalName;
        string namespaceUri = reader.NamespaceURI;
        OdfNamespace ns = OdfNamespaces.Identify(namespaceUri);
        List<(string Prefix, string LocalName, string Namespace, string Value)> attributes = _attributes;
        attributes.Clear();
        string? href = null;
        bool isRenamedStyle = _isRenamedStyle;
        _isRenamedStyle = false;
        if (reader.HasAttributes && reader.MoveToFirstAttribute())
        {
            do
            {
                string value = reader.Value;
                if (_renames is not null && _renames.TryGetValue(value, out string? renamed)
                    && (IsStyleReference(reader.LocalName) || (isRenamedStyle && reader.LocalName == "name" && reader.NamespaceURI == OdfNamespaces.StyleUri)))
                {
                    value = renamed;
                }

                attributes.Add((reader.Prefix, reader.LocalName, reader.NamespaceURI, value));
                if (reader.NamespaceURI == OdfNamespaces.XlinkUri && reader.LocalName == "href")
                {
                    href = reader.Value;
                }
            }
            while (reader.MoveToNextAttribute());
            _ = reader.MoveToElement();
        }

        FileSource? file = null;
        DocumentSource? subdocument = null;
        if (href is not null && IsInlineParent(ns, localName))
        {
            string key = NormalizeLink(href);
            if (ns == OdfNamespace.Draw && localName == "object")
            {
                if (doc.Subdocuments.TryGetValue(key, out DocumentSource? found))
                {
                    subdocument = found;
                    _ = doc.Used.Add(key);
                }
            }
            else if (doc.Files.TryGetValue(key, out PackageFile? candidate) && candidate.Source is not null)
            {
                file = new FileSource(candidate.Source);
                _ = doc.Used.Add(key);
            }
        }

        bool inline = file is not null || subdocument is not null;
        xml.WriteStartElement(prefix, localName, namespaceUri);
        foreach ((string attributePrefix, string attributeName, string attributeNamespace, string value) in attributes)
        {
            if (inline && attributeNamespace == OdfNamespaces.XlinkUri && attributeName is "href" or "type" or "show" or "actuate")
            {
                continue;
            }

            if (attributePrefix.Length == 0 && attributeName == "xmlns")
            {
                xml.WriteAttributeString("xmlns", XmlnsNamespace, value);
            }
            else if (attributeNamespace.Length == 0)
            {
                xml.WriteAttributeString(attributeName, value);
            }
            else
            {
                xml.WriteAttributeString(attributePrefix, attributeName, attributeNamespace, value);
            }
        }

        if (file is not null)
        {
            xml.WriteStartElement("office", "binary-data", OdfNamespaces.OfficeUri);
            WriteBase64(xml, file.Source);
            xml.WriteEndElement();
        }
        else if (subdocument is not null)
        {
            WriteDocument(xml, subdocument, level + 1);
        }
    }

    // The content as base64 in lines of 76 characters separated by a line feed; the chunks hold whole lines, so only the last line is short.
    private void WriteBase64(XmlWriter xml, IBlobSource source)
    {
        using Stream stream = source.OpenRead();
        using RentedBuffer<byte> bytes = _scope.Buffers.Rent<byte>(LineBytes * LinesPerChunk);
        using RentedBuffer<char> chars = _scope.Buffers.Rent<char>(LineChars * LinesPerChunk);
        CancellationCheckpoint checkpoint = OdpReader.CreateTextCheckpoint(_scope);
        bool wroteLine = false;
        while (true)
        {
            int filled = ReadFully(stream, bytes.Span[..(LineBytes * LinesPerChunk)]);
            if (filled == 0)
            {
                break;
            }

            _ = Convert.TryToBase64Chars(bytes.Span[..filled], chars.Span, out int count);
            for (int at = 0; at < count; at += LineChars)
            {
                if (wroteLine)
                {
                    xml.WriteRaw("\n");
                }

                xml.WriteRaw(chars.Array, at, Math.Min(LineChars, count - at));
                wroteLine = true;
            }

            checkpoint.Tick();
            if (filled < LineBytes * LinesPerChunk)
            {
                break;
            }
        }
    }

    private static int ReadFully(Stream stream, Span<byte> buffer)
    {
        int total = 0;
        while (total < buffer.Length)
        {
            int read = stream.Read(buffer[total..]);
            if (read == 0)
            {
                break;
            }

            total += read;
        }

        return total;
    }

    private void ReportUnreferenced(DocumentSource doc)
    {
        foreach (KeyValuePair<string, PackageFile> pair in doc.Files)
        {
            if (!doc.Used.Contains(pair.Key) && !pair.Value.Path.StartsWith("META-INF/", StringComparison.Ordinal) && !pair.Value.Path.StartsWith("Thumbnails/", StringComparison.Ordinal))
            {
                _profile.Omit(OdfTargetProfile.OmissionCode, UnreferencedFeature);
            }
        }

        foreach (DocumentSource sub in doc.Subdocuments.Values)
        {
            ReportUnreferenced(sub);
        }
    }

    private sealed record PartSource(Action<XmlWriter> WriteChildren, IReadOnlyCollection<OdfNamespace>? AlsoDeclare);

    private sealed record PackageFile(string Path, string MediaType, IBlobSource? Source);

    private sealed record FileSource(IBlobSource Source);

    // A document as the writer sees it: its parts, the files that elements can refer to and its subdocuments, by the path elements use.
    private sealed class DocumentSource(string mediaType)
    {
        public string MediaType { get; } = mediaType;

        // The automatic styles of styles.xml that are written with another name.
        public Dictionary<string, string>? Renames { get; set; }

        public Func<Stream>?[] Parts { get; } = new Func<Stream>?[s_coreOrder.Length];

        public SortedDictionary<string, PackageFile> Files { get; } = new(StringComparer.Ordinal);

        public SortedDictionary<string, DocumentSource> Subdocuments { get; } = new(StringComparer.Ordinal);

        public HashSet<string> Used { get; } = new(StringComparer.Ordinal);
    }
}

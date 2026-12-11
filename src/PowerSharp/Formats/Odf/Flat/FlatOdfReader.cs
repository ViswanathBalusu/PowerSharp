// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Xml;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Odf.Flat;

/// <summary>
/// Reads a flat OpenDocument presentation (<c>.fodp</c>, root <c>office:document</c>) into the shape of a package: the root's children are split into
/// the virtual parts <c>styles.xml</c>, <c>content.xml</c>, <c>meta.xml</c> and <c>settings.xml</c>, the inline base64 data of <c>office:binary-data</c>
/// is decoded into blobs while the XML is read, and inline subdocuments (<c>draw:object</c> with an <c>office:document</c>) are split the same way
/// (OASIS ODF 1.4 Part 3 section 3.1; FR-ODP-020, FR-ODP-021, FR-ODP-022).
/// </summary>
/// <remarks>
/// <para>
/// The file is read once, forward, through the safe XML reader of the packaging layer (FR-ODP-030): DTDs are ignored, nothing is resolved, and the XML
/// limits of the operation apply. Elements are copied from that reader to one XML writer per virtual part as they come, so no DOM exists; an element
/// whose first child is <c>office:binary-data</c> or <c>office:document</c> is written with an <c>xlink:href</c> to the blob or to <c>./Object &lt;n&gt;</c>
/// instead of that child, which is how a package refers to the same things. The base64 text is read in chunks and goes through a decoder into the blob
/// store; a file of 100 MB with large images is read with a few hundred kilobytes of buffers plus what the store keeps in memory (and in temporary files
/// beyond its memory budget).
/// </para>
/// <para>
/// Which part an element of the root goes to is described at <see cref="FlatOdfDocument"/>. The text of the parts (everything but the binary data)
/// is held in memory and counted against <see cref="BlobStoreOptions.MaxInMemoryBytes"/> of the store: a flat file whose XML without its binary data
/// is larger than that fails with PS0511.
/// </para>
/// <para>
/// A root whose <c>office:mimetype</c> is a presentation or presentation-template type is accepted; without <c>office:mimetype</c> the file is accepted when
/// its <c>office:body</c> holds an <c>office:presentation</c> (as the format detector does); every other media type is an
/// <see cref="UnsupportedFormatException"/>, and so is a root in the OpenOffice.org 1.x namespaces (FR-ODP-032). A file without <c>office:body</c>
/// is corrupt. The reader does not interpret the document further: version handling, references and mapping are the business of the later stages.
/// </para>
/// </remarks>
internal sealed partial class FlatOdfReader
{
    /// <summary>The namespace of the <c>office:</c> elements and attributes in every ODF version.</summary>
    internal const string OfficeNamespace = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";

    private const string XlinkNamespace = "http://www.w3.org/1999/xlink";
    private const string LegacyNamespacePrefix = "http://openoffice.org/2000/";

    private static readonly SafeXmlReaderOptions s_xmlOptions = new(XmlDtdPolicy.Ignore) { ReportNonUtfEncoding = false };

    private static readonly string[] s_partNames = ["styles.xml", "content.xml", "meta.xml", "settings.xml"];
    private static readonly string[] s_rootNames = ["document-styles", "document-content", "document-meta", "document-settings"];

    private static readonly PartKind[] s_toStyles = [PartKind.Styles];
    private static readonly PartKind[] s_toContent = [PartKind.Content];
    private static readonly PartKind[] s_toMeta = [PartKind.Meta];
    private static readonly PartKind[] s_toSettings = [PartKind.Settings];
    private static readonly PartKind[] s_toStylesAndContent = [PartKind.Styles, PartKind.Content];

    private readonly BlobStore _blobs;
    private readonly OperationScope _scope;
    private readonly FlatSpoolBudget _spool;

    private FlatOdfReader(BlobStore blobs, OperationScope scope)
    {
        _blobs = blobs;
        _scope = scope;
        _spool = new FlatSpoolBudget(blobs.Options.MaxInMemoryBytes, scope);
    }

    private enum PartKind
    {
        Styles = 0,
        Content = 1,
        Meta = 2,
        Settings = 3,
    }

    /// <summary>Reads a flat OpenDocument presentation.</summary>
    /// <param name="source">The XML file, readable; it is read from its current position to its end and not closed.</param>
    /// <param name="blobs">The store that receives the decoded binary data. The caller owns it and disposes it after the document is no longer used.</param>
    /// <param name="scope">The operation scope: limits, diagnostics, cancellation.</param>
    /// <returns>The document, split into virtual parts.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="source"/> cannot be read.</exception>
    /// <exception cref="CorruptDocumentException">The XML is not well-formed, or the document has no <c>office:body</c>.</exception>
    /// <exception cref="UnsupportedFormatException">The file is not a flat OpenDocument presentation or uses the OpenOffice.org 1.x format.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit of the XML reader, the size of a decoded binary, the depth of inline subdocuments or the in-memory budget for the parts is exceeded (PS0511).</exception>
    public static FlatOdfDocument Read(Stream source, BlobStore blobs, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(blobs);
        ArgumentNullException.ThrowIfNull(scope);
        if (!source.CanRead)
        {
            throw new ArgumentException("The stream cannot be read.", nameof(source));
        }

        return new FlatOdfReader(blobs, scope).ReadDocument(source);
    }

    private FlatOdfDocument ReadDocument(Stream source)
    {
        using XmlReader xml = SafeXml.CreateReader(source, s_xmlOptions, _scope, null);
        try
        {
            if (xml.MoveToContent() != XmlNodeType.Element)
            {
                ThrowUnsupported("The file has no root element, so it is not a flat OpenDocument file.");
            }

            CheckRoot(xml);
            return SplitDocument(xml, 0);
        }
        catch (XmlException exception)
        {
            ThrowMalformed(exception);
            throw;
        }
    }

    private static PartKind[] Route(XmlReader reader)
    {
        if (reader.NamespaceURI != OfficeNamespace)
        {
            return s_toContent;
        }

        return reader.LocalName switch
        {
            "meta" => s_toMeta,
            "settings" => s_toSettings,
            "font-face-decls" or "automatic-styles" => s_toStylesAndContent,
            "styles" or "master-styles" => s_toStyles,
            _ => s_toContent,
        };
    }

    private static DiagnosticLocation? Locate(XmlReader reader)
    {
        if (reader is IXmlLineInfo info && info.HasLineInfo())
        {
            return new DiagnosticLocation(Line: info.LineNumber, Column: info.LinePosition);
        }

        return null;
    }

    private void CheckRoot(XmlReader xml)
    {
        if (xml.NamespaceURI == OfficeNamespace && xml.LocalName == "document")
        {
            return;
        }

        if (xml.NamespaceURI.StartsWith(LegacyNamespacePrefix, StringComparison.Ordinal))
        {
            ThrowUnsupported("The file uses the OpenOffice.org 1.x format, which PowerSharp does not read.");
        }

        ThrowUnsupported("The XML file is not a flat OpenDocument file: its root element is not office:document.");
    }

    // Splits the office:document element that the reader is on (the root of the file, or an inline subdocument) into virtual parts. The reader ends
    // on the last node of the element.
    private FlatOdfDocument SplitDocument(XmlReader xml, int level)
    {
        var root = FlatElementStart.Capture(xml, (OfficeNamespace, "mimetype"));
        string? mediaType = xml.GetAttribute("mimetype", OfficeNamespace);
        string? version = xml.GetAttribute("version", OfficeNamespace);
        OdfMediaKind kind = OdfFormatDetection.Classify(mediaType?.Trim());
        if (level == 0)
        {
            CheckMediaType(kind, mediaType);
        }

        using var state = new DocumentState(this, root, level);
        if (!xml.IsEmptyElement)
        {
            while (xml.Read())
            {
                if (xml.NodeType == XmlNodeType.Element)
                {
                    PartKind[] kinds = Route(xml);
                    if (xml.NamespaceURI == OfficeNamespace && xml.LocalName == "body")
                    {
                        state.EnterBody(xml.Depth);
                    }

                    CopyElement(xml, state.Targets(kinds), state);
                }
                else if (xml.NodeType == XmlNodeType.EndElement)
                {
                    break;
                }
            }
        }

        if (level == 0)
        {
            if (!state.BodySeen)
            {
                ThrowNoBody();
            }

            if (kind == OdfMediaKind.NotOdf)
            {
                // No office:mimetype: the body decides, as the format detector does.
                if (!state.SawPresentation)
                {
                    ThrowUnsupported("The flat file has no office:mimetype and its body has no office:presentation, so it is not a presentation.");
                }

                kind = OdfMediaKind.Presentation;
            }
        }

        ImmutableArray<FlatOdfPart> parts = state.Complete();
        return new FlatOdfDocument(
            level == 0 ? DocumentFormat.Fodp : null,
            kind,
            mediaType,
            version,
            parts,
            [.. state.Resources],
            [.. state.Subdocuments],
            _scope);
    }

    private void CheckMediaType(OdfMediaKind kind, string? mediaType)
    {
        if (kind is OdfMediaKind.Presentation or OdfMediaKind.PresentationTemplate || string.IsNullOrWhiteSpace(mediaType))
        {
            return;
        }

        string shown = MessageText.Sanitize(mediaType);
        string message = kind switch
        {
            OdfMediaKind.LegacyOpenOffice => "The file uses the OpenOffice.org 1.x format (media type " + shown + "), which PowerSharp does not read.",
            OdfMediaKind.OtherOdf => "The file is an OpenDocument document that is not a presentation (media type " + shown + ").",
            _ => "The file is not an OpenDocument presentation (media type " + shown + ").",
        };
        ThrowUnsupported(message);
    }

    [DoesNotReturn]
    private void ThrowUnsupported(string message)
    {
        var exception = new UnsupportedFormatException(FormatErrorCodes.Read, message);
        var diagnostic = new Diagnostic
        {
            Code = FormatErrorCodes.Read,
            Severity = DiagnosticSeverity.Error,
            Category = DiagnosticCategory.Compatibility,
            Message = message,
        };
        _scope.Diagnostics.ReportAndThrow(diagnostic, exception);
    }

    [DoesNotReturn]
    private void ThrowNoBody()
    {
        // The registry has no code made for a flat file without office:body (FR-ODP-453 names none); the code of a source that is invalid or
        // unsupported, which OdfPackage uses for the same kind of refusal, is the closest registered one.
        string message = "The flat OpenDocument file has no office:body.";
        var location = new DiagnosticLocation(PartName: "content.xml");
        var exception = new CorruptDocumentException(FormatErrorCodes.Read, message, location, null);
        var diagnostic = new Diagnostic
        {
            Code = FormatErrorCodes.Read,
            Severity = DiagnosticSeverity.Error,
            Category = DiagnosticCategory.SourceCorruption,
            Message = message,
            Location = location,
        };
        _scope.Diagnostics.ReportAndThrow(diagnostic, exception);
    }

    [DoesNotReturn]
    private void ThrowMalformed(XmlException cause)
    {
        int line = cause.LineNumber;
        int position = cause.LinePosition;
        DiagnosticLocation? location = line > 0 ? new DiagnosticLocation(Line: line, Column: position > 0 ? position : null) : null;
        string where = line > 0 ? string.Create(CultureInfo.InvariantCulture, $" (line {line}, position {position})") : string.Empty;
        string message = "The flat OpenDocument file is not well-formed XML" + where + ".";
        var diagnostic = new Diagnostic
        {
            Code = FormatErrorCodes.Read,
            Severity = DiagnosticSeverity.Error,
            Category = DiagnosticCategory.SourceCorruption,
            Message = message,
            Location = location,
        };
        _scope.Diagnostics.ReportAndThrow(diagnostic, new CorruptDocumentException(FormatErrorCodes.Read, message, location ?? new DiagnosticLocation(), cause));
    }

    private void ReportInvalidBinary(string parentLocalName, DiagnosticLocation? location)
    {
        // PS0410 (A value could not be parsed for its type) is registered in the primitives assembly, whose descriptor list is not visible from here, so
        // the diagnostic is built from the registered code, as OdfPackage does for PS0610.
        var diagnostic = new Diagnostic
        {
            Code = DiagnosticCode.Parse("PS0410", CultureInfo.InvariantCulture),
            Severity = DiagnosticSeverity.Warning,
            Category = DiagnosticCategory.SourceCorruption,
            Message = "The base64 content of office:binary-data in " + MessageText.Sanitize(parentLocalName) + " is not valid and was ignored.",
            Location = location,
        };
        _scope.Diagnostics.Report(diagnostic);
    }

    /// <summary>The state of one office:document while it is split: its part outputs, its resources and subdocuments, and what the body holds.</summary>
    private sealed class DocumentState : IDisposable
    {
        private readonly FlatOdfReader _owner;
        private readonly FlatElementStart _root;
        private readonly FlatOdfPartOutput?[] _outputs = new FlatOdfPartOutput?[4];
        private readonly Dictionary<string, BlobId> _pathIds = new(StringComparer.Ordinal);
        private readonly Dictionary<BlobId, string> _objectPaths = [];
        private int _bodyDepth = -1;
        private int _objectCount;

        public DocumentState(FlatOdfReader owner, FlatElementStart root, int level)
        {
            _owner = owner;
            _root = root;
            Level = level;
        }

        public int Level { get; }

        public bool BodySeen { get; private set; }

        public bool SawPresentation { get; private set; }

        public List<FlatOdfResource> Resources { get; } = [];

        public List<FlatOdfSubdocument> Subdocuments { get; } = [];

        public void EnterBody(int depth)
        {
            _bodyDepth = depth;
            BodySeen = true;
        }

        // Called for every element that is copied: the presentation body is the office:presentation child of office:body.
        public void Observe(XmlReader reader)
        {
            if (_bodyDepth >= 0 && reader.Depth == _bodyDepth + 1 && reader.NamespaceURI == OfficeNamespace && reader.LocalName == "presentation")
            {
                SawPresentation = true;
            }
        }

        public FlatOdfPartOutput[] Targets(PartKind[] kinds)
        {
            var targets = new FlatOdfPartOutput[kinds.Length];
            for (int i = 0; i < kinds.Length; i++)
            {
                int index = (int)kinds[i];
                targets[i] = _outputs[index] ??= new FlatOdfPartOutput(
                    s_partNames[index],
                    FlatElementStart.Create(_root.Prefix, s_rootNames[index], _root.Namespace, _root.Attributes),
                    _owner._spool);
            }

            return targets;
        }

        public ImmutableArray<FlatOdfPart> Complete()
        {
            ImmutableArray<FlatOdfPart>.Builder parts = ImmutableArray.CreateBuilder<FlatOdfPart>(_outputs.Length);
            foreach (FlatOdfPartOutput? output in _outputs)
            {
                if (output is not null)
                {
                    parts.Add(output.Complete());
                }
            }

            return parts.ToImmutable();
        }

        // Registers a decoded binary under its package path and gives the path; the same content is registered once.
        public string Register(FlatResourceKind kind, Base64BlobResult blob)
        {
            if (kind == FlatResourceKind.Object)
            {
                if (_objectPaths.TryGetValue(blob.Id, out string? known))
                {
                    return known;
                }

                string objectPath = FlatOdfResourceNames.ObjectPath(++_objectCount);
                _objectPaths[blob.Id] = objectPath;
                _pathIds[objectPath] = blob.Id;
                Resources.Add(new FlatOdfResource(objectPath, blob.Id, blob.Length));
                return objectPath;
            }

            int digits = FlatOdfResourceNames.HashDigits;
            while (true)
            {
                string path = FlatOdfResourceNames.FilePath(kind, blob.Id, blob.Prefix.Span, digits);
                if (!_pathIds.TryGetValue(path, out BlobId existing))
                {
                    _pathIds[path] = blob.Id;
                    Resources.Add(new FlatOdfResource(path, blob.Id, blob.Length));
                    return path;
                }

                if (existing == blob.Id)
                {
                    return path;
                }

                // Two contents with the same first digits: use more of the hash for the second one.
                digits = Math.Min(digits * 2, BlobId.HexLength);
            }
        }

        public string NextObjectPath()
        {
            return FlatOdfResourceNames.ObjectPath(++_objectCount);
        }

        // Releases the buffers of the outputs that were not completed, when the read fails half way.
        public void Dispose()
        {
            foreach (FlatOdfPartOutput? output in _outputs)
            {
                output?.Dispose();
            }
        }
    }
}

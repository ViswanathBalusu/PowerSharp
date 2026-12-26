// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Threading;
using System.Xml;
using PowerSharp.Formats.Odf.Crypto;
using PowerSharp.Formats.Odf.Flat;
using PowerSharp.Formats.Odf.Manifest;
using PowerSharp.Formats.Odf.Masters;
using PowerSharp.Formats.Odf.Media;
using PowerSharp.Formats.Odf.Meta;
using PowerSharp.Formats.Odf.Scripts;
using PowerSharp.Formats.Odf.Settings;
using PowerSharp.Formats.Odf.Shapes;
using PowerSharp.Formats.Odf.Signatures;
using PowerSharp.Formats.Odf.Slides;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Objects;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;
using PowerSharp.Security;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Odf;

/// <summary>
/// Loads an OpenDocument presentation (<c>.odp</c>, <c>.otp</c>, <c>.fodp</c>) into the model: opens and decrypts the package, or splits the flat file, and runs the
/// readers of the parts in the order in which they need each other (spec 23 sections 4 and 5, IR-ODP-002).
/// </summary>
/// <remarks>
/// <para>
/// The order is: <c>meta.xml</c>, whose generator decides how later parts are understood; the styles of both <c>styles.xml</c> and <c>content.xml</c>; the
/// fonts; the master pages; the slides; and the settings, which name slides and shows.
/// </para>
/// <para>
/// What has no place in the model is kept: unmapped elements with their nearest node, unmapped files as <see cref="OdfSourceDocument.Files"/>.
/// </para>
/// </remarks>
internal sealed class OdpPresentationLoader
{
    private const string ContentName = "content.xml";
    private const string StylesName = "styles.xml";
    private const string MetaName = "meta.xml";
    private const string SettingsName = "settings.xml";

    private const int MaxForeignNamespaces = 64;
    private const int MaxNamespaceLength = 256;

    private readonly LoadOptions _options;
    private readonly OperationScope _scope;
    private readonly Presentation _presentation;
    private readonly DocumentFormat _format;
    private readonly PartSource _parts;
    private readonly LoadContext _load;
    private readonly SortedSet<string> _foreign = new(StringComparer.Ordinal);
    private BlobId? _signed;
    private bool _isEncrypted;

    private OdpPresentationLoader(LoadOptions options, OperationScope scope, Presentation presentation, DocumentFormat format, PartSource parts)
    {
        _options = options;
        _scope = scope;
        _presentation = presentation;
        _format = format;
        _parts = parts;
        _load = new LoadContext(options, scope.Diagnostics);
    }

    /// <summary>Loads a presentation.</summary>
    /// <param name="stream">The file, from the current position of the stream. It stays open.</param>
    /// <param name="format">The format that detection found: <see cref="DocumentFormat.Odp"/>, <see cref="DocumentFormat.Otp"/> or <see cref="DocumentFormat.Fodp"/>.</param>
    /// <param name="options">The load options, with those of the format in <see cref="LoadOptions.Odp"/>.</param>
    /// <param name="progress">Receives the progress, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The presentation, which the caller disposes.</returns>
    /// <exception cref="CorruptDocumentException">The file is damaged.</exception>
    /// <exception cref="UnsupportedFormatException">The file is not an ODF presentation, or uses an encryption that is not supported.</exception>
    /// <exception cref="EncryptedDocumentException">The file is encrypted and no password was given.</exception>
    /// <exception cref="InvalidPasswordException">The password was rejected.</exception>
    /// <exception cref="ResourceLimitExceededException">The file exceeds a limit of the options.</exception>
    internal static Presentation Load(Stream stream, DocumentFormat format, LoadOptions options, IProgress<ProgressInfo>? progress = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var guard = RepairingDiagnosticsSink.Create(options);
        return guard.Run(() =>
        {
            using var scope = new OperationScope(options.Limits, guard.Reporter, progress, options.TimeProvider, options.Blobs.TemporaryDirectory, cancellation: cancellationToken);
            Presentation presentation = scope.Run(load => Load(stream, format, options, load));
            presentation.SetLoadDiagnostics(guard.Reporter.Complete());
            return presentation;
        });
    }

    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The presentation owns the blob store; a failure disposes both.")]
    private static Presentation Load(Stream stream, DocumentFormat format, LoadOptions options, OperationScope scope)
    {
        BlobStore? blobs = null;
        Presentation? presentation = null;
        try
        {
            blobs = new BlobStore(options.Blobs, scope.Diagnostics);
            using DocumentSource source = SourceOpener.Open(stream, options, blobs, scope);
            using OdfPackageDecryption? opened = format == DocumentFormat.Fodp ? null : OdfPackageDecryption.Open(source, options, blobs, scope);
            PartSource parts = opened is null ? ReadFlat(source, blobs, scope) : new PackageParts(opened.Package, blobs, scope);

            // The package says whether it is a template; the caller may have named the format by the extension.
            DocumentFormat actual = opened?.Package.Format ?? DocumentFormat.Fodp;
            presentation = new Presentation(new DeterministicIds(options.IdSeed ?? parts.Seed()));
            presentation.AdoptBlobStore(blobs);
            presentation.SourceFormat = actual;
            if (opened is { Password: { } password, Encryption: { } encryption })
            {
                presentation.Security.RecordLoaded(encryption, password);
            }
            else if (opened?.Encryption is not null)
            {
                // Without a password an OpenPGP key opened it. The file does not prove for whom it was encrypted, so only the fact is kept.
                presentation.Security.RecordOpenPgp();
            }

            BlobId? signed = opened?.KeepSigned(blobs, scope.Cancellation);
            if (signed is { } archive)
            {
                presentation.Security.Signatures.FileSignatures = OdfSignatureReader.CreateVerifier(blobs, archive, options);
            }

            new OdpPresentationLoader(options, scope, presentation, actual, parts) { _signed = signed, _isEncrypted = opened?.Encryption is not null }.Run();
            return presentation;
        }
        catch (Exception exception)
        {
            presentation?.Dispose();
            blobs?.Dispose();
            if (exception is PowerSharpException)
            {
                _ = OdfErrors.Tag(exception, format);
            }

            throw;
        }
    }

    private static FlatParts ReadFlat(DocumentSource source, BlobStore blobs, OperationScope scope)
    {
        using Stream file = source.OpenRead();
        return new FlatParts(FlatOdfReader.Read(file, blobs, scope), blobs, scope);
    }

    private void Run()
    {
        ProgressScope progress = _scope.Progress.BeginPhase(ProgressPhase.Reading, 1.0, 5, ProgressUnit.Parts);
        OdpLoadOptions options = _options.Odp;
        var index = new OdfStyleIndex(_scope);

        // The producer decides how angles and extensions are understood, so the metadata come before everything else.
        var meta = new OdfMetaReader(new OdfReadContext(_presentation, _scope, index, options) { Content = _parts.Content });
        Read(MetaName, reader => ReadSection(reader, "meta", meta.Read));
        ReadLabels();
        progress.Advance(1);

        OdfDocumentVersion version = Read(ContentName, reader => index.ReadPart(reader, OdfStyleSource.Content)) ?? OdfVersions.Default;
        _ = Read(StylesName, reader => index.ReadPart(reader, OdfStyleSource.Styles));
        progress.Advance(1);

        var document = new OdfReadContext(_presentation, _scope, index, options, meta.Generator) { DropsObject = () => _load.TryDrop(EmbeddedBinaryKind.OleObject) };
        _ = OdfImageReader.Attach(document, _parts.Content);
        OdfFontReader.Read(document);

        var drawing = new OdfDrawingReader(document);
        var masters = new MasterPageReader(drawing, new LayerMapper(_scope));
        _ = Read(StylesName, reader => ReadSection(reader, "master-styles", masters.ReadMasterStyles));
        masters.EnsureAny();
        new MasterRegrouper(document).Build(masters.Pages);
        progress.Advance(1);

        var pages = new PageReader(drawing, masters, new OdfLayoutSynthesis(document));
        var sections = new SectionMarkerReader(_presentation, _scope);
        if (options.UseRoundTripMarkers)
        {
            pages.ChildReader = sections.TryRead;
        }

        bool read = false;
        _ = Read(ContentName, reader => ReadContent(reader, pages, ref read));
        if (!read)
        {
            OdfErrors.ThrowCorrupt(
                _scope.Diagnostics, _format, OdfErrors.StructureCode, "The document has no office:presentation element, so it has no slides.", new DiagnosticLocation(PartName: _parts.NameOf(ContentName)));
        }

        progress.Advance(1);
        _ = Read(SettingsName, reader => ReadSection(reader, "settings", section => new OdfSettingsReader(document).Read(section, masters.Handout.SlidesPerPage)));
        progress.Advance(1);
        KeepFiles(version, meta, masters, sections.Complete() > 0);
        Finish(document, masters, progress);
    }

    // Sensitivity labels are custom properties in every format but OOXML (FR-ODP-416).
    private void ReadLabels()
    {
        if (_presentation.ExistingProperties is not { } properties)
        {
            return;
        }

        foreach (CustomProperty property in properties.Custom)
        {
            if (property.Name.StartsWith("MSIP_Label_", StringComparison.OrdinalIgnoreCase))
            {
                _ = BinaryLabelMapper.Apply(_presentation.Security, properties.Custom, _scope.Diagnostics);
                return;
            }
        }
    }

    // Everything in the document but the styles, which are read before, and the slides: the scripts, and what a producer added.
    private void ReadContent(XmlReader reader, PageReader pages, ref bool read)
    {
        bool found = false;
        OdfXmlWalk.ReadChildren(reader, child =>
        {
            if (OdfNamespaces.IsElement(child, OdfNamespace.Office, "font-face-decls") || OdfNamespaces.IsElement(child, OdfNamespace.Office, "automatic-styles"))
            {
                child.Skip();
            }
            else if (OdfNamespaces.IsElement(child, OdfNamespace.Office, "body"))
            {
                OdfXmlWalk.ReadChildren(child, content =>
                {
                    if (!found && OdfNamespaces.IsElement(content, OdfNamespace.Office, "presentation"))
                    {
                        found = true;
                        pages.ReadPresentation(content);
                    }
                    else
                    {
                        pages.Part.Capture.CaptureElement(content, _presentation.Settings, PreservedAnchor.PartLevel);
                    }
                });
            }
            else if (OdfNamespaces.IsElement(child, OdfNamespace.Office, "scripts"))
            {
                // OdfMacroPreserver keeps it.
                child.Skip();
            }
            else
            {
                pages.Part.Capture.CaptureElement(child, _presentation.Settings, PreservedAnchor.PartLevel);
            }
        });
        read = found;
    }

    // The files that no reader takes stay with the presentation, for a save as ODF; a save in another format reports them (FR-ARC-021).
    private void KeepFiles(OdfDocumentVersion version, OdfMetaReader meta, MasterPageReader masters, bool markers)
    {
        ImmutableArray<OdfKeptFile>.Builder files = ImmutableArray.CreateBuilder<OdfKeptFile>();
        ImmutableArray<(string, string)>.Builder directories = ImmutableArray.CreateBuilder<(string, string)>();
        int signatures = 0;
        OdfMacros macros = ReadMacros();
        if (_parts.Registry is { } registry)
        {
            HashSet<string> taken = _options.Odp.UseRoundTripMarkers ? PowerSharpPartsReader.Read(_presentation, registry, _scope) : [];
            markers |= taken.Count > 0;
            foreach (OdfResource resource in registry.PreservedFiles)
            {
                _scope.Cancellation.ThrowIfCancellationRequested();
                if (taken.Contains(resource.Path) || OdfMacroPreserver.IsMacroPath(resource.Path))
                {
                    continue;
                }

                if (resource.Kind == OdfResourceKind.Signature)
                {
                    signatures++;
                }
                else
                {
                    files.Add(new OdfKeptFile(resource.Path, resource.MediaType, registry.GetBlobId(resource)));
                }
            }

            foreach (ManifestEntry entry in registry.PreservedDirectories)
            {
                if (!OdfMacroPreserver.IsMacroPath(entry.FullPath))
                {
                    directories.Add((entry.FullPath, entry.MediaType));
                }
            }
        }

        foreach (OdfMasterPage page in masters.Pages)
        {
            markers |= page.MasterId is not null || page.LayoutId is not null;
        }

        _presentation.OdfSource = new OdfSourceDocument
        {
            Version = version,
            Generator = meta.Generator,
            Template = meta.Template,
            UsedMarkers = markers,
            ForeignNamespaces = [.. _foreign],
            Files = files.ToImmutable(),
            Directories = directories.ToImmutable(),
            Macros = macros,
            SignatureFiles = signatures,
            IsEncrypted = _isEncrypted,
            SignedFile = _isEncrypted || _load.DroppedCount > 0 ? null : _signed,
        };
    }

    // The macros are data: they are kept for a save as ODF and never run (FR-ODP-364).
    private OdfMacros ReadMacros()
    {
        OdfMacros macros = OdfMacros.Empty;
        _ = Read(ContentName, reader => macros = OdfMacroPreserver.Read(_parts.Registry, _presentation.Blobs, _scope, reader));
        int count = macros.Files.Length + (macros.ScriptsElement is null ? 0 : 1);
        return count > 0 && _load.TryDrop(EmbeddedBinaryKind.VbaProject, count) ? OdfMacros.Empty : macros;
    }

    private void Finish(OdfReadContext document, MasterPageReader masters, ProgressScope progress)
    {
        foreach (OdfMasterPage page in masters.Pages)
        {
            if (((SlideBase?)page.Layout ?? page.Master) is { } replacement)
            {
                document.Losses.Replace(page.Extras, replacement);
            }
        }

        int objects = 0;
        foreach (SlideBase page in _presentation.GetPages())
        {
            foreach (Shape shape in page.Shapes.Descendants())
            {
                objects += shape is OleObjectFrame { Source: EmbeddedOle } ? 1 : 0;
            }
        }

        _load.ReportDroppedBinaries();
        _load.ReportKeptBinaries(objects, 0);
        PreservedHolders.Register(_presentation);
        progress.Complete();
        _scope.Diagnostics.ThrowIfAborted();
        _presentation.SetConversionReport(document.Losses.Build(_format));
        _presentation.OdfSource = _presentation.OdfSource! with { Approximated = document.Losses.FeaturesByElement() };
        _presentation.EditDiagnostics = _options.Diagnostics.CreateReporter();
        _presentation.ChartOptions = _options.Charts;
        _presentation.ChartResources = _options.Resources;
        _presentation.Slides.Limits = _options.Limits;
        _presentation.MarkLoaded();
    }

    // What the root of a part declares beside the standards; the names come from the file, so there is a limit.
    private void AddForeignNamespaces(XmlReader reader)
    {
        for (bool more = reader.MoveToFirstAttribute(); more; more = reader.MoveToNextAttribute())
        {
            string uri = reader.Value;
            if (_foreign.Count >= MaxForeignNamespaces || reader.Prefix != "xmlns" || uri.Length is 0 or > MaxNamespaceLength || IsStandard(uri))
            {
                continue;
            }

            _ = _foreign.Add(OdfNamespaces.PrefixOf(OdfNamespaces.Identify(uri)) ?? uri);
        }

        _ = reader.MoveToElement();
    }

    private static bool IsStandard(string uri)
    {
        return uri.StartsWith("urn:oasis:names:tc:opendocument:", StringComparison.Ordinal)
            || uri.StartsWith("http://www.w3.org/", StringComparison.Ordinal)
            || uri.StartsWith("http://purl.org/dc/", StringComparison.Ordinal);
    }

    // Reads the first child of the root with the given name; the rest of the part is not looked at.
    private static void ReadSection(XmlReader reader, string localName, Action<XmlReader> read)
    {
        bool found = false;
        OdfXmlWalk.ReadChildren(reader, child =>
        {
            if (!found && OdfNamespaces.IsElement(child, OdfNamespace.Office, localName))
            {
                found = true;
                read(child);
            }
            else
            {
                child.Skip();
            }
        });
    }

    // Opens a part on its root element and reads it. Gives the version of the part, or null when there is no such part.
    private OdfDocumentVersion? Read(string name, Action<XmlReader> read)
    {
        try
        {
            using XmlReader? reader = _parts.Open(name, out OdfDocumentVersion version);
            if (reader is null)
            {
                return null;
            }

            if (reader.NodeType == XmlNodeType.Element)
            {
                AddForeignNamespaces(reader);
                read(reader);
            }

            return version;
        }
        catch (XmlException exception)
        {
            OdfErrors.ThrowMalformedXml(_scope.Diagnostics, _format, _parts.NameOf(name), exception);
            throw;
        }
    }

    /// <summary>The parts of a file, whether it is a package or one XML file.</summary>
    private abstract class PartSource
    {
        public abstract OdfDocumentContent Content { get; }

        /// <summary>Gets the files of a package; a flat file has none that a slide does not hold.</summary>
        public abstract OdfResourceRegistry? Registry { get; }

        public abstract XmlReader? Open(string name, out OdfDocumentVersion version);

        /// <summary>Gives the name of a part for messages, or <see langword="null"/> for a flat file.</summary>
        public abstract string? NameOf(string part);

        public abstract Guid Seed();
    }

    private sealed class PackageParts : PartSource
    {
        private readonly OdfPackage _package;
        private readonly OperationScope _scope;

        public PackageParts(OdfPackage package, BlobStore blobs, OperationScope scope)
        {
            _package = package;
            _scope = scope;
            Registry = OdfResourceRegistry.Create(package, blobs);
            Content = new OdfDocumentContent(package, Registry, blobs, scope);
        }

        public override OdfDocumentContent Content { get; }

        public override OdfResourceRegistry Registry { get; }

        public override XmlReader? Open(string name, out OdfDocumentVersion version)
        {
            if (_package.TryGetEntry(name, out ZipPackageEntry? entry))
            {
                return OdfXmlReaderFactory.OpenPart(_package.Zip, entry, _scope, out version);
            }

            version = OdfVersions.Default;
            return null;
        }

        public override string NameOf(string part)
        {
            return part;
        }

        public override Guid Seed()
        {
            using Stream content = _package.OpenPart(_package.Content);
            return DeterministicIds.SeedFromMainPart(content);
        }
    }

    private sealed class FlatParts(FlatOdfDocument document, BlobStore blobs, OperationScope scope) : PartSource
    {
        public override OdfDocumentContent Content { get; } = new(document, blobs, scope);

        public override OdfResourceRegistry? Registry => null;

        public override XmlReader? Open(string name, out OdfDocumentVersion version)
        {
            version = OdfVersions.Resolve(document.Version, scope);
            foreach (FlatOdfPart part in document.CoreParts)
            {
                if (string.Equals(part.Name, name, StringComparison.Ordinal))
                {
                    XmlReader reader = document.CreateXmlReader(part);
                    _ = reader.MoveToContent();
                    return reader;
                }
            }

            return null;
        }

        public override string? NameOf(string part)
        {
            return null;
        }

        public override Guid Seed()
        {
            using Stream content = document.Content!.OpenRead();
            return DeterministicIds.SeedFromMainPart(content);
        }
    }
}

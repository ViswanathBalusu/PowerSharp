// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Export.Pdf.Diagnostics;
using PowerSharp.Export.Pdf.Images;
using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Export.Pdf.Navigation;
using PowerSharp.Export.Pdf.Profiles;
using PowerSharp.Export.Pdf.Security;
using PowerSharp.Export.Pdf.Signing;
using PowerSharp.Export.Pdf.Structure;
using PowerSharp.Export.Pdf.Text;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Export.Shared;
using PowerSharp.Formats.Pptx.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Scene;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Text;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Pdf;

/// <summary>
/// One export (spec 27 section 6.2) in steps, so that the synchronous and the asynchronous entry point share it: <see cref="Begin"/>, then
/// <see cref="WriteNextPage"/> until it returns <see langword="false"/>, then <see cref="Finish"/>.
/// </summary>
internal sealed class PdfExportJob : IDisposable
{
    private readonly Presentation _presentation;
    private readonly Stream _output;
    private readonly CancellationToken _ct;
    private readonly CollectingDiagnosticsSink _collector = new();
    private readonly DiagnosticsReporter _reporter;
    private readonly IDiagnosticsSink _sink;
    private PdfExportOptions _options;
    private ExportPageSource? _scene;
    private RenderSession? _session;
    private PdfPageSource? _source;
    private PdfNavigation? _navigation;
    private PdfExportPipeline? _pipeline;
    private PdfDocumentWriter? _writer;
    private PlannerOptions _planner = PlannerOptions.Default;
    private FontProvider? _fallbackFonts;
    private PackageSpool? _unsigned;
    private ByteRangePatcher? _signed;
    private DateTimeOffset _signingTime;

    /// <summary>Initializes a new instance and validates the options.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="output">The stream that receives the file. The job does not close it.</param>
    /// <param name="options">The options.</param>
    /// <param name="ct">A token that cancels the work.</param>
    public PdfExportJob(Presentation presentation, Stream output, PdfExportOptions options, CancellationToken ct)
    {
        options.Validate();
        _presentation = presentation;
        _output = output;
        _options = options;
        _ct = ct;
        _sink = ExportSupport.Sink(_collector, options.Runtime.Diagnostics, options.Rendering.Diagnostics);
        _reporter = new DiagnosticsReporter(_sink);
    }

    /// <summary>Resolves the profile, builds the first page and starts the file. Every failure that the options cause comes before the first byte.</summary>
    public void Begin()
    {
        _ct.ThrowIfCancellationRequested();
        PdfProfile profile = PdfProfileResolver.Resolve(_options, _reporter);
        PdfCompliance compliance = profile.Compliance;
        if (PdfAProfile.NeedsStructure(compliance))
        {
            PdfUaProfile.RequireSlides(compliance, _options.Layout, _reporter);
        }

        _options = PdfProfileResolver.Apply(_options, profile);
        PdfProfileResolver.Report(profile, _reporter);
        PdfDiagnostics.ReportUnusedOptions(_options, _reporter);
        _scene = new ExportPageSource(
            _presentation,
            _options.Rendering with
            {
                Diagnostics = _sink,
                Structure = _options.Accessibility.Tagged ? StructureMode.Tagged : StructureMode.None,
                ColorGlyphs = _options.Fonts.ColorGlyphs ? _options.Rendering.ColorGlyphs : ColorGlyphMode.Never,
                MetafilesAsImages = _options.Images.MetafilesAsPng,
            },
            _options.Layout,
            _options.Runtime.Limits);
        _session = _scene.Session;
        _source = new PdfPageSource(_scene, _options, _reporter);
        int[] slides = [.. (_options.Rendering.IncludeHiddenSlides ? _options.Pages with { IncludeHidden = true } : _options.Pages).Resolve(_presentation).Select(static position => position - 1)];
        PdfMediaPolicy.Report(_presentation, slides, _reporter);
        _pipeline = new PdfExportPipeline(_source, _options, new PdfPageExtras(_presentation, _source.Pages, slides, _options), _ct);
        _navigation = new PdfNavigation(_presentation, _source.Pages, slides, _options.Navigation, _reporter);

        ResourceLimits limits = _options.Runtime.Limits ?? ResourceLimits.Server;
        _planner = new PlannerOptions { IslandDpi = _options.Images.RasterIslandDpi, Limits = limits, Diagnostics = _reporter, BackendName = "pdf" };
        if (_options.Signature is { } signature)
        {
            _signingTime = signature.SigningTime ?? _options.Runtime.Time.GetUtcNow();
            _unsigned = new PackageSpool(_presentation.Blobs);
        }

        _writer = new PdfDocumentWriter(_unsigned ?? _output, CreateSettings(limits));
        _reporter.ThrowIfAborted();
        _writer.BeginDocument(new DocumentInfo(pageCountHint: _source.Pages.Count));
        if (!_pipeline.HasPage)
        {
            throw new InvalidOperationException("The scene has fewer pages than it listed.");
        }
    }

    /// <summary>Writes the current page and builds the next one.</summary>
    /// <returns>Whether another page is to be written.</returns>
    public bool WriteNextPage()
    {
        bool more = _pipeline!.WriteNext(_writer!, _navigation!, _planner);
        _reporter.ThrowIfAborted();
        return more;
    }

    /// <summary>Ends the file.</summary>
    public void Finish()
    {
        _ct.ThrowIfCancellationRequested();
        CheckStructure();
        _pipeline!.Report(_pipeline.Written, ExportProgress.FontsPhase);
        _navigation!.Finish(_writer!);
        _writer!.FinishToken = _ct;
        _writer.EndDocument();
        _reporter.ThrowIfAborted();
        _pipeline.Report(_pipeline.Written, ExportProgress.FinishPhase);
    }

    /// <summary>Gets a value indicating whether the finished file is still to be signed and copied to the output.</summary>
    public bool NeedsSignature => _options.Signature is not null;

    /// <summary>Signs the finished file (spec 27 section 6.16).</summary>
    /// <returns>A task for the callbacks of the signer.</returns>
    public async Task SignAsync()
    {
        PdfDocumentWriter writer = _writer!;
        var signer = new PdfDocumentSigner(_options.Signature!, _signingTime, _unsigned!, _reporter);
        _signed = await signer.SignAsync(writer.Revision!, writer.SignaturePlaces, writer.SignatureFields!, _ct).ConfigureAwait(false);
    }

    /// <summary>Copies the signed file to the output.</summary>
    public void WriteSigned()
    {
        _signed!.CopyTo(_output, _ct);
        _output.Flush();
    }

    /// <summary>Copies the signed file to an output that sees only asynchronous calls.</summary>
    /// <param name="output">The output.</param>
    /// <returns>A task for the copy.</returns>
    public Task WriteSignedAsync(Stream output)
    {
        return _signed!.CopyToAsync(output, _ct);
    }

    /// <summary>Closes the job and returns its result.</summary>
    /// <returns>The result.</returns>
    public PdfExportResult Complete()
    {
        PdfDocumentWriter writer = _writer!;
        var statistics = new PdfExportStatistics(
            FontsSubset: writer.Fonts.Fonts.Count(static font => font.Embedding == PdfFontEmbedding.Subset),
            FontsFull: writer.Fonts.Fonts.Count(static font => font.Embedding == PdfFontEmbedding.Full),
            FontsOutlined: writer.Text.OutlinedFaceCount,
            FontsNotEmbedded: writer.Text.NotEmbeddedCount,
            ImagesPassedThrough: writer.Images?.Registry.PassedThroughCount ?? 0,
            ImagesFlate: (writer.Images?.Registry.FlateCount ?? 0) + (writer.Images?.Vectors.RasterCount ?? 0),
            ImagesJpeg: writer.Images?.Registry.JpegCount ?? 0,
            ImagesDownsampled: writer.Images?.DownsampledCount ?? 0,
            RasterIslands: writer.RasterIslandCount,
            RasterIslandPixels: writer.RasterIslandPixelCount,
            FormXObjects: writer.FormXObjectCount,
            LinkAnnotations: _navigation!.LinkCount,
            OutlineItems: _navigation.OutlineItemCount,
            StructureElements: writer.StructureElementCount,
            EmbeddedFiles: writer.Files.Count);
        long bytes = _signed?.Length ?? writer.BytesWritten;
        ReadOnlyMemory<byte> fileId = writer.FileId!.Value;

        int written = _pipeline!.Written;
        PdfTelemetry.Finished(bytes, statistics.FontsSubset + statistics.FontsFull);

        // The session reports its summary when it closes, which belongs to the result.
        Dispose();
        _ = _reporter.Complete();
        PdfCompliance compliance = writer.IsSettledAsPdfA4 ? _options.Compliance with { PdfA = PdfAPart.A4 } : _options.Compliance;
        return new PdfExportResult(new ExportSummary("pdf", written, bytes, _collector.Diagnostics), compliance, fileId, statistics);
    }

    public void Dispose()
    {
        _pipeline?.Dispose();
        _writer?.Dispose();
        _unsigned?.Dispose();
        _scene?.Dispose();
        _fallbackFonts?.Dispose();
    }

    // FR-PDF-305, FR-PDF-336, FR-PDF-339: a claim of tags that say what the content is, against the tree that was written.
    private void CheckStructure()
    {
        PdfCompliance compliance = _options.Compliance;
        if (!PdfAProfile.NeedsStructure(compliance) || _writer!.Structure is not { } structure)
        {
            return;
        }

        List<PdfStructureElement> elements = [.. structure.GetElements()];
        PdfUaProfile.CheckTree(elements, [.. _source!.Pages.Select(page => _presentation.Slides[page.Index].Number)], compliance.PdfUa != PdfUaPart.None, _reporter);
        ILookup<int, PdfStructureElement> pages = elements.ToLookup(static element => element.PageIndex);
        for (int page = 0; page < _source.Pages.Count; page++)
        {
            if (_source.Pages[page].Kind == ScenePageKind.Slide && !_source.Pages[page].IsBeforeLastStep)
            {
                PdfUaProfile.CheckSlide([.. pages[page]], _presentation.Slides[_source.Pages[page].Index], compliance, _reporter, _source.Pages[page].GetStepState());
            }
        }
    }

    private PdfDocumentWriterSettings CreateSettings(ResourceLimits limits)
    {
        PdfMetadataOptions metadata = _options.Metadata;
        (int major, int minor) = PdfProfileResolver.GetNumbers(_options.Compliance.Version);
        PdfEncryptionOptions? encryption = _options.Encryption;
        PdfImageOptions images = _options.Images;
        PdfCompliance compliance = _options.Compliance;
        PdfInformation information = DocumentMetadata.GetInformation(_presentation, metadata);
        if (compliance.PdfUa != PdfUaPart.None)
        {
            information = PdfUaProfile.RequireTitle(information, _presentation, compliance, _reporter);
        }

        return new PdfDocumentWriterSettings
        {
            MajorVersion = major,
            MinorVersion = minor,
            ObjectStreams = _options.Compression.ObjectStreams,
            MaxObjectsPerObjectStream = _options.Compression.MaxObjectsPerObjectStream,
            CompressContentStreams = _options.Compression.ContentStreams == PdfStreamCompression.Flate,
            CompressionLevel = _options.Compression.Level,
            Diagnostics = _reporter,
            Information = information,
            FileDate = information.ModificationDate ?? _options.Runtime.Time.GetUtcNow(),
            Xmp = metadata.WriteXmp ? new XmpMetadata { DocumentId = metadata.DocumentId, Identification = PdfAProfile.GetIdentification(compliance) } : null,
            CustomProperties = metadata.IncludeCustomProperties ? DocumentMetadata.GetCustomProperties(_presentation) : [],
            DeriveXmpIdentifiers = metadata.WriteXmp,
            DocumentIdentifier = _presentation.Properties.Core.Identifier,
            Language = DocumentMetadata.GetLanguage(_presentation, metadata),
            RequireLanguage = PdfAProfile.NeedsStructure(compliance),
            ProfileName = compliance.ToString(),
            Extension = _options.Extension,
            Encryption = encryption is null
                ? null
                : new PdfEncryptionSettings
                {
                    UserPassword = encryption.UserPassword is { } user ? new string(user.AsSpan()) : null,
                    OwnerPassword = encryption.OwnerPassword is { } owner ? new string(owner.AsSpan()) : null,
                    Algorithm = encryption.Algorithm,
                    Permissions = encryption.Permissions,
                    EncryptMetadata = encryption.EncryptMetadata,
                    Random = encryption.Random,
                },
            Signature = _options.Signature is { } signature
                ? new PdfSignatureFieldSettings
                {
                    Reason = signature.Reason,
                    Location = signature.Location,
                    ContactInfo = signature.ContactInfo,
                    SigningTime = _signingTime,
                    ReservedBytes = signature.ReservedContentsBytes,
                    HasDocumentTimestamp = signature.Level == PadesLevel.BLTA,
                }
                : null,
            IslandRenderer = new ManagedRasterBackend(
                new RasterBackendOptions { Limits = RasterLimits.From(limits), ImageMaterializer = _session!.ImageMaterializer, Diagnostics = _sink }),
            RasterIslandPixelLimit = limits.MaxRasterIslandPixels,
            InvisibleTextOverIslands = images.InvisibleTextOverIslands,
            Text = new PdfTextSettings
            {
                Fonts = _options.Fonts,
                ActualTextForRtl = _options.Accessibility.ActualTextForRtl,
                IslandDpi = _planner.EffectiveIslandDpi,
                FallbackFaces = _options.Fonts.Restricted == RestrictedFontHandling.Raster ? GetFallbackFaces() : [],
            },
            ImageMaterializer = _session.ImageMaterializer,
            ImageResolution = images.SufficientResolution,
            ImageSettings = new PdfImageSettings
            {
                Compression = images.Compression,
                JpegQuality = images.JpegQuality,
                PassThroughJpeg = images.PassThroughJpeg,
                TransparentColor = images.TransparentColor,
                MaxPixels = Math.Min(limits.MaxImagePixels, limits.MaxRenderPixels),
                MaxSide = limits.MaxImageDimension,
                Files = _session.FindBlob,
            },
            MetafileRasterDpi = images.MetafilesAsPng ? images.MetafileRasterDpi : null,
            Tagged = _options.Accessibility.Tagged,
            MathMLForFormulas = _options.Accessibility.MathMLForFormulas,
            LayoutAttributes = _options.Accessibility.LayoutAttributes,
            DisplayDocTitle = _options.Navigation.DisplayDocTitle,
            PageMode = _options.Navigation.PageMode switch
            {
                PdfPageMode.UseNone => CatalogPageMode.UseNone,
                PdfPageMode.FullScreen => CatalogPageMode.FullScreen,
                _ => CatalogPageMode.Unspecified,
            },
        };
    }

    // The faces for the text of fonts that may not be embedded: the default fonts of the options, then the provider's choice for common families.
    private List<IFontFaceRef> GetFallbackFaces()
    {
        FontOptions options = _options.Rendering.Fonts;
        if (options != FontOptions.Default)
        {
            _fallbackFonts = FontProvider.Create(options, _sink);
        }

        IFontProvider provider = _fallbackFonts ?? PowerSharpTextDefaults.FontProvider;
        var faces = new List<IFontFaceRef>();
        foreach (string family in (ReadOnlySpan<string>)["Arial", "Segoe UI", "Liberation Sans", "Noto Sans"])
        {
            if (provider.Resolve(new FontRequest(family)).Face is { } face && !faces.Contains(face))
            {
                faces.Add(face);
            }
        }

        return faces;
    }
}

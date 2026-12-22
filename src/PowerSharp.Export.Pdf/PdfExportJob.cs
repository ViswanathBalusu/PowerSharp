// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using PowerSharp.Export.Pdf.Diagnostics;
using PowerSharp.Export.Pdf.Images;
using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Export.Pdf.Navigation;
using PowerSharp.Export.Pdf.Profiles;
using PowerSharp.Export.Pdf.Security;
using PowerSharp.Export.Pdf.Structure;
using PowerSharp.Export.Pdf.Text;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Export.Shared;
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
    private IEnumerator<PdfSourcePage>? _pages;
    private PdfDocumentWriter? _writer;
    private PlannerOptions _planner = PlannerOptions.Default;
    private FontProvider? _fallbackFonts;
    private int _written;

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
        PdfAProfile.RequireSupported(compliance, _reporter);
        if (PdfAProfile.NeedsStructure(compliance))
        {
            PdfUaProfile.RequireSlides(compliance, _options.Layout, _reporter);
        }

        _options = PdfProfileResolver.Apply(_options, profile);
        PdfProfileResolver.Report(profile, _reporter);
        PdfDiagnostics.ReportPendingOptions(_options, _reporter);
        _scene = new ExportPageSource(
            _presentation,
            _options.Rendering with
            {
                Diagnostics = _sink,
                Structure = _options.Accessibility.Tagged ? StructureMode.Tagged : StructureMode.None,
                ColorGlyphs = _options.Fonts.ColorGlyphs ? _options.Rendering.ColorGlyphs : ColorGlyphMode.Never,
                MetafilesAsImages = _options.Images.MetafilesAsPng,
            },
            _options.Layout);
        _session = _scene.Session;
        _source = new PdfPageSource(_scene, _options, _reporter);
        _pages = _source.Build(_ct).GetEnumerator();
        bool hasPage = MoveNext();
        int[] slides = [.. (_options.Rendering.IncludeHiddenSlides ? _options.Pages with { IncludeHidden = true } : _options.Pages).Resolve(_presentation).Select(static position => position - 1)];
        _navigation = new PdfNavigation(_presentation, _source.Pages, slides, _options.Navigation, _reporter);

        ResourceLimits limits = _options.Runtime.Limits ?? ResourceLimits.Server;
        _planner = new PlannerOptions { IslandDpi = _options.Images.RasterIslandDpi, Limits = limits, Diagnostics = _reporter, BackendName = "pdf" };
        _writer = new PdfDocumentWriter(_output, CreateSettings(limits));
        _reporter.ThrowIfAborted();
        _writer.BeginDocument(new DocumentInfo(pageCountHint: _source.Pages.Count));
        if (!hasPage)
        {
            throw new InvalidOperationException("The scene has fewer pages than it listed.");
        }
    }

    /// <summary>Writes the current page and builds the next one.</summary>
    /// <returns>Whether another page is to be written.</returns>
    public bool WriteNextPage()
    {
        _ct.ThrowIfCancellationRequested();
        PdfSourcePage page = _pages!.Current;
        // The resolution is per inch of the page, which has UserUnit points to the unit.
        PlannerOptions planner = page.UserUnit == 1 ? _planner : _planner with { IslandDpi = (float)(_planner.EffectiveIslandDpi * page.UserUnit) };
        DisplayList list = _writer!.PrepareForProfile(page.DisplayList, planner.EffectiveIslandDpi, planner.Limits, _ct);
        DisplayList planned = FallbackRewriter.Rewrite(FallbackPlanner.Plan(list, _writer.Capabilities), planner);
        _writer.NextPageLinks = _navigation!.GetLinks(_writer, page, _written);
        _writer.RenderScaledPage(planned, page.UserUnit, _ct);
        _written++;
        Report(_written, ExportProgress.WritePhase);
        _reporter.ThrowIfAborted();
        return MoveNext();
    }

    /// <summary>Ends the file.</summary>
    public void Finish()
    {
        _ct.ThrowIfCancellationRequested();
        CheckStructure();
        Report(_written, ExportProgress.FontsPhase);
        _navigation!.Finish(_writer!);
        _writer!.FinishToken = _ct;
        _writer.EndDocument();
        _reporter.ThrowIfAborted();
        Report(_written, ExportProgress.FinishPhase);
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
        long bytes = writer.BytesWritten;
        ReadOnlyMemory<byte> fileId = writer.FileId!.Value;

        // The session reports its summary when it closes, which belongs to the result.
        Dispose();
        _ = _reporter.Complete();
        return new PdfExportResult(new ExportSummary("pdf", _written, bytes, _collector.Diagnostics), _options.Compliance, fileId, statistics);
    }

    public void Dispose()
    {
        _pages?.Dispose();
        _writer?.Dispose();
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
            PdfUaProfile.CheckSlide([.. pages[page]], _presentation.Slides[_source.Pages[page].Index], compliance, _reporter);
        }
    }

    private bool MoveNext()
    {
        if (!_pages!.MoveNext())
        {
            return false;
        }

        Report(_written + 1, ExportProgress.ScenePhase);
        return true;
    }

    private void Report(int pagesDone, string phase)
    {
        _options.Runtime.Progress?.Report(new ExportProgress(pagesDone, _source!.Pages.Count, phase));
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

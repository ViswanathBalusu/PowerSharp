// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Importing;
using PowerSharp.AgentInterface.Operations.Slides;
using PowerSharp.Formats;
using PowerSharp.Graphics.Backends;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.FileStructure;
using PowerSharp.Import.Pdf.Security;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Resources;

namespace PowerSharp.Import.Pdf.Operations;

/// <summary>
/// Imports pages of a PDF file as slides (<c>importPdfPages</c>, spec 31 section 12.3, FR-IMP-471); the same as
/// <see cref="PdfImporter.ImportPages(Presentation, ReadOnlyMemory{byte}, PdfImportOptions?, System.Threading.CancellationToken)"/>.
/// </summary>
public sealed record ImportPdfPagesOperation() : DeckOperation("importPdfPages")
{
    /// <summary>Gets where the file comes from.</summary>
    public required ImportSourceJson Source { get; init; }

    /// <summary>Gets the pages as <see cref="PageSelection.Parse"/> reads them, or <c>all</c> or <see langword="null"/> for every page.</summary>
    public string? Pages { get; init; }

    /// <summary>Gets what the pages become.</summary>
    [JsonConverter(typeof(PdfImportModeConverter))]
    public PdfImportMode Mode { get; init; }

    /// <summary>Gets the index of the first new slide, or <see langword="null"/> to append.</summary>
    public int? Position { get; init; }

    /// <summary>Gets the layout of the new slides, or <see langword="null"/> for a blank one.</summary>
    public LayoutSelectorJson? Layout { get; init; }

    /// <summary>Gets how a page is fitted into the slide.</summary>
    [JsonConverter(typeof(PageFitConverter))]
    public PageFit Fit { get; init; }

    /// <summary>Gets whether the slides of the presentation get the size of the first page, or <see langword="null"/> for this when it has no slides.</summary>
    public bool? ResizeSlides { get; init; }

    /// <summary>Gets what one text box holds, or <see langword="null"/> for blocks.</summary>
    [JsonConverter(typeof(TextGroupingConverter))]
    public TextGrouping? TextGrouping { get; init; }

    /// <summary>Gets what text becomes in the editable mode.</summary>
    [JsonConverter(typeof(PdfTextModeConverter))]
    public PdfTextMode TextMode { get; init; }

    /// <summary>Gets whether text in a grid of lines becomes a table.</summary>
    public bool DetectTables { get; init; }

    /// <summary>Gets whether the title and the text of a page go into the placeholders of <see cref="Layout"/>.</summary>
    public bool SemanticPlaceholders { get; init; }

    /// <summary>Gets whether tags record the source on the new slides and shapes, or <see langword="null"/> for yes.</summary>
    public bool? RecordProvenance { get; init; }
}

/// <summary>Reads and writes <see cref="PdfImportMode"/> as <c>editable</c>, <c>picture</c>, <c>pictureWithText</c> and <c>auto</c>.</summary>
internal sealed class PdfImportModeConverter() : TokenConverter<PdfImportMode>("editable", "picture", "pictureWithText", "auto");

/// <summary>Reads and writes <see cref="PageFit"/> as <c>contain</c>, <c>cover</c>, <c>stretch</c> and <c>none</c>.</summary>
internal sealed class PageFitConverter() : TokenConverter<PageFit>("contain", "cover", "stretch", "none");

/// <summary>Reads and writes <see cref="TextGrouping"/> as <c>lines</c>, <c>paragraphs</c> and <c>blocks</c>.</summary>
internal sealed class TextGroupingConverter() : TokenConverter<TextGrouping>("lines", "paragraphs", "blocks");

/// <summary>Reads and writes <see cref="PdfTextMode"/> as <c>editable</c>, <c>outlines</c> and <c>hybrid</c>.</summary>
internal sealed class PdfTextModeConverter() : TokenConverter<PdfTextMode>("editable", "outlines", "hybrid");

/// <summary>Validates and applies <see cref="ImportPdfPagesOperation"/>.</summary>
internal static class ImportPdfPagesOperations
{
    /// <summary>The most pages of one operation (PSA3110).</summary>
    internal const int MaxPages = 200;

    private const string AllPages = "all";

    /// <summary>Checks the operation: first its members, then the file.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    /// <param name="rasterizer">What draws pages in this host, or <see langword="null"/>.</param>
    public static void Validate(ImportPdfPagesOperation operation, ValidationContext context, Func<BlobStore, IRasterIslandRenderer>? rasterizer)
    {
        if (rasterizer is null && operation.Mode is PdfImportMode.Picture or PdfImportMode.PictureWithText)
        {
            ImportOperationErrors.Report(context, ImportOperationErrors.ModeUnavailable, "/mode", "The host cannot draw pages.", ["editable", "auto"], operation.Mode == PdfImportMode.Picture ? "picture" : "pictureWithText");
        }

        bool hasPages = TryParse(operation.Pages, out PageSelection? pages);
        if (!hasPages)
        {
            ImportOperationErrors.Report(context, ImportOperationErrors.PageSelectionInvalid, "/pages", "It is no list of pages and ranges.", [AllPages, "1-3,5,9-"], operation.Pages);
        }

        int count = context.Presentation.Slides.Count;
        if (operation.Position is { } position && (position < 0 || position > count))
        {
            string range = string.Create(CultureInfo.InvariantCulture, $"0 to {count}");
            string detail = string.Create(CultureInfo.InvariantCulture, $"The presentation has {count} slides.");
            context.Report(PsaCodes.ValueOutOfRange, "/position", PsaCodes.Format(PsaCodes.ValueOutOfRange, detail), null, [range], position.ToString(CultureInfo.InvariantCulture), "Give an integer from " + range + ".");
        }

        if (operation.Layout is { } selector)
        {
            _ = LayoutSelection.TryResolve(selector, context, "/layout", null, null, [], out _);
        }
        else if (context.Presentation.Masters.Count == 0)
        {
            ImportOperationErrors.Report(context, ImportOperationErrors.LayoutUnsuitable, "/layout", "The presentation has no slide master.");
        }

        if (hasPages && ImportSourceResolver.TryResolve(context, operation.Source, "/source", ResourceKind.Document, out ResolvedImportSource? resolved))
        {
            CheckFile(context, resolved, operation, pages!);
        }
    }

    /// <summary>Applies the operation.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    /// <param name="rasterizer">What draws pages in this host, or <see langword="null"/>.</param>
    public static void Apply(ImportPdfPagesOperation operation, ApplyContext context, Func<BlobStore, IRasterIslandRenderer>? rasterizer)
    {
        _ = TryParse(operation.Pages, out PageSelection? pages);
        var options = new PdfImportOptions
        {
            Pages = pages!,
            Mode = operation.Mode,
            InsertAt = operation.Position,
            Layout = operation.Layout is { } selector ? LayoutSelection.Resolve(selector, context, null, null, []) : null,
            Fit = operation.Fit,
            ResizeSlides = operation.ResizeSlides,
            TextGrouping = operation.TextGrouping ?? TextGrouping.Blocks,
            TextMode = operation.TextMode,
            DetectTables = operation.DetectTables,
            SemanticPlaceholders = operation.SemanticPlaceholders,
            RecordProvenance = operation.RecordProvenance ?? true,
            Rasterizer = rasterizer,
            Limits = PdfImportLimits.Default with { MaxPages = MaxPages },
        };
        PdfImportResult result = new PdfImportRun(context.Presentation, options, context.Scope).Import(ReadBlob(context.Presentation, ImportSourceResolver.Take(operation.Source).Blob));
        foreach (Slide slide in result.Slides)
        {
            context.ReportCreated(ElementRef.Of(slide));
        }

        context.ReportData(JsonElement.Parse(result.Report.ToJson()));
    }

    private static bool TryParse(string? text, [NotNullWhen(true)] out PageSelection? pages)
    {
        try
        {
            pages = text is null or AllPages ? PageSelection.All : PageSelection.Parse(text);
            return true;
        }
        catch (ArgumentException)
        {
            pages = null;
            return false;
        }
    }

    // What the import refuses before it makes a slide. Its diagnostics are left out: the import itself reports them.
    private static void CheckFile(ValidationContext context, ResolvedImportSource source, ImportPdfPagesOperation operation, PageSelection pages)
    {
        PdfImportLimits limits = PdfImportLimits.Default with { MaxPages = MaxPages };
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Callback(static _ => DiagnosticAction.Continue)), cancellation: context.Scope.Cancellation);
        var guard = new LimitGuard(scope);
        int count = 0;
        try
        {
            using var document = new PdfDocument(DocumentOpener.Open(ReadBlob(context.Presentation, source.Blob), null, scope.Diagnostics, guard, limits));
            if (IsDenied(document.Open.Security, operation.Mode, scope.Diagnostics))
            {
                ImportOperationErrors.Report(context, ImportOperationErrors.PermissionDenied, "/mode");
                return;
            }

            count = document.Pages.Pages.Count;
            _ = pages.Resolve(count, guard, limits[PdfLimitKind.MaxPages]);
        }
        catch (EncryptedDocumentException)
        {
            ImportOperationErrors.Report(context, ImportOperationErrors.SourceEncrypted, "/source", "The file needs a password.");
        }
        catch (ResourceLimitExceededException exception)
        {
            bool isPages = exception.LimitId.Name.EndsWith(nameof(PdfImportLimits.MaxPages), StringComparison.Ordinal);
            ImportOperationErrors.Report(
                context, ImportOperationErrors.InputTooLarge, isPages ? "/pages" : "/source", isPages ? "It selects more than 200 pages." : exception.Message, isPages ? ["at most 200 pages"] : null);
        }
        catch (PowerSharpException)
        {
            ImportOperationErrors.Report(context, ImportOperationErrors.SourceInvalid, "/source", "It is no PDF file that can be read.", ["a PDF file"]);
        }
        catch (ArgumentException)
        {
            string number = count.ToString(CultureInfo.InvariantCulture);
            ImportOperationErrors.Report(context, ImportOperationErrors.PageSelectionInvalid, "/pages", "The file has " + number + " pages.", ["pages from 1 to " + number], operation.Pages);
        }
    }

    private static bool IsDenied(PdfSecurity? security, PdfImportMode mode, DiagnosticsReporter reporter)
    {
        return PermissionGate.Check(security, mode, PdfPermissionPolicy.Ignore, reporter).Count > 0;
    }

    private static byte[] ReadBlob(Presentation presentation, BlobId blob)
    {
        using Stream stream = presentation.Blobs.Get(blob).OpenRead();
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }
}

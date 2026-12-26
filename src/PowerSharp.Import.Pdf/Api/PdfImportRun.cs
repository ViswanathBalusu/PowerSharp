// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using PowerSharp.AgentInterface.Lint.Rules;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Annotations;
using PowerSharp.Import.Pdf.Conversion;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.FileStructure;
using PowerSharp.Import.Pdf.Security;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;
using PowerSharp.Shapes;
using PowerSharp.Text;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Import.Pdf;

/// <summary>Imports the pages of one file (spec 31 section 3.4). Everything that can be refused is refused before the presentation changes.</summary>
/// <param name="target">The presentation.</param>
/// <param name="options">The options, which are valid.</param>
/// <param name="scope">The operation.</param>
internal sealed class PdfImportRun(Presentation target, PdfImportOptions options, OperationScope scope)
{
    private readonly PdfReportBuilder _report = new();

    /// <summary>Gets the guard of the import, which also checks the size of the file while it is read.</summary>
    public LimitGuard Guard { get; } = new(scope) { Aggregator = new ImportDiagnosticAggregator(scope.Diagnostics, "document") };

    /// <summary>Gets the limits of the import.</summary>
    public PdfImportLimits Limits => options.Limits;

    /// <summary>Imports a file.</summary>
    /// <param name="pdf">The file.</param>
    /// <returns>The slides and the report.</returns>
    public PdfImportResult Import(ReadOnlyMemory<byte> pdf)
    {
        ImportDiagnosticAggregator whole = Guard.Aggregator!;
        _ = Guard.Check(options.Limits[PdfLimitKind.MaxFileBytes], pdf.Length);
        using var document = new PdfDocument(DocumentOpener.Open(pdf, options.Password, scope.Diagnostics, Guard, options.Limits));
        IReadOnlyList<string> overridden = PermissionGate.Check(document.Open.Security, options.Mode, options.Permissions, scope.Diagnostics);
        IReadOnlyList<int> selected = options.Pages.Resolve(document.Pages.Pages.Count, Guard, options.Limits[PdfLimitKind.MaxPages]);
        return ImportTransaction.Run(target, _ =>
        {
            (IReadOnlyList<Slide> slides, IReadOnlyList<FontSubstitution> fonts) = AddSlides(document, selected, pdf);
            Guard.Aggregator = null;
            _report.Add(whole);
            return new PdfImportResult(slides, _report.Build(fonts, overridden));
        });
    }

    private static string GetVersion()
    {
        string? version = typeof(PdfImporter).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        return version?.Split('+')[0] is { Length: > 0 } text ? text : "0.0.0";
    }

    // A text of a PDF file can have characters that XML cannot.
    internal static string? Clean(string? text)
    {
        if (text is null)
        {
            return null;
        }

        var clean = new StringBuilder(text.Length);
        foreach (Rune rune in text.EnumerateRunes())
        {
            if (!rune.IsBmp || XmlConvert.IsXmlChar((char)rune.Value))
            {
                _ = clean.Append(rune);
            }
        }

        return clean.Length > 0 ? clean.ToString() : null;
    }

    private (IReadOnlyList<Slide> Slides, IReadOnlyList<FontSubstitution> Fonts) AddSlides(PdfDocument document, IReadOnlyList<int> selected, ReadOnlyMemory<byte> pdf)
    {
        IReadOnlyList<PdfPage> pages = document.Pages.Pages;
        ImportDiagnosticAggregator? whole = Guard.Aggregator;
        bool isEmpty = target.Slides.Count == 0;
        if (isEmpty && options.ImportDocumentInfo)
        {
            SetInfo(DocumentInfo.Read(document));
        }

        new Actions(document.Store).IgnoreDocument(document.Open.Catalog);
        if (selected.Count == 0)
        {
            return ([], []);
        }

        if (options.ResizeSlides ?? isEmpty)
        {
            // What is wrong with the box is reported with the page.
            Guard.Aggregator = null;
            target.SetSlideSize(PageSlideFactory.GetSize(PageGeometry.Read(pages[selected[0]], document.Store, options.PageBox)));
            Guard.Aggregator = whole;
        }

        // The slides are there first, so that links find those of later pages. A link to a page that is selected twice goes to its first slide.
        IReadOnlyList<Slide> slides = PageSlideFactory.Add(target, options, selected.Count);
        Dictionary<int, Slide> slideOfPage = [];
        for (int i = 0; i < slides.Count; i++)
        {
            _ = slideOfPage.TryAdd(selected[i], slides[i]);
        }

        string? hash = options.RecordProvenance ? Convert.ToHexStringLower(SHA256.HashData(pdf.Span)) : null;
        using FontProvider? own = options.Fonts == FontOptions.Default ? null : FontProvider.Create(options.Fonts);
        using var converter = new PageConverter(target, document, options, own ?? PowerSharpTextDefaults.FontProvider, slideOfPage.GetValueOrDefault);
        using ProgressScope progress = scope.Progress.BeginPhase(ProgressPhase.Importing, 1, slides.Count, ProgressUnit.Pages);
        for (int i = 0; i < slides.Count; i++)
        {
            Guard.ThrowIfCancellationRequested();
            Slide slide = slides[i];
            Shape[] before = [.. slide.Shapes.Shapes];
            Guard.Aggregator = new ImportDiagnosticAggregator(scope.Diagnostics, PdfReportBuilder.GetUnit(selected[i]));
            ChosenMode mode = converter.Convert(pages[selected[i]], slide);

            // Placeholders that got text were replaced.
            int existing = slide.Shapes.Shapes.TakeWhile(shape => before.Contains(shape)).Count();
            if (hash is not null)
            {
                Record(slide, existing, new ImportProvenance(ImportSourceKind.Pdf, hash, GetVersion(), selected[i] + 1));
            }

            _report.AddPage(slide, existing, mode, Guard.Aggregator);
            progress.Advance(1, Guard.Aggregator.Unit, target.Slides.IndexOf(slide));
        }

        if (options.OutlinesToSections)
        {
            Guard.Aggregator = whole;
            OutlineSections.Add(target, slides, OutlineSections.Read(document), slideOfPage.GetValueOrDefault);
        }

        if (hash is not null && converter.Substitutions.Count > 0)
        {
            RecordFonts(slides, converter.Substitutions);
        }

        progress.Complete();
        return (slides, converter.Substitutions);
    }

    private void SetInfo(PdfDocumentInfo info)
    {
        CoreProperties core = target.Properties.Core;
        core.Title = Clean(info.Title) ?? core.Title;
        core.Creator = Clean(info.Author) ?? core.Creator;
        core.Subject = Clean(info.Subject) ?? core.Subject;
        core.Keywords = Clean(info.Keywords) ?? core.Keywords;
        core.Created = info.Created ?? core.Created;
        core.Modified = info.Modified ?? core.Modified;
    }

    // Which families stand for others is known only when all pages are converted. A slide names those that its text has.
    private static void RecordFonts(IReadOnlyList<Slide> slides, IReadOnlyList<FontSubstitution> substitutions)
    {
        HashSet<string> families = [.. substitutions.Select(static substitution => substitution.UsedFamily)];
        foreach (Slide slide in slides)
        {
            string[] used =
            [
                .. PdfReportBuilder.ListAll(slide.Shapes.Shapes)
                    .SelectMany(ContentRules.Bodies)
                    .SelectMany(static body => body.Paragraphs).SelectMany(static paragraph => paragraph.Runs)
                    .Select(static run => run.Properties.Latin?.Typeface)
                    .OfType<string>().Where(families.Contains).Distinct().Order(StringComparer.Ordinal),
            ];
            if (used.Length > 0)
            {
                ProvenanceTags.WriteSubstitutedFonts(slide.CustomData, used);
            }
        }
    }

    private static void Record(Slide slide, int existing, ImportProvenance provenance)
    {
        _ = ProvenanceTags.Write(slide.CustomData, provenance, true);
        foreach (Shape shape in PdfReportBuilder.ListAll(slide.Shapes.Shapes.Skip(existing)))
        {
            _ = ProvenanceTags.Write(shape.CustomData, provenance, true);
        }
    }
}

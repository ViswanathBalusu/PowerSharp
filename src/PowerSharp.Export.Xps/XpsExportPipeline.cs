// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Xml;
using PowerSharp.Export.Shared;
using PowerSharp.Export.Xps.Writer;
using PowerSharp.Graphics;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;
using PowerSharp.Rendering.Scene;

namespace PowerSharp.Export.Xps;

// The export of spec 28 section 6.2: pages in order, each written as soon as its display list is built and then released; the parts that depend
// on every page follow the last one.
internal static class XpsExportPipeline
{
    private const string DictionaryName = "shared";

    public static XpsExportResult Export(
        Presentation presentation,
        Stream output,
        XpsExportOptions options,
        XpsVariant variant,
        bool extensionMismatch,
        CancellationToken ct)
    {
        options.Validate();
        ct.ThrowIfCancellationRequested();
        ExportSupport.ThrowIfLayoutNotDrawn(options.Layout);
        var collector = new CollectingDiagnosticsSink();
        IDiagnosticsSink sink = ExportSupport.Sink(collector, options.Runtime.Diagnostics, options.Rendering.Diagnostics);
        var reporter = new DiagnosticsReporter(sink);
        RenderOptions rendering = options.Rendering with { PageLayout = options.Layout, Diagnostics = sink };
        using var session = RenderSession.Create(presentation, rendering);
        IReadOnlyList<PageRef> pages = ExportSupport.GetPages(session, presentation, options.Pages, options.Rendering.IncludeHiddenSlides);
        if (pages.Count == 0)
        {
            XpsDiagnostics.ThrowNoPages(reporter);
        }

        if (extensionMismatch)
        {
            XpsDiagnostics.ReportExtensionMismatch(reporter);
        }

        if (options.DocumentOutline)
        {
            XpsDiagnostics.ReportNotWritten(reporter, nameof(XpsExportOptions.DocumentOutline));
        }

        if (options.Thumbnail is not null)
        {
            XpsDiagnostics.ReportNotWritten(reporter, nameof(XpsExportOptions.Thumbnail));
        }

        using var scope = new OperationScope(
            options.Runtime.Limits ?? ResourceLimits.Server,
            reporter,
            timeProvider: options.Runtime.Time,
            cancellation: ct);
        var names = new XpsPartNames();
        using XpsSharedContent? shared = options.ReuseSharedContent
            ? new XpsSharedContent(variant, names.ResourceDictionary(DictionaryName))
            : null;
        int degree = options.Runtime.MaxDegreeOfParallelism;

        // Shared content needs the number of uses of every sub-list before the first page is written.
        var framed = new List<DisplayList>();
        if (shared is not null)
        {
            foreach (ScenePage page in ExportSupport.BuildPages(session, pages, degree, ct))
            {
                DisplayList list = Frame(page.DisplayList, options, reporter);
                shared.CountUses(list);
                framed.Add(list);
            }
        }

        var counted = new CountingStream(output);
        DocumentPropertiesSnapshot properties = Read(presentation);
        using var package = new XpsPackageWriter(counted, variant, scope, options.ZipCompression, properties.Core.Modified?.UtcDateTime);
        var infos = new List<XpsPageInfo>(pages.Count);
        bool referencesDictionary = false;
        foreach (DisplayList list in Lists())
        {
            ct.ThrowIfCancellationRequested();
            bool usesShared = shared is not null && shared.UsesSharedContent(list);
            referencesDictionary |= usesShared;
            WritePage(package, infos.Count + 1, variant, list, properties.Language, usesShared ? shared : null, ct);
            infos.Add(new XpsPageInfo(list.PageSize.Width, list.PageSize.Height));
            options.Runtime.Progress?.Report(new ExportProgress(infos.Count, pages.Count, ExportProgress.WritePhase));
        }

        if (referencesDictionary)
        {
            using Stream entry = package.BeginDictionary(shared!.PartName);
            if (shared.HasPart)
            {
                shared.WriteTo(entry);
            }
            else
            {
                WriteEmptyDictionary(variant, entry);
            }
        }

        using (Stream entry = package.BeginFixedDocument())
        {
            FixedDocumentWriter.WriteDocument(variant, infos, entry);
        }

        using (Stream entry = package.BeginFixedDocumentSequence())
        {
            FixedDocumentWriter.WriteSequence(variant, entry);
        }

        if (options.CoreProperties && CorePropertiesWriter.HasValues(properties.Core))
        {
            using Stream entry = package.BeginCoreProperties();
            CorePropertiesWriter.Write(properties.Core, entry);
        }

        ct.ThrowIfCancellationRequested();
        package.WritePackageRelationships();
        package.WriteContentTypes();
        package.Finish();
        scope.Complete();
        _ = reporter.Complete();
        var summary = new ExportSummary("xps", infos.Count, counted.Written, collector.Diagnostics);
        var statistics = new XpsExportStatistics(0, 0, 0, 0, 0, 0, 0, 0, referencesDictionary ? 1 : 0);
        return new XpsExportResult(summary, variant, statistics);

        // The display lists of the pages in order: those kept for counting, else built as they are written.
        IEnumerable<DisplayList> Lists()
        {
            if (shared is not null)
            {
                for (int i = 0; i < framed.Count; i++)
                {
                    DisplayList kept = framed[i];
                    framed[i] = null!;
                    yield return kept;
                }

                yield break;
            }

            foreach (ScenePage page in ExportSupport.BuildPages(session, pages, degree, ct))
            {
                yield return Frame(page.DisplayList, options, reporter);
            }
        }
    }

    private static DisplayList Frame(DisplayList page, XpsExportOptions options, DiagnosticsReporter reporter)
    {
        return options.SlideFrame is { } style ? SlideFrameDecorator.AddFrame(page, style, reporter, options.Runtime.Limits) : page;
    }

    private static void WritePage(
        XpsPackageWriter package,
        int number,
        XpsVariant variant,
        DisplayList list,
        string? language,
        XpsSharedContent? shared,
        CancellationToken ct)
    {
        using (Stream entry = package.BeginPage(number))
        {
            var brushes = XpsPageBrushResources.Scan(list, variant);
            using var page = FixedPageWriter.Begin(
                variant,
                list.PageSize.Width,
                list.PageSize.Height,
                language,
                rootName: null,
                entry,
                (xml, ns) => _ = brushes.Write(xml, ns, list, remoteSource: shared?.PartName));
            new XpsPageEmitter(page, resources: brushes, shared: shared).EmitPage(list, ct);
            page.Complete();
        }

        if (shared is not null)
        {
            _ = package.WritePageRelationships(number, [shared.PartName]);
        }
    }

    private static void WriteEmptyDictionary(XpsVariant variant, Stream output)
    {
        using XmlWriter xml = SafeXml.CreateWriter(output, SafeXmlWriterOptions.Default);
        XpsResourceDictionaryWriter.StartDictionary(xml, variant, XpsRelationships.TypeBase(variant), source: null);
        xml.WriteEndElement();
        xml.Flush();
    }

    private static DocumentPropertiesSnapshot Read(Presentation presentation)
    {
        CoreProperties core = presentation.Properties.Core;
        string? language = core.Language;
        try
        {
            _ = FixedPageWriter.NormalizeLanguage(language);
        }
        catch (ArgumentException)
        {
            // A document may hold any text as its language; a page takes only a language tag.
            language = null;
        }

        var properties = new XpsDocumentProperties
        {
            Title = core.Title,
            Author = core.Creator,
            Subject = core.Subject,
            Keywords = core.Keywords,
            Comments = core.Description,
            Category = core.Category,
            Language = core.Language,
            Created = core.Created,
            Modified = core.Modified,
        };
        return new DocumentPropertiesSnapshot(properties, language);
    }

    private readonly record struct DocumentPropertiesSnapshot(XpsDocumentProperties Core, string? Language);
}

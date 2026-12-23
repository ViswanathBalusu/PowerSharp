// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp;

public sealed partial class Presentation
{
    // Autofit at save (spec 12 FR-LYT-265 and section 6.13.4), in every save entry point: after the encryption guard, so that a refused save changes
    // nothing, and before the writer, so that the values are in the bytes that are written and signed. Without the service the values are kept, and
    // PS1110 says that some are stale.
    private void FitText(SaveOptions options, CancellationToken cancellationToken)
    {
        FitShapes(options, cancellationToken);
        FitTables(options, cancellationToken);
    }

    // Row heights and frame extents at save (spec 13 FR-TBL-133). Without the service the declared values are kept, and PS1306 says so once per save.
    private void FitTables(SaveOptions options, CancellationToken cancellationToken)
    {
        if (options.Layout.TableFit is { } service)
        {
            _ = service.Apply(this, options.Layout.RecomputeAutofit, cancellationToken);
        }
        else if (GetPages().Any(static page => page.Shapes.Descendants().OfType<Table>().Any(static table => table.IsLayoutDirty)))
        {
            ReportStale(options, DiagnosticDescriptors.RowHeightsAndFrameExtent, "Row heights and frame extent not recomputed at save (no layout service).");
        }
    }

    private void FitShapes(SaveOptions options, CancellationToken cancellationToken)
    {
        if (options.Layout.TextFit is { } service)
        {
            service.Apply(this, options.Layout.RecomputeAutofit, cancellationToken);
            return;
        }

        if (!HasStaleAutofit())
        {
            return;
        }

        ReportStale(options, DiagnosticDescriptors.AutofitValuesLeftStaleAtSave, "Autofit values left stale at save because no text-fit service was available.");
    }

    private static void ReportStale(SaveOptions options, DiagnosticDescriptor descriptor, string message)
    {
        options.Diagnostics.CreateReporter().Report(new Diagnostic
        {
            Code = descriptor.Code,
            Severity = descriptor.DefaultSeverity,
            Category = descriptor.Category,
            Message = message,
        });
    }

    // The bodies that the service would recompute: those of the shapes of every page that changed since they were loaded or fitted.
    private bool HasStaleAutofit()
    {
        return GetPages().Any(static page => page.Shapes.Descendants().OfType<AutoShape>().Any(
            static shape => shape.TextBody is { IsLayoutDirty: true } body && body.GetEffective().Autofit is Autofit.Normal or Autofit.Shape));
    }

    internal IEnumerable<SlideBase> GetPages()
    {
        IEnumerable<SlideBase> pages = [.. Masters, .. Layouts, .. Slides];
        pages = pages.Concat(Slides.Select(static slide => slide.Notes).OfType<SlideBase>());
        if (NotesMaster is { } notesMaster)
        {
            pages = pages.Append(notesMaster);
        }

        if (HandoutMaster is { } handoutMaster)
        {
            pages = pages.Append(handoutMaster);
        }

        return pages;
    }
}

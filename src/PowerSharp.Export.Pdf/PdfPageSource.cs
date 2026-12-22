// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Threading;
using PowerSharp.Export.Pdf.Diagnostics;
using PowerSharp.Export.Shared;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;
using PowerSharp.Rendering.Scene;

namespace PowerSharp.Export.Pdf;

/// <summary>A page that is ready to be written.</summary>
/// <param name="DisplayList">The drawing, in units of <paramref name="UserUnit"/> points.</param>
/// <param name="UserUnit">The size of one unit in points (FR-PDF-013).</param>
/// <param name="Links">The click regions of a slide page, in points, y down.</param>
internal readonly record struct PdfSourcePage(DisplayList DisplayList, double UserUnit, IReadOnlyList<SceneLinkArea>? Links = null);

/// <summary>Gets the pages of an export from scene construction (spec 27 section 6.2 steps 2 and 4, FR-PDF-010 to FR-PDF-019).</summary>
internal sealed class PdfPageSource
{
    /// <summary>The shortest page side of a PDF page in units.</summary>
    public const double MinimumSide = 3;

    /// <summary>The longest page side of a PDF page in units.</summary>
    public const double MaximumSide = 14400;

    private readonly RenderSession _session;
    private readonly PdfExportOptions _options;
    private readonly DiagnosticsReporter _reporter;

    /// <summary>Initializes a new instance and finds the pages.</summary>
    /// <param name="session">The session, made with the layout of the options.</param>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The effective options.</param>
    /// <param name="reporter">The reporter.</param>
    /// <exception cref="PdfExportException">There is no page to export (<c>PS2704</c>).</exception>
    public PdfPageSource(RenderSession session, Presentation presentation, PdfExportOptions options, DiagnosticsReporter reporter)
    {
        _session = session;
        _options = options;
        _reporter = reporter;
        Pages = ExportSupport.GetPages(session, presentation, options.Pages, options.Rendering.IncludeHiddenSlides);
        if (Pages.Count == 0)
        {
            PdfExportException.Throw(reporter, DiagnosticDescriptors.SelectionProducesNoPages, "The presentation has no slide to export, or every selected slide is hidden.");
        }
    }

    /// <summary>Gets the pages in the order of the file.</summary>
    public IReadOnlyList<PageRef> Pages { get; }

    /// <summary>Builds the pages in order, some of them ahead when the options allow it (FR-PDF-431).</summary>
    /// <param name="ct">A token that cancels the work.</param>
    /// <returns>The pages.</returns>
    public IEnumerable<PdfSourcePage> Build(CancellationToken ct)
    {
        int index = 0;
        foreach (ScenePage page in ExportSupport.BuildPages(_session, Pages, _options.Runtime.MaxDegreeOfParallelism, ct))
        {
            DisplayList list = page.DisplayList;
            if (_options.SlideFrame is { } frame && page.Page.Kind == ScenePageKind.Slide)
            {
                list = SlideFrameDecorator.AddFrame(list, frame, _reporter, _options.Runtime.Limits);
            }

            yield return Fit(list, _options.Compliance, index++, _reporter, _options.Runtime.Limits) with { Links = page.Page.Kind == ScenePageKind.Slide ? page.Links : null };
        }
    }

    /// <summary>Makes a page fit the limits of PDF page sizes with a user unit (FR-PDF-013).</summary>
    /// <param name="page">The page.</param>
    /// <param name="compliance">The version and the standards of the file.</param>
    /// <param name="pageIndex">The zero-based index of the page, for the message.</param>
    /// <param name="reporter">The reporter.</param>
    /// <param name="limits">The limits, or <see langword="null"/> for the defaults.</param>
    /// <returns>The page itself when its size is within the limits.</returns>
    /// <exception cref="PdfExportException">The size does not fit and the version has no user unit, or no unit makes both sides fit (<c>PS2703</c>).</exception>
    public static PdfSourcePage Fit(DisplayList page, PdfCompliance compliance, int pageIndex, DiagnosticsReporter reporter, ResourceLimits? limits)
    {
        double width = page.PageSize.Width;
        double height = page.PageSize.Height;
        double unit = GetUserUnit(width, height);
        if (unit == 1)
        {
            return new PdfSourcePage(page, 1);
        }

        if (unit == 0 || compliance.Version < PdfVersion.Pdf16)
        {
            PdfExportException.Throw(
                reporter,
                DiagnosticDescriptors.PageSizeOutside314400,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Page {pageIndex + 1} is {width} x {height} points; {(unit == 0 ? "no page unit makes both sides fit" : "PDF " + PdfCompliance.GetVersionText(compliance.Version) + " has no page unit; use PDF 1.6 or later")}."));
        }

        var size = new SizeF((float)(width / unit), (float)(height / unit));
        var builder = new DisplayListBuilder(size, page.Info, page.Background, reporter, limits);
        builder.DrawList(builder.ImportSubList(page), Matrix3x2.CreateScale((float)(1 / unit)));
        return new PdfSourcePage(builder.Build(), unit);
    }

    /// <summary>Finds the user unit of a page size: a whole number for large pages, a power of a half for small ones.</summary>
    /// <param name="width">The width in points, above 0.</param>
    /// <param name="height">The height in points, above 0.</param>
    /// <returns>The unit in points, 1 when none is needed, or 0 when the sides differ too much for any unit.</returns>
    internal static double GetUserUnit(double width, double height)
    {
        double shortest = Math.Min(width, height);
        double longest = Math.Max(width, height);
        double unit = 1;
        if (longest > MaximumSide)
        {
            unit = Math.Ceiling(longest / MaximumSide);
        }
        else
        {
            while (shortest / unit < MinimumSide)
            {
                unit /= 2;
            }
        }

        return shortest / unit >= MinimumSide && longest / unit <= MaximumSide ? unit : 0;
    }
}

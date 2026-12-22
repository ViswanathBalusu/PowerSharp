// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface;
using PowerSharp.Export.Svg;
using PowerSharp.Export.Web.Diagnostics;
using PowerSharp.Export.Web.Html;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Export.Web;

/// <summary>Calls the hooks of the caller (T30.08.01, FR-WEB-100, FR-WEB-104, FR-WEB-105). What one throws ends the export with <c>PS3005</c>.</summary>
internal sealed class HtmlHookInvoker
{
    private readonly HtmlExportSession _session;
    private readonly HtmlHooks _hooks;
    private readonly SvgSizing _sizing;
    private readonly float _scale;

    /// <summary>Creates the invoker of an export.</summary>
    /// <param name="session">The export.</param>
    public HtmlHookInvoker(HtmlExportSession session)
    {
        _session = session;
        _hooks = session.Options.Hooks ?? new HtmlHooks();
        _sizing = session.Options.SlideImages is SlideImageFormat.SvgImage svg ? svg.Options.Size : new SvgSizing();
        _scale = session.Options.SlideImages is SlideImageFormat.BitmapImage bitmap ? bitmap.Scale : 1f;
    }

    /// <summary>Calls the hook at the start of a page.</summary>
    public void StartDocument(HtmlWriter writer, SlideEntry? slide = null)
    {
        Invoke(_hooks.DocumentStart, writer, slide, null, null);
    }

    /// <summary>Calls the hook at the end of a page.</summary>
    public void EndDocument(HtmlWriter writer, SlideEntry? slide = null)
    {
        Invoke(_hooks.DocumentEnd, writer, slide, null, null);
    }

    /// <summary>Calls the hook at the start of the section of a slide.</summary>
    public void StartSlide(HtmlWriter writer, SlideEntry slide)
    {
        Invoke(_hooks.SlideStart, writer, slide, null, slide.Reference);
    }

    /// <summary>Calls the hook at the end of the section of a slide.</summary>
    public void EndSlide(HtmlWriter writer, SlideEntry slide)
    {
        Invoke(_hooks.SlideEnd, writer, slide, null, slide.Reference);
    }

    /// <summary>Calls the hook before the text of a shape.</summary>
    public void StartShape(HtmlWriter writer, SlideEntry slide, Shape? shape, string reference)
    {
        Invoke(_hooks.ShapeStart, writer, slide, shape, reference);
    }

    /// <summary>Calls the hook after the text of a shape.</summary>
    public void EndShape(HtmlWriter writer, SlideEntry slide, Shape? shape, string reference)
    {
        Invoke(_hooks.ShapeEnd, writer, slide, shape, reference);
    }

    private void Invoke(Action<HtmlHookContext, IHtmlBuilder>? hook, HtmlWriter writer, SlideEntry? slide, Shape? shape, string? reference)
    {
        if (hook is null)
        {
            return;
        }

        ElementRef? element = reference is not null && ElementRef.TryParse(reference, out ElementRef? parsed) ? parsed : null;
        SlideSize size = _session.Presentation.SlideSize;
        var image = new SizeF((float)_sizing.FromPoints(size.Width.ToPoints()) * _scale, (float)_sizing.FromPoints(size.Height.ToPoints()) * _scale);
        var context = new HtmlHookContext(_session.Presentation, slide?.Slide, shape, element, slide?.PageIndex ?? -1, _session.Slides.Count, image, _sizing);
        var builder = new HtmlBuilder(writer, _session, reference);
        try
        {
            hook(context, builder);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            WebExportException.Throw(_session.Reporter, DiagnosticDescriptors.HookThrew, "The hook failed.", element, exception);
        }

        builder.Complete();
        _session.ThrowIfChanged();
    }
}

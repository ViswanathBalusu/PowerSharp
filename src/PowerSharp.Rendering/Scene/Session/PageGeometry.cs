// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Graphics;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Values;
using PowerSharp.Rendering.Diagnostics;
using PowerSharp.RichText;
using DrawnPageKind = PowerSharp.Graphics.PageKind;

namespace PowerSharp.Rendering.Scene;

/// <summary>The size and the description of a page (FR-SCN-020 to FR-SCN-023).</summary>
internal static class PageGeometry
{
    private const float DefaultWidth = 720f;
    private const float DefaultHeight = 540f;

    /// <summary>Tells whether a page of a kind has the slide size; the other pages have the notes size.</summary>
    internal static bool HasSlideSize(ScenePageKind kind)
    {
        return kind is ScenePageKind.Slide or ScenePageKind.Layout or ScenePageKind.Master;
    }

    /// <summary>Gets the size in points that <see cref="GetSize(SessionSnapshot, PageRef)"/> gives a slide, without a report.</summary>
    internal static SizeF GetSlideSize(Presentation presentation)
    {
        (Length width, Length height) = (presentation.SlideSize.Width, presentation.SlideSize.Height);
        return width.Emu <= 0 || height.Emu <= 0
            ? new SizeF(DefaultWidth, DefaultHeight)
            : new SizeF((float)new Length(Clamp(width)).ToPoints(), (float)new Length(Clamp(height)).ToPoints());
    }

    /// <summary>
    /// Gets the size in points of a page without its comments area, which is that of the slide on it. A size that is not positive is replaced and a side outside the range of the file format is clamped,
    /// which is reported once per session and size (PS2410).
    /// </summary>
    internal static SizeF GetSize(SessionSnapshot snapshot, PageRef page)
    {
        Presentation presentation = snapshot.Presentation;
        bool slideSize = HasSlideSize(page.Kind);
        (Length width, Length height) = slideSize
            ? (presentation.SlideSize.Width, presentation.SlideSize.Height)
            : (presentation.NotesSize.Width, presentation.NotesSize.Height);
        if (page.Kind == ScenePageKind.HandoutPage && snapshot.Options.PageLayout is HandoutPageLayout { PageSize: { } own })
        {
            (width, height) = (own.Width, own.Height);
        }

        long usedWidth = Clamp(width);
        long usedHeight = Clamp(height);
        bool isReplaced = width.Emu <= 0 || height.Emu <= 0;
        if (isReplaced || usedWidth != width.Emu || usedHeight != height.Emu)
        {
            snapshot.Reporter.Report(
                DiagnosticDescriptors.PageSizeInvalid,
                new DiagnosticLocation(PageIndex: page.Index),
                deduplicationKey: slideSize ? "slide-size" : "notes-size",
                elementRef: "deck");
        }

        return isReplaced
            ? new SizeF(DefaultWidth, DefaultHeight)
            : new SizeF((float)new Length(usedWidth).ToPoints(), (float)new Length(usedHeight).ToPoints());
    }

    /// <summary>Gets the size in points of the page that is drawn, without its comments area. For the page of one shape it is that of the slide.</summary>
    internal static SizeF GetSize(PageBuildRequest request)
    {
        PageRef page = request.Page;
        return request.OwnSize ?? GetSize(
            request.Snapshot,
            page.Kind != ScenePageKind.ShapeImage ? page
                : page with { Kind = request.Source is Slide or SlideLayout or SlideMaster ? ScenePageKind.Slide : ScenePageKind.NotesMaster });
    }

    /// <summary>Gets the size of a page in points with its comments area, which makes it wider or higher (FR-SCN-300).</summary>
    internal static SizeF GetPageSize(PageBuildRequest request)
    {
        SizeF size = GetSize(request);
        if (CommentsAreaLayout.Find(request.Snapshot, request.Page) is not { } area)
        {
            return size;
        }

        RectangleF bounds = CommentsAreaLayout.GetBounds(size, area.Placement, area.Options);
        return new SizeF(Math.Max(size.Width, bounds.Right), Math.Max(size.Height, bounds.Bottom));
    }

    /// <summary>Describes a page: its kind, index, slide number, language and source.</summary>
    internal static PageInfo GetInfo(PageBuildRequest request)
    {
        PageRef page = request.Page;

        // Slide.Number counts from the first slide number and includes hidden slides.
        string label = request.Slide is { } slide ? slide.Number.ToString(CultureInfo.InvariantCulture)
            : page.Kind == ScenePageKind.HandoutPage ? (page.Index + 1).ToString(CultureInfo.InvariantCulture)
            : string.Empty;
        return new PageInfo(KindOf(page.Kind), page.Index, label, GetDefaultLanguage(request.Snapshot.Presentation), page.Source.ToString());
    }

    /// <summary>Gets the language that text of the presentation has when it declares none.</summary>
    internal static string GetDefaultLanguage(Presentation presentation)
    {
        ListStyle style = presentation.DefaultTextStyle;
        string? language = style.GetLevel(0)?.DefaultRunPropertiesOrNull?.Language ?? style.DefaultLevel?.DefaultRunPropertiesOrNull?.Language;

        // A file can hold anything as a language, which PageInfo refuses.
        return language is not null && LanguageTag.IsWellFormed(language) ? language : presentation.TextOptions.DefaultLanguage;
    }

    private static DrawnPageKind KindOf(ScenePageKind kind)
    {
        return kind switch
        {
            ScenePageKind.NotesPage or ScenePageKind.NotesMaster => DrawnPageKind.NotesPage,
            ScenePageKind.HandoutPage or ScenePageKind.HandoutMaster => DrawnPageKind.HandoutPage,
            ScenePageKind.ShapeImage => DrawnPageKind.ShapeThumbnail,
            _ => DrawnPageKind.Slide,
        };
    }

    private static long Clamp(Length side)
    {
        return Math.Clamp(side.Emu, SlideSize.MinExtentEmu, SlideSize.MaxExtentEmu);
    }
}

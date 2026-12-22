// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Export.Web;

/// <summary>
/// Functions of the caller that take part in an export (spec 30 section 3.3). Those that get an <see cref="IHtmlBuilder"/> can add markup at their place. They are called
/// one after the other in the order of the page, and none may change the presentation; what one throws ends the export with <c>PS3005</c>.
/// </summary>
/// <param name="DocumentStart">Called at the start of each page, after the skip link.</param>
/// <param name="DocumentEnd">Called at the end of each page.</param>
/// <param name="SlideStart">Called at the start of the section of a slide, before its title.</param>
/// <param name="SlideEnd">Called at the end of the section of a slide.</param>
/// <param name="ShapeStart">Called before the text, table or figure of a shape. Shapes that have none, such as decorative ones, are passed over, and so are all without a semantic layer.</param>
/// <param name="ShapeEnd">Called after it.</param>
/// <param name="Font">Called once for each face that the export would carry; <see langword="false"/> treats the face as excluded.</param>
public sealed record HtmlHooks(
    Action<HtmlHookContext, IHtmlBuilder>? DocumentStart = null,
    Action<HtmlHookContext, IHtmlBuilder>? DocumentEnd = null,
    Action<HtmlHookContext, IHtmlBuilder>? SlideStart = null,
    Action<HtmlHookContext, IHtmlBuilder>? SlideEnd = null,
    Action<HtmlHookContext, IHtmlBuilder>? ShapeStart = null,
    Action<HtmlHookContext, IHtmlBuilder>? ShapeEnd = null,
    Func<HtmlFontContext, bool>? Font = null);

/// <summary>A face that an export is about to carry.</summary>
public sealed class HtmlFontContext
{
    internal HtmlFontContext(string family, FontStyleFlags style, string mediaType, ReadOnlyMemory<byte> data)
    {
        Family = family;
        Style = style;
        MediaType = mediaType;
        Data = data;
    }

    /// <summary>Gets the family name.</summary>
    public string Family { get; }

    /// <summary>Gets the style of the face.</summary>
    public FontStyleFlags Style { get; }

    /// <summary>Gets the media type of <see cref="Data"/>.</summary>
    public string MediaType { get; }

    /// <summary>Gets the font from which the export cuts its subset. The question comes before the first text is written with the face, because the answer decides how that text is written.</summary>
    public ReadOnlyMemory<byte> Data { get; }
}

/// <summary>The style of a face.</summary>
#pragma warning disable CA1711 // the name of spec 30 section 3.3
[Flags]
public enum FontStyleFlags
{
    /// <summary>Upright, of normal weight.</summary>
    Regular = 0,

    /// <summary>Bold.</summary>
    Bold = 1,

    /// <summary>Italic or oblique.</summary>
    Italic = 2,
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;

namespace PowerSharp.Formats.Pptx;

/// <summary>What a PPTX-family variant is for: an editable presentation, a slide show that opens in show mode, or a template.</summary>
internal enum PptxVariantRole
{
    /// <summary>A presentation (<c>.pptx</c>, <c>.pptm</c>).</summary>
    Presentation = 0,

    /// <summary>A slide show (<c>.ppsx</c>, <c>.ppsm</c>).</summary>
    SlideShow,

    /// <summary>A template (<c>.potx</c>, <c>.potm</c>).</summary>
    Template,
}

/// <summary>One of the six main-part content types of the PPTX family (spec 21 section 5.1).</summary>
/// <param name="Format">The <see cref="DocumentFormat"/> that names the variant.</param>
/// <param name="MainContentType">The content type of the presentation part.</param>
/// <param name="Role">What the variant is for.</param>
/// <param name="IsMacroEnabled">Whether the variant may carry a VBA project (FR-PPTX-161, FR-PPTX-162).</param>
internal sealed record PptxVariant(DocumentFormat Format, string MainContentType, PptxVariantRole Role, bool IsMacroEnabled);

/// <summary>
/// The static table of the six variants of the PPTX family and their main-part content types (spec 21 section 5.1, FR-PPTX-001, FR-PPTX-160,
/// FR-PPTX-163).
/// </summary>
/// <remarks>
/// <see cref="DocumentFormat.PptxFlatXml"/> is not a variant: a flat OPC document holds any of the six, so it has no main content type of
/// its own. <see cref="IsPptxFamily"/> still counts it as a format of the family. Content types compare as media types: ignoring the case of
/// ASCII letters, with parameters and surrounding spaces left out (ECMA-376-2:2021 clause 9.1.2).
/// </remarks>
internal static class PptxVariants
{
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string MsPpt = "application/vnd.ms-powerpoint.";

    private static readonly PptxVariant[] s_all =
    [
        new(DocumentFormat.Pptx, Pml + "presentation.main+xml", PptxVariantRole.Presentation, IsMacroEnabled: false),
        new(DocumentFormat.Pptm, MsPpt + "presentation.macroEnabled.main+xml", PptxVariantRole.Presentation, IsMacroEnabled: true),
        new(DocumentFormat.Ppsx, Pml + "slideshow.main+xml", PptxVariantRole.SlideShow, IsMacroEnabled: false),
        new(DocumentFormat.Ppsm, MsPpt + "slideshow.macroEnabled.main+xml", PptxVariantRole.SlideShow, IsMacroEnabled: true),
        new(DocumentFormat.Potx, Pml + "template.main+xml", PptxVariantRole.Template, IsMacroEnabled: false),
        new(DocumentFormat.Potm, MsPpt + "template.macroEnabled.main+xml", PptxVariantRole.Template, IsMacroEnabled: true),
    ];

    private static readonly FrozenDictionary<string, PptxVariant> s_byContentType = BuildByContentType();
    private static readonly FrozenDictionary<DocumentFormat, PptxVariant> s_byFormat = BuildByFormat();

    /// <summary>Gets the six variants, in the order of the table of section 5.1.</summary>
    public static ImmutableArray<PptxVariant> All { get; } = [.. s_all];

    /// <summary>Gets the six main-part content types, in the order of <see cref="All"/>.</summary>
    public static ImmutableArray<string> MainContentTypes { get; } = [.. Array.ConvertAll(s_all, static variant => variant.MainContentType)];

    /// <summary>Tells whether a format is part of the PPTX family: one of the six variants or flat OPC XML.</summary>
    /// <param name="format">The format.</param>
    /// <returns><see langword="true"/> for <see cref="DocumentFormat.Pptx"/> through <see cref="DocumentFormat.Potm"/> and <see cref="DocumentFormat.PptxFlatXml"/>.</returns>
    public static bool IsPptxFamily(DocumentFormat format)
    {
        return format == DocumentFormat.PptxFlatXml || s_byFormat.ContainsKey(format);
    }

    /// <summary>Finds a variant by its format.</summary>
    /// <param name="format">The format.</param>
    /// <param name="variant">The variant, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> for one of the six variants; <see langword="false"/> for flat OPC XML, which has no main content type, and for every other format.</returns>
    public static bool TryGetByFormat(DocumentFormat format, [NotNullWhen(true)] out PptxVariant? variant)
    {
        return s_byFormat.TryGetValue(format, out variant);
    }

    /// <summary>Finds a variant by the content type of its presentation part.</summary>
    /// <param name="contentType">The content type as read; its case, its parameters and the spaces around it do not matter.</param>
    /// <param name="variant">The variant, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the content type is a main content type of the table.</returns>
    public static bool TryGetByContentType(ReadOnlySpan<char> contentType, [NotNullWhen(true)] out PptxVariant? variant)
    {
        variant = null;
        ReadOnlySpan<char> mediaType = MediaTypeOf(contentType);
        return !mediaType.IsEmpty && s_byContentType.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(mediaType, out variant);
    }

    /// <summary>
    /// Gets the media type of a content type: the text before the first semicolon, without the spaces and tabs around it. The comparison of
    /// content types in the PPTX code goes through this, so that <c>Application/XML; charset=utf-8</c> equals <c>application/xml</c>.
    /// </summary>
    /// <param name="contentType">The content type as read.</param>
    /// <returns>The media type, which is empty when <paramref name="contentType"/> is empty or starts with a semicolon.</returns>
    public static ReadOnlySpan<char> MediaTypeOf(ReadOnlySpan<char> contentType)
    {
        int semicolon = contentType.IndexOf(';');
        ReadOnlySpan<char> mediaType = semicolon < 0 ? contentType : contentType[..semicolon];
        return mediaType.Trim(" \t");
    }

    private static FrozenDictionary<string, PptxVariant> BuildByContentType()
    {
        var map = new Dictionary<string, PptxVariant>(s_all.Length, StringComparer.OrdinalIgnoreCase);
        foreach (PptxVariant variant in s_all)
        {
            map.Add(variant.MainContentType, variant);
        }

        return map.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    private static FrozenDictionary<DocumentFormat, PptxVariant> BuildByFormat()
    {
        var map = new Dictionary<DocumentFormat, PptxVariant>(s_all.Length);
        foreach (PptxVariant variant in s_all)
        {
            map.Add(variant.Format, variant);
        }

        return map.ToFrozenDictionary();
    }
}

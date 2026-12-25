// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Rendering.Caching;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Text.Fonts;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Makes the keys of pages and shared lists that are kept in the store of <see cref="RenderOptions.Cache"/> for other sessions, presentations and processes (T24.22.01, FR-SCN-263, FR-SCN-261):
/// hashes of the content of the slide, its layout and its master, of what the presentation gives them, of the options that change a page, of the font faces, and of the version of PowerSharp.
/// </summary>
/// <remarks>
/// <para>
/// <b>When in doubt there is no key.</b> A page is only looked up when everything that it shows is in the hash: shapes, connectors, groups, pictures and tables. A page with a chart, a diagram, media,
/// ink, a 3D model, a zoom, an embedded object, a control, a date, or a link to a slide is built in every session.
/// </para>
/// <para>
/// <b>Fonts.</b> The faces of the families that the text names are in the key by their content. The face of a character that they do not have can be of any family, so the names of all families
/// are in the key too; a face that changed under its name is found when the entry is read.
/// </para>
/// </remarks>
/// <param name="snapshot">The session.</param>
/// <param name="version">The version of PowerSharp; <see langword="null"/> for the one that runs.</param>
internal sealed class PersistentCacheKey(SessionSnapshot snapshot, string? version = null)
{
    /// <summary>The version of the scenes and of the form of the entries. It changes with every change of either that keeps the version of PowerSharp.</summary>
    internal const int FormatVersion = 1;

    private readonly ConcurrentDictionary<SlideBase, string?> _pages = new(ReferenceEqualityComparer.Instance);
    private readonly ConcurrentDictionary<(SlideBase Source, SlideLayout? Layout, ThemeOverride? Override), UInt128> _fonts = [];
    private readonly Lazy<byte[]> _session = new(() => DescribeSession(snapshot, version));

    /// <summary>Tells whether pages that are built with these options can be kept: nothing in them can draw or answer something that no key describes.</summary>
    internal static bool Allows(RenderOptions options)
    {
        return options is
        {
            Cache: not null,
            PageLayout: SlidePageLayout { Comments: CommentsPlacement.None },
            Overlay: null,
            Resources: null,
            Diagnostics: null,
            AnimationState: null,
            Overrides: null,
            RenderZoomTargetsLive: false,

            // The prompts of a layout can have fields.
            RenderEmptyPlaceholders: false,
            ShowPlaceholderPrompts: false,
        }
            && options.Contributors.Islands is null or SessionIslands
            && options.Contributors with { Islands = null } == SceneContributors.Default with { Islands = null };
    }

    /// <summary>Gets the key of the page of a slide, or <see langword="null"/> when it has to be built.</summary>
    internal RenderCacheKey? ForSlide(Slide slide)
    {
        if (slide.Layout is not { Master: { } master } layout)
        {
            return null;
        }

        bool hasNumber = false;
        if (!IsKnown(slide.Shapes.Shapes, skipPlaceholders: false, ref hasNumber)
            || !IsKnown(layout.Shapes.Shapes, skipPlaceholders: true, ref hasNumber)
            || !IsKnown(master.Shapes.Shapes, skipPlaceholders: true, ref hasNumber)
            || Hash(slide) is not { } own || Hash(layout) is not { } ofLayout || Hash(master) is not { } ofMaster)
        {
            return null;
        }

        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        RenderCacheKey.WriteCommon(writer, "page", version);
        writer.Write(_session.Value);
        writer.Write(own);
        writer.Write(ofLayout);
        writer.Write(ofMaster);
        EffectiveTheme theme = slide.GetEffectiveTheme();
        RenderCacheKey.Write(writer, ContentHasher.HashFonts(slide, theme, snapshot.Fonts));
        foreach (SlideBase source in new SlideBase[] { layout, master })
        {
            RenderCacheKey.Write(writer, _fonts.GetOrAdd((source, layout, slide.ThemeOverride), key => ContentHasher.HashFonts(key.Source, theme, snapshot.Fonts)));
        }

        writer.Write(hasNumber ? slide.Number : -1);
        return RenderCacheKey.Finish(stream);
    }

    /// <summary>Gets the key of a list of the shapes of a master or layout, or <see langword="null"/> when it has to be built.</summary>
    /// <param name="source">The master or layout.</param>
    /// <param name="key">Its key in the session.</param>
    /// <param name="part">The number of the list in it.</param>
    internal RenderCacheKey? ForList(SlideBase source, in SceneCacheKey key, int part)
    {
        if (Hash(source) is not { } hash)
        {
            return null;
        }

        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        RenderCacheKey.WriteCommon(writer, "list", version);
        writer.Write(_session.Value);
        writer.Write(hash);
        RenderCacheKey.Write(writer, key.Content);
        RenderCacheKey.Write(writer, key.Colors);
        writer.Write(part);
        return RenderCacheKey.Finish(stream);
    }

    // The page cannot change while the session is in use, so a layout or master is hashed once.
    private string? Hash(SlideBase page)
    {
        return page is Slide ? new PowerSharp.ContentHasher(snapshot.Presentation).HashForStore(page)
            : _pages.GetOrAdd(page, static (page, presentation) => new PowerSharp.ContentHasher(presentation).HashForStore(page), snapshot.Presentation);
    }

    private static byte[] DescribeSession(SessionSnapshot snapshot, string? version)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(FormatVersion);
        RenderCacheKey.WriteCommon(writer, "session", version);
        RenderCacheKey.Write(writer, ContentHasher.HashPresentation(snapshot.Presentation));
        Write(writer, snapshot.Options);
        Write(writer, snapshot.Options.Fonts);
        foreach (FontFamilyInfo family in snapshot.Fonts.GetFamilies())
        {
            writer.Write(family.Name);
            writer.Write(family.FaceCount);
        }

        return stream.ToArray();
    }

    // Every option that changes a page of the known shapes. Those that Allows asks for are not here, nor those of charts, diagrams and ink, nor what only says how the work is done.
    private static void Write(BinaryWriter writer, RenderOptions options)
    {
        writer.Write((int)options.ColorMode);
        writer.Write(options.Limits.MaxGroupDepth);
        writer.Write(options.Limits.MaxShapesPerPage);
        writer.Write(options.Limits.MaxCommandsPerPage);
        writer.Write((int)options.ColorGlyphs);
        writer.Write((int)options.Fields);
        writer.Write((int)options.Structure);
        writer.Write((int)options.ReadingOrder);
        writer.Write((int)options.ElementMarkers);
        writer.Write(options.TitleHeadingLevel);
        foreach (bool value in new[]
        {
            options.RenderHiddenShapes, options.DisableLigatures, options.DisableText3D, options.DisableLineEndCropping, options.PreferSvg, options.ApplyImageOrientation,
            options.CroppedVectorsAsImages, options.MetafilesAsImages, options.EmitLinks, options.AllowScriptLinks, options.SlideShowSemantics, options.OmitBackground,
        })
        {
            writer.Write(value);
        }

        // Effects that no command describes are drawn into pictures.
        writer.Write(options.Contributors.Islands is not null);
        if (options.Contributors.Islands is SessionIslands islands)
        {
            RenderCacheKey.Write(writer, islands.Limits);
        }
    }

    // The sources and the replaced families show in the faces of the text.
    private static void Write(BinaryWriter writer, FontOptions fonts)
    {
        writer.Write(fonts.UseBuiltInFallbacks);
        writer.Write(fonts.UseBuiltInSubstitutions);
        writer.Write(fonts.DefaultRegularFont ?? string.Empty);
        writer.Write(fonts.DefaultEastAsianFont ?? string.Empty);
        writer.Write(fonts.SubstitutionRules.Count);
        foreach (FontSubstitutionRule rule in fonts.SubstitutionRules)
        {
            writer.Write(rule.SourceFamily);
            writer.Write(rule.TargetFamily);
            writer.Write((int)rule.Condition);
        }

        writer.Write(fonts.FallbackRules.Count);
        foreach (FontFallbackRule rule in fonts.FallbackRules)
        {
            writer.Write(rule.FirstCodePoint);
            writer.Write(rule.LastCodePoint);
            writer.Write(string.Join('\n', rule.Families));
        }
    }

    private static bool IsKnown(IEnumerable<Shape> shapes, bool skipPlaceholders, ref bool hasNumber)
    {
        foreach (Shape shape in shapes)
        {
            // Placeholders of a layout or master are not drawn, whatever they hold.
            if (skipPlaceholders && shape.Placeholder is not null)
            {
                continue;
            }

            bool isKnown = shape switch
            {
                GroupShape group => IsKnown(group.Shapes, skipPlaceholders, ref hasNumber),
                AutoShape auto => IsKnown(auto.TextBody, ref hasNumber),
                Table table => IsKnown(table, ref hasNumber),
                _ => shape.Kind is ShapeKind.Picture or ShapeKind.Connector,
            };
            if (!isKnown)
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsKnown(Table table, ref bool hasNumber)
    {
        foreach (TableCell cell in table.Rows.SelectMany(static row => row.Cells))
        {
            if (!IsKnown(cell.TextBody, ref hasNumber))
            {
                return false;
            }
        }

        return true;
    }

    // The number of the slide is in the key. A date changes without a change of the presentation.
    private static bool IsKnown(TextBody? body, ref bool hasNumber)
    {
        foreach (TextField field in body?.Paragraphs.SelectMany(static paragraph => paragraph.Items).OfType<TextField>() ?? [])
        {
            if (field.Type.Kind != FieldKind.SlideNumber)
            {
                return false;
            }

            hasNumber = true;
        }

        return true;
    }
}

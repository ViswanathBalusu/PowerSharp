// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.Pictures;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Tables;

namespace PowerSharp.Localization;

/// <summary>The options of <see cref="RtlMirroring.MirrorForRtl"/> (spec 40 FR-ENH-143).</summary>
/// <remarks>The record is immutable; change a copy with a <c>with</c> expression.</remarks>
public sealed record RtlMirrorOptions
{
    /// <summary>Gets the options with every default.</summary>
    public static RtlMirrorOptions Default { get; } = new();

    /// <summary>Gets the slides to mirror, or <see langword="null"/> for the whole deck with its layouts and masters.</summary>
    public IReadOnlyList<Slide>? Slides { get; init; }

    /// <summary>Gets the refs of the shapes, besides pictures, that go to their mirrored place and otherwise stay as they are: neither flipped nor with other text, columns or axes. A group counts with all that is in it.</summary>
    public IReadOnlyList<ElementRef> KeepUnmirrored { get; init; } = [];

    /// <summary>Gets a value indicating whether pictures are flipped too. The default is <see langword="false"/>: people, maps and screenshots would be wrong in a mirror.</summary>
    public bool MirrorPictures { get; init; }

    /// <summary>Gets the brand kit whose logos are never flipped, also when <see cref="MirrorPictures"/> is set, or <see langword="null"/>.</summary>
    public BrandKit? BrandKit { get; init; }

    /// <summary>Gets a value indicating whether tables get the right-to-left setting, which keeps the order of their columns in the file, and not the opposite order of columns.</summary>
    public bool UseTableRtlFlag { get; init; }
}

/// <summary>Mirrors decks for languages that are written from right to left (spec 40 EN-08, FR-ENH-143).</summary>
public static class RtlMirroring
{
    /// <summary>
    /// Mirrors slides about their vertical middle line, as one change: places, arrows and other shapes that point to a side, connectors, the columns of tables, the horizontal axis of charts, the direction of
    /// diagrams, and the direction and alignment of text. Pictures keep their orientation.
    /// </summary>
    /// <param name="presentation">The presentation. A second call takes the places back, but text stays right to left.</param>
    /// <param name="options">The options, or <see langword="null"/> for <see cref="RtlMirrorOptions.Default"/>.</param>
    /// <remarks>
    /// Without <see cref="RtlMirrorOptions.Slides"/> the layouts and masters are mirrored as well, so that placeholders go on following them and what they draw goes to the other side; their text styles stay, and
    /// every paragraph of the slides gets its direction itself. Notes, the paths of animations and guides are not changed.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A slide of the options is not in the presentation.</exception>
    public static void MirrorForRtl(this Presentation presentation, RtlMirrorOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        options ??= RtlMirrorOptions.Default;
        if (options.Slides?.Any(slide => slide is null || !ReferenceEquals(slide.Presentation, presentation)) == true)
        {
            throw new ArgumentException("A slide is not in the presentation.", nameof(options));
        }

        SlideBase[] pages = [.. PagesOf(presentation, options.Slides)];
        Func<Shape, bool> keeps = KeepsOf(presentation, options);
        ConnectorUpdate update = presentation.ConnectorUpdate;
        PresentationVersion stamp = presentation.VersionStamp;
        using var mutation = MutationScope.Begin(stamp);

        // Connectors get their mirror image; following their shapes one by one would give them other routes.
        presentation.ConnectorUpdate = ConnectorUpdate.None;
        stamp.BeginBatch();
        try
        {
            foreach (Shape shape in pages.SelectMany(static page => page.Shapes.Shapes))
            {
                MirrorContent(shape, options, keeps);
            }

            GeometryMirror.Apply(pages, presentation.SlideSize.Width, keeps, ownPlaces: options.Slides is not null);
        }
        finally
        {
            stamp.EndBatch(presentation, changed: false);
            presentation.ConnectorUpdate = update;
        }
    }

    /// <summary>Lists the pages that are mirrored: the slides, or the whole deck with masters and layouts first.</summary>
    internal static IEnumerable<SlideBase> PagesOf(Presentation presentation, IReadOnlyList<Slide>? slides)
    {
        if (slides is not null)
        {
            return slides.Distinct();
        }

        return presentation.Masters.SelectMany(static master => master.Layouts.Cast<SlideBase>().Prepend(master)).Concat(presentation.Slides);
    }

    // The prompts of layout and master placeholders are not text of the deck.
    private static void MirrorContent(Shape shape, RtlMirrorOptions options, Func<Shape, bool> keeps)
    {
        if (keeps(shape))
        {
            return;
        }

        switch (shape)
        {
            case GroupShape group:
                foreach (Shape child in group.Shapes)
                {
                    MirrorContent(child, options, keeps);
                }

                break;
            case Table table:
                TableChartMirror.Apply(table, options.UseTableRtlFlag);
                foreach (TableCell cell in TableText.CellsWithText(table, includeContinuations: true))
                {
                    TextMirror.Apply(cell.TextBody!);
                }

                break;
            case ChartFrame { ChartKind: ChartKind.Classic } frame:
                _ = TableChartMirror.Apply(frame.Chart);
                break;
            case SmartArtFrame frame:
                Reverse(frame.Diagram);
                break;
            case ITextBodyOwner { TextBody: { } body } when shape.Placeholder is null || shape.FindAncestor<Slide>() is not null:
                TextMirror.Apply(body);
                break;
        }
    }

    private static void Reverse(SmartArtDiagram diagram)
    {
        try
        {
            diagram.SetReversed(!diagram.IsReversed);
        }
        catch (InvalidOperationException)
        {
            // Its layout definition cannot be read, so the diagram can only be moved.
        }
    }

    private static Func<Shape, bool> KeepsOf(Presentation presentation, RtlMirrorOptions options)
    {
        RefScopeSet? kept = options.KeepUnmirrored.Count == 0 ? null : new RefScopeSet(presentation, options.KeepUnmirrored);
        HashSet<string> logos = options.BrandKit is { } kit ? kit.Logos.Select(static logo => logo.ImageSha256).ToHashSet(StringComparer.OrdinalIgnoreCase) : [];
        return shape => (shape is PictureFrame picture && (!options.MirrorPictures || IsLogo(picture)))
            || (kept is not null && ElementRef.TryOf(shape, out ElementRef? reference) && kept.Contains(reference));

        bool IsLogo(PictureFrame picture)
        {
            return logos.Count > 0 && picture.Image is { IsDefault: false } image && image.TryResolve(presentation, out PresentationImage? data)
                && logos.Contains(Convert.ToHexStringLower(SHA256.HashData(data.ReadAllBytes().Span)));
        }
    }
}

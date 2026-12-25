// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Pictures;

namespace PowerSharp.RichText;

/// <summary>
/// Finds and replaces the images that the fill, the effects and the underline fill of run properties hold, so that the image collection counts them as uses (spec 14 FR-IMG-047, FR-IMG-049). It lists the same hosts
/// as <see cref="BulletImages"/>, in document order.
/// </summary>
internal static class RunImages
{
    /// <summary>Lists the run properties in the text that a node holds whose formatting can hold an image.</summary>
    /// <param name="host">The node, or <see langword="null"/>.</param>
    /// <returns>The run properties.</returns>
    internal static IEnumerable<RunProperties> OfHost(ModelNode? host)
    {
        return host switch
        {
            ITextBodyOwner { TextBody: { } body } => Of(body),
            TextBody body => Of(body),
            ListStyle style => Of(style),
            MasterTextStyles styles => Of(styles),
            SlideMaster master => Of(master.TextStyles),
            NotesMaster notes => Of(notes.NotesStyle),
            _ => [],
        };
    }

    /// <summary>Calls a function for the fill, the effects and the underline fill of run properties.</summary>
    /// <param name="properties">The run properties.</param>
    /// <param name="fill">Receives a fill.</param>
    /// <param name="effects">Receives the effects.</param>
    internal static void Visit(RunProperties properties, Action<Fill> fill, Action<EffectProperties> effects)
    {
        if (properties.Fill is { } own)
        {
            fill(own);
        }

        if (properties.Effects is { } declared)
        {
            effects(declared);
        }

        if (properties.UnderlineFill is UnderlineFill.Explicit { Fill: { } underline })
        {
            fill(underline);
        }
    }

    /// <summary>Replaces an image in the text that a node holds.</summary>
    /// <param name="host">The node.</param>
    /// <param name="old">A handle of the image to replace.</param>
    /// <param name="replacement">The handle to use instead.</param>
    internal static void ReplaceAll(ModelNode host, ImageReference old, ImageReference replacement)
    {
        foreach (RunProperties properties in OfHost(host).ToArray())
        {
            if (properties.Fill is { } fill)
            {
                properties.Fill = ImageHandles.Replace(fill, old, replacement);
            }

            if (properties.Effects is { } effects)
            {
                properties.Effects = ImageHandles.Replace(effects, old, replacement);
            }

            if (properties.UnderlineFill is UnderlineFill.Explicit { Fill: { } underline })
            {
                properties.UnderlineFill = new UnderlineFill.Explicit(ImageHandles.Replace(underline, old, replacement));
            }
        }
    }

    private static IEnumerable<RunProperties> Of(TextBody body)
    {
        foreach (RunProperties found in Of(body.ListStyle))
        {
            yield return found;
        }

        foreach (Paragraph paragraph in body.Paragraphs)
        {
            if (DefaultOf(paragraph.Properties) is { } own)
            {
                yield return own;
            }

            foreach (InlineItem item in paragraph.Items)
            {
                if (item is TextField { ParagraphProperties: { } inField } && DefaultOf(inField) is { } fieldDefault)
                {
                    yield return fieldDefault;
                }

                if (RunSplitter.PropertiesOf(item) is { } properties && CanHoldImage(properties))
                {
                    yield return properties;
                }
            }

            if (CanHoldImage(paragraph.EndProperties))
            {
                yield return paragraph.EndProperties;
            }
        }
    }

    private static IEnumerable<RunProperties> Of(MasterTextStyles? styles)
    {
        return styles is null ? [] : Of(styles.Title).Concat(Of(styles.Body)).Concat(Of(styles.Other));
    }

    private static IEnumerable<RunProperties> Of(ListStyle? style)
    {
        if (style is null)
        {
            yield break;
        }

        if (DefaultOf(style.DefaultLevel) is { } inDefault)
        {
            yield return inDefault;
        }

        for (int level = 0; level < ListStyle.LevelCount; level++)
        {
            if (DefaultOf(style.GetLevel(level)) is { } found)
            {
                yield return found;
            }
        }
    }

    private static RunProperties? DefaultOf(ParagraphProperties? level)
    {
        return level?.DefaultRunPropertiesOrNull is { } run && CanHoldImage(run) ? run : null;
    }

    private static bool CanHoldImage(RunProperties properties)
    {
        return properties.Fill is PictureFill || properties.Effects is EffectDag or EffectList { FillOverlay: not null } || properties.UnderlineFill is UnderlineFill.Explicit { Fill: PictureFill };
    }
}

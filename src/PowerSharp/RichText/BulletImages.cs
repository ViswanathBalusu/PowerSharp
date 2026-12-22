// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Pictures;

namespace PowerSharp.RichText;

/// <summary>
/// Finds and replaces the images that picture bullets hold (<see cref="Bullet.Picture"/>, spec 14 FR-IMG-047, FR-IMG-049, SR-IMG-041), so that the image collection counts
/// a picture bullet as a use of its image. A picture bullet sits in the paragraph properties of a paragraph or of the paragraph properties of a field, and in the default level and the
/// nine levels of a list style, which a text body, a slide master (title, body and other styles), a notes master and the presentation (default text style) hold.
/// </summary>
/// <remarks>
/// The enumerations give the owner of each bullet, so that the caller can report the node it prefers as the user; the order is document order: the list style of a body first, then its
/// paragraphs, and inside a list style the default level first and then the levels 0 to 8. A property set that declares no bullet, or a bullet that is not a picture, gives nothing.
/// A default handle (an image that is no image) is left out, as the other usage collectors do.
/// </remarks>
internal static class BulletImages
{
    /// <summary>Lists the picture bullets of a text body: those of its list style and then those of its paragraphs and of the paragraph properties of their fields.</summary>
    /// <param name="body">The body, or <see langword="null"/>.</param>
    /// <returns>The owners of the bullets and their images.</returns>
    internal static IEnumerable<(ParagraphProperties Owner, ImageReference Image)> Of(TextBody? body)
    {
        if (body is null)
        {
            yield break;
        }

        foreach ((ParagraphProperties, ImageReference) found in Of(body.ListStyle))
        {
            yield return found;
        }

        foreach (Paragraph paragraph in body.Paragraphs)
        {
            if (ImageOf(paragraph.Properties) is { } own)
            {
                yield return (paragraph.Properties, own);
            }

            foreach (InlineItem item in paragraph.Items)
            {
                if (item is TextField { ParagraphProperties: { } fieldProperties } && ImageOf(fieldProperties) is { } inField)
                {
                    yield return (fieldProperties, inField);
                }
            }
        }
    }

    /// <summary>Lists the picture bullets of a list style: its default level and then its levels 0 to 8.</summary>
    /// <param name="style">The list style, or <see langword="null"/>.</param>
    /// <returns>The owners of the bullets and their images.</returns>
    internal static IEnumerable<(ParagraphProperties Owner, ImageReference Image)> Of(ListStyle? style)
    {
        if (style is null)
        {
            yield break;
        }

        if (style.DefaultLevel is { } defaultLevel && ImageOf(defaultLevel) is { } inDefault)
        {
            yield return (defaultLevel, inDefault);
        }

        for (int level = 0; level < 9; level++)
        {
            if (style.GetLevel(level) is { } properties && ImageOf(properties) is { } image)
            {
                yield return (properties, image);
            }
        }
    }

    /// <summary>Lists the picture bullets of the three text styles of a slide master: title, body and other.</summary>
    /// <param name="styles">The styles, or <see langword="null"/>.</param>
    /// <returns>The owners of the bullets and their images.</returns>
    internal static IEnumerable<(ParagraphProperties Owner, ImageReference Image)> Of(MasterTextStyles? styles)
    {
        if (styles is null)
        {
            yield break;
        }

        foreach (ListStyle style in new[] { styles.Title, styles.Body, styles.Other })
        {
            foreach ((ParagraphProperties, ImageReference) found in Of(style))
            {
                yield return found;
            }
        }
    }

    /// <summary>
    /// Lists the picture bullets of the text that a node holds: the body of a text-body owner (a shape or a table cell), a text body, a list style, the text styles of a master, or a
    /// slide master or notes master, whose text styles count. A node that holds no text gives nothing.
    /// </summary>
    /// <param name="host">The node, or <see langword="null"/>.</param>
    /// <returns>The owners of the bullets and their images.</returns>
    internal static IEnumerable<(ParagraphProperties Owner, ImageReference Image)> OfHost(ModelNode? host)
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

    /// <summary>Replaces the image of every picture bullet in the text that a node holds (<see cref="OfHost"/>), keeping what the file declared inside each bullet.</summary>
    /// <param name="host">The node.</param>
    /// <param name="old">A handle of the image to replace.</param>
    /// <param name="replacement">The handle to use instead; not <c>default(ImageReference)</c>.</param>
    /// <returns>The number of bullets that were changed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="host"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="replacement"/> is <c>default(ImageReference)</c>.</exception>
    internal static int ReplaceAll(ModelNode host, ImageReference old, ImageReference replacement)
    {
        ArgumentNullException.ThrowIfNull(host);
        int changed = 0;
        foreach ((ParagraphProperties owner, _) in OfHost(host).ToArray())
        {
            if (Replace(owner, old, replacement))
            {
                changed++;
            }
        }

        return changed;
    }
    /// <summary>Gets the image of the picture bullet that a property set declares.</summary>
    /// <param name="properties">The property set.</param>
    /// <returns>The image, or <see langword="null"/> when the set declares no picture bullet.</returns>
    internal static ImageReference? ImageOf(ParagraphProperties properties)
    {
        ArgumentNullException.ThrowIfNull(properties);
        return properties.Bullet is Bullet.Picture { Image.IsDefault: false } picture ? picture.Image : null;
    }

    /// <summary>
    /// Replaces the image of the picture bullet that a property set declares, keeping what the file declared inside the bullet, as <c>ReplaceEverywhere</c> keeps the crop and the
    /// effects of a picture fill (spec 14 FR-IMG-049).
    /// </summary>
    /// <param name="properties">The property set.</param>
    /// <param name="old">A handle of the image to replace.</param>
    /// <param name="replacement">The handle to use instead; not <c>default(ImageReference)</c>.</param>
    /// <returns><see langword="true"/> when the set declared a picture bullet of the old image and now declares one of the replacement.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="properties"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="replacement"/> is <c>default(ImageReference)</c>.</exception>
    internal static bool Replace(ParagraphProperties properties, ImageReference old, ImageReference replacement)
    {
        ArgumentNullException.ThrowIfNull(properties);
        if (properties.Bullet is not Bullet.Picture picture || picture.Image != old)
        {
            return false;
        }

        properties.Bullet = picture with { Image = replacement };
        return true;
    }
}

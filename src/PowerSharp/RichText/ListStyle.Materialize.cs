// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Shapes;

namespace PowerSharp.RichText;

// The preview of a level (spec 11 FR-TXT-116).
public sealed partial class ListStyle
{
    /// <summary>
    /// Gets the formatting that a paragraph at a level would get from this list style on a page: this style, then the default text style of the presentation, then the built-in defaults.
    /// </summary>
    /// <param name="level">The level, from 0 to 8.</param>
    /// <param name="context">The slide, layout or master whose theme and presentation apply.</param>
    /// <returns>An immutable snapshot. <see cref="EffectiveBullet.IsVisible"/> is that of a paragraph with text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="level"/> is not from 0 to 8.</exception>
    public EffectiveParagraphProperties Materialize(int level, SlideBase context)
    {
        ArgumentNullException.ThrowIfNull(context);
        ThrowIfInvalidLevel(level);
        return Materialize(level, TextScope.OfPage(context, this));
    }

    /// <summary>
    /// Gets the formatting that a paragraph at a level would get from this list style in a shape. When the style is one that the text of the shape inherits from, such as the list style of
    /// its layout placeholder, the chain starts there; any other style takes the place of the list style of the shape.
    /// </summary>
    /// <param name="level">The level, from 0 to 8.</param>
    /// <param name="context">The shape; one without text only gives its theme.</param>
    /// <returns>An immutable snapshot. <see cref="EffectiveBullet.IsVisible"/> is that of a paragraph with text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="level"/> is not from 0 to 8.</exception>
    public EffectiveParagraphProperties Materialize(int level, Shape context)
    {
        ArgumentNullException.ThrowIfNull(context);
        ThrowIfInvalidLevel(level);
        return Materialize(level, TextScope.Of((context as ITextBodyOwner)?.TextBody).StartingAt(this));
    }

    private static EffectiveParagraphProperties Materialize(int level, TextScope scope)
    {
        var query = new TextQuery(scope, level, null, null);
        return ParagraphChains.Resolve(query, BulletResolver.Resolve(query, RunChains.Resolve(query), hasText: true));
    }
}

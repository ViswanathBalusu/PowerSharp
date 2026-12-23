// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.RichText;

// The clone of character properties for another part or presentation (T11.29.02).
public sealed partial class RunProperties
{
    /// <summary>
    /// Creates a detached copy like <see cref="Clone()"/> whose hyperlinks point at the targets that <paramref name="map"/> names and
    /// whose preserved payloads carry its relationship IDs.
    /// </summary>
    /// <param name="map">The translation, or <see langword="null"/> to copy as it is.</param>
    /// <returns>The copy, which has no owner.</returns>
    internal RunProperties Clone(TextCloneMap? map)
    {
        RunProperties copy = Clone();
        if (map is not null)
        {
            copy.ApplyMap(map);
        }

        return copy;
    }

    /// <summary>
    /// Translates a detached copy in place: gives its click and hover hyperlinks the targets of the map and its preserved payloads the
    /// relationship IDs of the map. Records nothing, because the copy has no owner.
    /// </summary>
    /// <param name="map">The translation.</param>
    internal void ApplyMap(TextCloneMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        _bag = _bag.WithClickHyperlink(HyperlinkRetargeting.Retarget(_bag.ClickHyperlink, map.Target)).WithHoverHyperlink(HyperlinkRetargeting.Retarget(_bag.HoverHyperlink, map.Target));
        if (map.Image is { } image)
        {
            MapFormattingImages(image);
        }

        TextCloning.RemapPreserved(this, map);
    }
}

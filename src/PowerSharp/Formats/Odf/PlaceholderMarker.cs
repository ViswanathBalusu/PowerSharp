// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Odf;

/// <summary>
/// The value of <c>ps:placeholder</c>: the placeholder of a shape as the model has it, which <c>presentation:class</c> cannot say (FR-ODP-089). It is the type token, the
/// index or <c>-</c>, the orientation, the size, and <c>prompt</c> for a custom prompt, separated by spaces.
/// </summary>
internal static class PlaceholderMarker
{
    private const string NoIndex = "-";
    private const string CustomPrompt = "prompt";

    /// <summary>Formats a placeholder.</summary>
    /// <param name="placeholder">The placeholder.</param>
    /// <returns>The value.</returns>
    public static string Format(Placeholder placeholder)
    {
        return string.Join(
            ' ',
            placeholder.TypeToken,
            placeholder.Index?.ToString(CultureInfo.InvariantCulture) ?? NoIndex,
            PlaceholderTokens.ToToken(placeholder.Orientation),
            PlaceholderTokens.ToToken(placeholder.Size)) + (placeholder.HasCustomPrompt ? " " + CustomPrompt : string.Empty);
    }

    /// <summary>Reads a placeholder.</summary>
    /// <param name="value">The value, or <see langword="null"/>.</param>
    /// <returns>The placeholder, or <see langword="null"/> for a value that <see cref="Format"/> does not write.</returns>
    public static Placeholder? Parse(string? value)
    {
        if (value?.Split(' ') is not { Length: 4 or 5 } parts || parts[0].Length == 0 || (parts.Length == 5 && parts[4] != CustomPrompt)
            || !PlaceholderTokens.TryParse(parts[2], out PlaceholderOrientation orientation) || !PlaceholderTokens.TryParse(parts[3], out PlaceholderSize size))
        {
            return null;
        }

        uint? index = null;
        if (parts[1] != NoIndex)
        {
            if (!uint.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out uint number))
            {
                return null;
            }

            index = number;
        }

        return Placeholder.FromTypeToken(parts[0], index, orientation, size, parts.Length == 5);
    }
}

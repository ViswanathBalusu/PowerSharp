// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Ppt.RoundTrip;

/// <summary>
/// The string tags that keep the title of the alternative text and the decorative mark of a shape without DrawingML of its own, such as a group (NFR-NFR-213). [MS-ODRAW] has a property for
/// the description only, and programs keep the tags that they do not know.
/// </summary>
internal static class AccessibilityTags
{
    /// <summary>The name of the tag with the title.</summary>
    internal const string TitleName = "___PowerSharp_AltTextTitle";

    /// <summary>The name of the tag of a decorative shape.</summary>
    internal const string DecorativeName = "___PowerSharp_Decorative";

    private const string True = "1";

    /// <summary>Tells whether a shape has something that needs a tag.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="true"/> for a decorative shape and for one with a title.</returns>
    internal static bool IsNeeded(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return shape.IsDecorative || !string.IsNullOrEmpty(shape.AltTextTitle);
    }

    /// <summary>Writes the tags of a shape.</summary>
    /// <param name="writer">The writer, in a <c>ProgTags</c> container.</param>
    /// <param name="shape">The shape.</param>
    internal static void Write(RecordWriter writer, Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        if (!string.IsNullOrEmpty(shape.AltTextTitle))
        {
            ProgTagWriter.WriteString(writer, TitleName, shape.AltTextTitle);
        }

        if (shape.IsDecorative)
        {
            ProgTagWriter.WriteString(writer, DecorativeName, True);
        }
    }

    /// <summary>Reads a tag into a shape.</summary>
    /// <param name="node">What the tag belongs to.</param>
    /// <param name="name">The name of the tag.</param>
    /// <param name="value">Its value.</param>
    /// <returns><see langword="true"/> when the tag is one of these, so that it is no tag of the user.</returns>
    internal static bool TryRead(ModelNode node, string? name, string? value)
    {
        if (node is not Shape shape)
        {
            return false;
        }

        switch (name)
        {
            case TitleName:
                // A damaged file can have any character here.
                string title = value?.Replace("\0", string.Empty, StringComparison.Ordinal) ?? string.Empty;
                shape.AltTextTitle = title.Length == 0 ? shape.AltTextTitle : title;
                return true;
            case DecorativeName:
                shape.IsDecorative |= value == True;
                return true;
            default:
                return false;
        }
    }
}

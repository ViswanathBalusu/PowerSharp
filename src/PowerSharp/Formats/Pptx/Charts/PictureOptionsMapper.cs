// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Reads and writes <c>c:pictureOptions</c> of a series, a point, a wall and the floor (table 5.6.1, SR-CHM-051, FR-CHM-185).</summary>
internal static class PictureOptionsMapper
{
    private static readonly ChartSchema s_options = new("applyToFront", "applyToSides", "applyToEnd", "pictureFormat", "pictureStackUnit");

    /// <summary>Reads the element that the reader is on.</summary>
    /// <param name="content">The context of the part.</param>
    /// <param name="owner">The node of the parent element.</param>
    /// <returns>The options.</returns>
    public static PictureOptions Read(ChartReadContext content, ChartElement owner)
    {
        ArgumentNullException.ThrowIfNull(content);
        var options = new PictureOptions();
        content.ReadInto(
            owner,
            name =>
            {
                switch (name)
                {
                    case "applyToFront":
                        options = options with { ApplyToFront = content.ReadBoolean(owner) };
                        return true;
                    case "applyToSides":
                        options = options with { ApplyToSides = content.ReadBoolean(owner) };
                        return true;
                    case "applyToEnd":
                        options = options with { ApplyToEnd = content.ReadBoolean(owner) };
                        return true;
                    case "pictureFormat":
                        options = options with { Format = content.ReadToken(owner, ChartSimpleTypes.PictureFormats, PictureFormat.Stretch) };
                        return true;
                    case "pictureStackUnit":
                        options = options with { StackUnit = ReadUnit(content, owner) };
                        return true;
                    default:
                        return false;
                }
            },
            isAlwaysKept: true);
        return options;
    }

    /// <summary>Adds the element.</summary>
    /// <param name="children">The children of the element that has the options.</param>
    /// <param name="options">The options, or <see langword="null"/>.</param>
    public static void Add(ChartChildren children, PictureOptions? options)
    {
        ArgumentNullException.ThrowIfNull(children);
        if (options is null)
        {
            return;
        }

        children.Inline("pictureOptions", s_options, own =>
        {
            own.DeclaredBoolean("applyToFront", options.ApplyToFront, absent: true);
            own.DeclaredBoolean("applyToSides", options.ApplyToSides, absent: true);
            own.DeclaredBoolean("applyToEnd", options.ApplyToEnd, absent: true);
            if (options.Format != PictureFormat.Stretch || own.WasRead("pictureFormat"))
            {
                own.Token("pictureFormat", options.Format, ChartSimpleTypes.PictureFormats);
            }

            if (options.StackUnit != 1 || own.WasRead("pictureStackUnit"))
            {
                own.Double("pictureStackUnit", options.StackUnit);
            }
        });
    }

    private static double ReadUnit(ChartReadContext content, ChartElement owner)
    {
        if (content.PeekDouble() is <= 0)
        {
            content.Report(ChartDiagnostics.InvalidChartValue);
        }

        return content.ReadDouble(owner) is > 0 and { } unit ? unit : 1;
    }
}

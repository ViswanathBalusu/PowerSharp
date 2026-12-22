// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Reads and writes <c>c:layout</c> of the plot area, titles, the legend and labels (table 5.8.3, SR-CHM-072).</summary>
/// <remarks>
/// A layout is a value without a node, so what the file has besides is kept with its owner. The kept content of <c>c:manualLayout</c> also says which children the file had, and an element without it is an
/// automatic layout that is written again where it was.
/// </remarks>
internal static class ManualLayoutMapper
{
    private const string Layout = "layout";
    private const string Manual = "manualLayout";

    private static readonly ChartSchema s_layout = new(Manual);
    private static readonly ChartSchema s_manual = new("layoutTarget", "xMode", "yMode", "wMode", "hMode", "x", "y", "w", "h");

    /// <summary>Reads <c>c:layout</c>.</summary>
    /// <param name="content">The context of the part, on the start tag.</param>
    /// <param name="owner">The element that has the layout.</param>
    /// <param name="isPlotArea">Whether the owner is the plot area; the others have no <c>c:layoutTarget</c>, and one in the file is only kept.</param>
    /// <returns>The layout, or <see langword="null"/> for an automatic one.</returns>
    public static ManualLayout? Read(ChartReadContext content, ChartElement owner, bool isPlotArea = false)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(owner);
        ManualLayout? layout = null;
        content.ReadInto(owner, name =>
        {
            if (name != Manual)
            {
                return false;
            }

            var read = new ManualLayout();
            content.ReadInto(
                owner,
                child =>
                {
                    switch (child)
                    {
                        case "layoutTarget" when isPlotArea:
                            read = read with { Target = content.ReadToken(owner, ChartSimpleTypes.LayoutTargets, LayoutTarget.Outer) };
                            return true;
                        case "xMode":
                            read = read with { XMode = ReadMode() };
                            return true;
                        case "yMode":
                            read = read with { YMode = ReadMode() };
                            return true;
                        case "wMode":
                            read = read with { WidthMode = ReadMode() };
                            return true;
                        case "hMode":
                            read = read with { HeightMode = ReadMode() };
                            return true;
                        case "x":
                            read = read with { X = content.ReadDouble(owner) };
                            return true;
                        case "y":
                            read = read with { Y = content.ReadDouble(owner) };
                            return true;
                        case "w":
                            read = read with { Width = content.ReadDouble(owner) };
                            return true;
                        case "h":
                            read = read with { Height = content.ReadDouble(owner) };
                            return true;
                        default:
                            return false;
                    }
                },
                isAlwaysKept: true);
            layout = read;
            return true;
        });
        return layout;

        LayoutMode ReadMode()
        {
            return content.ReadToken(owner, ChartSimpleTypes.LayoutModes, LayoutMode.Factor);
        }
    }

    /// <summary>Adds <c>c:layout</c>.</summary>
    /// <param name="children">The children of the owner.</param>
    /// <param name="layout">The layout, or <see langword="null"/> for an automatic one.</param>
    /// <param name="name">The name of the element, which data labels also have in their extension.</param>
    public static void Add(ChartChildren children, ManualLayout? layout, string name = Layout)
    {
        ArgumentNullException.ThrowIfNull(children);
        if (layout is null)
        {
            // An element that had no manual layout is content of the file; one that had is gone with the layout.
            if (children.WasRead(name) && !children.HasKept(Manual))
            {
                children.Inline(name, s_layout, null);
            }

            return;
        }

        children.Inline(name, s_layout, own => own.Inline(Manual, s_manual, manual =>
        {
            if (layout.Target != LayoutTarget.Outer || manual.WasRead("layoutTarget"))
            {
                manual.Token("layoutTarget", layout.Target, ChartSimpleTypes.LayoutTargets);
            }

            AddMode(manual, "xMode", layout.XMode);
            AddMode(manual, "yMode", layout.YMode);
            AddMode(manual, "wMode", layout.WidthMode);
            AddMode(manual, "hMode", layout.HeightMode);
            AddNumber(manual, "x", layout.X);
            AddNumber(manual, "y", layout.Y);
            AddNumber(manual, "w", layout.Width);
            AddNumber(manual, "h", layout.Height);
        }));
    }

    private static void AddMode(ChartChildren children, string name, LayoutMode mode)
    {
        if (mode != LayoutMode.Factor || children.WasRead(name))
        {
            children.Token(name, mode, ChartSimpleTypes.LayoutModes);
        }
    }

    private static void AddNumber(ChartChildren children, string name, double? value)
    {
        if (value is { } number)
        {
            children.Double(name, number);
        }
    }
}

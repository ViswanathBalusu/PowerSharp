// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Masters;
using PowerSharp.Formats.Odf.Shapes;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Odf.Slides;

/// <summary>
/// Reads the placeholder attributes of drawing elements and links the placeholders of a slide to those of its layout (FR-ODP-087, FR-ODP-088).
/// </summary>
/// <remarks>
/// A placeholder is linked to the layout placeholder of the same type and ordinal. LibreOffice writes the class <c>outline</c> for every empty content
/// placeholder, whatever kind its page layout asks for (observed with version 26.8: a layout with a title and a chart gives slides with a title and an
/// outline), so a content placeholder without one of its type takes the first content placeholder that no other one uses.
/// </remarks>
internal static class PlaceholderReader
{
    /// <summary>Tells whether the attribute the reader is on belongs to the placeholder mapping.</summary>
    /// <param name="reader">The reader, on an attribute.</param>
    /// <returns><see langword="true"/> for <c>presentation:class</c>, <c>-placeholder</c>, <c>-user-transformed</c> and <c>-style-name</c>.</returns>
    public static bool IsMapped(XmlReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        return OdfNamespaces.Identify(reader.NamespaceURI) == OdfNamespace.Presentation && reader.LocalName is "class" or "placeholder" or "user-transformed" or "style-name";
    }

    /// <summary>Reads the placeholder attributes of the element the reader is on.</summary>
    /// <param name="reader">The reader, on the start tag. It is not moved.</param>
    /// <param name="part">The part.</param>
    /// <param name="styles">The style names of the element.</param>
    /// <param name="bounds">The box of the element, or <see langword="null"/>.</param>
    /// <returns>The placeholder, or <see langword="null"/> for an element without a class or with one that is not in table 5.2 (PS2311).</returns>
    public static OdfPlaceholderFrame? Read(XmlReader reader, OdfPartContext part, OdfShapeStyleRefs styles, Rect2D? bounds)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(part);
        if (OdfNamespaces.GetAttribute(reader, OdfNamespace.Presentation, "class") is not { } value)
        {
            return null;
        }

        DiagnosticLocation? location = part.Locate(reader);
        string presentationClass = value.Trim();
        if (!OdfPlaceholderMap.TryGetType(presentationClass, onTitleLayout: false, out PlaceholderType type))
        {
            ReportUnmatched(part.Scope, presentationClass, location);
            return null;
        }

        _ = OdfBoolean.TryRead(OdfNamespaces.GetAttribute(reader, OdfNamespace.Presentation, "user-transformed"), part.Scope, "presentation:user-transformed", location, out bool transformed);
        _ = OdfBoolean.TryRead(OdfNamespaces.GetAttribute(reader, OdfNamespace.Presentation, "placeholder"), part.Scope, "presentation:placeholder", location, out bool empty);
        return new OdfPlaceholderFrame(presentationClass, type, bounds, transformed, empty, styles, location);
    }

    /// <summary>Gets the list style whose levels the text of a placeholder inherits from its master, or <see langword="null"/> when it inherits none.</summary>
    /// <param name="presentationClass">The class.</param>
    /// <param name="masterPage">The master page.</param>
    /// <returns>The list style.</returns>
    public static ListStyle? InheritedLevels(string presentationClass, OdfMasterPage masterPage)
    {
        ArgumentNullException.ThrowIfNull(masterPage);
        return presentationClass switch
        {
            "title" => masterPage.TextStyles?.Title,
            "outline" or "text" => masterPage.TextStyles?.Body,
            "subtitle" => masterPage.OutlineStyles?.Subtitle,
            "notes" => masterPage.OutlineStyles?.Notes,
            _ => null,
        };
    }

    /// <summary>Makes a shape a placeholder of a master or a layout.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="type">The placeholder type.</param>
    /// <param name="index">The index, or <see langword="null"/> for a title.</param>
    /// <param name="vertical">Whether its text is vertical.</param>
    public static void Mark(Shape shape, PlaceholderType type, uint? index, bool vertical = false)
    {
        ArgumentNullException.ThrowIfNull(shape);
        shape.Placeholder = new Placeholder(type, index, vertical ? PlaceholderOrientation.Vertical : PlaceholderOrientation.Horizontal, PlaceholderSize.Full);
    }

    /// <summary>Tells whether the class is one that a layout or a slide can hold.</summary>
    /// <param name="type">The placeholder type.</param>
    /// <returns><see langword="false"/> for the header and the slide image, which only notes and handouts have.</returns>
    public static bool IsSlideType(PlaceholderType type)
    {
        return type is not (PlaceholderType.Header or PlaceholderType.SlideImage or PlaceholderType.Unknown);
    }

    /// <summary>Finds for each placeholder of a slide its placeholder on the layout.</summary>
    /// <param name="layoutTypes">The types of the layout placeholders, in order; a centered title counts as a title.</param>
    /// <param name="slideTypes">The types of the slide placeholders, in order.</param>
    /// <returns>For each slide placeholder the position of its layout placeholder, or -1 when the layout has none.</returns>
    public static int[] Pair(IReadOnlyList<PlaceholderType> layoutTypes, IReadOnlyList<PlaceholderType> slideTypes)
    {
        ArgumentNullException.ThrowIfNull(layoutTypes);
        ArgumentNullException.ThrowIfNull(slideTypes);
        int[] result = new int[slideTypes.Count];
        bool[] used = new bool[layoutTypes.Count];
        for (int i = 0; i < result.Length; i++)
        {
            result[i] = FirstFree(layoutTypes, used, type => Same(type, slideTypes[i]));
        }

        for (int i = 0; i < result.Length; i++)
        {
            if (result[i] < 0 && IsContent(slideTypes[i]))
            {
                result[i] = FirstFree(layoutTypes, used, IsContent);
            }
        }

        return result;
    }

    /// <summary>Reports a placeholder that no layout placeholder can match (PS2311).</summary>
    /// <param name="scope">The operation scope.</param>
    /// <param name="presentationClass">The class.</param>
    /// <param name="location">Where the element is, or <see langword="null"/>.</param>
    public static void ReportUnmatched(OperationScope scope, string presentationClass, DiagnosticLocation? location)
    {
        ArgumentNullException.ThrowIfNull(scope);
        scope.Diagnostics.Report(DiagnosticDescriptors.PlaceholderCouldNotBeMatched, location, deduplicationKey: "odf.placeholder:" + presentationClass);
    }

    private static int FirstFree(IReadOnlyList<PlaceholderType> types, bool[] used, Func<PlaceholderType, bool> accept)
    {
        for (int i = 0; i < used.Length; i++)
        {
            if (!used[i] && accept(types[i]))
            {
                used[i] = true;
                return i;
            }
        }

        return -1;
    }

    private static bool Same(PlaceholderType left, PlaceholderType right)
    {
        return left == right || (IsTitle(left) && IsTitle(right));
    }

    private static bool IsTitle(PlaceholderType type)
    {
        return type is PlaceholderType.Title or PlaceholderType.CenteredTitle;
    }

    private static bool IsContent(PlaceholderType type)
    {
        return type is PlaceholderType.Body or PlaceholderType.Object or PlaceholderType.Picture or PlaceholderType.Chart or PlaceholderType.Table or PlaceholderType.Diagram;
    }
}

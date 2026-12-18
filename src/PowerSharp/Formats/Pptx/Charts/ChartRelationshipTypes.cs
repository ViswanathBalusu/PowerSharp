// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>
/// One relationship that a chart or chartEx part is about to receive, or already has: its type and the position of the markup that refers to it
/// (spec 16 section 5.1, SR-CHM-006).
/// </summary>
/// <param name="Type">The relationship type, Transitional or Strict.</param>
/// <param name="MarkupOrder">
/// The ordinal of the first reference to the relationship in the document order of the part (images in formatting, <c>c:externalData</c> or
/// <c>cx:externalData</c>, <c>c:legacyDrawingHF</c>, <c>c:userShapes</c>); it decides among the relationships that markup refers to. A relationship
/// that no element refers to uses <see cref="int.MaxValue"/> and comes last.
/// </param>
internal readonly record struct ChartRelationshipRequest(string Type, int MarkupOrder);

/// <summary>
/// The relationship types of the chart parts (spec 16 section 5.1, SR-CHM-008) and the order in which a chart or chartEx part allocates its
/// relationships (SR-CHM-006, FR-PPTX-064).
/// </summary>
/// <remarks>
/// <para>
/// <b>Types.</b> The Office document types (<c>odr:</c>) are written in the Strict class as the Strict prefix with the same name
/// (<see cref="OoxmlNamespaces.ToStrictRelationshipType"/>); the Microsoft types <see cref="ChartStyle"/>, <see cref="ChartColorStyle"/> and
/// <see cref="ChartEx"/> are the same in both classes. <see cref="For"/> gives the spelling of a conformance class, and
/// <see cref="Translate"/> reads either spelling as the Transitional one.
/// </para>
/// <para>
/// <b>Order.</b> A new chart relationship is allocated in the order chart style, chart color style, theme override, then the relationships that
/// markup refers to in document order, so a new chart with the two style parts and a workbook gets <c>rId1</c>, <c>rId2</c> and <c>rId3</c> in that
/// order, as PowerPoint writes it (observed; to be verified by T16.16.01). The same order serves <c>Normalize</c>, which renumbers from
/// <c>rId1</c> (spec 21 section 6.5). Ties are broken by the position in the list that the caller gives, so the result never depends on a sort.
/// </para>
/// </remarks>
internal static class ChartRelationshipTypes
{
    /// <summary>The relationship type of a chart (<c>odr:chart</c>), from any part that has a shape tree.</summary>
    public const string Chart = OoxmlNamespaces.TransitionalRelationshipTypePrefix + "chart";

    /// <summary>The relationship type of an extended chart, from any part that has a shape tree. It is the same in both conformance classes.</summary>
    public const string ChartEx = "http://schemas.microsoft.com/office/2014/relationships/chartEx";

    /// <summary>The relationship type of the style part of a chart or chartEx part. It is the same in both conformance classes.</summary>
    public const string ChartStyle = "http://schemas.microsoft.com/office/2011/relationships/chartStyle";

    /// <summary>The relationship type of the color style part of a chart or chartEx part. It is the same in both conformance classes.</summary>
    public const string ChartColorStyle = "http://schemas.microsoft.com/office/2011/relationships/chartColorStyle";

    /// <summary>The relationship type of the drawing (user shapes) of a chart (<c>odr:chartUserShapes</c>).</summary>
    public const string ChartUserShapes = OoxmlNamespaces.TransitionalRelationshipTypePrefix + "chartUserShapes";

    /// <summary>The relationship type of the theme override of a chart or chartEx part (<c>odr:themeOverride</c>).</summary>
    public const string ThemeOverride = OoxmlNamespaces.TransitionalRelationshipTypePrefix + "themeOverride";

    /// <summary>The relationship type of an embedded workbook (<c>odr:package</c>).</summary>
    public const string Package = OoxmlNamespaces.TransitionalRelationshipTypePrefix + "package";

    /// <summary>The relationship type of an embedded legacy workbook and of an external workbook (<c>odr:oleObject</c>).</summary>
    public const string OleObject = OoxmlNamespaces.TransitionalRelationshipTypePrefix + "oleObject";

    /// <summary>The relationship type of an image in a chart, chartEx or chart drawing part (<c>odr:image</c>).</summary>
    public const string Image = OoxmlNamespaces.TransitionalRelationshipTypePrefix + "image";

    /// <summary>The relationship type of a hyperlink in chart rich text or a chart drawing (<c>odr:hyperlink</c>).</summary>
    public const string Hyperlink = OoxmlNamespaces.TransitionalRelationshipTypePrefix + "hyperlink";

    /// <summary>The relationship type of the header and footer drawing of a chart (<c>odr:vmlDrawing</c>).</summary>
    public const string VmlDrawing = OoxmlNamespaces.TransitionalRelationshipTypePrefix + "vmlDrawing";

    // Ranks of the three relationships that come first, then the rank of everything that markup refers to.
    private const int RankChartStyle = 0;
    private const int RankChartColorStyle = 1;
    private const int RankThemeOverride = 2;
    private const int RankMarkup = 3;

    /// <summary>Gives the spelling of a relationship type in a conformance class (SR-CHM-008).</summary>
    /// <param name="transitionalType">The Transitional type.</param>
    /// <param name="conformance">The conformance class of the package that is written.</param>
    /// <returns>
    /// <paramref name="transitionalType"/> itself for the Transitional class and for the Microsoft types; the Strict spelling of an Office document
    /// type for the Strict class.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="transitionalType"/> is <see langword="null"/>.</exception>
    public static string For(string transitionalType, ConformanceClass conformance)
    {
        ArgumentNullException.ThrowIfNull(transitionalType);
        return conformance == ConformanceClass.Strict ? OoxmlNamespaces.ToStrictRelationshipType(transitionalType) : transitionalType;
    }

    /// <summary>Reads a relationship type of either conformance class as the Transitional type, which every comparison of this chapter uses.</summary>
    /// <param name="relationshipType">The type as read.</param>
    /// <returns>The Transitional type, or <paramref name="relationshipType"/> itself when it has no other form.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="relationshipType"/> is <see langword="null"/>.</exception>
    public static string Translate(string relationshipType)
    {
        return OoxmlNamespaces.ToTransitionalRelationshipType(relationshipType);
    }

    /// <summary>Gives the rank of a relationship type in the allocation order of a chart part: chart style, chart color style, theme override, then markup order.</summary>
    /// <param name="relationshipType">The type, Transitional or Strict.</param>
    /// <returns>0, 1 or 2 for the three leading types and 3 for every other type.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="relationshipType"/> is <see langword="null"/>.</exception>
    public static int Rank(string relationshipType)
    {
        string type = Translate(relationshipType);
        if (string.Equals(type, ChartStyle, StringComparison.Ordinal))
        {
            return RankChartStyle;
        }

        if (string.Equals(type, ChartColorStyle, StringComparison.Ordinal))
        {
            return RankChartColorStyle;
        }

        return string.Equals(type, ThemeOverride, StringComparison.Ordinal) ? RankThemeOverride : RankMarkup;
    }

    /// <summary>Gives the order in which relationships are allocated or numbered: by <see cref="Rank"/>, then by markup order, then by position in <paramref name="requests"/>.</summary>
    /// <param name="requests">The relationships, in any order.</param>
    /// <returns>The indexes into <paramref name="requests"/>, in allocation order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="requests"/> is <see langword="null"/>, or a request has no type.</exception>
    public static int[] Order(IReadOnlyList<ChartRelationshipRequest> requests)
    {
        ArgumentNullException.ThrowIfNull(requests);
        var keys = new (int Rank, int Markup, int Index)[requests.Count];
        int[] order = new int[requests.Count];
        for (int i = 0; i < keys.Length; i++)
        {
            keys[i] = (Rank(requests[i].Type), requests[i].MarkupOrder, i);
            order[i] = i;
        }

        Array.Sort(order, (left, right) => CompareKeys(keys[left], keys[right]));
        return order;
    }

    /// <summary>Allocates the identifiers of new relationships of a chart or chartEx part in the order of <see cref="Order"/> (<c>Preserve</c>, SR-CHM-006).</summary>
    /// <param name="allocator">The allocator of the part, which already holds the identifiers of the loaded relationships.</param>
    /// <param name="requests">The new relationships, in any order.</param>
    /// <returns>The identifier of each request, at the index of the request.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="allocator"/> or <paramref name="requests"/> is <see langword="null"/>.</exception>
    public static string[] AllocateIds(RelationshipIdAllocator allocator, IReadOnlyList<ChartRelationshipRequest> requests)
    {
        ArgumentNullException.ThrowIfNull(allocator);
        int[] order = Order(requests);
        string[] ids = new string[requests.Count];
        foreach (int index in order)
        {
            ids[index] = allocator.Allocate();
        }

        return ids;
    }

    /// <summary>Renumbers the relationships of a chart or chartEx part from <c>rId1</c> in the order of <see cref="Order"/> (<c>Normalize</c>, SR-CHM-006).</summary>
    /// <param name="relationships">The relationships of the part.</param>
    /// <param name="markupOrders">The markup order of each relationship, at the same index; <see cref="int.MaxValue"/> for a relationship that no element refers to.</param>
    /// <returns>The renumbered relationships in the new order and the map from the old identifiers to the new ones.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>, or a relationship is.</exception>
    /// <exception cref="ArgumentException">The two lists differ in length, or two relationships have the same identifier.</exception>
    public static RelationshipRenumbering Normalize(IReadOnlyList<Relationship> relationships, IReadOnlyList<int> markupOrders)
    {
        ArgumentNullException.ThrowIfNull(relationships);
        ArgumentNullException.ThrowIfNull(markupOrders);
        if (relationships.Count != markupOrders.Count)
        {
            throw new ArgumentException("There is not one markup order for each relationship.", nameof(markupOrders));
        }

        var requests = new ChartRelationshipRequest[relationships.Count];
        for (int i = 0; i < requests.Length; i++)
        {
            ArgumentNullException.ThrowIfNull(relationships[i]);
            requests[i] = new ChartRelationshipRequest(relationships[i].Type, markupOrders[i]);
        }

        int[] order = Order(requests);
        var ordered = new Relationship[order.Length];
        for (int i = 0; i < order.Length; i++)
        {
            ordered[i] = relationships[order[i]];
        }

        return RelationshipIdAllocator.Normalize(ordered);
    }

    private static int CompareKeys((int Rank, int Markup, int Index) left, (int Rank, int Markup, int Index) right)
    {
        int result = left.Rank.CompareTo(right.Rank);
        if (result == 0 && left.Rank == RankMarkup)
        {
            result = left.Markup.CompareTo(right.Markup);
        }

        return result != 0 ? result : left.Index.CompareTo(right.Index);
    }
}

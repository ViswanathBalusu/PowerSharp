// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.AgentInterface.Builder;

namespace PowerSharp.AgentInterface.Views;

/// <summary>Says what a layout is good for (FR-AIX-121, spec 07 section 12.1).</summary>
/// <remarks>
/// <para>The type of the layout decides:</para>
/// <list type="table">
/// <listheader><term>Type</term><description>Hint</description></listheader>
/// <item><term><c>title</c></term><description>title</description></item>
/// <item><term><c>secHead</c></term><description>section</description></item>
/// <item><term><c>twoObj</c>, <c>twoColTx</c></term><description>twoColumn</description></item>
/// <item><term><c>twoTxTwoObj</c></term><description>comparison</description></item>
/// <item><term><c>picTx</c></term><description>picture</description></item>
/// <item><term><c>chart</c>, <c>txAndChart</c>, <c>chartAndTx</c></term><description>chart</description></item>
/// <item><term><c>tbl</c></term><description>table</description></item>
/// <item><term><c>objTx</c></term><description>quote</description></item>
/// <item><term><c>blank</c></term><description>blank</description></item>
/// <item><term><c>titleOnly</c></term><description>closing</description></item>
/// <item><term>other known types</term><description>bullets</description></item>
/// </list>
/// <para>
/// A layout that a person made has the type <c>cust</c> or none, so its placeholders decide. Date, footer, slide number and header do not count. The first
/// rule that holds wins: no placeholder is blank; a centered title or subtitle is title; two texts and two objects are comparison; a chart is chart; a table is
/// table; a picture is picture; two content placeholders are twoColumn; one is bullets; a title alone is closing.
/// </para>
/// </remarks>
internal static class UsageHintRules
{
    /// <summary>Gets the hint of a layout.</summary>
    /// <param name="type">The type of the layout.</param>
    /// <param name="roles">The roles of its placeholders.</param>
    internal static SlideKind GetHint(SlideLayoutType type, IEnumerable<PlaceholderType> roles)
    {
        return type switch
        {
            SlideLayoutType.Title => SlideKind.Title,
            SlideLayoutType.SectionHeader => SlideKind.Section,
            SlideLayoutType.TwoObjects or SlideLayoutType.TwoColumnText => SlideKind.TwoColumn,
            SlideLayoutType.TwoTextAndTwoObjects => SlideKind.Comparison,
            SlideLayoutType.PictureWithCaption => SlideKind.Picture,
            SlideLayoutType.Chart or SlideLayoutType.TextAndChart or SlideLayoutType.ChartAndText => SlideKind.Chart,
            SlideLayoutType.Table => SlideKind.Table,
            SlideLayoutType.ObjectWithCaption => SlideKind.Quote,
            SlideLayoutType.Blank => SlideKind.Blank,
            SlideLayoutType.TitleOnly => SlideKind.Closing,
            SlideLayoutType.Custom or SlideLayoutType.Unknown => FromRoles(roles),
            _ => SlideKind.Bullets,
        };
    }

    private static SlideKind FromRoles(IEnumerable<PlaceholderType> roles)
    {
        int titles = 0;
        int texts = 0;
        int objects = 0;
        bool opens = false;
        bool chart = false;
        bool table = false;
        bool picture = false;
        foreach (PlaceholderType role in roles)
        {
            switch (role)
            {
                case PlaceholderType.DateTime or PlaceholderType.Footer or PlaceholderType.SlideNumber or PlaceholderType.Header:
                    break;
                case PlaceholderType.Title:
                    titles++;
                    break;
                case PlaceholderType.CenteredTitle or PlaceholderType.Subtitle:
                    opens = true;
                    break;
                case PlaceholderType.Body:
                    texts++;
                    break;
                default:
                    objects++;
                    chart |= role == PlaceholderType.Chart;
                    table |= role == PlaceholderType.Table;
                    picture |= role is PlaceholderType.Picture or PlaceholderType.ClipArt;
                    break;
            }
        }

        return opens ? SlideKind.Title
            : texts >= 2 && objects >= 2 ? SlideKind.Comparison
            : chart ? SlideKind.Chart
            : table ? SlideKind.Table
            : picture ? SlideKind.Picture
            : texts + objects >= 2 ? SlideKind.TwoColumn
            : texts + objects == 1 ? SlideKind.Bullets
            : titles > 0 ? SlideKind.Closing
            : SlideKind.Blank;
    }
}

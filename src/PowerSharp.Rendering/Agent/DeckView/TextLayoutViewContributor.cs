// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Rendering.Export;
using PowerSharp.Rendering.Fonts;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering;

/// <summary>
/// The Layout fields that only a layout knows, for every text body that a shape or a cell shows (chapter 12 section 12.1, FR-LYT-450): <c>overflow</c> {<c>fits</c>,
/// <c>overflowPt</c>, <c>overflowWidthPt</c> when a line is too wide, <c>lines</c>, <c>visibleLines</c>, <c>firstHidden</c> {<c>paragraph</c>, <c>offset</c>} when lines
/// are hidden}, and <c>autofitComputed</c> {<c>fontScale</c>, <c>lineSpacingReduction</c>} in percent for a body whose text changed since its autofit was computed.
/// </summary>
/// <param name="fonts">The fonts, or <see langword="null"/> for those that the presentation was loaded with (<see cref="LoadOptions.Fonts"/>).</param>
internal sealed class TextLayoutViewContributor(IFontProvider? fonts) : DeckViewContributor<TextBody>
{
    private static readonly DeckViewField s_overflow = new("overflow", DetailLevel.Layout);
    private static readonly DeckViewField s_autofit = new("autofitComputed", DetailLevel.Layout);

    public override IReadOnlyList<DeckViewField> Fields { get; } = [s_overflow, s_autofit];

    protected override void ContributeCore(TextBody node, DeckViewNodeBuilder builder)
    {
        if (builder.Detail < DetailLevel.Layout || PlacedText.TryCreate(node, SharedFonts.For(node.Presentation, fonts), CancellationToken.None) is not { Layout: { } layout })
        {
            return;
        }

        OverflowInfo overflow = layout.Overflow;
        var members = new List<KeyValuePair<string, DeckViewValue>>(6)
        {
            new("fits", DeckViewValue.FromBoolean(overflow.Fits)),
            new("overflowPt", DeckViewValue.FromNumber(Round(overflow.ExcessHeightPt))),
        };
        if (Round(overflow.ExcessWidthPt) > 0)
        {
            members.Add(new("overflowWidthPt", DeckViewValue.FromNumber(Round(overflow.ExcessWidthPt))));
        }

        members.Add(new("lines", DeckViewValue.FromInteger(layout.Lines.Count + overflow.HiddenLineCount)));
        members.Add(new("visibleLines", DeckViewValue.FromInteger(layout.Lines.Count)));
        if (overflow.HiddenLineCount > 0)
        {
            members.Add(new("firstHidden", Object(
                new("paragraph", DeckViewValue.FromInteger(overflow.FirstHiddenParagraph)),
                new("offset", DeckViewValue.FromInteger(overflow.FirstHiddenOffset)))));
        }

        _ = builder.Set(s_overflow, Object([.. members]));
        if (node.IsLayoutDirty && layout.Autofit is { Kind: LayoutAutofitKind.Normal } autofit)
        {
            _ = builder.Set(s_autofit, Object(
                new("fontScale", DeckViewValue.FromNumber(Round(autofit.FontScale * 100))),
                new("lineSpacingReduction", DeckViewValue.FromNumber(Round(autofit.LineSpacingReduction * 100)))));
        }
    }

    internal static DeckViewValue Object(params KeyValuePair<string, DeckViewValue>[] members)
    {
        return DeckViewValue.FromObject(new DeckViewObject(members));
    }

    private static double Round(double value)
    {
        return Math.Max(0, Math.Round(value, 1, MidpointRounding.ToEven));
    }
}

/// <summary>The contributors that describe a deck with what the layout and the fonts tell (chapter 12 section 12.1).</summary>
public static class RenderingDeckView
{
    /// <summary>
    /// Creates the contributors of <see cref="DeckViewContributors.Default"/> with the text layout, font and export fields, for <see cref="DescribeOptions.Contributors"/>.
    /// </summary>
    /// <param name="fonts">The fonts, or <see langword="null"/> for those that the presentation was loaded with (<see cref="LoadOptions.Fonts"/>). Use those that the slides are rendered with.</param>
    /// <returns>The contributors. They can be used from several threads when the fonts can.</returns>
    public static DeckViewContributors CreateContributors(IFontProvider? fonts = null)
    {
        return new DeckViewContributors([
            .. DeckViewContributors.Default.Contributors, new TextLayoutViewContributor(fonts), new MathLayoutViewContributor(fonts), new FontViewContributor(fonts), new DeckFontViewContributor(fonts), new ExportDeckViewContributor(fonts)]);
    }
}

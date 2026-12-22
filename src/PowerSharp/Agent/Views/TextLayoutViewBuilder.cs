// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// The text body fields of the Layout and Full levels (spec 11 section 12.1, FR-TXT-402, FR-TXT-404), as effective values.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><description>
/// Layout: <c>bodyFormat</c> {<c>insets</c> {<c>left</c>, <c>top</c>, <c>right</c>, <c>bottom</c>} as lengths in points, <c>anchor</c>, <c>wrap</c>, and when they are not the usual
/// ones <c>anchorCenter</c>, <c>verticalType</c>, <c>columns</c> with <c>columnSpacing</c> and <c>rtlColumns</c>, <c>rotation</c> in degrees, <c>upright</c>, <c>warp</c>
/// {<c>preset</c>}}, in the names and tokens of <c>setTextBodyFormat</c>; <c>autofit</c> {<c>mode</c>: <c>none</c>, <c>normal</c> or <c>shape</c>, <c>fontScale</c> and
/// <c>lineSpacingReduction</c> in percent}, with the stored scale. Overflow needs a layout provider and is added by chapter 12.
/// </description></item>
/// <item><description>Full: <c>listStyle</c> {<c>default</c>, <c>levels</c>}: which levels the list style of the body itself declares; left out when it declares none.</description></item>
/// </list>
/// </remarks>
internal static class TextLayoutViewBuilder
{
    /// <summary>Gets the contributor of the Layout level.</summary>
    internal static IDeckViewContributor Layout { get; } = new TextBodyLayoutContributor();

    /// <summary>Gets the contributor of the Full level.</summary>
    internal static IDeckViewContributor Full { get; } = new TextBodyFullContributor();

    private sealed class TextBodyLayoutContributor : DeckViewContributor<TextBody>
    {
        private static readonly DeckViewField s_format = new("bodyFormat", DetailLevel.Layout);
        private static readonly DeckViewField s_autofit = new("autofit", DetailLevel.Layout);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_format, s_autofit];

        protected override void ContributeCore(TextBody node, DeckViewNodeBuilder builder)
        {
            if (builder.Detail < DetailLevel.Layout)
            {
                return;
            }

            EffectiveTextBodyProperties body = node.GetEffective();
            _ = builder.Set(s_format, FormatOf(body));
            var autofit = new List<KeyValuePair<string, DeckViewValue>>(3)
            {
                new("mode", DeckViewValue.FromToken(body.Autofit switch
                {
                    Autofit.Normal => "normal",
                    Autofit.Shape => "shape",
                    _ => "none",
                })),
            };
            if (body.Autofit is Autofit.Normal normal)
            {
                if (normal.FontScale is { } scale)
                {
                    autofit.Add(new("fontScale", DeckViewValue.FromNumber(scale.Percent)));
                }

                if (normal.LineSpacingReduction is { } reduction)
                {
                    autofit.Add(new("lineSpacingReduction", DeckViewValue.FromNumber(reduction.Percent)));
                }
            }

            _ = builder.Set(s_autofit, DeckViewValue.FromObject(new DeckViewObject(autofit)));
        }

        private static DeckViewValue FormatOf(EffectiveTextBodyProperties body)
        {
            var members = new List<KeyValuePair<string, DeckViewValue>>(10)
            {
                new("insets", DeckViewValue.FromObject(new DeckViewObject(
                [
                    new("left", TextStyleViewBuilder.PointsOf(body.InsetLeft)),
                    new("top", TextStyleViewBuilder.PointsOf(body.InsetTop)),
                    new("right", TextStyleViewBuilder.PointsOf(body.InsetRight)),
                    new("bottom", TextStyleViewBuilder.PointsOf(body.InsetBottom)),
                ]))),
                new("anchor", TextStyleViewBuilder.TokenOf(body.Anchor)),
                new("wrap", TextStyleViewBuilder.TokenOf(body.Wrap)),
            };
            if (body.AnchorCenter)
            {
                members.Add(new("anchorCenter", DeckViewValue.FromBoolean(true)));
            }

            if (body.VerticalType != VerticalTextKind.Horizontal)
            {
                members.Add(new("verticalType", TextStyleViewBuilder.TokenOf(body.VerticalType)));
            }

            if (body.ColumnCount > 1)
            {
                members.Add(new("columns", DeckViewValue.FromInteger(body.ColumnCount)));
                members.Add(new("columnSpacing", TextStyleViewBuilder.PointsOf(body.ColumnSpacing)));
                if (body.RightToLeftColumns)
                {
                    members.Add(new("rtlColumns", DeckViewValue.FromBoolean(true)));
                }
            }

            if (body.Rotation.Units != 0)
            {
                members.Add(new("rotation", DeckViewValue.FromNumber(body.Rotation.Degrees)));
            }

            if (body.Upright)
            {
                members.Add(new("upright", DeckViewValue.FromBoolean(true)));
            }

            if (body.Warp is { } warp)
            {
                members.Add(new("warp", DeckViewValue.FromObject(new DeckViewObject([new("preset", TextStyleViewBuilder.TokenOf(warp.Preset))]))));
            }

            return DeckViewValue.FromObject(new DeckViewObject(members));
        }
    }

    private sealed class TextBodyFullContributor : DeckViewContributor<TextBody>
    {
        private static readonly DeckViewField s_listStyle = new("listStyle", DetailLevel.Full);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_listStyle];

        protected override void ContributeCore(TextBody node, DeckViewNodeBuilder builder)
        {
            ListStyle style = node.ListStyle;
            List<DeckViewValue> levels = [.. Enumerable.Range(0, ListStyle.LevelCount).Where(level => style.GetLevel(level) is not null).Select(static level => DeckViewValue.FromInteger(level))];
            if (levels.Count == 0 && style.DefaultLevel is null)
            {
                return;
            }

            _ = builder.Set(s_listStyle, DeckViewValue.FromObject(new DeckViewObject(
            [
                new("default", DeckViewValue.FromBoolean(style.DefaultLevel is not null)),
                new("levels", DeckViewValue.FromArray(levels)),
            ])));
        }
    }
}

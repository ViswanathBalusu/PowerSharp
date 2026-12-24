// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Primitives;

namespace PowerSharp.RichText;

/// <summary>Resolves the properties of a text body (spec 11 sections 6.1.4 and 6.1.5, FR-TXT-139).</summary>
internal static class BodyPropertiesResolver
{
    private static readonly ResolutionChain<TextQuery, Angle> s_rotation = Chain(TextBodyProperty.Rotation, TextChain.Value<TextBodyProperties, Angle>(static body => body.Rotation), Angle.Zero);
    private static readonly ResolutionChain<TextQuery, bool> s_spaceFirstLastParagraph = Chain(TextBodyProperty.SpaceFirstLastParagraph, TextChain.Value<TextBodyProperties, bool>(static body => body.SpaceFirstLastParagraph), false);
    private static readonly ResolutionChain<TextQuery, TextVerticalOverflow> s_verticalOverflow =
        Chain(TextBodyProperty.VerticalOverflow, TextChain.Value<TextBodyProperties, TextVerticalOverflow>(static body => body.VerticalOverflow), TextVerticalOverflow.Overflow);

    private static readonly ResolutionChain<TextQuery, TextHorizontalOverflow> s_horizontalOverflow =
        Chain(TextBodyProperty.HorizontalOverflow, TextChain.Value<TextBodyProperties, TextHorizontalOverflow>(static body => body.HorizontalOverflow), TextHorizontalOverflow.Overflow);

    private static readonly ResolutionChain<TextQuery, VerticalTextKind> s_verticalType =
        Chain(TextBodyProperty.VerticalType, TextChain.Value<TextBodyProperties, VerticalTextKind>(static body => body.VerticalType), VerticalTextKind.Horizontal, inCell: true);

    private static readonly ResolutionChain<TextQuery, TextWrapping> s_wrap = Chain(TextBodyProperty.Wrap, TextChain.Value<TextBodyProperties, TextWrapping>(static body => body.Wrap), TextWrapping.Square);
    private static readonly ResolutionChain<TextQuery, Length> s_insetLeft = Chain(TextBodyProperty.InsetLeft, TextChain.Value<TextBodyProperties, Length>(static body => body.InsetLeft), TextDefaults.HorizontalInset);
    private static readonly ResolutionChain<TextQuery, Length> s_insetTop = Chain(TextBodyProperty.InsetTop, TextChain.Value<TextBodyProperties, Length>(static body => body.InsetTop), TextDefaults.VerticalInset);
    private static readonly ResolutionChain<TextQuery, Length> s_insetRight = Chain(TextBodyProperty.InsetRight, TextChain.Value<TextBodyProperties, Length>(static body => body.InsetRight), TextDefaults.HorizontalInset);
    private static readonly ResolutionChain<TextQuery, Length> s_insetBottom = Chain(TextBodyProperty.InsetBottom, TextChain.Value<TextBodyProperties, Length>(static body => body.InsetBottom), TextDefaults.VerticalInset);
    private static readonly ResolutionChain<TextQuery, int> s_columnCount = Chain(TextBodyProperty.ColumnCount, TextChain.Value<TextBodyProperties, int>(static body => body.ColumnCount), 1);
    private static readonly ResolutionChain<TextQuery, Length> s_columnSpacing = Chain(TextBodyProperty.ColumnSpacing, TextChain.Value<TextBodyProperties, Length>(static body => body.ColumnSpacing), Length.Zero);
    private static readonly ResolutionChain<TextQuery, bool> s_rightToLeftColumns = Chain(TextBodyProperty.RightToLeftColumns, TextChain.Value<TextBodyProperties, bool>(static body => body.RightToLeftColumns), false);
    private static readonly ResolutionChain<TextQuery, bool> s_fromWordArt = Chain(TextBodyProperty.FromWordArt, TextChain.Value<TextBodyProperties, bool>(static body => body.FromWordArt), false);
    private static readonly ResolutionChain<TextQuery, TextAnchor> s_anchor = Chain(TextBodyProperty.Anchor, TextChain.Value<TextBodyProperties, TextAnchor>(static body => body.Anchor), TextAnchor.Top);
    private static readonly ResolutionChain<TextQuery, bool> s_anchorCenter = Chain(TextBodyProperty.AnchorCenter, TextChain.Value<TextBodyProperties, bool>(static body => body.AnchorCenter), false);
    private static readonly ResolutionChain<TextQuery, bool> s_forceAntialias = Chain(TextBodyProperty.ForceAntialias, TextChain.Value<TextBodyProperties, bool>(static body => body.ForceAntialias), false);
    private static readonly ResolutionChain<TextQuery, bool> s_upright = Chain(TextBodyProperty.Upright, TextChain.Value<TextBodyProperties, bool>(static body => body.Upright), false);
    private static readonly ResolutionChain<TextQuery, bool> s_compatibleLineSpacing = Chain(TextBodyProperty.CompatibleLineSpacing, TextChain.Value<TextBodyProperties, bool>(static body => body.CompatibleLineSpacing), false);
    private static readonly ResolutionChain<TextQuery, TextWarp?> s_warp = Chain(TextBodyProperty.Warp, TextChain.Optional<TextBodyProperties, TextWarp>(static body => body.Warp), null, inCell: true);
    private static readonly ResolutionChain<TextQuery, Autofit> s_autofit = Chain(TextBodyProperty.Autofit, ResolutionChain.Reference<TextBodyProperties, Autofit>(static body => body.Autofit), TextDefaults.Autofit);

    // The 3D members are inherited as the warp is, but a table cell has none. Only the renderer reads them.
    private static readonly ResolutionChain<TextQuery, Scene3D?> s_scene3D = Chain(nameof(TextBodyProperties.Scene3D), TextChain.Optional<TextBodyProperties, Scene3D>(static body => body.Scene3D), null);
    private static readonly ResolutionChain<TextQuery, Text3DSpec?> s_text3D = Chain(nameof(TextBodyProperties.Text3D), TextChain.Optional<TextBodyProperties, Text3DSpec>(static body => body.Text3D), null);

    /// <summary>Resolves the 3D scene and the 3D format of a text body (FR-TXT-029).</summary>
    internal static (Scene3D? Scene, Text3DSpec? Format) ResolveThreeD(TextBody body)
    {
        var query = new TextQuery(TextScope.Of(body), 0, null, null);
        return (s_scene3D.Resolve(query).Value, s_text3D.Resolve(query).Value);
    }

    /// <summary>Resolves every body property.</summary>
    internal static EffectiveTextBodyProperties Resolve(TextQuery query)
    {
        return new EffectiveTextBodyProperties(query)
        {
            Rotation = s_rotation.Resolve(query).Value,
            SpaceFirstLastParagraph = s_spaceFirstLastParagraph.Resolve(query).Value,
            VerticalOverflow = s_verticalOverflow.Resolve(query).Value,
            HorizontalOverflow = s_horizontalOverflow.Resolve(query).Value,
            VerticalType = s_verticalType.Resolve(query).Value,
            Wrap = s_wrap.Resolve(query).Value,
            InsetLeft = s_insetLeft.Resolve(query).Value,
            InsetTop = s_insetTop.Resolve(query).Value,
            InsetRight = s_insetRight.Resolve(query).Value,
            InsetBottom = s_insetBottom.Resolve(query).Value,
            ColumnCount = s_columnCount.Resolve(query).Value,
            ColumnSpacing = s_columnSpacing.Resolve(query).Value,
            RightToLeftColumns = s_rightToLeftColumns.Resolve(query).Value,
            FromWordArt = s_fromWordArt.Resolve(query).Value,
            Anchor = s_anchor.Resolve(query).Value,
            AnchorCenter = s_anchorCenter.Resolve(query).Value,
            ForceAntialias = s_forceAntialias.Resolve(query).Value,
            Upright = s_upright.Resolve(query).Value,
            CompatibleLineSpacing = s_compatibleLineSpacing.Resolve(query).Value,
            Warp = s_warp.Resolve(query).Value,
            Autofit = s_autofit.Resolve(query).Value,
        };
    }

    internal static EffectiveExplanation Explain(TextBodyProperty property, TextQuery query)
    {
        return property switch
        {
            TextBodyProperty.Rotation => s_rotation.Explain(query),
            TextBodyProperty.SpaceFirstLastParagraph => s_spaceFirstLastParagraph.Explain(query),
            TextBodyProperty.VerticalOverflow => s_verticalOverflow.Explain(query),
            TextBodyProperty.HorizontalOverflow => s_horizontalOverflow.Explain(query),
            TextBodyProperty.VerticalType => s_verticalType.Explain(query),
            TextBodyProperty.Wrap => s_wrap.Explain(query),
            TextBodyProperty.InsetLeft => s_insetLeft.Explain(query),
            TextBodyProperty.InsetTop => s_insetTop.Explain(query),
            TextBodyProperty.InsetRight => s_insetRight.Explain(query),
            TextBodyProperty.InsetBottom => s_insetBottom.Explain(query),
            TextBodyProperty.ColumnCount => s_columnCount.Explain(query),
            TextBodyProperty.ColumnSpacing => s_columnSpacing.Explain(query),
            TextBodyProperty.RightToLeftColumns => s_rightToLeftColumns.Explain(query),
            TextBodyProperty.FromWordArt => s_fromWordArt.Explain(query),
            TextBodyProperty.Anchor => s_anchor.Explain(query),
            TextBodyProperty.AnchorCenter => s_anchorCenter.Explain(query),
            TextBodyProperty.ForceAntialias => s_forceAntialias.Explain(query),
            TextBodyProperty.Upright => s_upright.Explain(query),
            TextBodyProperty.CompatibleLineSpacing => s_compatibleLineSpacing.Explain(query),
            TextBodyProperty.Warp => s_warp.Explain(query),
            TextBodyProperty.Autofit => s_autofit.Explain(query),
            _ => throw new ArgumentOutOfRangeException(nameof(property), property, "The value is not a member of the enumeration."),
        };
    }

    // A table cell takes only the properties marked with inCell from the text body; the others belong to a:tcPr (spec 13).
    private static ResolutionChain<TextQuery, T> Chain<T>(TextBodyProperty property, DeclaredValueReader<TextBodyProperties, T> read, T builtInDefault, bool inCell = false)
    {
        return Chain(property.ToString(), read, builtInDefault, inCell);
    }

    private static ResolutionChain<TextQuery, T> Chain<T>(string property, DeclaredValueReader<TextBodyProperties, T> read, T builtInDefault, bool inCell = false)
    {
        return new ResolutionChain<TextQuery, T>(
            property,
            builtInDefault,
            TextChain.Step(SourceLevel.Declared, query => query.Scope.IsTableCell && !inCell ? null : query.Scope.OwnBody, read),
            TextChain.Step(SourceLevel.Layout, static query => query.Scope.LayoutBody, read),
            TextChain.Step(SourceLevel.Master, static query => query.Scope.MasterBody, read));
    }
}

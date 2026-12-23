// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Tests.Shapes.ShapeDeck;
using static PowerSharp.Tests.Shapes.ShapeEdits;

namespace PowerSharp.Tests.Shapes;

/// <summary>Tests of what ungrouping does with what the group itself has (T09.09.03, FR-SHP-204).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-204")]
public sealed class UngroupPropertyTests
{
    private static readonly GradientFill s_gradient = new(
        [new GradientStop(new Ratio(0), ColorSpec.FromSrgb(255, 0, 0)), new GradientStop(new Ratio(Ratio.UnitsPerWhole), ColorSpec.FromSrgb(0, 0, 255))],
        null,
        null,
        TileFlip.None,
        null);

    private static readonly EffectList s_shadow = EffectList.Empty with
    {
        OuterShadow = new OuterShadow(ColorSpec.FromSrgb(0, 0, 0), new Length(50_800), new Length(38_100), default, new Ratio(Ratio.UnitsPerWhole), new Ratio(Ratio.UnitsPerWhole), default, default, RectAlignment.Bottom, false),
    };

    private static GroupShape AddPlainGroup(ShapeCollection shapes)
    {
        return AddGroup(shapes, new DeclaredGroupTransform(At(0, 0), Sized(1_000_000, 1_000_000), At(0, 0), Sized(1_000_000, 1_000_000), Degrees(0), false, false));
    }

    private static AutoShape AddFilled(ShapeCollection shapes, string name, Fill? fill)
    {
        AutoShape shape = AddBox(shapes, name, Full(0, 0, 100_000, 100_000));
        if (fill is not null)
        {
            shape.Format.Fill = fill;
        }

        return shape;
    }

    [TestMethod]
    public void GroupWithGradientShadowAndAnimation_MaterializesTheFillAndListsTheDrops()
    {
        ShapeDeck deck = NewShapeXml.CreateDeckForDumps();
        GroupShape group = AddPlainGroup(deck.Slide.Shapes.Shapes);
        group.Format.Fill = s_gradient;
        group.Format.Effects = s_shadow;
        AutoShape follows = AddFilled(group.Shapes, "follows", Fill.Group);
        AutoShape own = AddFilled(group.Shapes, "own", Fill.None);
        SlideTiming timing = ((Slide)deck.Slide).GetOrCreateTiming();
        _ = timing.MainSequence.AddEffect(group, EffectPresets.Resolve(EffectType.Fade), EffectTrigger.OnClick);

        UngroupResult result = deck.Slide.Shapes.Ungroup(group);

        Assert.AreEqual(UngroupDrops.Effects | UngroupDrops.Animations, result.Dropped);
        Assert.HasCount(2, result);
        Assert.AreEqual(s_gradient, follows.Format.Fill);
        Assert.AreEqual(Fill.None, own.Format.Fill);
        Assert.IsNull(follows.Format.Effects);
        Assert.IsEmpty(timing.MainSequence.Effects);
    }

    [TestMethod]
    public void NestedGroups_TakeTheFillThroughAGroupWithoutOne_AndStopAtAGroupWithOne()
    {
        ShapeDeck deck = NewShapeXml.CreateDeckForDumps();
        GroupShape group = AddPlainGroup(deck.Slide.Shapes.Shapes);
        group.Format.Fill = s_gradient;
        GroupShape silent = AddPlainGroup(group.Shapes);
        AutoShape through = AddFilled(silent.Shapes, "through", Fill.Group);
        GroupShape painted = AddPlainGroup(group.Shapes);
        painted.Format.Fill = Fill.None;
        AutoShape stays = AddFilled(painted.Shapes, "stays", Fill.Group);

        UngroupResult result = deck.Slide.Shapes.Ungroup(group);

        Assert.AreEqual(UngroupDrops.None, result.Dropped);
        Assert.AreEqual(s_gradient, through.Format.Fill);
        Assert.AreEqual(Fill.Group, stays.Format.Fill);
    }

    [TestMethod]
    public void GroupWithoutItsOwnFill_LeavesTheGroupFillOfItsShapes_AndListsTheHyperlink()
    {
        ShapeDeck deck = NewShapeXml.CreateDeckForDumps();
        GroupShape group = AddPlainGroup(deck.Slide.Shapes.Shapes);
        group.ClickAction = Hyperlink.None;
        AutoShape follows = AddFilled(group.Shapes, "follows", Fill.Group);

        UngroupResult result = deck.Slide.Shapes.Ungroup(group);

        Assert.AreEqual(UngroupDrops.Hyperlinks, result.Dropped);
        Assert.AreEqual(Fill.Group, follows.Format.Fill);
    }
}

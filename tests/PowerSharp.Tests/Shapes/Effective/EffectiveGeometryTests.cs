// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Effective;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes.Effective;

/// <summary>
/// Tests of the effective geometry (T09.06.02, spec 09 section 6.1, FR-SHP-061, IR-SHP-009): each level as the source, the geometry as one unit with its
/// adjust values, the default, and the cache.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-061")]
[Requirement("IR-SHP-009")]
public sealed class EffectiveGeometryTests
{
    private static readonly PresetGeometry s_rect = PresetGeometry.Create(PresetShape.Rectangle);
    private static readonly PresetGeometry s_ellipse = PresetGeometry.Create(PresetShape.Ellipse);
    private static readonly PresetGeometry s_rounded = PresetGeometry.Create(PresetShape.RoundRectangle).WithAdjustment("adj", 40_000);

    private static void AssertGeometry(ShapeGeometry expected, SourceLevel source, ModelNode? node, EffectiveValue<ShapeGeometry> actual)
    {
        Assert.AreEqual(expected, actual.Value);
        Assert.AreEqual(source, actual.Source);
        Assert.AreSame(node, actual.SourceNode);
    }

    [TestMethod]
    public void Placeholder_InheritsRoundRectWithItsAdjustment_FromTheLayout()
    {
        var deck = new ShapeDeck();
        AutoShape master = ShapeDeck.Add(deck.Master, new AutoShape(), PlaceholderType.Title, geometry: s_ellipse);
        AutoShape layout = ShapeDeck.Add(deck.Layout, new AutoShape(), PlaceholderType.Title, geometry: s_rounded);
        AutoShape shape = ShapeDeck.Add(deck.Slide, new AutoShape(), PlaceholderType.Title);

        EffectiveValue<ShapeGeometry> geometry = new EffectiveGeometryResolver(ShapeDeck.Chain(shape, layout, master)).Get(shape);

        AssertGeometry(s_rounded, SourceLevel.Layout, layout, geometry);
        Assert.AreEqual(40_000, ((PresetGeometry)geometry.Value).GetAdjustment("adj"));
    }

    [TestMethod]
    public void Placeholder_InheritsFromTheMaster_WhenTheLayoutDeclaresNone()
    {
        var deck = new ShapeDeck();
        AutoShape master = ShapeDeck.Add(deck.Master, new AutoShape(), PlaceholderType.Title, geometry: s_ellipse);
        AutoShape layout = ShapeDeck.Add(deck.Layout, new AutoShape(), PlaceholderType.Title);
        AutoShape shape = ShapeDeck.Add(deck.Slide, new AutoShape(), PlaceholderType.Title);

        AssertGeometry(s_ellipse, SourceLevel.Master, master, new EffectiveGeometryResolver(ShapeDeck.Chain(shape, layout, master)).Get(shape));

        // The same through the chain of the model.
        AssertGeometry(s_ellipse, SourceLevel.Master, master, layout.GetEffectiveGeometry());
        Assert.IsNull(layout.Geometry);
    }

    [TestMethod]
    public void Geometry_IsOneUnit_AdjustmentsOfAWeakerLevelDoNotApply()
    {
        var deck = new ShapeDeck();
        _ = ShapeDeck.Add(deck.Master, new AutoShape(), PlaceholderType.Title, geometry: s_rounded);
        AutoShape layout = ShapeDeck.Add(deck.Layout, new AutoShape(), PlaceholderType.Title, geometry: PresetGeometry.Create(PresetShape.RoundRectangle));

        EffectiveValue<ShapeGeometry> geometry = layout.GetEffectiveGeometry();

        AssertGeometry(PresetGeometry.Create(PresetShape.RoundRectangle), SourceLevel.Declared, layout, geometry);

        // 16667 is the default of adj in presetShapeDefinitions.xml.
        Assert.AreEqual(16_667, ((PresetGeometry)geometry.Value).GetAdjustment("adj"));
    }

    [TestMethod]
    public void CustomGeometry_IsInheritedWhole()
    {
        var deck = new ShapeDeck();
        var custom = s_ellipse.ToCustomGeometry(new(100), new(200));
        AutoShape master = ShapeDeck.Add(deck.Master, new AutoShape(), PlaceholderType.Title, geometry: custom);
        AutoShape layout = ShapeDeck.Add(deck.Layout, new AutoShape(), PlaceholderType.Title);

        AssertGeometry(custom, SourceLevel.Master, master, layout.GetEffectiveGeometry());
    }

    [TestMethod]
    public void NothingDeclared_IsRect_AndLineForAConnector()
    {
        var deck = new ShapeDeck();
        _ = ShapeDeck.Add(deck.Master, new AutoShape(), PlaceholderType.Title, geometry: s_ellipse);

        AssertGeometry(s_rect, SourceLevel.BuiltInDefault, null, ShapeDeck.Add(deck.Layout, new AutoShape()).GetEffectiveGeometry());
        AssertGeometry(s_rect, SourceLevel.BuiltInDefault, null, ShapeDeck.Add(deck.Layout, new AutoShape(), PlaceholderType.Body).GetEffectiveGeometry());
        AssertGeometry(s_rect, SourceLevel.BuiltInDefault, null, ShapeDeck.Add(deck.Slide, new PictureFrame()).GetEffectiveGeometry());
        AssertGeometry(s_rect, SourceLevel.BuiltInDefault, null, new AutoShape().GetEffectiveGeometry());
        AssertGeometry(PresetGeometry.Create(PresetShape.Line), SourceLevel.BuiltInDefault, null, ShapeDeck.Add(deck.Slide, new Connector()).GetEffectiveGeometry());
    }

    [TestMethod]
    public void Picture_AndConnector_ReportTheirOwnGeometry()
    {
        var deck = new ShapeDeck();
        PictureFrame picture = ShapeDeck.Add(deck.Slide, new PictureFrame(), geometry: s_ellipse);
        Connector connector = ShapeDeck.Add(deck.Slide, new Connector(), geometry: PresetGeometry.Create(PresetShape.CurvedConnector3));

        AssertGeometry(s_ellipse, SourceLevel.Declared, picture, picture.GetEffectiveGeometry());
        AssertGeometry(PresetGeometry.Create(PresetShape.CurvedConnector3), SourceLevel.Declared, connector, connector.GetEffectiveGeometry());
    }

    [TestMethod]
    public void Cache_FollowsEveryLevel_AndUndo()
    {
        var deck = new ShapeDeck();
        AutoShape master = ShapeDeck.Add(deck.Master, new AutoShape(), PlaceholderType.Title, geometry: s_ellipse);
        AutoShape layout = ShapeDeck.Add(deck.Layout, new AutoShape(), PlaceholderType.Title);
        AssertGeometry(s_ellipse, SourceLevel.Master, master, layout.GetEffectiveGeometry());

        master.Geometry = s_rounded;
        AssertGeometry(s_rounded, SourceLevel.Master, master, layout.GetEffectiveGeometry());

        layout.Geometry = s_rect;
        AssertGeometry(s_rect, SourceLevel.Declared, layout, layout.GetEffectiveGeometry());

        Assert.IsNotNull(deck.Presentation.History!.Undo());
        AssertGeometry(s_rounded, SourceLevel.Master, master, layout.GetEffectiveGeometry());
    }

    [TestMethod]
    public void CurrentValue_IsReadWithoutAllocating()
    {
        var deck = new ShapeDeck();
        _ = ShapeDeck.Add(deck.Master, new AutoShape(), PlaceholderType.Title, geometry: s_ellipse);
        AutoShape layout = ShapeDeck.Add(deck.Layout, new AutoShape(), PlaceholderType.Title);
        for (int i = 0; i < 100; i++)
        {
            _ = layout.GetEffectiveGeometry();
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1_000; i++)
        {
            _ = layout.GetEffectiveGeometry();
        }

        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}

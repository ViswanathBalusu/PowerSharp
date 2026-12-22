// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using static PowerSharp.Tests.Shapes.ShapeDeck;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// Tests of the connector ends after a geometry change (T09.29.04, FR-SHP-088). An ellipse has 8 connection sites and a rectangle 4
/// (presetShapeDefinitions of ECMA-376 Part 1).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-088")]
public sealed class GeometryChangeConnectorTests
{
    private static (ShapeDeck Deck, AutoShape Target, Connector Connector) NewGlued(int startSite, int endSite)
    {
        var deck = new ShapeDeck();
        AutoShape target = Add(deck.Slide, new AutoShape(), transform: Full(0, 0, 100, 100), geometry: PresetGeometry.Create(PresetShape.Ellipse));
        Connector connector = Add(deck.Slide, new Connector(), transform: Full(0, 0, 100, 100));
        connector.Start = new ConnectionEnd(target.Id, startSite);
        connector.End = new ConnectionEnd(target.Id, endSite);
        return (deck, target, connector);
    }

    [TestMethod]
    public void OnlyTheEndsWithoutASiteAreFreed_InTheSameUndoStep()
    {
        (ShapeDeck deck, AutoShape target, Connector connector) = NewGlued(2, 5);
        long version = deck.Presentation.Version;

        target.Geometry = PresetGeometry.Create(PresetShape.Rectangle);

        Assert.AreEqual(new ConnectionEnd(target.Id, 2), connector.Start);
        Assert.IsNull(connector.End);
        Assert.AreEqual(version + 1, deck.Presentation.Version);

        Assert.IsNotNull(deck.Presentation.History!.Undo());
        Assert.AreEqual(PresetShape.Ellipse, ((PresetGeometry)target.Geometry).Preset);
        Assert.AreEqual(new ConnectionEnd(target.Id, 5), connector.End);
    }

    [TestMethod]
    public void RemovingTheGeometry_LeavesTheSitesOfTheRectangle()
    {
        (_, AutoShape target, Connector connector) = NewGlued(3, 4);

        target.DeclaredGeometry = null;

        Assert.AreEqual(new ConnectionEnd(target.Id, 3), connector.Start);
        Assert.IsNull(connector.End);
    }

    [TestMethod]
    public void AGeometryWithoutSites_FreesBothEnds_ButNotAnEndThatNeverHadASite()
    {
        (_, AutoShape target, Connector connector) = NewGlued(0, 20);

        target.Geometry = new CustomGeometryBuilder().BeginPath().MoveTo(Length.Zero, Length.Zero).LineTo(new Length(10), new Length(10)).Build();

        Assert.IsNull(connector.Start);
        Assert.AreEqual(new ConnectionEnd(target.Id, 20), connector.End);
    }

    [TestMethod]
    public void MoreSitesAndOtherShapes_KeepTheirEnds()
    {
        (ShapeDeck deck, AutoShape target, Connector connector) = NewGlued(1, 7);
        AutoShape other = Add(deck.Slide, new AutoShape(), transform: Full(500, 0, 100, 100), geometry: PresetGeometry.Create(PresetShape.Ellipse));

        other.Geometry = PresetGeometry.Create(PresetShape.Rectangle);
        target.Geometry = PresetGeometry.Create(PresetShape.Ellipse);

        Assert.AreEqual(new ConnectionEnd(target.Id, 1), connector.Start);
        Assert.AreEqual(new ConnectionEnd(target.Id, 7), connector.End);
    }
}

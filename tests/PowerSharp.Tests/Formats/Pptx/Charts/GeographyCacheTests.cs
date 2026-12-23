// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Linq;
using System.Text;
using PowerSharp.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>The outlines of the regions of maps, which nothing decodes or fetches (T16.14.07).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-107")]
[Requirement("FR-CHM-218")]
public sealed class GeographyCacheTests
{
    private const string Binary = "1HpZc+M4kuZf";

    private static string Space(string cache, string attributes = " projectionType=\"albers\" viewedRegionType=\"countryRegion\" cultureLanguage=\"en-US\" cultureRegion=\"US\" attribution=\"Powered by nobody\"")
    {
        return ChartExText.Space(ChartExText.Series("regionMap", after: "<cx:layoutPr><cx:regionLabelLayout val=\"showAll\"/><cx:geography" + attributes + (cache.Length == 0 ? "/>" : ">" + cache + "</cx:geography>") + "</cx:layoutPr>"));
    }

    [TestMethod]
    public void AMap_HasItsSettings()
    {
        var map = (RegionMapSettings)ChartExText.RoundTrip(Space("<cx:geoCache provider=\"{E9337A44-BEBE-4D9F-B70C-5C5E7DAFC167}\"><cx:binary>" + Binary + "</cx:binary></cx:geoCache>")).Series.Single().Extended!;
        Assert.AreEqual((RegionMapProjection.Albers, RegionMapArea.CountryRegion, RegionLabelLayout.ShowAll), (map.Projection, map.Area, map.RegionLabels));
        Assert.AreEqual(("en-US", "US", "Powered by nobody"), (map.CultureLanguage, map.CultureRegion, map.Attribution));
        Assert.AreEqual(("{E9337A44-BEBE-4D9F-B70C-5C5E7DAFC167}", true), (map.Cache!.Provider, map.Cache.IsBinary));
    }

    [TestMethod]
    [DataRow("<cx:geoCache provider=\"p\"><cx:binary>" + Binary + "</cx:binary></cx:geoCache>", Binary, true)]
    [DataRow("<cx:geoCache provider=\"p\"><cx:clear><cx:geoLocationQueryResults/></cx:clear></cx:geoCache>", null, false)]
    public void TheCache_StaysTheSameAfterAnEdit(string cache, string? content, bool isBinary)
    {
        using Presentation presentation = ChartExText.Deck(Space(cache)).Load();
        Chart chart = ChartDeck.FrameOf(presentation).Chart;
        var map = (RegionMapSettings)chart.Series.Single().Extended!;
        GeoCacheBlob blob = map.Cache!;
        Assert.AreEqual(isBinary, blob.IsBinary);
        if (content is not null)
        {
            using var reader = new StreamReader(presentation.Blobs.Get(blob.Content).OpenRead(), Encoding.UTF8);
            Assert.AreEqual(content, reader.ReadToEnd());
        }

        var numbers = new NumericValueStore();
        _ = numbers.TryAdd(0, 9);
        chart.Series.Single().Values.LoadContent(ChartValueContent.OfNumbers("Sheet1!$B$2", "General", 1, numbers));
        map.Projection = RegionMapProjection.Miller;
        Assert.Contains(cache, ChartExText.Write(chart));
        using Presentation again = PageRoundTrip.Load(ChartDeck.Save(presentation));
        var read = (RegionMapSettings)ChartDeck.FrameOf(again).Chart.Series.Single().Extended!;
        Assert.AreEqual((blob, RegionMapProjection.Miller), (read.Cache, read.Projection));
        Assert.AreEqual(9d, ChartDeck.FrameOf(again).Chart.Series.Single().Values[0].Number);
    }

    [TestMethod]
    public void AMapWithoutACache_HasNone()
    {
        Assert.IsNull(((RegionMapSettings)ChartExText.RoundTrip(Space(string.Empty)).Series.Single().Extended!).Cache);
        Assert.IsNull(((RegionMapSettings)ChartExText.RoundTrip(ChartExText.Space(ChartExText.Series("regionMap"))).Series.Single().Extended!).Cache);
    }

    [TestMethod]
    public void NewSettings_HaveTheAttributesThatTheSchemaRequires()
    {
        Chart chart = ChartExText.Load(ChartExText.Space(ChartExText.Series("regionMap")));
        ((RegionMapSettings)chart.Series.Single().Extended!).Area = RegionMapArea.World;
        Assert.Contains("<cx:geography viewedRegionType=\"world\" cultureLanguage=\"\" cultureRegion=\"\" attribution=\"\"/>", ChartExText.Write(chart));
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace PowerSharp.Conformance.Charts.Data;

[TestClass]
public sealed class RefreshManifestTests
{
    [TestMethod]
    public void EveryFixtureRecordsCellsAndCaches()
    {
        foreach (string name in RefreshManifest.Names)
        {
            JsonElement fixture = RefreshManifest.Fixture(name);

            Assert.IsGreaterThan(0, fixture.GetProperty("cells").GetArrayLength(), name);
            Assert.IsTrue(fixture.GetProperty("plotVisOnly").GetString() is "0" or "1", name);
            Assert.IsGreaterThan(0, fixture.GetProperty("series").GetArrayLength(), name);
            foreach (JsonElement series in fixture.GetProperty("series").EnumerateArray())
            {
                string[] recorded = [.. RefreshManifest.SeriesDimensions.Where(dimension => series.TryGetProperty(dimension, out _))];
                Assert.IsTrue(recorded.Contains("values") || recorded.Contains("y"), name);
                foreach (string dimension in recorded)
                {
                    Assert.IsTrue(series.GetProperty(dimension).TryGetProperty("f", out _), name + " " + dimension);
                }
            }
        }
    }

    [TestMethod]
    public void TheCasesOfTheTaskAreThere()
    {
        foreach (string name in new[] { "hidden-True", "hidden-False", "values", "dispna", "categories-mixed", "format-first", "multilevel-True", "multilevel-False", "scatter" })
        {
            CollectionAssert.Contains(RefreshManifest.Names.ToArray(), name);
        }

        StringAssert.StartsWith(RefreshManifest.Root.GetProperty("tool").GetString(), "Excel 16.0", System.StringComparison.Ordinal);
    }
}

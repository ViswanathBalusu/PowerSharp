// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Text.Json;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;

#pragma warning disable CA1861

namespace PowerSharp.Tests.Charts.Binding;

[TestClass]
public sealed class JsonBindingTests
{
    private static ChartSourceData Read(string json, JsonBindingOptions? options = null)
    {
        using var document = JsonDocument.Parse(json);
        var binding = ChartDataBinding.FromJson(document.RootElement, options);
        return binding.Read(CancellationToken.None);
    }

    [TestMethod]
    public void ObjectsTakeTheFirstTextAndTheNumbersInOrder()
    {
        ChartSourceData data = Read("""[{"id":1,"q":"Q1","b":2},{"q":"Q2","id":2,"a":3,"b":null}]""");
        CollectionAssert.AreEqual(new[] { "Q1", "Q2" }, data.Categories.ToArray());
        CollectionAssert.AreEqual(new[] { "id", "b", "a" }, data.Series.Select(static series => series.Name).ToArray());
        CollectionAssert.AreEqual(new double?[] { 2, null }, data.Series[1].Values.ToArray());
        CollectionAssert.AreEqual(new double?[] { null, 3 }, data.Series[2].Values.ToArray());
    }

    [TestMethod]
    public void ColumnsByPointerAndFields()
    {
        ChartSourceData data = Read("""{"x/y":[{"year":[2024,2025],"v":[1,2],"w":[3,4]}]}""", new JsonBindingOptions { JsonPointer = "/x~1y/0", CategoryField = "year", SeriesFields = ["w"] });
        CollectionAssert.AreEqual(new[] { 2024.0, 2025.0 }, data.CategoryNumbers!.ToArray());
        Assert.AreEqual("w", data.Series.Single().Name);
        CollectionAssert.AreEqual(new double?[] { 3, 4 }, data.Series[0].Values.ToArray());
    }

    [TestMethod]
    public void TextsAreNumbersOnlyWithCoercion()
    {
        const string Json = """[{"q":"Q1","a":"5"}]""";
        Assert.AreEqual("seriesFields", Read(Json).Rejections.Single().Member);
        Assert.AreEqual((1, 2), Read(Json, new JsonBindingOptions { SeriesFields = ["a"] }) is { Rejections: [var cell] } ? (cell.Row, cell.Column) : default);
        ChartSourceData coerced = Read(Json, new JsonBindingOptions { CoerceStrings = true });
        Assert.AreEqual(5, coerced.Series[0].Values[0]);
        Assert.AreEqual(new ChartCoercedValue(1, 2, "5", 5), coerced.Coercions.Single());
    }

    [TestMethod]
    [DataRow("""{"a":[1],"b":[1,2]}""", "value")]
    [DataRow("""[]""", "value")]
    [DataRow("""[{"a":1}]""", "categoryField")]
    [DataRow("""[{"q":"x","a":true}]""", "seriesFields")]
    public void UnusableDataIsRejected(string json, string member)
    {
        Assert.AreEqual(member, Read(json).Rejections.First().Member);
    }

    [TestMethod]
    public void APointerThatSelectsNothingIsRejected()
    {
        Assert.AreEqual("pointer", Read("[]", new JsonBindingOptions { JsonPointer = "/no" }).Rejections.Single().Member);
    }

    [TestMethod]
    public void ManyDifferentMembersAreRefusedBeforeTheRowsAreMade()
    {
        string json = "[" + string.Join(',', Enumerable.Range(0, 2000).Select(static i => "{\"k" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\":1}")) + "]";
        Assert.HasCount(1, Read(json).Rejections);
    }
}

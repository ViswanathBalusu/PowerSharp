// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;

#pragma warning disable CA1861

namespace PowerSharp.Tests.Charts.Binding;

[TestClass]
public sealed class CsvBindingTests
{
    private static ChartSourceData Read(string csv, CsvBindingOptions? options = null)
    {
        return ChartDataBinding.FromCsv(csv, options).Read(CancellationToken.None);
    }

    [TestMethod]
    public void QuotesLineBreaksAndBlanks()
    {
        ChartSourceData data = Read("\uFEFFq,\"North \"\"N\"\"\",South\r\n\"Q\r\n1\",1.5,\r\nQ2,,-2e1\r\n");
        CollectionAssert.AreEqual(new[] { "Q\r\n1", "Q2" }, data.Categories.ToArray());
        CollectionAssert.AreEqual(new[] { "North \"N\"", "South" }, data.Series.Select(static series => series.Name).ToArray());
        CollectionAssert.AreEqual(new double?[] { 1.5, null }, data.Series[0].Values.ToArray());
        CollectionAssert.AreEqual(new double?[] { null, -20 }, data.Series[1].Values.ToArray());
        Assert.IsEmpty(data.Rejections);
    }

    [TestMethod]
    public void DelimiterCultureCategoryColumnAndNoHeader()
    {
        var comma = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        comma.NumberFormat.NumberDecimalSeparator = ",";
        comma.NumberFormat.NumberGroupSeparator = ".";
        ChartSourceData data = Read("a;q;b\n1.234,5;x;2", new CsvBindingOptions { Delimiter = ';', Culture = comma, CategoryColumn = "q" });
        CollectionAssert.AreEqual(new[] { "x" }, data.Categories.ToArray());
        Assert.AreEqual(1234.5, data.Series[0].Values[0]);
        Assert.AreEqual(2, data.Series[1].Values[0]);
        ChartSourceData bare = Read("x,1\ny,2", new CsvBindingOptions { HasHeaderRow = false });
        Assert.AreEqual("Series 1", bare.Series[0].Name);
        CollectionAssert.AreEqual(new[] { "x", "y" }, bare.Categories.ToArray());
    }

    [TestMethod]
    public void RejectionsNameRowAndColumn()
    {
        ChartSourceData data = Read("q,a,b\nQ1,1,many\nQ2,NaN,2");
        CollectionAssert.AreEquivalent(new[] { (2, 3), (3, 2) }, data.Rejections.Select(static item => (item.Row, item.Column)).ToArray());
        Assert.AreEqual((2, 1), Read("q,a\n\"open,1") is { Rejections: [var open] } ? (open.Row, open.Column) : default);
        Assert.HasCount(1, Read("q,a\nQ1").Rejections);
        Assert.HasCount(1, Read("q\nQ1").Rejections);
        Assert.HasCount(1, Read("q,a\nQ1,1", new CsvBindingOptions { CategoryColumn = "no" }).Rejections);
    }

    [TestMethod]
    public void OptionsThatCannotWorkThrow()
    {
        _ = Assert.Throws<ArgumentException>(() => ChartDataBinding.FromCsv("a", new CsvBindingOptions { Delimiter = '"' }));
        _ = Assert.Throws<OperationCanceledException>(() => ChartDataBinding.FromCsv("q,a\n" + new string(',', 10_000)).Read(new CancellationToken(true)));
    }
}

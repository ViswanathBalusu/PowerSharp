// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;

#pragma warning disable CA1861

namespace PowerSharp.Tests.Charts.Binding;

[TestClass]
public sealed class RowBindingTests
{
    [TestMethod]
    public void TypedRowsKeepDates()
    {
        ChartSourceData data = ChartDataBinding.FromRows(["day", "n", "m"], [[new DateOnly(2026, 1, 2), 3, 1.5m], [new DateOnly(2026, 1, 3), null, 2L]]).Read(CancellationToken.None);
        CollectionAssert.AreEqual(new[] { new DateOnly(2026, 1, 2), new DateOnly(2026, 1, 3) }, data.CategoryDates!.ToArray());
        CollectionAssert.AreEqual(new double?[] { 3, null }, data.Series[0].Values.ToArray());
        CollectionAssert.AreEqual(new double?[] { 1.5, 2 }, data.Series[1].Values.ToArray());
    }

    [TestMethod]
    public void TextsAndShortRowsAreRejected()
    {
        Assert.AreEqual((1, 2), ChartDataBinding.FromRows(["q", "n"], [["a", "1"]]).Read(CancellationToken.None) is { Rejections: [var cell] } ? (cell.Row, cell.Column) : default);
        Assert.HasCount(1, ChartDataBinding.FromRows(["q", "n"], [["a"]]).Read(CancellationToken.None).Rejections);
        Assert.HasCount(1, ChartDataBinding.FromRows(["q", "n"], [["a", 1]], new RowBindingOptions { SeriesColumns = ["no"] }).Read(CancellationToken.None).Rejections);
    }

    [TestMethod]
    public void DataTableColumnsMapAndNullsAreBlanks()
    {
        using var table = new DataTable { Locale = CultureInfo.InvariantCulture };
        _ = table.Columns.Add("n", typeof(int));
        _ = table.Columns.Add("q", typeof(string));
        _ = table.Rows.Add(1, "a");
        _ = table.Rows.Add(DBNull.Value, "b");
        ChartSourceData data = ChartDataBinding.FromDataTable(table, new TableBindingOptions { CategoryColumn = "q" }).Read(CancellationToken.None);
        CollectionAssert.AreEqual(new[] { "a", "b" }, data.Categories.ToArray());
        CollectionAssert.AreEqual(new double?[] { 1, null }, data.Series.Single().Values.ToArray());
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Charts.Model;

/// <summary>Tests of the values of a dimension (T16.01.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-060")]
[Requirement("FR-CHM-061")]
[Requirement("FR-CHM-064")]
[Requirement("FR-CHM-067")]
[Requirement("FR-CHM-068")]
public sealed class ChartValuesTests
{
    [TestMethod]
    public void New_HasNoSource()
    {
        var values = new ChartValues(ChartDimension.Values);

        Assert.AreEqual(ChartValueSource.None, values.Source);
        Assert.AreEqual((0, 0, false), (values.PointCount, values.LevelCount, values.IsNumeric));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => values[0]);
        foreach (ChartValue value in values)
        {
            Assert.Fail("There is no value, but got " + value);
        }
    }

    [TestMethod]
    public void Content_HasOneSource()
    {
        var values = new ChartValues(ChartDimension.Values);
        values.SetContent(ChartValueContent.OfNumbers("'My sheet'!$B$2:$B$4", "0.0", 3, new NumericValueStore()));
        Assert.AreEqual((ChartValueSource.Reference, "'My sheet'!$B$2:$B$4", "0.0", true), (values.Source, values.Formula, values.FormatCode, values.IsNumeric));

        values.SetContent(ChartValueContent.OfTexts(null, 2, ["a", "b"]));

        Assert.AreEqual((ChartValueSource.StringLiterals, null, null, false), (values.Source, values.Formula, values.FormatCode, values.IsNumeric));
        Assert.AreEqual("b", values[1].Text);
    }

    [TestMethod]
    public void MissingPoints_AreBlank()
    {
        var numbers = new NumericValueStore();
        Assert.IsTrue(numbers.TryAdd(70, 7.5, "0%"));
        Assert.IsTrue(numbers.TryAddError(2, "#N/A"));
        Assert.IsFalse(numbers.TryAdd(70, 1));
        Assert.IsFalse(numbers.TryAdd(2, 1));
        var values = new ChartValues(ChartDimension.Values);
        values.SetContent(ChartValueContent.OfNumbers("A1:A100", null, 100, numbers));

        Assert.AreEqual(71, numbers.Length);
        Assert.AreEqual(new ChartValue(ChartValueKind.Number, 7.5, null, "0%"), values[70]);
        Assert.AreEqual(new ChartValue(ChartValueKind.Error, 0, "#N/A", null), values[2]);
        Assert.AreEqual(ChartValue.Blank, values[0]);
        Assert.AreEqual(ChartValue.Blank, values[99]);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => values[100]);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => values.GetValue(0, 1));
    }

    [TestMethod]
    public void Enumeration_AllocatesNothing()
    {
        const int Count = 10000;
        var numbers = new NumericValueStore(Count);
        for (int index = 0; index < Count; index++)
        {
            _ = numbers.TryAdd(index, index);
        }

        var values = new ChartValues(ChartDimension.Values);
        values.SetContent(ChartValueContent.OfNumbers(null, null, Count, numbers));
        _ = Sum(values);

        long before = GC.GetAllocatedBytesForCurrentThread();
        (int count, double sum) = Sum(values);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.AreEqual(0, allocated);
        Assert.AreEqual(Count, count);
        Assert.AreEqual(49995000, sum);

        static (int Count, double Sum) Sum(ChartValues source)
        {
            int count = 0;
            double sum = 0;
            foreach (ChartValue value in source)
            {
                count++;
                sum += value.Number;
            }

            return (count, sum);
        }
    }

    [TestMethod]
    [Requirement("FR-CHM-065")]
    public void Stale_IsOnlyAReferenceAndEndsWithNewContent()
    {
        var values = new ChartValues(ChartDimension.Values);
        values.SetContent(ChartValueContent.OfNumbers(null, null, 0, new NumericValueStore()));
        values.MarkCacheStale();
        Assert.IsFalse(values.IsCacheStale);

        values.SetContent(ChartValueContent.OfNumbers("A1", null, 0, new NumericValueStore()));
        values.MarkCacheStale();
        Assert.IsTrue(values.IsCacheStale);

        values.SetContent(ChartValueContent.OfNumbers("A1", null, 0, new NumericValueStore()));
        Assert.IsFalse(values.IsCacheStale);
    }

    [TestMethod]
    public void FromNumber_RefusesNaN()
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ChartValue.FromNumber(double.NaN));
        Assert.AreEqual("1.5", ChartValue.FromNumber(1.5).ToString());
        Assert.AreEqual(string.Empty, ChartValue.Blank.ToString());
    }
}

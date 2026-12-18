// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Reflection;
using PowerSharp.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Charts;

/// <summary>Tests of <see cref="ChartSaveOptions"/> and its composition into <see cref="SaveOptions"/> (spec 16 section 3.19, IR-CHM-005).</summary>
[TestClass]
public sealed class ChartSaveOptionsTests
{
    [TestMethod]
    [Requirement("IR-CHM-005")]
    public void Defaults_AreTheOnesOfSection319()
    {
        var options = new ChartSaveOptions();

        Assert.AreEqual(ExtendedChartFallback.SnapshotWhenChanged, options.ExtendedFallback);
        Assert.IsTrue(options.RefreshStaleCaches);
        Assert.IsTrue(options.WriteStyleParts);
        Assert.AreEqual(options, ChartSaveOptions.Default);
    }

    [TestMethod]
    [Requirement("IR-CHM-005")]
    public void ExtendedChartFallback_HasTheFourMembersOfSection319InOrder()
    {
        string[] names = [.. Enum.GetNames<ExtendedChartFallback>()];

        string[] expected = ["Keep", "SnapshotWhenChanged", "Snapshot", "Placeholder"];
        CollectionAssert.AreEqual(expected, names);
        Assert.AreEqual(0, (int)ExtendedChartFallback.Keep);
        Assert.AreEqual(1, (int)ExtendedChartFallback.SnapshotWhenChanged);
        Assert.AreEqual(2, (int)ExtendedChartFallback.Snapshot);
        Assert.AreEqual(3, (int)ExtendedChartFallback.Placeholder);
    }

    [TestMethod]
    [Requirement("IR-CHM-005")]
    public void TheType_IsAnImmutableSealedRecord()
    {
        Type type = typeof(ChartSaveOptions);

        Assert.IsTrue(type.IsSealed);
        Assert.IsNotNull(type.GetMethod("<Clone>$", BindingFlags.Public | BindingFlags.Instance), "A record has a clone method.");
        foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(static p => p.Name != "EqualityContract"))
        {
            MethodInfo setter = property.SetMethod!;
            Assert.IsTrue(setter.ReturnParameter.GetRequiredCustomModifiers().Any(static m => m.FullName == "System.Runtime.CompilerServices.IsExternalInit"), property.Name + " is init-only.");
        }
    }

    [TestMethod]
    [Requirement("IR-CHM-005")]
    public void With_CopiesTheOptionsAndLeavesTheOriginalUnchanged()
    {
        var original = new ChartSaveOptions();

        ChartSaveOptions fallback = original with { ExtendedFallback = ExtendedChartFallback.Placeholder };
        ChartSaveOptions stale = original with { RefreshStaleCaches = false };
        ChartSaveOptions style = original with { WriteStyleParts = false };

        Assert.AreEqual(ExtendedChartFallback.Placeholder, fallback.ExtendedFallback);
        Assert.IsTrue(fallback.RefreshStaleCaches);
        Assert.IsTrue(fallback.WriteStyleParts);
        Assert.AreEqual(ExtendedChartFallback.SnapshotWhenChanged, stale.ExtendedFallback);
        Assert.IsFalse(stale.RefreshStaleCaches);
        Assert.IsTrue(stale.WriteStyleParts);
        Assert.AreEqual(ExtendedChartFallback.SnapshotWhenChanged, style.ExtendedFallback);
        Assert.IsTrue(style.RefreshStaleCaches);
        Assert.IsFalse(style.WriteStyleParts);

        Assert.AreEqual(ExtendedChartFallback.SnapshotWhenChanged, original.ExtendedFallback);
        Assert.IsTrue(original.RefreshStaleCaches);
        Assert.IsTrue(original.WriteStyleParts);
        Assert.AreNotSame(original, fallback);
    }

    [TestMethod]
    [Requirement("IR-CHM-005")]
    public void Equality_ComparesTheValues()
    {
        var a = new ChartSaveOptions { ExtendedFallback = ExtendedChartFallback.Keep, RefreshStaleCaches = false };
        var b = new ChartSaveOptions { ExtendedFallback = ExtendedChartFallback.Keep, RefreshStaleCaches = false };

        Assert.AreEqual(a, b);
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
        Assert.AreNotEqual(a, new ChartSaveOptions());
        Assert.AreNotEqual(a, b with { WriteStyleParts = false });
    }

    [TestMethod]
    [Requirement("IR-CHM-005")]
    [DataRow(-1)]
    [DataRow(4)]
    [DataRow(int.MaxValue)]
    [DataRow(int.MinValue)]
    public void ExtendedFallback_OutsideTheEnumeration_ThrowsOnConstruction(int value)
    {
        ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new ChartSaveOptions { ExtendedFallback = (ExtendedChartFallback)value });
        Assert.AreEqual(nameof(ChartSaveOptions.ExtendedFallback), exception.ParamName);

        ArgumentOutOfRangeException copy = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = ChartSaveOptions.Default with { ExtendedFallback = (ExtendedChartFallback)value });
        Assert.AreEqual(nameof(ChartSaveOptions.ExtendedFallback), copy.ParamName);
    }

    [TestMethod]
    [Requirement("IR-CHM-005")]
    public void ExtendedFallback_EveryMember_IsAccepted()
    {
        foreach (ExtendedChartFallback fallback in Enum.GetValues<ExtendedChartFallback>())
        {
            Assert.AreEqual(fallback, new ChartSaveOptions { ExtendedFallback = fallback }.ExtendedFallback);
        }
    }

    [TestMethod]
    [Requirement("IR-CHM-005")]
    public void SaveOptions_ComposesTheChartOptions_WithTheDefaultAndValidates()
    {
        var save = new SaveOptions();

        Assert.AreSame(ChartSaveOptions.Default, save.Charts);
        save.Validate();

        var custom = new ChartSaveOptions { RefreshStaleCaches = false };
        SaveOptions changed = save with { Charts = custom };
        Assert.AreSame(custom, changed.Charts);
        Assert.AreSame(ChartSaveOptions.Default, save.Charts);
        changed.Validate();

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => new SaveOptions { Charts = null! }.Validate());
        Assert.AreEqual("Charts", exception.ParamName);
    }

    [TestMethod]
    [Requirement("IR-CHM-005")]
    public void SaveOptions_HasAChartsMemberOfTheTypeOfSection319()
    {
        PropertyInfo? property = typeof(SaveOptions).GetProperty("Charts", BindingFlags.Public | BindingFlags.Instance);

        Assert.IsNotNull(property);
        Assert.AreEqual(typeof(ChartSaveOptions), property.PropertyType);
    }
}

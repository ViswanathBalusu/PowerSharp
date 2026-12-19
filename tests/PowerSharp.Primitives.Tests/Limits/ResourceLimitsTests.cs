// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Tests.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Limits;

/// <summary>
/// Tests of <see cref="ResourceLimits"/>, <see cref="LimitId"/> and <see cref="LimitIds"/> (T05.02.01, FR-DIA-130, FR-DIA-133,
/// FR-DIA-134, FR-DIA-136): every limit of the catalog is a property and is accessible by its identifier, a new instance carries the
/// Server values of the catalog, <see cref="ResourceLimits.Validate"/> rejects what FR-DIA-133 names, and <c>with</c> copies
/// customize single limits.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed partial class ResourceLimitsTests
{
    private static readonly string[] s_unitSuffixes = ["Ki", "Mi", "Gi", "KiB", "MiB", "GiB", "M", "s"];

    // ---- The catalog and the generated surface ----

    [TestMethod]
    [Requirement("FR-DIA-130")]
    [Requirement("FR-DIA-136")]
    public void LimitIds_All_ListsTheLimitsOfTheCatalogInOrder()
    {
        string[] catalogNames = [.. CatalogEntries().Select(e => e.GetProperty("name").GetString()!)];

        CollectionAssert.AreEqual(catalogNames, LimitIds.All.Select(id => id.Name).ToArray());
        Assert.HasCount(70, catalogNames);
        Assert.AreEqual(catalogNames.Length, catalogNames.Distinct(StringComparer.Ordinal).Count());
    }

    [TestMethod]
    [Requirement("FR-DIA-136")]
    public void LimitIds_EveryMemberIsTheIdOfThePropertyWithTheSameName()
    {
        FieldInfo[] fields = [.. typeof(LimitIds).GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.FieldType == typeof(LimitId))];

        Assert.HasCount(LimitIds.All.Count, fields);
        foreach (FieldInfo field in fields)
        {
            var id = (LimitId)field.GetValue(null)!;
            Assert.AreEqual(field.Name, id.Name);
            Assert.IsNotNull(typeof(ResourceLimits).GetProperty(field.Name), field.Name + " is not a property of ResourceLimits.");
            Assert.IsTrue(LimitIds.All.Contains(id), field.Name + " is not in LimitIds.All.");
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-130")]
    public void ResourceLimits_HasOneInitPropertyPerLimitAndNothingElseThatIsSettable()
    {
        string[] limitProperties = [.. LimitProperties().Select(p => p.Name).Order(StringComparer.Ordinal)];

        CollectionAssert.AreEqual(LimitIds.All.Select(id => id.Name).Order(StringComparer.Ordinal).ToArray(), limitProperties);
        foreach (PropertyInfo property in LimitProperties())
        {
            Assert.IsNotNull(property.SetMethod, property.Name + " has no setter.");
            Assert.IsTrue(
                property.SetMethod.ReturnParameter.GetRequiredCustomModifiers().Any(m => m.FullName == "System.Runtime.CompilerServices.IsExternalInit"),
                property.Name + " is not an init property.");
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-130")]
    [Requirement("FR-DIA-136")]
    public void Get_EveryLimitById_ReturnsTheServerValueOfTheCatalog()
    {
        var limits = new ResourceLimits();
        var derived = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (JsonElement entry in CatalogEntries())
        {
            string name = entry.GetProperty("name").GetString()!;
            if (entry.TryGetProperty("derivedFrom", out JsonElement source))
            {
                derived[name] = source.GetString()!;
                continue;
            }

            long expected = entry.GetProperty("server").ValueKind == JsonValueKind.Null ? long.MaxValue : checked((long)CatalogNumber(entry.GetProperty("server")));

            Assert.AreEqual(expected, limits.Get(new LimitId(name)), name);
        }

        foreach ((string name, string source) in derived)
        {
            Assert.AreEqual(limits.Get(new LimitId(source)), limits.Get(new LimitId(name)), name);
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-130")]
    public void Get_ById_EqualsThePropertyValue()
    {
        var limits = new ResourceLimits { MaxImagePixels = 12_345, MaxXmlDepth = 7, MaxCompressionRatio = 55.9, MaxDuration = TimeSpan.FromSeconds(3) };

        Assert.AreEqual(12_345L, limits.Get(LimitIds.MaxImagePixels));
        Assert.AreEqual(7L, limits.Get(LimitIds.MaxXmlDepth));
        Assert.AreEqual(55L, limits.Get(LimitIds.MaxCompressionRatio), "A ratio is rounded down.");
        Assert.AreEqual(3000L, limits.Get(LimitIds.MaxDuration), "A duration is given in milliseconds.");
        Assert.AreEqual(limits.MaxInputBytes, limits.Get(new LimitId("MaxInputBytes")), "A LimitId made from the name is the same limit.");
    }

    [TestMethod]
    [Requirement("FR-DIA-136")]
    public void Get_Duration_RoundsUpToMillisecondsAndReportsNoLimitAsMaxValue()
    {
        Assert.AreEqual(long.MaxValue, new ResourceLimits().Get(LimitIds.MaxDuration), "The Server preset has no time limit.");
        Assert.AreEqual(1L, (new ResourceLimits { MaxDuration = TimeSpan.FromTicks(1) }).Get(LimitIds.MaxDuration));
        Assert.AreEqual(2L, (new ResourceLimits { MaxDuration = TimeSpan.FromMilliseconds(1.5) }).Get(LimitIds.MaxDuration));
        Assert.AreEqual(2L, (new ResourceLimits { MaxDuration = TimeSpan.FromMilliseconds(2) }).Get(LimitIds.MaxDuration));
    }

    [TestMethod]
    [Requirement("FR-DIA-136")]
    public void Get_Ratio_SaturatesInsteadOfOverflowing()
    {
        Assert.AreEqual(long.MaxValue, (new ResourceLimits { MaxCompressionRatio = 1e30 }).Get(LimitIds.MaxCompressionRatio));
        Assert.AreEqual(1L, (new ResourceLimits { MaxCompressionRatio = 1.99 }).Get(LimitIds.MaxCompressionRatio));
    }

    [TestMethod]
    [Requirement("FR-DIA-136")]
    [DataRow("")]
    [DataRow("MaxNothing")]
    [DataRow("maxslides")]
    [DataRow("MaxSlides ")]
    public void Get_UnknownName_ThrowsArgumentExceptionNamingTheParameter(string name)
    {
        var limits = new ResourceLimits();

        ArgumentException exception = Assert.Throws<ArgumentException>(() => limits.Get(new LimitId(name)));

        Assert.AreEqual("id", exception.ParamName);
        StringAssert.Contains(exception.Message, "is not the name of a limit");
    }

    [TestMethod]
    [Requirement("FR-DIA-136")]
    public void Get_DefaultLimitId_ThrowsArgumentException()
    {
        var limits = new ResourceLimits();

        ArgumentException exception = Assert.Throws<ArgumentException>(() => limits.Get(default));

        Assert.AreEqual("id", exception.ParamName);
    }

    [TestMethod]
    [Requirement("FR-DIA-136")]
    public void LimitId_HasValueEqualityAndItsNameAsText()
    {
        Assert.AreEqual(LimitIds.MaxImagePixels, new LimitId("MaxImagePixels"));
        Assert.AreNotEqual(LimitIds.MaxImagePixels, LimitIds.MaxImageDimension);
        Assert.AreEqual("MaxImagePixels", LimitIds.MaxImagePixels.ToString());
        Assert.AreEqual("MaxImagePixels", LimitIds.MaxImagePixels.Name);
        Assert.AreEqual(string.Empty, default(LimitId).ToString());
        Assert.AreEqual(LimitIds.MaxImagePixels.GetHashCode(), new LimitId("MaxImagePixels").GetHashCode());
    }

    // ---- Defaults and customization ----

    [TestMethod]
    [Requirement("FR-DIA-131")]
    [Requirement("FR-DIA-134")]
    public void NewInstance_CarriesTheServerValuesOfSpec05Section81()
    {
        var limits = new ResourceLimits();

        Assert.AreEqual(2L * 1024 * 1024 * 1024, limits.MaxInputBytes);
        Assert.AreEqual(100_000L, limits.MaxPackageEntries);
        Assert.AreEqual(8L * 1024 * 1024 * 1024, limits.MaxTotalUncompressedBytes);
        Assert.AreEqual(2L * 1024 * 1024 * 1024, limits.MaxEntryUncompressedBytes);
        Assert.AreEqual(1000d, limits.MaxCompressionRatio);
        Assert.AreEqual(512L * 1024 * 1024, limits.MaxXmlPartBytes);
        Assert.AreEqual(256, limits.MaxXmlDepth);
        Assert.AreEqual(256L * 1024 * 1024, limits.MaxImagePixels);
        Assert.AreEqual(2L * 1024 * 1024 * 1024, limits.MemoryBudgetBytes);
        Assert.AreEqual(10_000L, limits.MaxSlides);
        Assert.AreEqual(10_000_000L, limits.MaxMetafileRecords);
        Assert.IsNull(limits.MaxDuration);
        limits.Validate();
    }

    [TestMethod]
    [Requirement("FR-DIA-134")]
    public void With_ChangesOneLimitOfACopyAndKeepsTheOriginal()
    {
        var original = new ResourceLimits();

        ResourceLimits custom = original with { MaxImagePixels = 1_000_000, MaxDuration = TimeSpan.FromSeconds(30) };

        Assert.AreEqual(256L * 1024 * 1024, original.MaxImagePixels);
        Assert.IsNull(original.MaxDuration);
        Assert.AreEqual(1_000_000L, custom.MaxImagePixels);
        Assert.AreEqual(TimeSpan.FromSeconds(30), custom.MaxDuration);
        Assert.AreEqual(original.MaxInputBytes, custom.MaxInputBytes);
        Assert.AreNotEqual(original, custom);
        Assert.AreEqual(original, custom with { MaxImagePixels = original.MaxImagePixels, MaxDuration = null });
        custom.Validate();
    }

    [TestMethod]
    [Requirement("FR-DIA-130")]
    public void MaxPerSlideOutputs_EqualsMaxSlidesUnlessSet()
    {
        var limits = new ResourceLimits();
        Assert.AreEqual(limits.MaxSlides, limits.MaxPerSlideOutputs);

        ResourceLimits fewerSlides = limits with { MaxSlides = 50 };
        Assert.AreEqual(50L, fewerSlides.MaxPerSlideOutputs, "The derived limit follows MaxSlides in a copy.");
        Assert.AreEqual(50L, fewerSlides.Get(LimitIds.MaxPerSlideOutputs));

        ResourceLimits explicitOutputs = fewerSlides with { MaxPerSlideOutputs = 7 };
        Assert.AreEqual(7L, explicitOutputs.MaxPerSlideOutputs);
        Assert.AreEqual(50L, explicitOutputs.MaxSlides);
        Assert.AreEqual(7L, (explicitOutputs with { MaxSlides = 9 }).MaxPerSlideOutputs, "A set value stays.");
        Assert.AreEqual(10_000L, limits.MaxPerSlideOutputs, "The original is unchanged.");
    }

    // ---- Validate (FR-DIA-133) ----

    [TestMethod]
    [Requirement("FR-DIA-133")]
    public void Validate_DefaultInstance_Succeeds()
    {
        new ResourceLimits().Validate();
    }

    [TestMethod]
    [Requirement("FR-DIA-133")]
    public void Validate_EveryLimitSetToZero_FailsNamingTheLimit()
    {
        foreach (PropertyInfo property in LimitProperties())
        {
            var limits = new ResourceLimits();
            property.SetValue(limits, ValueOf(property.PropertyType, 0));

            ArgumentException exception = Assert.Throws<ArgumentException>(limits.Validate, property.Name);

            Assert.AreEqual(property.Name, exception.ParamName, property.Name);
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-133")]
    public void Validate_EveryLimitNegative_FailsNamingTheLimit()
    {
        foreach (PropertyInfo property in LimitProperties())
        {
            var limits = new ResourceLimits();
            property.SetValue(limits, ValueOf(property.PropertyType, -1));

            ArgumentException exception = Assert.Throws<ArgumentException>(limits.Validate, property.Name);

            Assert.AreEqual(property.Name, exception.ParamName, property.Name);
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-133")]
    public void Validate_EveryLimitAtItsSmallestPositiveValue_Succeeds()
    {
        foreach (PropertyInfo property in LimitProperties())
        {
            // The relations need the three byte limits in order, so they all take 1 (equal is allowed) except the ratio, whose minimum is 1.
            var limits = new ResourceLimits
            {
                MaxTotalUncompressedBytes = 1,
                MaxEntryUncompressedBytes = 1,
                MaxXmlPartBytes = 1,
            };
            property.SetValue(limits, ValueOf(property.PropertyType, 1));

            limits.Validate();
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-133")]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    [DataRow(double.NegativeInfinity)]
    public void Validate_RatioThatIsNotFinite_Fails(double ratio)
    {
        var limits = new ResourceLimits { MaxCompressionRatio = ratio };

        ArgumentException exception = Assert.Throws<ArgumentException>(limits.Validate);

        Assert.AreEqual(nameof(ResourceLimits.MaxCompressionRatio), exception.ParamName);
    }

    [TestMethod]
    [Requirement("FR-DIA-133")]
    public void Validate_RatioBelowOne_FailsAndOneIsAllowed()
    {
        var limits = new ResourceLimits { MaxCompressionRatio = 0.999 };

        ArgumentException exception = Assert.Throws<ArgumentException>(limits.Validate);

        Assert.AreEqual(nameof(ResourceLimits.MaxCompressionRatio), exception.ParamName);
        StringAssert.Contains(exception.Message, "at least 1");
        (limits with { MaxCompressionRatio = 1 }).Validate();
    }

    [TestMethod]
    [Requirement("FR-DIA-133")]
    public void Validate_EntryAboveTotal_FailsNamingTheEntryLimit()
    {
        var limits = new ResourceLimits { MaxTotalUncompressedBytes = 1000, MaxEntryUncompressedBytes = 1001, MaxXmlPartBytes = 10 };

        ArgumentException exception = Assert.Throws<ArgumentException>(limits.Validate);

        Assert.AreEqual(nameof(ResourceLimits.MaxEntryUncompressedBytes), exception.ParamName);
        StringAssert.Contains(exception.Message, "MaxTotalUncompressedBytes");
        (limits with { MaxEntryUncompressedBytes = 1000 }).Validate();
    }

    [TestMethod]
    [Requirement("FR-DIA-133")]
    public void Validate_XmlPartAboveEntry_FailsNamingTheXmlPartLimit()
    {
        var limits = new ResourceLimits { MaxTotalUncompressedBytes = 10_000, MaxEntryUncompressedBytes = 1000, MaxXmlPartBytes = 1001 };

        ArgumentException exception = Assert.Throws<ArgumentException>(limits.Validate);

        Assert.AreEqual(nameof(ResourceLimits.MaxXmlPartBytes), exception.ParamName);
        StringAssert.Contains(exception.Message, "MaxEntryUncompressedBytes");
        (limits with { MaxXmlPartBytes = 1000 }).Validate();
    }

    [TestMethod]
    [Requirement("FR-DIA-133")]
    public void Validate_NoDuration_Succeeds_AndANonPositiveDurationFails()
    {
        (new ResourceLimits { MaxDuration = null }).Validate();
        (new ResourceLimits { MaxDuration = TimeSpan.FromTicks(1) }).Validate();

        foreach (TimeSpan duration in new[] { TimeSpan.Zero, TimeSpan.FromSeconds(-1), TimeSpan.MinValue })
        {
            ArgumentException exception = Assert.Throws<ArgumentException>((new ResourceLimits { MaxDuration = duration }).Validate);

            Assert.AreEqual(nameof(ResourceLimits.MaxDuration), exception.ParamName);
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-133")]
    public void Validate_NonPositiveMaxPerSlideOutputs_Fails()
    {
        ArgumentException exception = Assert.Throws<ArgumentException>((new ResourceLimits { MaxPerSlideOutputs = 0 }).Validate);

        Assert.AreEqual(nameof(ResourceLimits.MaxPerSlideOutputs), exception.ParamName);
    }

    // ---- Helpers ----

    private static IEnumerable<PropertyInfo> LimitProperties()
    {
        return typeof(ResourceLimits).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.PropertyType == typeof(long) || p.PropertyType == typeof(int) || p.PropertyType == typeof(double) || p.PropertyType == typeof(TimeSpan?));
    }

    // The value of a limit property's type that has the given number of units: whole numbers, or ticks for the duration.
    private static object ValueOf(Type type, int amount)
    {
        if (type == typeof(int))
        {
            return amount;
        }

        if (type == typeof(long))
        {
            return (long)amount;
        }

        if (type == typeof(double))
        {
            return (double)amount;
        }

        return TimeSpan.FromTicks(amount);
    }

    private static List<JsonElement> CatalogEntries()
    {
        using var document = JsonDocument.Parse(RegistryFiles.ReadText("eng/limits/limits.json"));
        return [.. document.RootElement.GetProperty("limits").EnumerateArray().Select(e => e.Clone())];
    }

    // A catalog value in base units: a number, or "<integer> <unit>"; seconds are milliseconds.
    private static double CatalogNumber(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Number)
        {
            return value.GetDouble();
        }

        Match match = Quantity().Match(value.GetString()!);
        Assert.IsTrue(match.Success, "Unexpected value " + value.GetString());
        double number = double.Parse(match.Groups["n"].Value, CultureInfo.InvariantCulture);
        string unit = match.Groups["u"].Value;
        Assert.IsTrue(unit.Length == 0 || s_unitSuffixes.Contains(unit, StringComparer.Ordinal));
        return number * unit switch
        {
            "Ki" or "KiB" => 1024d,
            "Mi" or "MiB" => 1024d * 1024,
            "Gi" or "GiB" => 1024d * 1024 * 1024,
            "M" => 1_000_000d,
            "s" => 1000d,
            _ => 1d,
        };
    }

    [GeneratedRegex(@"^(?<n>[0-9]+)(?: (?<u>[A-Za-z]+))?$")]
    private static partial Regex Quantity();
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Binding.Expressions;
using PowerSharp.Enhancements;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Enhancements;

/// <summary>
/// Tests of <see cref="EnhancementLimits"/> (T40.37.01, FR-ENH-400, FR-ENH-401, FR-ENH-405 to FR-ENH-409): the defaults of spec 40 section 8, the
/// validation of every limit, the composition with <see cref="ResourceLimits"/> and the flow of a configured value into the features that read it.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-400")]
[Requirement("FR-ENH-405")]
[Requirement("FR-ENH-409")]
public sealed class EnhancementLimitsTests
{
    private const long Mi = 1024L * 1024;

    // The defaults of spec 40 section 8 (FR-ENH-400, FR-ENH-405, FR-ENH-408, FR-ENH-409) and of the backlog tasks that spec 40 refers to for the others
    // (T40.10.06 Markdown, T40.02.05 deck-as-code, T40.19.04 XLIFF), written out as literals.
    public static IEnumerable<object[]> ExpectedDefaults()
    {
        yield return ["MaxGeneratedParagraphs", 10_000L];
        yield return ["MaxGeneratedSlides", 1_000L];
        yield return ["MaxBindingNestingDepth", 16L];
        yield return ["MaxMarkdownInputLength", 10L * Mi];
        yield return ["MaxMarkdownBlockDepth", 64L];
        yield return ["MaxMarkdownInlineDepth", 64L];
        yield return ["MaxMarkdownTableColumns", 1_000L];
        yield return ["MaxMarkdownSlides", 1_000L];
        yield return ["MaxDiffSlides", 2_000L];
        yield return ["MaxDiffShapesPerSlidePair", 10_000L];
        yield return ["MaxDiffSimilarityCells", 1_000_000L];
        yield return ["MaxDeckAsCodeFiles", 10_000L];
        yield return ["MaxDeckAsCodeFileBytes", 64L * Mi];
        yield return ["MaxXliffUnits", 200_000L];
        yield return ["MaxXliffInlineNestingDepth", 32L];
        yield return ["MaxManifestBytes", 16L * Mi];
        yield return ["MaxJumbfNestingDepth", 32L];
        yield return ["MaxJumbfBoxCount", 1_000_000L];
        yield return ["MaxCborNestingDepth", 32L];
        yield return ["MaxCborItems", 1_000_000L];
        yield return ["MaxRenderCacheBytes", 256L * Mi];
    }

    private static PropertyInfo LimitProperty(string name)
    {
        PropertyInfo? property = typeof(EnhancementLimits).GetProperty(name);
        Assert.IsNotNull(property, name);
        return property;
    }

    private static EnhancementLimits With(string name, long value)
    {
        EnhancementLimits limits = new();
        PropertyInfo property = LimitProperty(name);
        Type type = property.PropertyType;
        object boxed = type == typeof(int) ? (object)(int)value : value;

        // The init accessor is a public setter with a required modreq, which reflection can call on a copy that nobody has seen yet.
        property.SetValue(limits, boxed);
        return limits;
    }

    private static string Nested(int depth)
    {
        return string.Concat(Enumerable.Repeat("{{#if a}}", depth)) + "x" + string.Concat(Enumerable.Repeat("{{/if}}", depth));
    }

    [TestMethod]
    [DynamicData(nameof(ExpectedDefaults))]
    public void Default_HoldsTheValueOfTheSpec(string name, long expected)
    {
        Assert.AreEqual(expected, EnhancementLimits.Default.Get(new LimitId(name)));
        Assert.AreEqual(expected, new EnhancementLimits().Get(new LimitId(name)));
        Assert.AreEqual(expected, Convert.ToInt64(LimitProperty(name).GetValue(EnhancementLimits.Default), System.Globalization.CultureInfo.InvariantCulture));
    }

    [TestMethod]
    public void Default_HasNoLimitThatTheTableMissesAndEveryLimitHasTheWholeNumberType()
    {
        string[] expected = ExpectedDefaults().Select(row => (string)row[0]).Order(StringComparer.Ordinal).ToArray();
        string[] actual = typeof(EnhancementLimits).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.Name.StartsWith("Max", StringComparison.Ordinal))
            .Select(property => property.Name)
            .Order(StringComparer.Ordinal)
            .ToArray();

        CollectionAssert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void Default_ComposesTheServerResourceLimits()
    {
        Assert.AreEqual(ResourceLimits.Server, EnhancementLimits.Default.Resources);
        Assert.AreEqual(new ResourceLimits(), new EnhancementLimits().Resources);
    }

    [TestMethod]
    [DynamicData(nameof(ExpectedDefaults))]
    public void Limit_BelowOne_IsRejectedWhenSet(string name, long unused)
    {
        _ = unused;

        foreach (long bad in new[] { 0L, -1L })
        {
            TargetInvocationException wrapper = Assert.Throws<TargetInvocationException>(() => With(name, bad));
            ArgumentOutOfRangeException exception = Assert.IsInstanceOfType<ArgumentOutOfRangeException>(wrapper.InnerException);
            Assert.AreEqual(name, exception.ParamName);
        }

        Assert.AreEqual(1L, With(name, 1).Get(new LimitId(name)));
    }

    [TestMethod]
    public void With_ChangesOneLimitAndKeepsTheOthers()
    {
        EnhancementLimits changed = EnhancementLimits.Default with { MaxXliffUnits = 5, MaxManifestBytes = 4096 };

        Assert.AreEqual(5, changed.MaxXliffUnits);
        Assert.AreEqual(4096L, changed.MaxManifestBytes);
        Assert.AreEqual(16, changed.MaxBindingNestingDepth);
        Assert.AreEqual(200_000, EnhancementLimits.Default.MaxXliffUnits);
        Assert.AreNotEqual(EnhancementLimits.Default, changed);
        Assert.AreEqual(changed, EnhancementLimits.Default with { MaxXliffUnits = 5, MaxManifestBytes = 4096 });
    }

    [TestMethod]
    public void Resources_Null_IsRejectedAndAnOverrideIsKept()
    {
        Assert.Throws<ArgumentNullException>(() => _ = new EnhancementLimits { Resources = null! });

        EnhancementLimits limits = EnhancementLimits.Default with { Resources = ResourceLimits.Untrusted };

        Assert.AreEqual(ResourceLimits.Untrusted, limits.Resources);
        Assert.AreEqual(1_000, limits.Resources.MaxCustomProperties);
        Assert.AreEqual(10_000, limits.MaxDiffShapesPerSlidePair);
    }

    [TestMethod]
    public void Validate_ChecksTheResourceLimits()
    {
        EnhancementLimits.Default.Validate();
        (EnhancementLimits.Default with { Resources = ResourceLimits.TrustedDesktop }).Validate();

        EnhancementLimits invalid = EnhancementLimits.Default with { Resources = ResourceLimits.Server with { MaxCompressionRatio = 0.5 } };
        ArgumentException exception = Assert.Throws<ArgumentException>(invalid.Validate);

        Assert.AreEqual(nameof(ResourceLimits.MaxCompressionRatio), exception.ParamName);
    }

    [TestMethod]
    public void Get_UnknownName_IsRejected()
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(() => EnhancementLimits.Default.Get(new LimitId("MaxSlides")));

        Assert.AreEqual("id", exception.ParamName);
        Assert.Throws<ArgumentException>(() => EnhancementLimits.Default.Get(default));
    }

    [TestMethod]
    public void BindingParser_ReadsTheNestingLimitFromTheRecord()
    {
        EnhancementLimits two = EnhancementLimits.Default with { MaxBindingNestingDepth = 2 };

        Assert.HasCount(5, BindingParser.ParseWithLimits(Nested(2), two));
        ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(() => BindingParser.ParseWithLimits(Nested(3), two));
        Assert.AreEqual(2, exception.ConfiguredValue);
        Assert.AreEqual(3, exception.ObservedValue);
        Assert.HasCount(33, BindingParser.ParseWithLimits(Nested(16), EnhancementLimits.Default));
        Assert.Throws<ResourceLimitExceededException>(() => BindingParser.ParseWithLimits(Nested(17), EnhancementLimits.Default));
        Assert.Throws<ArgumentNullException>(() => BindingParser.ParseWithLimits("x", null!));
    }
}

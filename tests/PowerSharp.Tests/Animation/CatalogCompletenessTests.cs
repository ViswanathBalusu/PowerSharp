// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Animation;

/// <summary>Every name of an effect and of an option stands for something in the catalog, and the coverage document lists every preset (T20.15.06).</summary>
[TestClass]
[Requirement("FR-ANI-171")]
[Requirement("FR-ANI-172")]
public sealed class CatalogCompletenessTests
{
    [TestMethod]
    public void EveryEffectName_HasAPresetThatCanBeCreated()
    {
        // Custom stands for the effects of a file, and no way of PowerPoint 2019 creates Blink (docs/animation/preset-coverage.md).
        string[] missing = [.. Enum.GetNames<EffectType>().Where(static name => EffectPresets.Resolve(Enum.Parse<EffectType>(name)) is var key
            && EffectPresets.Find(key.Class, key.PresetId) is not { Template: not null }).Order(StringComparer.Ordinal)];
        Assert.AreEqual("Blink, Custom", string.Join(", ", missing));
    }

    [TestMethod]
    public void EveryOptionName_IsUsedByAPreset_ButThoseWithoutAKnownNumber()
    {
        var used = EffectPresets.All.SelectMany(static preset => preset.Subtypes).Select(static subtype => subtype.Name).ToHashSet();
        // Neither a deck of PowerPoint 2019 nor a specification gives these a number (docs/animation/preset-coverage.md).
        Assert.AreEqual("Center, ObjectCenter, SlideCenter, Clockwise, CounterClockwise, Down, FontAllCaps, FontShadow, FontStrikethrough, OrdinalMask, Slightly, Up", string.Join(", ", Enum.GetValues<EffectSubtype>().Where(subtype => !used.Contains(subtype))));
    }

    [TestMethod]
    public void TheCoverageDocument_ListsEveryPreset()
    {
        string path = Path.Combine(RepositoryRoot(), "docs", "animation", "preset-coverage.md");
        string[] rows = [.. File.ReadAllLines(path).Where(static line => line.StartsWith("| ", StringComparison.Ordinal) && !line.StartsWith("| Class", StringComparison.Ordinal))];
        string[] expected = [.. EffectPresets.All.Select(static preset => "| " + preset.Key.Class + " | " + preset.Key.PresetId.ToString(System.Globalization.CultureInfo.InvariantCulture) + " | " + preset.Name + " |"
            + " " + string.Join(", ", preset.Subtypes.Select(static subtype => subtype.Name + (subtype.HasTemplate ? string.Empty : " (name only)"))) + " |"
            + " " + string.Join(", ", preset.Subtypes.Select(static subtype => subtype.Source.Split('/')[0]).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)) + " |")];
        CollectionAssert.AreEqual(expected, rows, string.Join("\n", expected));
    }

    private static string RepositoryRoot()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
            {
                return directory.FullName;
            }
        }

        Assert.Inconclusive("The repository is not above the tests.");
        return string.Empty;
    }
}

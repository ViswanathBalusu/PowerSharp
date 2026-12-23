// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Tables;

/// <summary>Tests of <see cref="AnimationPresetTable"/> (T23.12.02): it has every preset of the catalog that LibreOffice names, and both directions agree.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-293")]
[Requirement("SR-ODP-040")]
public sealed class AnimationPresetTableTests
{
    private static IEnumerable<EffectPreset> Visual => EffectPresets.All.Where(static preset => preset.Key.Class is EffectClass.Entrance or EffectClass.Exit or EffectClass.Emphasis or EffectClass.MotionPath);

    [TestMethod]
    public void FindName_EveryPresetOfTheCatalog_HasANameThatIsReadBack()
    {
        var missing = new List<string>();
        foreach (EffectPreset preset in Visual)
        {
            string? name = AnimationPresetTable.FindName(preset.Key.Class, preset.Key.PresetId);
            if (name is null)
            {
                missing.Add($"{preset.Key.Class} {preset.Key.PresetId}");
                continue;
            }

            Assert.IsTrue(AnimationPresetTable.TryFind(name, out AnimationPresetRow row), name);
            Assert.AreEqual((preset.Key.Class, preset.Key.PresetId), (row.Class, row.PresetId), name);
        }

        // Custom effects have no name, and LibreOffice gives none to Blink.
        Assert.AreEqual("Entrance 0, Exit 0, Emphasis 0, Emphasis 35, MotionPath 0", string.Join(", ", missing.OrderBy(static text => Array.IndexOf(["Ent", "Exi", "Emp", "Mot"], text[..3]))));
    }

    [TestMethod]
    public void Rows_Names_AreUnique()
    {
        Assert.AreEqual(AnimationPresetTable.Rows.Count, AnimationPresetTable.Rows.Select(static row => row.Name).Distinct(StringComparer.Ordinal).Count());
        Assert.AreEqual(AnimationPresetTable.Rows.Count, AnimationPresetTable.Rows.Select(static row => (row.Class, row.PresetId)).Distinct().Count());
    }

    [TestMethod]
    public void FormatSubtype_EverySubtypeOfTheCatalog_IsReadBack()
    {
        foreach (EffectPreset preset in Visual)
        {
            foreach (int subtype in preset.Subtypes.Select(static subtype => subtype.Id))
            {
                string? name = AnimationPresetTable.FormatSubtype(preset.Key.Class, preset.Key.PresetId, subtype);
                Assert.AreEqual(subtype, AnimationPresetTable.ParseSubtype(name), $"{preset.Key.Class} {preset.Key.PresetId} {name}");
            }
        }
    }

    [TestMethod]
    [DataRow("ooo-entrance-appear", EffectClass.Entrance, 1)]
    [DataRow("ooo-entrance-fade-in", EffectClass.Entrance, 10)]
    [DataRow("ooo-emphasis-spin", EffectClass.Emphasis, 8)]
    [DataRow("ooo-exit-disappear", EffectClass.Exit, 1)]
    public void TryFind_NamesThatLibreOfficeWrites_AreThePresets(string name, EffectClass effectClass, int preset)
    {
        Assert.IsTrue(AnimationPresetTable.TryFind(name, out AnimationPresetRow row));
        Assert.AreEqual((effectClass, preset), (row.Class, row.PresetId));
    }

    [TestMethod]
    [DataRow(null, 0)]
    [DataRow("", 0)]
    [DataRow("from-left", 8)]
    [DataRow("from-bottom", 4)]
    [DataRow("4", 4)]
    [DataRow("sideways", null)]
    public void ParseSubtype_NameNumberOrNothing_IsTheNumber(string? name, int? subtype)
    {
        Assert.AreEqual(subtype, AnimationPresetTable.ParseSubtype(name));
        Assert.IsFalse(AnimationPresetTable.TryFind(name, out _));
    }
}

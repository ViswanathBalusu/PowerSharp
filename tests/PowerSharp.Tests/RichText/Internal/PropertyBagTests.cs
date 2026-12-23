// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText.Internal;

/// <summary>The compact storage of the declared run properties (T11.26.02): every member keeps its value beside every other one, and clearing removes it.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-TXT-003")]
public sealed class PropertyBagTests
{
    [TestMethod]
    public void EveryMember_SetInAnyOrder_ReadsItsOwnValueAndClearsAlone()
    {
        var values = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["Size"] = Length.FromPoints(4000),
            ["Bold"] = true,
            ["Italic"] = false,
            ["Underline"] = TextUnderline.Words,
            ["Strike"] = TextStrike.Double,
            ["Caps"] = TextCaps.All,
            ["Spacing"] = Length.FromPoints(-4000),
            ["KerningMinSize"] = Length.FromPoints(0),
            ["Baseline"] = new Ratio(-25000),
            ["Language"] = "en-US",
            ["AlternateLanguage"] = "de-DE",
            ["Kumimoji"] = true,
            ["NormalizeHeight"] = false,
            ["NoProof"] = true,
            ["Dirty"] = false,
            ["SpellingError"] = true,
            ["SmartTagClean"] = false,
            ["SmartTagId"] = uint.MaxValue,
            ["Bookmark"] = "mark",
            ["Latin"] = new TextFont("Arial"),
            ["EastAsian"] = new TextFont("MS Gothic"),
            ["ComplexScript"] = new TextFont("Mangal"),
            ["Symbol"] = new TextFont("Symbol"),
            ["Highlight"] = ColorSpec.FromSrgb(1, 2, 3),
            ["RightToLeft"] = true,
        };
        var properties = new RunProperties();
        Random random = TestRandom.Create();
        foreach ((string name, object value) in values.OrderBy(_ => random.Next()).ToArray())
        {
            Property(name).SetValue(properties, value);
        }

        RunProperties copy = properties;
        foreach ((string name, object value) in values)
        {
            Assert.AreEqual(value, Property(name).GetValue(copy), name);
        }

        var remaining = new HashSet<string>(values.Keys, StringComparer.Ordinal);
        foreach (string name in values.Keys.OrderBy(_ => random.Next()).ToArray())
        {
            Property(name).SetValue(properties, null);
            _ = remaining.Remove(name);
            Assert.IsNull(Property(name).GetValue(properties), name);
            foreach (string other in remaining)
            {
                Assert.AreEqual(values[other], Property(other).GetValue(properties), other + " after clearing " + name);
            }
        }
    }

    [TestMethod]
    public void ClearAll_RemovesEveryValue()
    {
        var properties = new RunProperties { Size = Length.FromPoints(12), Bold = true, Language = "en-US" };

        properties.ClearAll();

        Assert.IsNull(properties.Size);
        Assert.IsNull(properties.Bold);
        Assert.IsNull(properties.Language);
    }

    [TestMethod]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    public void Equals_ByTheNumberOfReferenceValues_ComparesEachOne(int count)
    {
        Assert.AreEqual(Create(null), Create(null));
        for (int changed = 0; changed < count; changed++)
        {
            Assert.AreNotEqual(Create(null), Create(changed), $"value {changed}");
        }

        PropertyBag Create(int? changed)
        {
            PropertyBag bag = default(PropertyBag).WithLanguage(Text(0)).WithAlternateLanguage(Text(1)).WithBookmark(Text(2));
            bag = count > 3 ? bag.WithLatin(new TextFont(Text(3))) : bag;
            return count > 4 ? bag.WithEastAsian(new TextFont(Text(4))) : bag;

            string Text(int index)
            {
                return index == changed ? "other" : "same";
            }
        }
    }

    private static PropertyInfo Property(string name)
    {
        return typeof(RunProperties).GetProperty(name)!;
    }
}

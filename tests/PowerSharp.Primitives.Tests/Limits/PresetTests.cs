// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Tests.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Limits;

/// <summary>
/// Tests of the presets <see cref="ResourceLimits.Untrusted"/>, <see cref="ResourceLimits.Server"/> and
/// <see cref="ResourceLimits.TrustedDesktop"/>, of <see cref="LimitAction"/> and of <see cref="ResourceLimits.ActionOverrides"/>
/// (T05.02.02, FR-DIA-131, FR-DIA-135): the preset values are those of the catalog of spec 05 section 8.1, the presets are ordered
/// for every limit, <see cref="ResourceLimits.Server"/> is what a new instance carries, and an override is accepted only for an
/// action that the catalog allows for the limit.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed partial class PresetTests
{
    private static readonly string[] s_switchable = ["MaxAnimationFrames", "MaxImagePixels", "MaxImageDimension", "MaxRenderPixels", "MaxRenderDimension"];

    private static readonly string[] s_sortedOverrides = ["MaxImageDimension", "MaxImagePixels", "MaxRenderPixels"];

    private static readonly string[] s_unitSuffixes = ["Ki", "Mi", "Gi", "KiB", "MiB", "GiB", "M", "s"];

    // ---- Preset values and ordering ----

    [TestMethod]
    [Requirement("FR-DIA-131")]
    public void Presets_EveryLimitIsOrdered_UntrustedAtMostServerAtMostTrustedDesktop()
    {
        foreach (LimitId id in LimitIds.All)
        {
            long untrusted = ResourceLimits.Untrusted.Get(id);
            long server = ResourceLimits.Server.Get(id);
            long trustedDesktop = ResourceLimits.TrustedDesktop.Get(id);

            Assert.IsLessThanOrEqualTo(server, untrusted, id.Name + ": Untrusted must not exceed Server.");
            Assert.IsLessThanOrEqualTo(trustedDesktop, server, id.Name + ": Server must not exceed TrustedDesktop.");
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-131")]
    public void Presets_CarryTheValuesOfTheCatalog()
    {
        var derived = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (JsonElement entry in CatalogEntries())
        {
            string name = entry.GetProperty("name").GetString()!;
            if (entry.TryGetProperty("derivedFrom", out JsonElement source))
            {
                derived[name] = source.GetString()!;
                continue;
            }

            var id = new LimitId(name);
            Assert.AreEqual(CatalogValue(entry.GetProperty("untrusted")), ResourceLimits.Untrusted.Get(id), name + " Untrusted");
            Assert.AreEqual(CatalogValue(entry.GetProperty("server")), ResourceLimits.Server.Get(id), name + " Server");
            Assert.AreEqual(CatalogValue(entry.GetProperty("trustedDesktop")), ResourceLimits.TrustedDesktop.Get(id), name + " TrustedDesktop");
        }

        Assert.HasCount(1, derived);
        foreach (ResourceLimits preset in AllPresets())
        {
            foreach ((string name, string source) in derived)
            {
                Assert.AreEqual(preset.Get(new LimitId(source)), preset.Get(new LimitId(name)), name + " follows " + source);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-131")]
    public void Presets_SpotCheckAgainstSpec05Section81()
    {
        Assert.AreEqual(256L * 1024 * 1024, ResourceLimits.Untrusted.MaxInputBytes);
        Assert.AreEqual(2L * 1024 * 1024 * 1024, ResourceLimits.Server.MaxInputBytes);
        Assert.AreEqual(16L * 1024 * 1024 * 1024, ResourceLimits.TrustedDesktop.MaxInputBytes);
        Assert.AreEqual(100d, ResourceLimits.Untrusted.MaxCompressionRatio);
        Assert.AreEqual(1000d, ResourceLimits.Server.MaxCompressionRatio);
        Assert.AreEqual(10_000d, ResourceLimits.TrustedDesktop.MaxCompressionRatio);
        Assert.AreEqual(128, ResourceLimits.Untrusted.MaxXmlDepth);
        Assert.AreEqual(1_024, ResourceLimits.TrustedDesktop.MaxXmlDepth);
        Assert.AreEqual(1, ResourceLimits.Untrusted.MaxEmbeddedPackageDepth);
        Assert.AreEqual(2, ResourceLimits.Server.MaxEmbeddedPackageDepth);
        Assert.AreEqual(4, ResourceLimits.TrustedDesktop.MaxEmbeddedPackageDepth);
        Assert.AreEqual(2_000L, ResourceLimits.Untrusted.MaxSlides);
        Assert.AreEqual(100_000L, ResourceLimits.TrustedDesktop.MaxSlides);
        Assert.AreEqual(64L * 1024 * 1024, ResourceLimits.Untrusted.MaxImagePixels);
        Assert.AreEqual(1024L * 1024 * 1024, ResourceLimits.TrustedDesktop.MaxImagePixels);
        Assert.AreEqual(256L * 1024 * 1024, ResourceLimits.Untrusted.MaxExportBytes);
        Assert.AreEqual(256L * 1024 * 1024, ResourceLimits.Server.MaxExportBytes);
        Assert.AreEqual(1024L * 1024 * 1024, ResourceLimits.TrustedDesktop.MaxExportBytes);
        Assert.AreEqual(512L * 1024 * 1024, ResourceLimits.Untrusted.MemoryBudgetBytes);
        Assert.AreEqual(8L * 1024 * 1024 * 1024, ResourceLimits.TrustedDesktop.MemoryBudgetBytes);
    }

    [TestMethod]
    [Requirement("FR-DIA-131")]
    public void Presets_OnlyUntrustedHasATimeLimit_OfSixtySeconds()
    {
        Assert.AreEqual(TimeSpan.FromSeconds(60), ResourceLimits.Untrusted.MaxDuration);
        Assert.IsNull(ResourceLimits.Server.MaxDuration);
        Assert.IsNull(ResourceLimits.TrustedDesktop.MaxDuration);
    }

    [TestMethod]
    [Requirement("FR-DIA-131")]
    public void Presets_AreValid()
    {
        foreach (ResourceLimits preset in AllPresets())
        {
            preset.Validate();
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-131")]
    public void Presets_DerivedLimitFollowsMaxSlides_AndTheDistinctPresetsDiffer()
    {
        Assert.AreEqual(2_000L, ResourceLimits.Untrusted.MaxPerSlideOutputs);
        Assert.AreEqual(10_000L, ResourceLimits.Server.MaxPerSlideOutputs);
        Assert.AreEqual(100_000L, ResourceLimits.TrustedDesktop.MaxPerSlideOutputs);
        Assert.AreNotEqual(ResourceLimits.Untrusted, ResourceLimits.Server);
        Assert.AreNotEqual(ResourceLimits.Server, ResourceLimits.TrustedDesktop);
        Assert.AreNotEqual(ResourceLimits.Untrusted, ResourceLimits.TrustedDesktop);
    }

    [TestMethod]
    [Requirement("FR-DIA-131")]
    [Requirement("FR-DIA-134")]
    public void Presets_CanBeCustomizedWithoutChangingThePreset()
    {
        ResourceLimits custom = ResourceLimits.Untrusted with { MaxImagePixels = 1_000, MaxSlides = 10 };

        Assert.AreEqual(1_000L, custom.MaxImagePixels);
        Assert.AreEqual(10L, custom.MaxPerSlideOutputs);
        Assert.AreEqual(TimeSpan.FromSeconds(60), custom.MaxDuration);
        Assert.AreEqual(64L * 1024 * 1024, ResourceLimits.Untrusted.MaxImagePixels);
        Assert.AreEqual(2_000L, ResourceLimits.Untrusted.MaxSlides);
        custom.Validate();
    }

    // ---- Default identity ----

    [TestMethod]
    [Requirement("FR-DIA-131")]
    public void Server_IsWhatANewInstanceCarries()
    {
        var created = new ResourceLimits();

        Assert.AreEqual(ResourceLimits.Server, created);
        Assert.IsTrue(created == ResourceLimits.Server);
        Assert.AreEqual(ResourceLimits.Server.GetHashCode(), created.GetHashCode());
        foreach (LimitId id in LimitIds.All)
        {
            Assert.AreEqual(ResourceLimits.Server.Get(id), created.Get(id), id.Name);
        }

        Assert.AreNotEqual(ResourceLimits.Untrusted, created);
        Assert.AreNotEqual(ResourceLimits.TrustedDesktop, created);
    }

    [TestMethod]
    [Requirement("FR-DIA-131")]
    public void Presets_AreSingleInstances()
    {
        ResourceLimits[] first = [.. AllPresets()];
        ResourceLimits[] second = [.. AllPresets()];

        for (int i = 0; i < first.Length; i++)
        {
            Assert.AreSame(first[i], second[i]);
        }

        Assert.AreNotSame(ResourceLimits.Server, new ResourceLimits());
    }

    // ---- Actions (FR-DIA-135) ----

    [TestMethod]
    [Requirement("FR-DIA-135")]
    public void LimitAction_HasFailAndClamp()
    {
        CollectionAssert.AreEquivalent(new[] { LimitAction.Fail, LimitAction.Clamp }, Enum.GetValues<LimitAction>());
        LimitAction unset = default;
        Assert.AreEqual(LimitAction.Fail, unset);
    }

    [TestMethod]
    [Requirement("FR-DIA-135")]
    public void ActionRules_AgreeWithTheCatalogForEveryLimit()
    {
        foreach (JsonElement entry in CatalogEntries())
        {
            var id = new LimitId(entry.GetProperty("name").GetString()!);
            string[] allowed = [.. entry.GetProperty("actions").EnumerateArray().Select(a => a.GetString()!)];

            Assert.AreEqual(Enum.Parse<LimitAction>(entry.GetProperty("defaultAction").GetString()!), ResourceLimits.GetDefaultAction(id), id.Name + " default");
            Assert.AreEqual(allowed.Contains("Fail"), ResourceLimits.IsActionAllowed(id, LimitAction.Fail), id.Name + " Fail");
            Assert.AreEqual(allowed.Contains("Clamp"), ResourceLimits.IsActionAllowed(id, LimitAction.Clamp), id.Name + " Clamp");
            Assert.AreEqual(ResourceLimits.GetDefaultAction(id), new ResourceLimits().GetAction(id), id.Name + " effective");
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-135")]
    public void ActionRules_OnlyTheLimitsOfSection81ThatListBothActionsCanBeSwitched()
    {
        string[] both = [.. LimitIds.All.Where(id => ResourceLimits.IsActionAllowed(id, LimitAction.Fail) && ResourceLimits.IsActionAllowed(id, LimitAction.Clamp)).Select(id => id.Name)];

        CollectionAssert.AreEqual(s_switchable, both);
        Assert.AreEqual(LimitAction.Clamp, ResourceLimits.GetDefaultAction(LimitIds.MaxImagePixels));
        Assert.AreEqual(LimitAction.Clamp, ResourceLimits.GetDefaultAction(LimitIds.MaxImageDimension));
        Assert.AreEqual(LimitAction.Fail, ResourceLimits.GetDefaultAction(LimitIds.MaxRenderPixels));
        Assert.AreEqual(LimitAction.Clamp, ResourceLimits.GetDefaultAction(LimitIds.MaxRasterIslandPixels));
        Assert.IsFalse(ResourceLimits.IsActionAllowed(LimitIds.MaxRasterIslandPixels, LimitAction.Fail));
        Assert.AreEqual(LimitAction.Fail, ResourceLimits.GetDefaultAction(LimitIds.MaxInputBytes));
        Assert.IsFalse(ResourceLimits.IsActionAllowed(LimitIds.MaxInputBytes, LimitAction.Clamp));
    }

    [TestMethod]
    [Requirement("FR-DIA-135")]
    public void IsActionAllowed_UndefinedAction_IsNotAllowed()
    {
        Assert.IsFalse(ResourceLimits.IsActionAllowed(LimitIds.MaxImagePixels, (LimitAction)7));
    }

    [TestMethod]
    [Requirement("FR-DIA-135")]
    public void ActionRules_UnknownLimit_ThrowArgumentExceptionNamingTheParameter()
    {
        foreach (LimitId id in new[] { new LimitId("MaxNothing"), default, new LimitId("maximagepixels") })
        {
            Assert.AreEqual("id", Assert.Throws<ArgumentException>(() => ResourceLimits.GetDefaultAction(id)).ParamName);
            Assert.AreEqual("id", Assert.Throws<ArgumentException>(() => ResourceLimits.IsActionAllowed(id, LimitAction.Fail)).ParamName);
            Assert.AreEqual("id", Assert.Throws<ArgumentException>(() => new ResourceLimits().GetAction(id)).ParamName);
        }
    }

    // ---- ActionOverrides ----

    [TestMethod]
    [Requirement("FR-DIA-135")]
    public void ActionOverrides_Default_IsEmptyAndTheSameForEveryInstance()
    {
        var limits = new ResourceLimits();

        Assert.IsNotNull(limits.ActionOverrides);
        Assert.AreEqual(0, limits.ActionOverrides.Count);
        Assert.AreSame(limits.ActionOverrides, ResourceLimits.Untrusted.ActionOverrides);
        Assert.IsFalse(limits.ActionOverrides.ContainsKey(LimitIds.MaxImagePixels));
        Assert.IsFalse(limits.ActionOverrides.TryGetValue(LimitIds.MaxImagePixels, out _));
        Assert.Throws<KeyNotFoundException>(() => limits.ActionOverrides[LimitIds.MaxImagePixels]);
    }

    [TestMethod]
    [Requirement("FR-DIA-135")]
    public void ActionOverrides_ASwitchableLimit_IsAcceptedAndReportedByGetAction()
    {
        ResourceLimits limits = ResourceLimits.Server with
        {
            ActionOverrides = new Dictionary<LimitId, LimitAction>
            {
                [LimitIds.MaxImagePixels] = LimitAction.Fail,
                [LimitIds.MaxRenderPixels] = LimitAction.Clamp,
            },
        };

        Assert.AreEqual(LimitAction.Fail, limits.GetAction(LimitIds.MaxImagePixels));
        Assert.AreEqual(LimitAction.Clamp, limits.GetAction(LimitIds.MaxRenderPixels));
        Assert.AreEqual(LimitAction.Clamp, limits.GetAction(LimitIds.MaxImageDimension), "Not overridden: the default.");
        Assert.AreEqual(LimitAction.Fail, limits.GetAction(LimitIds.MaxInputBytes));
        Assert.AreEqual(LimitAction.Clamp, ResourceLimits.Server.GetAction(LimitIds.MaxImagePixels), "The preset is unchanged.");
        Assert.AreEqual(2, limits.ActionOverrides.Count);
        Assert.IsTrue(limits.ActionOverrides.TryGetValue(LimitIds.MaxRenderPixels, out LimitAction action));
        Assert.AreEqual(LimitAction.Clamp, action);
        Assert.AreEqual(LimitAction.Fail, limits.ActionOverrides[LimitIds.MaxImagePixels]);
        limits.Validate();
    }

    [TestMethod]
    [Requirement("FR-DIA-135")]
    public void ActionOverrides_AnActionThatTheLimitDoesNotAllow_IsRejectedForEveryLimit()
    {
        foreach (LimitId id in LimitIds.All)
        {
            foreach (LimitAction action in Enum.GetValues<LimitAction>())
            {
                if (ResourceLimits.IsActionAllowed(id, action))
                {
                    continue;
                }

                ArgumentException exception = Assert.Throws<ArgumentException>(
                    () => _ = new ResourceLimits { ActionOverrides = new Dictionary<LimitId, LimitAction> { [id] = action } },
                    id.Name + " " + action);

                Assert.AreEqual(nameof(ResourceLimits.ActionOverrides), exception.ParamName);
                StringAssert.Contains(exception.Message, id.Name);
                StringAssert.Contains(exception.Message, "not allowed");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-135")]
    public void ActionOverrides_TheOnlyActionOfALimit_IsAcceptedAsANoOp()
    {
        ResourceLimits limits = new()
        {
            ActionOverrides = new Dictionary<LimitId, LimitAction>
            {
                [LimitIds.MaxInputBytes] = LimitAction.Fail,
                [LimitIds.MaxRasterIslandPixels] = LimitAction.Clamp,
            },
        };

        Assert.AreEqual(LimitAction.Fail, limits.GetAction(LimitIds.MaxInputBytes));
        Assert.AreEqual(LimitAction.Clamp, limits.GetAction(LimitIds.MaxRasterIslandPixels));
    }

    [TestMethod]
    [Requirement("FR-DIA-135")]
    public void ActionOverrides_UnknownLimitOrUndefinedAction_IsRejected()
    {
        foreach (LimitId id in new[] { new LimitId("MaxNothing"), default })
        {
            ArgumentException unknown = Assert.Throws<ArgumentException>(
                () => _ = new ResourceLimits { ActionOverrides = new Dictionary<LimitId, LimitAction> { [id] = LimitAction.Fail } });
            Assert.AreEqual(nameof(ResourceLimits.ActionOverrides), unknown.ParamName);
            StringAssert.Contains(unknown.Message, "is not the name of a limit");
        }

        ArgumentException undefined = Assert.Throws<ArgumentException>(
            () => _ = new ResourceLimits { ActionOverrides = new Dictionary<LimitId, LimitAction> { [LimitIds.MaxImagePixels] = (LimitAction)7 } });
        Assert.AreEqual(nameof(ResourceLimits.ActionOverrides), undefined.ParamName);
    }

    [TestMethod]
    [Requirement("FR-DIA-135")]
    public void ActionOverrides_Null_ThrowsArgumentNullException()
    {
        ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => _ = new ResourceLimits { ActionOverrides = null! });

        Assert.AreEqual(nameof(ResourceLimits.ActionOverrides), exception.ParamName);
    }

    [TestMethod]
    [Requirement("FR-DIA-135")]
    public void ActionOverrides_ADuplicateFromACustomDictionary_IsRejected()
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => _ = new ResourceLimits { ActionOverrides = new DuplicatingDictionary() });

        Assert.AreEqual(nameof(ResourceLimits.ActionOverrides), exception.ParamName);
        StringAssert.Contains(exception.Message, "listed twice");
    }

    [TestMethod]
    [Requirement("FR-DIA-135")]
    public void ActionOverrides_AreCopied_SoLaterChangesOfTheSourceHaveNoEffect()
    {
        var source = new Dictionary<LimitId, LimitAction> { [LimitIds.MaxImagePixels] = LimitAction.Fail };
        ResourceLimits limits = new() { ActionOverrides = source };

        source[LimitIds.MaxImagePixels] = LimitAction.Clamp;
        source[LimitIds.MaxInputBytes] = LimitAction.Clamp;

        Assert.AreEqual(LimitAction.Fail, limits.GetAction(LimitIds.MaxImagePixels));
        Assert.AreEqual(1, limits.ActionOverrides.Count);
        Assert.IsFalse(limits.ActionOverrides is Dictionary<LimitId, LimitAction>, "The value must not be a mutable dictionary.");
    }

    [TestMethod]
    [Requirement("FR-DIA-135")]
    public void ActionOverrides_EnumerateInTheOrderOfTheNames()
    {
        ResourceLimits limits = new()
        {
            ActionOverrides = new Dictionary<LimitId, LimitAction>
            {
                [LimitIds.MaxRenderPixels] = LimitAction.Clamp,
                [LimitIds.MaxImagePixels] = LimitAction.Fail,
                [LimitIds.MaxImageDimension] = LimitAction.Fail,
            },
        };

        CollectionAssert.AreEqual(s_sortedOverrides, limits.ActionOverrides.Keys.Select(k => k.Name).ToArray());
        CollectionAssert.AreEqual(new[] { LimitAction.Fail, LimitAction.Fail, LimitAction.Clamp }, limits.ActionOverrides.Values.ToArray());
        CollectionAssert.AreEqual(s_sortedOverrides, limits.ActionOverrides.Select(p => p.Key.Name).ToArray());
        Assert.AreEqual("{ MaxImageDimension: Fail, MaxImagePixels: Fail, MaxRenderPixels: Clamp }", limits.ActionOverrides.ToString());
    }

    [TestMethod]
    [Requirement("FR-DIA-135")]
    public void ActionOverrides_WithTheSameEntries_AreEqualAndPartOfTheEqualityOfTheLimits()
    {
        ResourceLimits a = ResourceLimits.Server with { ActionOverrides = new Dictionary<LimitId, LimitAction> { [LimitIds.MaxImagePixels] = LimitAction.Fail } };
        ResourceLimits b = ResourceLimits.Server with { ActionOverrides = new Dictionary<LimitId, LimitAction> { [LimitIds.MaxImagePixels] = LimitAction.Fail } };
        ResourceLimits c = ResourceLimits.Server with { ActionOverrides = new Dictionary<LimitId, LimitAction> { [LimitIds.MaxImagePixels] = LimitAction.Clamp } };

        Assert.AreEqual(a, b);
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
        Assert.AreNotEqual(a, c);
        Assert.AreNotEqual(a, ResourceLimits.Server);
        Assert.AreEqual(ResourceLimits.Server, ResourceLimits.Server with { ActionOverrides = new Dictionary<LimitId, LimitAction>() }, "An empty override set is the default.");
    }

    [TestMethod]
    [Requirement("FR-DIA-135")]
    public void ActionOverrides_SurviveACopyWithAnotherLimit()
    {
        ResourceLimits limits = ResourceLimits.Server with { ActionOverrides = new Dictionary<LimitId, LimitAction> { [LimitIds.MaxImagePixels] = LimitAction.Fail } };

        ResourceLimits copy = limits with { MaxXmlDepth = 10 };

        Assert.AreEqual(LimitAction.Fail, copy.GetAction(LimitIds.MaxImagePixels));
        Assert.AreSame(limits.ActionOverrides, copy.ActionOverrides);
    }

    // ---- Helpers ----

    private static IEnumerable<ResourceLimits> AllPresets()
    {
        yield return ResourceLimits.Untrusted;
        yield return ResourceLimits.Server;
        yield return ResourceLimits.TrustedDesktop;
    }

    private static List<JsonElement> CatalogEntries()
    {
        using var document = JsonDocument.Parse(RegistryFiles.ReadText("eng/limits/limits.json"));
        return [.. document.RootElement.GetProperty("limits").EnumerateArray().Select(e => e.Clone())];
    }

    // The value that Get reports for a catalog value: whole units, milliseconds for durations, long.MaxValue for no limit.
    private static long CatalogValue(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Null)
        {
            return long.MaxValue;
        }

        if (value.ValueKind == JsonValueKind.Number)
        {
            return checked((long)value.GetDouble());
        }

        Match match = Quantity().Match(value.GetString()!);
        Assert.IsTrue(match.Success, "Unexpected value " + value.GetString());
        double number = double.Parse(match.Groups["n"].Value, CultureInfo.InvariantCulture);
        string unit = match.Groups["u"].Value;
        Assert.IsTrue(unit.Length == 0 || s_unitSuffixes.Contains(unit, StringComparer.Ordinal));
        return checked((long)(number * unit switch
        {
            "Ki" or "KiB" => 1024d,
            "Mi" or "MiB" => 1024d * 1024,
            "Gi" or "GiB" => 1024d * 1024 * 1024,
            "M" => 1_000_000d,
            "s" => 1000d,
            _ => 1d,
        }));
    }

    [GeneratedRegex(@"^(?<n>[0-9]+)(?: (?<u>[A-Za-z]+))?$")]
    private static partial Regex Quantity();

    /// <summary>A dictionary that lists one limit twice, which no real dictionary does.</summary>
    private sealed class DuplicatingDictionary : IReadOnlyDictionary<LimitId, LimitAction>
    {
        private static readonly KeyValuePair<LimitId, LimitAction>[] s_entries =
        [
            new(LimitIds.MaxImagePixels, LimitAction.Fail),
            new(LimitIds.MaxImagePixels, LimitAction.Clamp),
        ];

        public int Count => s_entries.Length;

        public IEnumerable<LimitId> Keys => s_entries.Select(e => e.Key);

        public IEnumerable<LimitAction> Values => s_entries.Select(e => e.Value);

        public LimitAction this[LimitId key] => throw new NotSupportedException();

        public bool ContainsKey(LimitId key)
        {
            throw new NotSupportedException();
        }

        public bool TryGetValue(LimitId key, out LimitAction value)
        {
            throw new NotSupportedException();
        }

        public IEnumerator<KeyValuePair<LimitId, LimitAction>> GetEnumerator()
        {
            return ((IEnumerable<KeyValuePair<LimitId, LimitAction>>)s_entries).GetEnumerator();
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }
    }
}

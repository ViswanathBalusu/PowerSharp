// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Resources;
using PowerSharp.Security;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Loading;

/// <summary>
/// Tests of the members of <see cref="LoadOptions"/> that spec 07 section 3.4 lists (T07.15.01, FR-DOM-300): defaults, <c>with</c>
/// copies and the validation messages.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-300")]
public sealed class LoadOptionsTests
{
    // ---- Defaults ----

    [TestMethod]
    public void Defaults_OfTheMembersOfSection34_AreTheDocumentedValues()
    {
        LoadOptions options = new();

        Assert.IsNull(options.Format);
        Assert.IsNull(options.Password);
        Assert.IsNull(options.Resources);
        Assert.IsNull(options.DefaultTextLanguage);
        Assert.IsNull(options.IdSeed);
        Assert.IsFalse(options.DropEmbeddedBinaries);
        Assert.IsFalse(options.EnableHistory);
        Assert.IsFalse(options.DeferSlideParsing);
        Assert.AreEqual(RepairPolicy.Repair, options.Repair);
        Assert.AreEqual(LoadScope.Full, options.Scope);
        Assert.AreEqual(1, options.MaxDegreeOfParallelism);
        Assert.AreSame(ResourceLimits.Server, options.Limits);
        Assert.AreSame(TimeProvider.System, options.TimeProvider);
    }

    [TestMethod]
    public void Defaults_OfTheRepairAndScopeEnumerations_AreTheirFirstValues()
    {
        Assert.AreEqual(0, (int)RepairPolicy.Repair);
        Assert.AreEqual(1, (int)RepairPolicy.Strict);
        Assert.AreEqual(0, (int)LoadScope.Full);
        Assert.AreEqual(1, (int)LoadScope.PropertiesOnly);
        Assert.AreEqual(2, Enum.GetValues<RepairPolicy>().Length);
        Assert.AreEqual(2, Enum.GetValues<LoadScope>().Length);
    }

    [TestMethod]
    public void Defaults_Validate_DoNotThrow()
    {
        new LoadOptions().Validate();
    }

    [TestMethod]
    public void Members_OfSection34_AllExistWithTheDeclaredTypes()
    {
        // Spec 07 section 3.4 sketch, with Spreadsheet replaced by Charts (spec 16 IR-CHM-005).
        (string Name, Type Type)[] expected =
        [
            ("Format", typeof(DocumentFormat?)),
            ("Password", typeof(SecretValue)),
            ("Fonts", typeof(PowerSharp.Primitives.Fonts.FontOptions)),
            ("Diagnostics", typeof(PowerSharp.Primitives.Diagnostics.DiagnosticsOptions)),
            ("Blobs", typeof(PowerSharp.Primitives.Blobs.BlobStoreOptions)),
            ("SourceAccess", typeof(PowerSharp.Primitives.Blobs.SourceAccess)),
            ("Resources", typeof(IResourceResolver)),
            ("Charts", typeof(PowerSharp.Spreadsheet.ChartWorkbookOptions)),
            ("DefaultTextLanguage", typeof(string)),
            ("DropEmbeddedBinaries", typeof(bool)),
            ("Repair", typeof(RepairPolicy)),
            ("EnableHistory", typeof(bool)),
            ("Scope", typeof(LoadScope)),
            ("DeferSlideParsing", typeof(bool)),
            ("MaxDegreeOfParallelism", typeof(int)),
            ("IdSeed", typeof(Guid?)),
            ("Limits", typeof(ResourceLimits)),
            ("TimeProvider", typeof(TimeProvider)),
        ];

        foreach ((string name, Type type) in expected)
        {
            PropertyInfo? property = typeof(LoadOptions).GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
            Assert.IsNotNull(property, name);
            Assert.AreEqual(type, property.PropertyType, name);
        }
    }

    // ---- With copies ----

    [TestMethod]
    public void With_EachNewMember_CopiesAndLeavesTheOriginalUnchanged()
    {
        using var secret = SecretValue.FromChars("pw");
        LoadOptions original = new();
        ResourceLimits untrusted = ResourceLimits.Untrusted;

        LoadOptions changed = original with
        {
            Password = secret,
            Resources = ResourceResolvers.DenyAll,
            DefaultTextLanguage = "de-DE",
            DropEmbeddedBinaries = true,
            Repair = RepairPolicy.Strict,
            EnableHistory = true,
            Scope = LoadScope.PropertiesOnly,
            DeferSlideParsing = true,
            MaxDegreeOfParallelism = 4,
            Limits = untrusted,
        };

        Assert.AreSame(secret, changed.Password);
        Assert.AreSame(ResourceResolvers.DenyAll, changed.Resources);
        Assert.AreEqual("de-DE", changed.DefaultTextLanguage);
        Assert.IsTrue(changed.DropEmbeddedBinaries);
        Assert.AreEqual(RepairPolicy.Strict, changed.Repair);
        Assert.IsTrue(changed.EnableHistory);
        Assert.AreEqual(LoadScope.PropertiesOnly, changed.Scope);
        Assert.IsTrue(changed.DeferSlideParsing);
        Assert.AreEqual(4, changed.MaxDegreeOfParallelism);
        Assert.AreSame(untrusted, changed.Limits);
        Assert.AreEqual(new LoadOptions(), original);
        Assert.AreNotEqual(original, changed);
        changed.Validate();
    }

    [TestMethod]
    public void Equality_SameValues_AreEqual()
    {
        LoadOptions first = new() { Repair = RepairPolicy.Strict, MaxDegreeOfParallelism = 2, DefaultTextLanguage = "en" };
        LoadOptions second = new() { Repair = RepairPolicy.Strict, MaxDegreeOfParallelism = 2, DefaultTextLanguage = "en" };

        Assert.AreEqual(first, second);
        Assert.AreNotEqual(first, first with { Scope = LoadScope.PropertiesOnly });
        Assert.AreNotEqual(first, first with { MaxDegreeOfParallelism = 3 });
    }

    [TestMethod]
    public void ToString_WithAPassword_DoesNotRevealIt()
    {
        using var secret = SecretValue.FromChars("hunter2-secret");

        string text = (new LoadOptions { Password = secret }).ToString();

        Assert.DoesNotContain("hunter2", text, StringComparison.Ordinal);
    }

    // ---- Validation ----

    [TestMethod]
    [DataRow("en")]
    [DataRow("en-US")]
    [DataRow("zh-Hant-TW")]
    [DataRow("x-private")]
    public void Validate_WellFormedDefaultTextLanguage_DoesNotThrow(string tag)
    {
        new LoadOptions { DefaultTextLanguage = tag }.Validate();
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(" en")]
    [DataRow("en_US")]
    [DataRow("english-language-x")]
    [DataRow("0409")]
    public void Validate_IllFormedDefaultTextLanguage_ThrowsNamingTheMember(string tag)
    {
        ArgumentException thrown = Assert.Throws<ArgumentException>(new LoadOptions { DefaultTextLanguage = tag }.Validate);

        Assert.AreEqual("DefaultTextLanguage", thrown.ParamName);
        StringAssert.Contains(thrown.Message, "BCP 47", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Validate_UndefinedRepairPolicy_ThrowsNamingTheMemberAndTheValue()
    {
        ArgumentException thrown = Assert.Throws<ArgumentException>(new LoadOptions { Repair = (RepairPolicy)7 }.Validate);

        Assert.AreEqual("Repair", thrown.ParamName);
        StringAssert.Contains(thrown.Message, "7", StringComparison.Ordinal);
        StringAssert.Contains(thrown.Message, "Strict", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Validate_UndefinedScope_ThrowsNamingTheMemberAndTheValue()
    {
        ArgumentException thrown = Assert.Throws<ArgumentException>(new LoadOptions { Scope = (LoadScope)(-1) }.Validate);

        Assert.AreEqual("Scope", thrown.ParamName);
        StringAssert.Contains(thrown.Message, "-1", StringComparison.Ordinal);
        StringAssert.Contains(thrown.Message, "PropertiesOnly", StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(int.MinValue)]
    public void Validate_MaxDegreeOfParallelismBelowOne_ThrowsNamingTheMember(int value)
    {
        ArgumentException thrown = Assert.Throws<ArgumentException>(new LoadOptions { MaxDegreeOfParallelism = value }.Validate);

        Assert.AreEqual("MaxDegreeOfParallelism", thrown.ParamName);
        StringAssert.Contains(thrown.Message, "at least 1", StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(64)]
    [DataRow(int.MaxValue)]
    public void Validate_MaxDegreeOfParallelismOneOrMore_DoesNotThrow(int value)
    {
        new LoadOptions { MaxDegreeOfParallelism = value }.Validate();
    }

    [TestMethod]
    public void Validate_NullLimits_ThrowsNamingTheMember()
    {
        ArgumentException thrown = Assert.Throws<ArgumentException>(new LoadOptions { Limits = null! }.Validate);

        Assert.AreEqual("Limits", thrown.ParamName);
    }

    [TestMethod]
    public void Validate_InvalidLimits_ThrowsNamingLimitsAndTheInnerLimit()
    {
        ResourceLimits invalid = ResourceLimits.Server with { MaxCompressionRatio = 0 };

        ArgumentException thrown = Assert.Throws<ArgumentException>(new LoadOptions { Limits = invalid }.Validate);

        Assert.AreEqual("Limits", thrown.ParamName);
        StringAssert.Contains(thrown.Message, "MaxCompressionRatio", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Validate_PresetLimits_DoNotThrow()
    {
        new LoadOptions { Limits = ResourceLimits.Untrusted }.Validate();
        new LoadOptions { Limits = ResourceLimits.Server }.Validate();
        new LoadOptions { Limits = ResourceLimits.TrustedDesktop }.Validate();
    }

    [TestMethod]
    public void Validate_NullPasswordAndResources_AreAllowed()
    {
        new LoadOptions { Password = null, Resources = null }.Validate();
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Tools;
using PowerSharp.Testing;
using PowerSharp.Tests.Brand.Fixtures;

namespace PowerSharp.Tests.AgentInterface;

/// <summary>The tool <c>deriveBrandKit</c> (T40.15.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-903")]
[Requirement("FR-ENH-900")]
public sealed class DeriveBrandKitToolTests
{
    [TestMethod]
    public void AnOpenTemplate_GivesTheKitThatTheOtherToolsRead()
    {
        (Presentation template, _) = BrandDeckBuilder.NewDeck();
        using Presentation open = template;
        long version = open.Version;

        DeriveBrandKitResult result = DeriveBrandKitTool.Run("deck_template", handle => handle == "deck_template" ? open : null);

        Assert.IsNull(result.ErrorCode, result.ErrorMessage);
        Assert.AreEqual(open.DeriveBrandKit().ToJson(), result.Kit);
        Assert.Contains(BrandDeckBuilder.Major, result.Kit!);
        Assert.IsTrue(BrandKit.TryParse(result.Kit!, out _, out _));
        Assert.IsNull(CheckBrandKitTool.Run(open, JsonElement.Parse(result.Kit!)).ErrorCode);
        Assert.IsTrue(AgentSchemas.TryGetText("brand-kit", out string? schema));
        Assert.IsTrue(JsonSchemaValidator.Create(JsonElement.Parse(schema)).Validate(JsonElement.Parse(result.Kit!)).IsValid);
        Assert.AreEqual(version, open.Version);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("deck_other\u0007")]
    public void AHandleThatIsNotOpen_FailsWithPsa4010(string? handle)
    {
        DeriveBrandKitResult result = DeriveBrandKitTool.Run(handle, static _ => null);

        Assert.AreEqual("PSA4010", result.ErrorCode);
        Assert.AreEqual("/template", result.JsonPointer);
        Assert.IsNull(result.Kit);
        Assert.DoesNotContain("\u0007", result.ErrorMessage!);
    }

    [TestMethod]
    public void AClosedDeck_FailsWithPsa4010()
    {
        var closed = Presentation.Create();
        closed.Dispose();

        Assert.AreEqual("PSA4010", DeriveBrandKitTool.Run("deck_a", _ => closed).ErrorCode);
    }

    [TestMethod]
    public void WithoutALookup_Throws()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(static () => DeriveBrandKitTool.Run("deck_a", null!));
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Operations.ProbeEngine;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>The entity tag and the version guard of a batch (T38.11.01, FR-AIX-033, FR-AIX-113).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-033")]
public sealed class VersionGuardTests
{
    [TestMethod]
    public void ETagOf_CombinesTheIdentityAndTheVersion()
    {
        using var deck = Presentation.Create(new CreateOptions { IdSeed = new Guid("0f9e8d7c-6b5a-4938-a271-605f4e3d2c1b") });
        byte[] input = [.. "PowerSharp/DeckView/identity"u8, .. Convert.FromHexString("0f9e8d7c6b5a4938a271605f4e3d2c1b")];
        string identity = Convert.ToHexStringLower(SHA256.HashData(input))[..16];

        Assert.AreEqual(identity + "-7", VersionGuard.ETagOf(deck, 7));
        Assert.AreEqual(identity + "-8", VersionGuard.ETagOf(deck, 8));
    }

    [TestMethod]
    public void Apply_StaleVersion_IsRejectedBeforeValidation()
    {
        using Presentation deck = Deck();
        int calls = 0;
        OperationEngine engine = Create(Rename, (_, _) => calls++);
        long read = deck.Version;
        var guarded = new ApplyOptions(IfMatchVersion: read);
        DeckOperation[] batch = [new ProbeOperation { Target = ShapeRef(deck), N = 1 }];

        ApplyResult first = engine.Apply(deck, batch, guarded);
        ApplyResult second = engine.Apply(deck, batch, guarded);

        Assert.AreEqual(ApplyStatus.Applied, first.Status);
        Assert.AreEqual(ApplyStatus.Rejected, second.Status);
        Assert.AreEqual(1, calls);
        OpError error = Assert.ContainsSingle(second.Errors);
        Assert.AreEqual("PSA3801", error.Code);
        Assert.AreEqual("/ifMatchVersion", error.JsonPointer);
        Assert.AreEqual(read.ToString(CultureInfo.InvariantCulture), error.Expected[0]);
        Assert.AreEqual(first.VersionAfter.ToString(CultureInfo.InvariantCulture), error.Found);
        Assert.AreEqual(first.VersionAfter, deck.Version);
        Assert.AreEqual("Skipped", Statuses(second));
    }

    [TestMethod]
    public void ApplyJson_StaleVersion_IsReportedInsteadOfSchemaErrors()
    {
        using Presentation deck = Deck();
        string stale = (deck.Version + 5).ToString(CultureInfo.InvariantCulture);

        ApplyResult result = Create(Rename).ApplyJson(deck, """{"ifMatchVersion":""" + stale + ""","ops":[{"op":"probe","n":"x"}]}""");
        ApplyResult typed = Create(Rename).Apply(deck, [], new ApplyOptions(IfMatchVersion: deck.Version + 5));

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.AreEqual("PSA3801", Assert.ContainsSingle(typed.Errors).Code);
    }

    [TestMethod]
    public void Apply_VersionOfADryRun_StillMatches()
    {
        using Presentation deck = Deck();
        OperationEngine engine = Create(Rename);
        long version = deck.Version;
        DeckOperation[] batch = [new ProbeOperation { Target = ShapeRef(deck), N = 1 }];

        ApplyResult dry = engine.Apply(deck, batch, new ApplyOptions(DryRun: true));

        Assert.AreEqual(version, dry.VersionAfter);
        Assert.AreEqual(ApplyStatus.Applied, engine.Apply(deck, batch, new ApplyOptions(IfMatchVersion: version)).Status);
        Assert.IsNull(VersionGuard.Check(null, 3));
        Assert.IsNull(VersionGuard.Check(3, 3));
    }
}

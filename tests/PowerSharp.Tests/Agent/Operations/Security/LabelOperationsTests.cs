// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Security;
using PowerSharp.Security;
using PowerSharp.Testing;
using PowerSharp.Tests.SecurityScanning;

namespace PowerSharp.Tests.Agent.Operations.Security;

/// <summary>The operations on sensitivity labels (T32.14.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-301")]
[Requirement("FR-SEC-303")]
public sealed class LabelOperationsTests
{
    private const string Internal = "2c6f3a10-1111-4222-8333-444455556666";
    private const string Secret = "2c6f3a10-1111-4222-8333-444455557777";
    private const string Site = "7d1e2b20-aaaa-4bbb-8ccc-ddddeeeeffff";
    private const string OtherSite = "7d1e2b20-aaaa-4bbb-8ccc-ddddeeee0000";

    private static readonly OperationTestKit s_kit = OperationTestKit.For(SecurityOperationModule.Instance).WithSnapshot(HostSecrets.Dump);

    private static Presentation Labeled()
    {
        Presentation deck = ScanDecks.Create();
        _ = deck.Security.SensitivityLabels.Set(new Guid(Internal), new Guid(Site), LabelAssignmentMethod.Standard);
        _ = deck.Security.SensitivityLabels.Set(new Guid(Internal), new Guid(OtherSite), LabelAssignmentMethod.Standard);
        return deck;
    }

    [TestMethod]
    public void Set_AddsTheLabel()
    {
        using Presentation deck = ScanDecks.Create();

        _ = s_kit.Apply(deck, new SetSensitivityLabelOperation { LabelId = Internal, SiteId = Site, Method = "privileged", ContentMarkings = ["header", "encryption"], Enabled = false })
            .Applied().Changed(0, "deck");

        SensitivityLabel label = deck.Security.SensitivityLabels.Single();
        Assert.AreEqual((LabelAssignmentMethod.Privileged, ContentMarkings.Header | ContentMarkings.Encryption, false, false), (label.Method, label.ContentMarkings, label.Enabled, label.Removed));
        Assert.IsFalse(deck.Security.HasPassword);
    }

    [TestMethod]
    public void Set_AnotherLabelOfTheSite_MarksTheOldOneAsRemoved_AndLeavesOtherSites()
    {
        using Presentation deck = Labeled();

        _ = s_kit.Apply(deck, new SetSensitivityLabelOperation { LabelId = Secret, SiteId = Site }).Applied();

        SensitivityLabelCollection labels = deck.Security.SensitivityLabels;
        Assert.HasCount(3, labels.ToList());
        Assert.IsTrue(labels.TryGet(new Guid(Internal), new Guid(Site), out SensitivityLabel? old) && old.Removed);
        Assert.IsTrue(labels.TryGet(new Guid(Internal), new Guid(OtherSite), out SensitivityLabel? foreign) && !foreign.Removed);
        Assert.IsTrue(labels.TryGet(new Guid(Secret), new Guid(Site), out SensitivityLabel? current) && current is { Enabled: true, Removed: false });
    }

    [TestMethod]
    public void Remove_KeepsARecordOrDeletes()
    {
        using Presentation deck = Labeled();

        _ = s_kit.Apply(deck, new RemoveSensitivityLabelOperation { LabelId = Internal }).Applied().Changed(0, "deck");
        Assert.IsTrue(deck.Security.SensitivityLabels.All(static label => label.Removed));
        _ = s_kit.Apply(deck, new RemoveSensitivityLabelOperation { LabelId = Internal, Mode = "delete" }).Applied();
        Assert.HasCount(0, deck.Security.SensitivityLabels.ToList());
    }

    [TestMethod]
    [Requirement("FR-SEC-304")]
    public void WhatIsWrong_IsNamed()
    {
        using Presentation deck = Labeled();

        _ = s_kit.Validate(deck, new SetSensitivityLabelOperation { LabelId = "internal", SiteId = Site }).Rejected().Error("PSA3204").At("/ops/0/labelId").Found("internal").HasHint();
        _ = s_kit.Validate(deck, new SetSensitivityLabelOperation { LabelId = Internal, SiteId = Guid.Empty.ToString() }).Rejected().Error("PSA3204").At("/ops/0/siteId");
        _ = s_kit.Validate(deck, new SetSensitivityLabelOperation { LabelId = Internal, SiteId = Site, ContentMarkings = ["header", "stamp"] }).Rejected().Error("PSA3806").At("/ops/0/contentMarkings/1");
        _ = s_kit.Validate(deck, new SetSensitivityLabelOperation { LabelId = Internal, SiteId = Site, Method = "auto" }).Rejected().Error("PSA3805").At("/ops/0/method");
        _ = s_kit.Validate(deck, new RemoveSensitivityLabelOperation { LabelId = "x" }).Rejected().Error("PSA3204").At("/ops/0/labelId");
        _ = s_kit.Validate(deck, new RemoveSensitivityLabelOperation { LabelId = Secret }).Rejected().Error("PSA3803").At("/ops/0/labelId").ExpectedIncludes(Internal).Found(Secret);
        _ = s_kit.Validate(deck, new RemoveSensitivityLabelOperation { LabelId = Internal, Mode = "hide" }).Rejected().Error("PSA3805").At("/ops/0/mode");
    }

    [TestMethod]
    [Requirement("FR-AIX-142")]
    public void ADryRunAndARollback_LeaveTheLabelsAsTheyWere()
    {
        DeckOperation[] all = [new SetSensitivityLabelOperation { LabelId = Secret, SiteId = Site }, new RemoveSensitivityLabelOperation { LabelId = Internal, Mode = "delete" }];

        _ = s_kit.DryRunEqualsRealRun(Labeled, all);
        using Presentation deck = Labeled();
        _ = s_kit.RollsBack(deck, [.. all, new RemoveSensitivityLabelOperation { LabelId = Internal }]).Error("PSA3803");
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Objects;
using PowerSharp.Objects;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Operations.Objects.ObjectFixture;
using static PowerSharp.Tests.Agent.Operations.Objects.ObjectKit;

namespace PowerSharp.Tests.Agent.Operations.Objects;

/// <summary>Tests of addActiveXControl and setActiveXProperties (T15.18.04, FR-MED-417).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-417")]
public sealed class ActiveXOperationTests
{
    private static AddActiveXControlOperation Add(ObjectFixture deck)
    {
        return new AddActiveXControlOperation
        {
            Parent = deck.Parent,
            Kind = ActiveXControlKind.WindowsMediaPlayer,
            Bounds = Box(0, 0, 914400, 457200),
            Properties = new Dictionary<string, string?> { ["URL"] = "clip.wmv" },
            AllowActiveX = true,
        };
    }

    private static string Added(ObjectFixture deck)
    {
        _ = Kit.Apply(deck.Presentation, Add(deck)).Applied();
        return ElementRef.Of(deck.Slide.Controls[0]).ToString();
    }

    private static string? Value(ActiveXControl control, string name)
    {
        return control.Properties.Single(property => property.Name == name).Value;
    }

    [TestMethod]
    public void Add_NeedsTheAllowance()
    {
        var deck = new ObjectFixture();

        Assert.AreEqual("PSA1510", deck.SingleError(Add(deck) with { AllowActiveX = null }).Code);
        Assert.AreEqual("PSA1510", deck.SingleError(Add(deck) with { AllowActiveX = false }).Code);
        Assert.AreEqual(0, deck.Slide.Controls.Count);
    }

    [TestMethod]
    public void Add_MakesAControl_WithARefAndItsUrl()
    {
        var deck = new ObjectFixture();

        string target = Added(deck);

        Assert.AreEqual(deck.Parent + "/control:1", target);
        Assert.AreEqual("clip.wmv", Value(deck.Slide.Controls[0], "URL"));
    }

    [TestMethod]
    public void Set_EditsProperties_AndRejectsUnknownOnes()
    {
        var deck = new ObjectFixture();
        string target = Added(deck);

        _ = Kit.Apply(deck.Presentation, new SetActiveXPropertiesOperation { Target = target, Properties = new Dictionary<string, string?> { ["URL"] = "other.wmv" } }).Applied();

        Assert.AreEqual("other.wmv", Value(deck.Slide.Controls[0], "URL"));
        OpError error = deck.SingleError(new SetActiveXPropertiesOperation { Target = target, Properties = new Dictionary<string, string?> { ["Nothing"] = "1" } });
        Assert.AreEqual("PSA1511", error.Code);
        Assert.AreEqual("PSA1514", deck.SingleError(new SetActiveXPropertiesOperation { Target = deck.Parent, Properties = new Dictionary<string, string?>() }).Code);
    }

    [TestMethod]
    public void Add_DryRunAndRollback()
    {
        var dry = new ObjectFixture();
        var real = new ObjectFixture();

        // The collection and the placeholder picture are made on first use, so they are made before the states are compared.
        _ = dry.Slide.Controls.Count + real.Slide.Controls.Count;
        _ = dry.Presentation.Images.Add(WindowsMediaPlayerTemplate.CreatePicture());
        _ = real.Presentation.Images.Add(WindowsMediaPlayerTemplate.CreatePicture());

        _ = Kit.DryRunEqualsRealRun(dry.Presentation, real.Presentation, ApplyOptions.Default, Add(real));

        var rejected = new ObjectFixture();
        _ = rejected.Slide.Controls.Count;
        _ = rejected.Presentation.Images.Add(WindowsMediaPlayerTemplate.CreatePicture());
        _ = Kit.RollsBack(rejected.Presentation, Add(rejected), Add(rejected) with { AllowActiveX = false });
    }
}

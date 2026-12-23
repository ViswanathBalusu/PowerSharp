// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Objects;
using PowerSharp.Objects;
using PowerSharp.Testing;
using PowerSharp.Tests.Media.Models;
using static PowerSharp.Tests.Agent.Operations.Objects.ObjectFixture;
using static PowerSharp.Tests.Agent.Operations.Objects.ObjectKit;

namespace PowerSharp.Tests.Agent.Operations.Objects;

/// <summary>Tests of addModel3D and setModel3DView (T15.18.06, FR-MED-419). Angles are in degrees.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-419")]
public sealed class Model3DOperationTests
{
    private static AddModel3DOperation Add(ObjectFixture deck)
    {
        return new AddModel3DOperation
        {
            Parent = deck.Parent,
            Source = new MediaSourceSpecJson { DataUri = "data:model/gltf-binary;base64," + Convert.ToBase64String(AddModel3DTests.Glb("[-1,-1,-1]", "[1,1,1]")) },
            Bounds = Box(0, 0, 914400, 914400),
        };
    }

    private static string Added(ObjectFixture deck)
    {
        _ = Kit.Apply(deck.Presentation, Add(deck)).Applied();
        return ElementRef.Of(deck.Single<Model3DFrame>()).ToString();
    }

    [TestMethod]
    public void Add_ValidatesTheModel()
    {
        var deck = new ObjectFixture();

        Assert.AreEqual("PSA1513", deck.SingleError(Add(deck) with { Source = TextSource("no model") }).Code);
    }

    [TestMethod]
    public void View_Changes_AndThePosterIsStale()
    {
        var deck = new ObjectFixture();
        string target = Added(deck);
        Model3DFrame frame = deck.Single<Model3DFrame>();
        Assert.IsFalse(frame.IsPosterStale);

        ApplyResult result = Kit.Apply(deck.Presentation, new SetModel3DViewOperation { Target = target, View = new Model3DViewJson { Rotation = new Rotation3Json { Y = 90 }, Scale = 2 } }).Result;

        Assert.AreEqual(ApplyStatus.Applied, result.Status);
        Assert.AreEqual(90, frame.View.ModelRotation.Longitude.Degrees, 1e-6);
        Assert.AreEqual(2, frame.View.ModelScale.X);
        Assert.IsTrue(frame.IsPosterStale);
        Assert.IsTrue(result.Operations[0].Diagnostics.Any(static warning => warning.Code.StartsWith("PS15", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void View_OutOfRange_IsRejected()
    {
        var deck = new ObjectFixture();
        string target = Added(deck);

        _ = deck.SingleError(new SetModel3DViewOperation { Target = target, View = new Model3DViewJson { FieldOfView = 180 } });
        _ = deck.SingleError(new SetModel3DViewOperation { Target = target, View = new Model3DViewJson { Scale = 0 } });
    }

    [TestMethod]
    public void Apply_DryRunUndoRollback()
    {
        DryRunUndoAndRollback(static deck =>
        {
            // The placeholder poster stays in the image store after a dry run, as the pictures of the fixture do.
            _ = deck.Presentation.Images.Add(Model3DDefaults.Placeholder());
            return Add(deck);
        });
    }
}

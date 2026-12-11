// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Animation;

/// <summary>
/// Tests of the common behavior data of <see cref="BehaviorNode"/> (T20.05.01, chapter 20 section 3.5, FR-ANI-060, SR-ANI-060,
/// IR-ANI-005).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ANI-060")]
[Requirement("IR-ANI-005")]
public sealed class BehaviorNodeTests
{
    [TestMethod]
    public void NewBehavior_DeclaresNothing()
    {
        var behavior = new TestBehavior();

        Assert.IsNull(behavior.Additive);
        Assert.IsNull(behavior.AdditiveToken);
        Assert.IsNull(behavior.Accumulate);
        Assert.IsNull(behavior.AccumulateToken);
        Assert.IsNull(behavior.TransformType);
        Assert.IsNull(behavior.TransformTypeToken);
        Assert.IsNull(behavior.From);
        Assert.IsNull(behavior.To);
        Assert.IsNull(behavior.By);
        Assert.IsNull(behavior.RuntimeContext);
        Assert.IsNull(behavior.Override);
        Assert.IsNull(behavior.OverrideToken);
        Assert.IsNull(behavior.Target);
        Assert.AreEqual(0, behavior.AttributeNames.Count);
    }

    [TestMethod]
    public void Behavior_IsALeafTimeNode_WithItsOwnCommonTimeNode()
    {
        var behavior = new TestBehavior();

        Assert.IsFalse(behavior.IsContainer);
        Assert.IsNotNull(behavior.Timing);
        Assert.AreSame(behavior, behavior.Timing.Parent);
        Assert.ThrowsExactly<InvalidOperationException>(() => behavior.Timing.Children.Add(new ParallelTimeNode()));
        Assert.AreEqual(TimeValue.Indefinite, behavior.DefaultDuration);
        TimeNode asNode = behavior;
        Assert.IsInstanceOfType<BehaviorNode>(asNode);
    }

    [TestMethod]
    [DataRow(BehaviorAdditive.Base, "base")]
    [DataRow(BehaviorAdditive.Sum, "sum")]
    [DataRow(BehaviorAdditive.Replace, "repl")]
    [DataRow(BehaviorAdditive.Multiply, "mult")]
    [DataRow(BehaviorAdditive.None, "none")]
    public void Additive_MapsToItsToken(BehaviorAdditive value, string token)
    {
        var behavior = new TestBehavior { Additive = value };

        Assert.AreEqual(value, behavior.Additive);
        Assert.AreEqual(token, behavior.AdditiveToken);

        var fromFile = new TestBehavior();
        fromFile.SetAdditiveFromToken(token);

        Assert.AreEqual(value, fromFile.Additive);
        Assert.AreEqual(token, fromFile.AdditiveToken);
    }

    [TestMethod]
    [DataRow(BehaviorAccumulate.None, "none")]
    [DataRow(BehaviorAccumulate.Always, "always")]
    public void Accumulate_MapsToItsToken(BehaviorAccumulate value, string token)
    {
        var behavior = new TestBehavior { Accumulate = value };

        Assert.AreEqual(value, behavior.Accumulate);
        Assert.AreEqual(token, behavior.AccumulateToken);

        var fromFile = new TestBehavior();
        fromFile.SetAccumulateFromToken(token);

        Assert.AreEqual(value, fromFile.Accumulate);
    }

    [TestMethod]
    [DataRow(BehaviorTransformType.Point, "pt")]
    [DataRow(BehaviorTransformType.Image, "img")]
    public void TransformType_MapsToItsToken(BehaviorTransformType value, string token)
    {
        var behavior = new TestBehavior { TransformType = value };

        Assert.AreEqual(value, behavior.TransformType);
        Assert.AreEqual(token, behavior.TransformTypeToken);

        var fromFile = new TestBehavior();
        fromFile.SetTransformTypeFromToken(token);

        Assert.AreEqual(value, fromFile.TransformType);
    }

    [TestMethod]
    [DataRow(BehaviorOverride.Normal, "normal")]
    [DataRow(BehaviorOverride.ChildStyle, "childStyle")]
    public void Override_MapsToItsToken(BehaviorOverride value, string token)
    {
        var behavior = new TestBehavior { Override = value };

        Assert.AreEqual(value, behavior.Override);
        Assert.AreEqual(token, behavior.OverrideToken);

        var fromFile = new TestBehavior();
        fromFile.SetOverrideFromToken(token);

        Assert.AreEqual(value, fromFile.Override);
    }

    [TestMethod]
    public void TokensThatTheSchemaDoesNotDefine_AreKeptAsUnknown()
    {
        var behavior = new TestBehavior();

        behavior.SetAdditiveFromToken("Base");
        behavior.SetAccumulateFromToken("sometimes");
        behavior.SetTransformTypeFromToken("");
        behavior.SetOverrideFromToken("childstyle");

        Assert.AreEqual(BehaviorAdditive.Unknown, behavior.Additive);
        Assert.AreEqual("Base", behavior.AdditiveToken);
        Assert.AreEqual(BehaviorAccumulate.Unknown, behavior.Accumulate);
        Assert.AreEqual("sometimes", behavior.AccumulateToken);
        Assert.AreEqual(BehaviorTransformType.Unknown, behavior.TransformType);
        Assert.AreEqual(string.Empty, behavior.TransformTypeToken);
        Assert.AreEqual(BehaviorOverride.Unknown, behavior.Override);
        Assert.AreEqual("childstyle", behavior.OverrideToken);
        Assert.ThrowsExactly<ArgumentNullException>(() => behavior.SetAdditiveFromToken(null!));
    }

    [TestMethod]
    public void Unknown_CannotBeAssigned_ExceptWhenItIsAlreadyTheValue()
    {
        var behavior = new TestBehavior();

        Assert.ThrowsExactly<ArgumentException>(() => behavior.Additive = BehaviorAdditive.Unknown);
        Assert.ThrowsExactly<ArgumentException>(() => behavior.Override = BehaviorOverride.Unknown);

        behavior.SetAdditiveFromToken("odd");
        behavior.Additive = BehaviorAdditive.Unknown;

        Assert.AreEqual("odd", behavior.AdditiveToken, "Assigning the unknown value again keeps its token.");

        behavior.Additive = BehaviorAdditive.Sum;

        Assert.AreEqual("sum", behavior.AdditiveToken);
        Assert.ThrowsExactly<ArgumentException>(() => behavior.Additive = BehaviorAdditive.Unknown);
    }

    [TestMethod]
    public void ValuesThatAreNotMembers_AreRejected()
    {
        var behavior = new TestBehavior();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => behavior.Additive = (BehaviorAdditive)99);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => behavior.Accumulate = (BehaviorAccumulate)(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => behavior.TransformType = (BehaviorTransformType)7);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => behavior.Override = (BehaviorOverride)3);
        Assert.IsNull(behavior.Additive);
    }

    [TestMethod]
    public void Enumerations_CanBeCleared()
    {
        var behavior = new TestBehavior { Additive = BehaviorAdditive.Sum, Accumulate = BehaviorAccumulate.Always };

        behavior.Additive = null;
        behavior.Accumulate = null;

        Assert.IsNull(behavior.Additive);
        Assert.IsNull(behavior.AdditiveToken);
        Assert.IsNull(behavior.Accumulate);
        Assert.IsNull(behavior.AccumulateToken);
    }

    [TestMethod]
    public void RawText_IsKeptVerbatim()
    {
        var behavior = new TestBehavior
        {
            From = " 0.5 ",
            To = "#ppt_x+1",
            By = string.Empty,
            RuntimeContext = "PPT",
        };

        Assert.AreEqual(" 0.5 ", behavior.From);
        Assert.AreEqual("#ppt_x+1", behavior.To);
        Assert.AreEqual(string.Empty, behavior.By, "An empty value is declared, not absent.");
        Assert.AreEqual("PPT", behavior.RuntimeContext);

        behavior.From = null;
        behavior.By = null;

        Assert.IsNull(behavior.From);
        Assert.IsNull(behavior.By);
    }

    [TestMethod]
    public void AttributeNames_AreCreatedOnceAndOwnedByTheBehavior()
    {
        var first = new TestBehavior();
        var second = new TestBehavior();

        first.AttributeNames.Add(AnimatedAttribute.PptX);

        AttributeNameList firstNames = first.AttributeNames;
        Assert.AreSame(firstNames, first.AttributeNames);
        Assert.AreNotSame(first.AttributeNames, second.AttributeNames);
        Assert.AreEqual(1, first.AttributeNames.Count);
        Assert.AreEqual(0, second.AttributeNames.Count);
        Assert.AreSame(first, first.AttributeNames.Parent);
    }

    // A behavior kind of the model is added by a later task; the common data is tested through this one.
    private sealed class TestBehavior : BehaviorNode
    {
    }
}

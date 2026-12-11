// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Primitives;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Animation;

/// <summary>
/// Tests of the common time node (<c>p:cTn</c>) and its enumerations (T20.04.03, FR-ANI-020, FR-ANI-023 to FR-ANI-029, FR-ANI-031,
/// IR-ANI-005, chapter 20 sections 3.2 and 3.4).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ANI-020")]
[Requirement("FR-ANI-023")]
[Requirement("FR-ANI-024")]
[Requirement("FR-ANI-025")]
[Requirement("FR-ANI-026")]
[Requirement("FR-ANI-027")]
[Requirement("FR-ANI-028")]
[Requirement("FR-ANI-029")]
[Requirement("FR-ANI-031")]
[Requirement("IR-ANI-005")]
public sealed class CommonTimeNodeTests
{
    // Reads a list through its public contract, as a caller that only knows IReadOnlyList<TimeNode> does (FR-ANI-004).
    private static IReadOnlyList<TimeNode> Upcast(IReadOnlyList<TimeNode> list)
    {
        return list;
    }

    // ---- Ownership ----

    [TestMethod]
    public void EveryTimeNode_OwnsExactlyOneCommonTimeNode()
    {
        foreach (TimeNode node in new TimeNode[] { new ParallelTimeNode(), new SequenceTimeNode(), new ExclusiveTimeNode() })
        {
            CommonTimeNode timing = node.Timing;

            Assert.IsNotNull(timing, node.GetType().Name);
            Assert.AreSame(timing, node.Timing, "The common time node is stable.");
            Assert.AreSame(node, timing.Parent, "The time node owns its common time node.");
        }
    }

    [TestMethod]
    public void CommonTimeNode_IsSealed_AndCannotBeCreatedOutsideTheLibrary()
    {
        Type type = typeof(CommonTimeNode);

        Assert.IsTrue(type.IsSealed);
        Assert.AreEqual(0, type.GetConstructors().Length, "There is no public constructor.");
    }

    [TestMethod]
    public void NewNode_DeclaresNothing()
    {
        CommonTimeNode timing = new ParallelTimeNode().Timing;

        Assert.AreEqual(0u, timing.Id);
        Assert.IsNull(timing.PresetId);
        Assert.IsNull(timing.PresetClass);
        Assert.IsNull(timing.PresetClassToken);
        Assert.IsNull(timing.PresetSubtype);
        Assert.IsNull(timing.Duration);
        Assert.IsNull(timing.RepeatCount);
        Assert.IsNull(timing.RepeatDuration);
        Assert.IsNull(timing.Speed);
        Assert.IsNull(timing.Accelerate);
        Assert.IsNull(timing.Decelerate);
        Assert.IsNull(timing.AutoReverse);
        Assert.IsNull(timing.Restart);
        Assert.IsNull(timing.RestartToken);
        Assert.IsNull(timing.Fill);
        Assert.IsNull(timing.FillToken);
        Assert.IsNull(timing.SyncBehavior);
        Assert.IsNull(timing.SyncBehaviorToken);
        Assert.IsNull(timing.TimeFilter);
        Assert.IsNull(timing.EventFilter);
        Assert.IsNull(timing.Display);
        Assert.IsNull(timing.MasterRelation);
        Assert.IsNull(timing.MasterRelationToken);
        Assert.IsNull(timing.BuildLevel);
        Assert.IsNull(timing.GroupId);
        Assert.IsNull(timing.IsAfterEffect);
        Assert.IsNull(timing.NodeType);
        Assert.IsNull(timing.NodeTypeToken);
        Assert.IsNull(timing.IsPlaceholderNode);
    }

    [TestMethod]
    public void ChildrenAndSubNodes_AreTheListsOfTheTimeNode()
    {
        var root = new ParallelTimeNode();
        var child = new SequenceTimeNode();
        var sub = new ParallelTimeNode();

        Assert.AreSame(root.Children, root.Timing.Children);
        Assert.AreSame(root.SubNodes, root.Timing.SubNodes);
        root.Timing.Children.Add(child);
        root.Timing.SubNodes.Add(sub);

        Assert.AreEqual(1, root.Timing.Children.Count);
        Assert.AreSame(child, root.Timing.Children[0]);
        Assert.AreSame(root, child.Parent);
        Assert.AreSame(sub, root.Timing.SubNodes[0]);
        Assert.AreEqual(1, Upcast(root.Timing.Children).Count);
        Assert.AreEqual(1, Upcast(root.Timing.SubNodes).Count);
    }

    [TestMethod]
    public void Children_OfALeafAcceptNothing()
    {
        CommonTimeNode leaf = new LeafTimeNode().Timing;

        Assert.ThrowsExactly<InvalidOperationException>(() => leaf.Children.Add(new ParallelTimeNode()));
        leaf.SubNodes.Add(new ParallelTimeNode());
        Assert.AreEqual(1, leaf.SubNodes.Count, "The sub node list is open to every kind of node.");
    }

    // ---- Plain declared values (FR-ANI-020, FR-ANI-021, FR-ANI-022, FR-ANI-025, FR-ANI-026, FR-ANI-028) ----

    [TestMethod]
    public void NumericAndBooleanProperties_HoldTheirValueAndNullRemovesThem()
    {
        CommonTimeNode timing = new ParallelTimeNode().Timing;

        timing.PresetId = 10;
        timing.PresetSubtype = -3;
        timing.BuildLevel = 2;
        timing.GroupId = uint.MaxValue;
        timing.AutoReverse = true;
        timing.Display = false;
        timing.IsAfterEffect = true;
        timing.IsPlaceholderNode = false;
        timing.Duration = TimeValue.FromMilliseconds(500);
        timing.RepeatDuration = TimeValue.Indefinite;
        timing.RepeatCount = RepeatCount.FromCount(2.5);

        Assert.AreEqual(10, timing.PresetId);
        Assert.AreEqual(-3, timing.PresetSubtype);
        Assert.AreEqual(2, timing.BuildLevel);
        Assert.AreEqual(uint.MaxValue, timing.GroupId);
        Assert.AreEqual(true, timing.AutoReverse);
        Assert.AreEqual(false, timing.Display);
        Assert.AreEqual(true, timing.IsAfterEffect);
        Assert.AreEqual(false, timing.IsPlaceholderNode);
        Assert.AreEqual(TimeValue.FromMilliseconds(500), timing.Duration);
        Assert.AreEqual(TimeValue.Indefinite, timing.RepeatDuration);
        Assert.AreEqual(RepeatCount.FromCount(2.5), timing.RepeatCount);

        timing.PresetId = null;
        timing.PresetSubtype = null;
        timing.BuildLevel = null;
        timing.GroupId = null;
        timing.AutoReverse = null;
        timing.Display = null;
        timing.IsAfterEffect = null;
        timing.IsPlaceholderNode = null;
        timing.Duration = null;
        timing.RepeatDuration = null;
        timing.RepeatCount = null;

        Assert.IsNull(timing.PresetId);
        Assert.IsNull(timing.PresetSubtype);
        Assert.IsNull(timing.BuildLevel);
        Assert.IsNull(timing.GroupId);
        Assert.IsNull(timing.AutoReverse);
        Assert.IsNull(timing.Display);
        Assert.IsNull(timing.IsAfterEffect);
        Assert.IsNull(timing.IsPlaceholderNode);
        Assert.IsNull(timing.Duration);
        Assert.IsNull(timing.RepeatDuration);
        Assert.IsNull(timing.RepeatCount);
    }

    [TestMethod]
    public void Durations_KeepZeroAndIndefiniteAsDeclaredValues()
    {
        CommonTimeNode timing = new ParallelTimeNode().Timing;

        timing.Duration = TimeValue.Zero;
        Assert.IsNotNull(timing.Duration, "Zero is declared, not removed.");
        Assert.AreEqual(0u, timing.Duration.Value.Milliseconds);

        timing.RepeatCount = RepeatCount.One;
        Assert.AreEqual(RepeatCount.One, timing.RepeatCount, "The default of one repetition stays declared.");
        timing.RepeatCount = RepeatCount.Indefinite;
        Assert.IsTrue(timing.RepeatCount!.Value.IsIndefinite);
    }

    // ---- Filters (FR-ANI-027) ----

    [TestMethod]
    public void Filters_AreKeptVerbatim_IncludingEmptyAndUnknownText()
    {
        CommonTimeNode timing = new ParallelTimeNode().Timing;

        timing.EventFilter = "cancelBubble";
        timing.TimeFilter = "0,0; 0.5,0.7; 1,1";
        Assert.AreEqual("cancelBubble", timing.EventFilter);
        Assert.AreEqual("0,0; 0.5,0.7; 1,1", timing.TimeFilter);

        timing.EventFilter = string.Empty;
        timing.TimeFilter = " Odd Case ";
        Assert.AreEqual(string.Empty, timing.EventFilter, "An empty filter is declared and stays.");
        Assert.AreEqual(" Odd Case ", timing.TimeFilter);

        timing.EventFilter = null;
        timing.TimeFilter = null;
        Assert.IsNull(timing.EventFilter);
        Assert.IsNull(timing.TimeFilter);
    }

    // ---- Speed (FR-ANI-023) ----

    [TestMethod]
    public void Speed_Zero_ThrowsAndKeepsTheValue()
    {
        CommonTimeNode timing = new ParallelTimeNode().Timing;
        timing.Speed = Ratio.FromPercent(50);

        ArgumentOutOfRangeException ex = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => timing.Speed = Ratio.Zero);

        Assert.AreEqual("value", ex.ParamName);
        StringAssert.Contains(ex.Message, "Speed cannot be zero");
        Assert.AreEqual(Ratio.FromPercent(50), timing.Speed);
    }

    [TestMethod]
    public void Speed_AcceptsNegativeAndLargeValues_AndNullRemovesIt()
    {
        CommonTimeNode timing = new ParallelTimeNode().Timing;

        timing.Speed = Ratio.FromPercent(-100);
        Assert.AreEqual(Ratio.FromPercent(-100), timing.Speed, "A negative speed plays in reverse.");
        timing.Speed = Ratio.FromPercent(400);
        Assert.AreEqual(400_000, timing.Speed!.Value.Units);
        timing.Speed = Ratio.One;
        Assert.AreEqual(Ratio.One, timing.Speed, "100% is the default and stays declared.");
        timing.Speed = null;
        Assert.IsNull(timing.Speed);
    }

    // ---- Accelerate and decelerate (FR-ANI-024) ----

    [TestMethod]
    public void AccelerateAndDecelerate_AcceptTheFullRange()
    {
        CommonTimeNode timing = new ParallelTimeNode().Timing;

        timing.Accelerate = Ratio.Zero;
        timing.Decelerate = Ratio.Zero;
        Assert.AreEqual(Ratio.Zero, timing.Accelerate, "Zero is the default and stays declared.");
        Assert.AreEqual(Ratio.Zero, timing.Decelerate);

        timing.Accelerate = Ratio.One;
        Assert.AreEqual(Ratio.One, timing.Accelerate);
        timing.Accelerate = Ratio.FromPercent(50);
        timing.Decelerate = Ratio.FromPercent(50);
        Assert.AreEqual(50_000, timing.Accelerate!.Value.Units);
        Assert.AreEqual(50_000, timing.Decelerate!.Value.Units, "A sum of exactly 100% is allowed.");
    }

    [TestMethod]
    public void AccelerateAndDecelerate_OutsideZeroToOne_Throw()
    {
        CommonTimeNode timing = new ParallelTimeNode().Timing;

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => timing.Accelerate = new Ratio(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => timing.Accelerate = new Ratio(100_001));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => timing.Decelerate = new Ratio(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => timing.Decelerate = new Ratio(100_001));
        Assert.IsNull(timing.Accelerate);
        Assert.IsNull(timing.Decelerate);
    }

    [TestMethod]
    public void Accelerate_ThatMakesTheSumExceedOne_ThrowsNamingBothProperties()
    {
        CommonTimeNode timing = new ParallelTimeNode().Timing;
        timing.Decelerate = Ratio.FromPercent(60);
        timing.Accelerate = Ratio.FromPercent(40);

        ArgumentException ex = Assert.ThrowsExactly<ArgumentException>(() => timing.Accelerate = Ratio.FromPercent(50));

        StringAssert.Contains(ex.Message, "Accelerate");
        StringAssert.Contains(ex.Message, "Decelerate");
        StringAssert.Contains(ex.Message, "50%");
        StringAssert.Contains(ex.Message, "60%");
        Assert.AreEqual("value", ex.ParamName);
        Assert.AreEqual(Ratio.FromPercent(40), timing.Accelerate, "A rejected value changes nothing.");
    }

    [TestMethod]
    public void Decelerate_ThatMakesTheSumExceedOne_ThrowsNamingBothProperties()
    {
        CommonTimeNode timing = new ParallelTimeNode().Timing;
        timing.Accelerate = Ratio.FromPercent(70);

        ArgumentException ex = Assert.ThrowsExactly<ArgumentException>(() => timing.Decelerate = Ratio.FromPercent(30.001));

        StringAssert.Contains(ex.Message, "Decelerate");
        StringAssert.Contains(ex.Message, "Accelerate");
        StringAssert.Contains(ex.Message, "70%");
        Assert.IsNull(timing.Decelerate);

        timing.Decelerate = Ratio.FromPercent(30);
        Assert.AreEqual(Ratio.FromPercent(30), timing.Decelerate);
    }

    [TestMethod]
    public void RemovingOneEase_FreesTheOther()
    {
        CommonTimeNode timing = new ParallelTimeNode().Timing;
        timing.Accelerate = Ratio.One;
        Assert.ThrowsExactly<ArgumentException>(() => timing.Decelerate = Ratio.FromPercent(1));

        timing.Accelerate = null;
        timing.Decelerate = Ratio.One;

        Assert.IsNull(timing.Accelerate);
        Assert.AreEqual(Ratio.One, timing.Decelerate);
    }

    // ---- Enumerations (FR-ANI-020, FR-ANI-025, FR-ANI-026, FR-ANI-029, IR-ANI-005) ----

    [TestMethod]
    public void PresetClass_MapsEveryMemberToItsToken()
    {
        CommonTimeNode timing = new ParallelTimeNode().Timing;
        (EffectClass Value, string Token)[] cases =
        [
            (EffectClass.Entrance, "entr"), (EffectClass.Exit, "exit"), (EffectClass.Emphasis, "emph"),
            (EffectClass.MotionPath, "path"), (EffectClass.OleVerb, "verb"), (EffectClass.MediaCall, "mediacall"),
        ];

        foreach ((EffectClass value, string token) in cases)
        {
            timing.PresetClass = value;
            Assert.AreEqual(value, timing.PresetClass, token);
            Assert.AreEqual(token, timing.PresetClassToken);
        }

        timing.PresetClass = null;
        Assert.IsNull(timing.PresetClass);
        Assert.IsNull(timing.PresetClassToken);
    }

    [TestMethod]
    public void Restart_MapsEveryMemberToItsToken()
    {
        CommonTimeNode timing = new ParallelTimeNode().Timing;
        (TimeNodeRestart Value, string Token)[] cases =
        [
            (TimeNodeRestart.Always, "always"), (TimeNodeRestart.WhenNotActive, "whenNotActive"), (TimeNodeRestart.Never, "never"),
        ];

        foreach ((TimeNodeRestart value, string token) in cases)
        {
            timing.Restart = value;
            Assert.AreEqual(value, timing.Restart, token);
            Assert.AreEqual(token, timing.RestartToken);
        }

        timing.Restart = null;
        Assert.IsNull(timing.Restart);
        Assert.IsNull(timing.RestartToken);
    }

    [TestMethod]
    public void Fill_MapsEveryMemberToItsToken()
    {
        CommonTimeNode timing = new ParallelTimeNode().Timing;
        (TimeNodeFill Value, string Token)[] cases =
        [
            (TimeNodeFill.Remove, "remove"), (TimeNodeFill.Freeze, "freeze"), (TimeNodeFill.Hold, "hold"), (TimeNodeFill.Transition, "transition"),
        ];

        foreach ((TimeNodeFill value, string token) in cases)
        {
            timing.Fill = value;
            Assert.AreEqual(value, timing.Fill, token);
            Assert.AreEqual(token, timing.FillToken);
        }

        timing.Fill = null;
        Assert.IsNull(timing.Fill);
        Assert.IsNull(timing.FillToken);
    }

    [TestMethod]
    public void SyncBehavior_MapsEveryMemberToItsToken()
    {
        CommonTimeNode timing = new ParallelTimeNode().Timing;
        (TimeNodeSync Value, string Token)[] cases = [(TimeNodeSync.CanSlip, "canSlip"), (TimeNodeSync.Locked, "locked")];

        foreach ((TimeNodeSync value, string token) in cases)
        {
            timing.SyncBehavior = value;
            Assert.AreEqual(value, timing.SyncBehavior, token);
            Assert.AreEqual(token, timing.SyncBehaviorToken);
        }

        timing.SyncBehavior = null;
        Assert.IsNull(timing.SyncBehavior);
        Assert.IsNull(timing.SyncBehaviorToken);
    }

    [TestMethod]
    public void MasterRelation_MapsEveryMemberToItsToken()
    {
        CommonTimeNode timing = new ParallelTimeNode().Timing;
        (MasterRelation Value, string Token)[] cases =
        [
            (MasterRelation.SameClick, "sameClick"), (MasterRelation.LastClick, "lastClick"), (MasterRelation.NextClick, "nextClick"),
        ];

        foreach ((MasterRelation value, string token) in cases)
        {
            timing.MasterRelation = value;
            Assert.AreEqual(value, timing.MasterRelation, token);
            Assert.AreEqual(token, timing.MasterRelationToken);
        }

        timing.MasterRelation = null;
        Assert.IsNull(timing.MasterRelation);
        Assert.IsNull(timing.MasterRelationToken);
    }

    [TestMethod]
    public void NodeType_MapsEveryMemberToItsToken()
    {
        CommonTimeNode timing = new ParallelTimeNode().Timing;
        (TimeNodeType Value, string Token)[] cases =
        [
            (TimeNodeType.ClickEffect, "clickEffect"), (TimeNodeType.WithEffect, "withEffect"), (TimeNodeType.AfterEffect, "afterEffect"),
            (TimeNodeType.MainSequence, "mainSeq"), (TimeNodeType.InteractiveSequence, "interactiveSeq"),
            (TimeNodeType.ClickParagraph, "clickPar"), (TimeNodeType.WithGroup, "withGroup"), (TimeNodeType.AfterGroup, "afterGroup"),
            (TimeNodeType.TimingRoot, "tmRoot"),
        ];

        foreach ((TimeNodeType value, string token) in cases)
        {
            timing.NodeType = value;
            Assert.AreEqual(value, timing.NodeType, token);
            Assert.AreEqual(token, timing.NodeTypeToken);
        }

        timing.NodeType = null;
        Assert.IsNull(timing.NodeType);
        Assert.IsNull(timing.NodeTypeToken);
    }

    [TestMethod]
    public void EveryEnumeration_EndsWithUnknown()
    {
        Assert.AreEqual(nameof(EffectClass.Unknown), Enum.GetNames<EffectClass>()[^1]);
        Assert.AreEqual(nameof(TimeNodeRestart.Unknown), Enum.GetNames<TimeNodeRestart>()[^1]);
        Assert.AreEqual(nameof(TimeNodeFill.Unknown), Enum.GetNames<TimeNodeFill>()[^1]);
        Assert.AreEqual(nameof(TimeNodeSync.Unknown), Enum.GetNames<TimeNodeSync>()[^1]);
        Assert.AreEqual(nameof(MasterRelation.Unknown), Enum.GetNames<MasterRelation>()[^1]);
        Assert.AreEqual(nameof(TimeNodeType.Unknown), Enum.GetNames<TimeNodeType>()[^1]);
    }

    [TestMethod]
    public void UnknownTokens_FromAFile_KeepTheRawToken()
    {
        CommonTimeNode timing = new ParallelTimeNode().Timing;

        timing.SetPresetClassFromToken("future");
        timing.SetRestartFromToken("Always");
        timing.SetFillFromToken("");
        timing.SetSyncBehaviorFromToken("cannotSlip");
        timing.SetMasterRelationFromToken("prevClick");
        timing.SetNodeTypeFromToken("customType");

        Assert.AreEqual(EffectClass.Unknown, timing.PresetClass);
        Assert.AreEqual("future", timing.PresetClassToken);
        Assert.AreEqual(TimeNodeRestart.Unknown, timing.Restart);
        Assert.AreEqual("Always", timing.RestartToken, "Tokens are case-sensitive and kept as spelled.");
        Assert.AreEqual(TimeNodeFill.Unknown, timing.Fill);
        Assert.AreEqual(string.Empty, timing.FillToken);
        Assert.AreEqual(TimeNodeSync.Unknown, timing.SyncBehavior);
        Assert.AreEqual("cannotSlip", timing.SyncBehaviorToken);
        Assert.AreEqual(MasterRelation.Unknown, timing.MasterRelation);
        Assert.AreEqual("prevClick", timing.MasterRelationToken);
        Assert.AreEqual(TimeNodeType.Unknown, timing.NodeType);
        Assert.AreEqual("customType", timing.NodeTypeToken);
    }

    [TestMethod]
    public void SchemaTokens_FromAFile_MapToTheirMembers()
    {
        CommonTimeNode timing = new ParallelTimeNode().Timing;

        timing.SetPresetClassFromToken("path");
        timing.SetRestartFromToken("whenNotActive");
        timing.SetFillFromToken("transition");
        timing.SetSyncBehaviorFromToken("locked");
        timing.SetMasterRelationFromToken("nextClick");
        timing.SetNodeTypeFromToken("tmRoot");

        Assert.AreEqual(EffectClass.MotionPath, timing.PresetClass);
        Assert.AreEqual(TimeNodeRestart.WhenNotActive, timing.Restart);
        Assert.AreEqual(TimeNodeFill.Transition, timing.Fill);
        Assert.AreEqual(TimeNodeSync.Locked, timing.SyncBehavior);
        Assert.AreEqual(MasterRelation.NextClick, timing.MasterRelation);
        Assert.AreEqual(TimeNodeType.TimingRoot, timing.NodeType);
    }

    [TestMethod]
    public void Unknown_CannotBeAssigned_ExceptWhenAlreadyUnknown()
    {
        CommonTimeNode timing = new ParallelTimeNode().Timing;

        Assert.ThrowsExactly<ArgumentException>(() => timing.PresetClass = EffectClass.Unknown);
        Assert.ThrowsExactly<ArgumentException>(() => timing.Restart = TimeNodeRestart.Unknown);
        Assert.ThrowsExactly<ArgumentException>(() => timing.Fill = TimeNodeFill.Unknown);
        Assert.ThrowsExactly<ArgumentException>(() => timing.SyncBehavior = TimeNodeSync.Unknown);
        Assert.ThrowsExactly<ArgumentException>(() => timing.MasterRelation = MasterRelation.Unknown);
        Assert.ThrowsExactly<ArgumentException>(() => timing.NodeType = TimeNodeType.Unknown);
        Assert.IsNull(timing.NodeType);

        timing.SetNodeTypeFromToken("x");
        timing.NodeType = TimeNodeType.Unknown;
        Assert.AreEqual("x", timing.NodeTypeToken, "Assigning Unknown to an unknown value keeps its token.");

        timing.NodeType = TimeNodeType.WithEffect;
        Assert.AreEqual("withEffect", timing.NodeTypeToken, "A member replaces the raw token.");
        Assert.ThrowsExactly<ArgumentException>(() => timing.NodeType = TimeNodeType.Unknown);
    }

    [TestMethod]
    public void UndefinedEnumerationValues_Throw()
    {
        CommonTimeNode timing = new ParallelTimeNode().Timing;

        Assert.AreEqual("value", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => timing.PresetClass = (EffectClass)99).ParamName);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => timing.Restart = (TimeNodeRestart)(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => timing.Fill = (TimeNodeFill)99);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => timing.SyncBehavior = (TimeNodeSync)99);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => timing.MasterRelation = (MasterRelation)99);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => timing.NodeType = (TimeNodeType)99);
        Assert.IsNull(timing.PresetClass);
    }

    [TestMethod]
    public void FromToken_RejectsNull()
    {
        CommonTimeNode timing = new ParallelTimeNode().Timing;

        Assert.ThrowsExactly<ArgumentNullException>(() => timing.SetNodeTypeFromToken(null!));
    }

    // ---- Declared defaults (FR-ANI-031, SR-ANI-019) ----

    [TestMethod]
    public void SettingTheSchemaDefault_KeepsItDeclared_AndNullRemovesIt()
    {
        CommonTimeNode timing = new SequenceTimeNode().Timing;

        timing.Speed = Ratio.One;
        timing.Accelerate = Ratio.Zero;
        timing.Decelerate = Ratio.Zero;
        timing.AutoReverse = false;
        timing.Restart = TimeNodeRestart.Always;
        timing.Fill = TimeNodeFill.Remove;
        timing.SyncBehavior = TimeNodeSync.CanSlip;
        timing.Display = true;
        timing.RepeatCount = RepeatCount.One;
        timing.IsAfterEffect = false;
        timing.IsPlaceholderNode = false;

        Assert.IsNotNull(timing.Speed);
        Assert.IsNotNull(timing.Accelerate);
        Assert.IsNotNull(timing.Decelerate);
        Assert.IsNotNull(timing.AutoReverse);
        Assert.IsNotNull(timing.Restart);
        Assert.IsNotNull(timing.Fill);
        Assert.IsNotNull(timing.SyncBehavior);
        Assert.IsNotNull(timing.Display);
        Assert.IsNotNull(timing.RepeatCount);
        Assert.IsNotNull(timing.IsAfterEffect);
        Assert.IsNotNull(timing.IsPlaceholderNode);

        timing.Speed = null;
        timing.Accelerate = null;
        timing.Decelerate = null;
        timing.AutoReverse = null;
        timing.Restart = null;
        timing.Fill = null;
        timing.SyncBehavior = null;
        timing.Display = null;
        timing.RepeatCount = null;
        timing.IsAfterEffect = null;
        timing.IsPlaceholderNode = null;

        Assert.IsNull(timing.Speed);
        Assert.IsNull(timing.Accelerate);
        Assert.IsNull(timing.Decelerate);
        Assert.IsNull(timing.AutoReverse);
        Assert.IsNull(timing.Restart);
        Assert.IsNull(timing.Fill);
        Assert.IsNull(timing.SyncBehavior);
        Assert.IsNull(timing.Display);
        Assert.IsNull(timing.RepeatCount);
        Assert.IsNull(timing.IsAfterEffect);
        Assert.IsNull(timing.IsPlaceholderNode);
    }

    [TestMethod]
    public void PropertiesOfOneNode_DoNotAffectAnother()
    {
        CommonTimeNode first = new ParallelTimeNode().Timing;
        CommonTimeNode second = new SequenceTimeNode().Timing;

        first.Speed = Ratio.FromPercent(200);
        first.NodeType = TimeNodeType.MainSequence;

        Assert.IsNull(second.Speed);
        Assert.IsNull(second.NodeType);
    }

    private sealed class LeafTimeNode : TimeNode
    {
        public LeafTimeNode()
            : base(isContainer: false)
        {
        }
    }
}

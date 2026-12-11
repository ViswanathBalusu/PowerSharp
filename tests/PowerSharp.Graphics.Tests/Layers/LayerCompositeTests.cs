// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Tests.Building;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Layers;

// FR-DLS-047: CompositeOperator, LayerParams.Composite and how the builder treats it.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-018")]
[Requirement("FR-DLS-045")]
[Requirement("FR-DLS-047")]
public sealed class LayerCompositeTests
{
    private static readonly string[] s_operatorNames =
    [
        "SourceOver", "Clear", "Copy", "Destination", "DestinationOver", "SourceIn", "DestinationIn", "SourceOut",
        "DestinationOut", "SourceAtop", "DestinationAtop", "Xor", "PlusLighter",
    ];

    [TestMethod]
    public void CompositeOperator_HasTheThirteenW3COperatorsWithStableNumbers()
    {
        CompositeOperator[] operators = Enum.GetValues<CompositeOperator>();

        Assert.HasCount(13, operators);
        for (int i = 0; i < s_operatorNames.Length; i++)
        {
            Assert.AreEqual(s_operatorNames[i], operators[i].ToString());
            Assert.AreEqual(i, (int)operators[i]);
        }
    }

    [TestMethod]
    public void Composite_DefaultsToSourceOver()
    {
        Assert.AreEqual(CompositeOperator.SourceOver, LayerParams.Default.Composite);
        Assert.AreEqual(CompositeOperator.SourceOver, new LayerParams(0.5f, BlendMode.Multiply, isolated: true).Composite);
        Assert.AreEqual(0, (int)default(LayerParams).Composite);
    }

    [TestMethod]
    public void Constructor_StoresEveryOperator()
    {
        foreach (CompositeOperator op in Enum.GetValues<CompositeOperator>())
        {
            Assert.AreEqual(op, new LayerParams(0.5f, composite: op).Composite);
        }
    }

    [TestMethod]
    public void Constructor_WithAnUndefinedOperator_Throws()
    {
        ArgumentOutOfRangeException tooLarge = Assert.Throws<ArgumentOutOfRangeException>(() => new LayerParams(1f, composite: (CompositeOperator)13));
        ArgumentOutOfRangeException negative = Assert.Throws<ArgumentOutOfRangeException>(() => new LayerParams(1f, composite: (CompositeOperator)(-1)));

        Assert.AreEqual("composite", tooLarge.ParamName);
        Assert.AreEqual("composite", negative.ParamName);
    }

    [TestMethod]
    public void Equality_DistinguishesTheOperator()
    {
        Assert.AreEqual(new LayerParams(0.5f, composite: CompositeOperator.Xor), new LayerParams(0.5f, composite: CompositeOperator.Xor));
        Assert.AreNotEqual(new LayerParams(0.5f, composite: CompositeOperator.Xor), new LayerParams(0.5f));
    }

    [TestMethod]
    public void IsPassThrough_IsFalseForAnyOperatorOtherThanSourceOver()
    {
        Assert.IsTrue(LayerParams.Default.IsPassThrough);
        foreach (CompositeOperator op in Enum.GetValues<CompositeOperator>())
        {
            Assert.AreEqual(op == CompositeOperator.SourceOver, new LayerParams(1f, composite: op).IsPassThrough, op.ToString());
        }
    }

    [TestMethod]
    public void ToString_NamesTheOperatorOnlyWhenItIsNotTheDefault()
    {
        Assert.AreEqual("PushLayer opacity 0.5 Multiply", new LayerParams(0.5f, BlendMode.Multiply).ToString());
        Assert.AreEqual(
            "PushLayer opacity 0.5 Multiply composite Xor isolated",
            new LayerParams(0.5f, BlendMode.Multiply, isolated: true, composite: CompositeOperator.Xor).ToString());
    }

    // ------------------------------------------------------------------ builder

    [TestMethod]
    public void Builder_KeepsTheOperatorOfARecordedLayer()
    {
        DisplayListBuilder builder = BuilderFixtures.NewBuilder();
        foreach (CompositeOperator op in Enum.GetValues<CompositeOperator>())
        {
            using (builder.Layer(new LayerParams(0.5f, BlendMode.Color, isolated: true, composite: op)))
            {
                builder.FillPath(new PathId(0), builder.AddPaint(BuilderFixtures.Red));
            }
        }

        DisplayList list = builder.Build();

        CompositeOperator[] recorded = list.Commands.ToArray()
            .Where(static command => command.Opcode == Opcode.PushLayer)
            .Select(command => command.AsPushLayer(list.Payloads).Parameters.Composite)
            .ToArray();
        CollectionAssert.AreEqual(Enum.GetValues<CompositeOperator>(), recorded);
    }

    [TestMethod]
    public void Builder_DropsAnInvisibleLayerOnlyWhenItsOperatorLeavesTheBackdropAlone()
    {
        foreach (CompositeOperator op in Enum.GetValues<CompositeOperator>())
        {
            DisplayListBuilder builder = BuilderFixtures.NewBuilder();
            using (builder.Layer(new LayerParams(0f, composite: op)))
            {
                builder.FillPath(new PathId(0), builder.AddPaint(BuilderFixtures.Red));
            }

            DisplayList list = builder.Build();

            bool dropped = list.CommandCount == 0;
            bool keepsBackdrop = op is CompositeOperator.SourceOver or CompositeOperator.Destination or CompositeOperator.DestinationOver
                or CompositeOperator.DestinationOut or CompositeOperator.SourceAtop or CompositeOperator.Xor or CompositeOperator.PlusLighter;
            Assert.AreEqual(keepsBackdrop, dropped, op.ToString());
            if (!dropped)
            {
                Assert.AreEqual(3, list.CommandCount, op.ToString());
                Assert.AreEqual(0, list.DroppedCommandCount, op.ToString());
            }
        }
    }

    [TestMethod]
    public void ImportSubList_CopiesTheOperatorOfItsLayers()
    {
        DisplayListBuilder source = BuilderFixtures.NewBuilder();
        using (source.Layer(new LayerParams(0.75f, BlendMode.Overlay, isolated: true, composite: CompositeOperator.SourceAtop)))
        {
            source.FillPath(new PathId(0), source.AddPaint(BuilderFixtures.Blue));
        }

        DisplayList sourceList = source.Build();

        DisplayListBuilder page = BuilderFixtures.NewBuilder();
        page.DrawList(page.ImportSubList(sourceList));
        DisplayList pageList = page.Build();

        DrawListView draw = pageList.Commands[^1].AsDrawList(pageList.Payloads);
        SubList imported = pageList.Resources[draw.SubList];
        LayerParams layer = imported.Commands[0].AsPushLayer(imported.Payloads).Parameters;
        Assert.AreEqual(CompositeOperator.SourceAtop, layer.Composite);
        Assert.AreEqual(BlendMode.Overlay, layer.Blend);
    }
}

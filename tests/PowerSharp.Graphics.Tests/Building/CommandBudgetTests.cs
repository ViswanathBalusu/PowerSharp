// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Tests.Building;

/// <summary>The command budget and the repair of open scopes that scene construction uses (T24.01.03, T24.01.07).</summary>
[TestClass]
public sealed class CommandBudgetTests
{
    private const string Full = "PushTransform BeginElement PushLayer PushClip FillPath PopClip PopLayer EndElement PopTransform FillPath";

    [TestMethod]
    [DataRow(0, "")]
    [DataRow(1, "")]
    [DataRow(2, "PushTransform PopTransform")]
    [DataRow(5, "PushTransform BeginElement EndElement PopTransform")]
    [DataRow(8, "PushTransform BeginElement PushLayer PushClip PopClip PopLayer EndElement PopTransform")]
    [DataRow(9, "PushTransform BeginElement PushLayer PushClip FillPath PopClip PopLayer EndElement PopTransform")]
    [DataRow(10, Full)]
    [DataRow(null, Full)]
    public void CommandBudget_KeepsRoomForTheClosingCommands(int? budget, string expected)
    {
        DisplayListBuilder builder = new(new SizeF(100, 100)) { CommandBudget = budget };
        Draw(builder);
        Assert.AreEqual(expected != Full, builder.IsCommandBudgetSpent);
        Assert.AreEqual(0, builder.ScopeDepth);
        Assert.IsTrue(builder.CurrentTransform.IsIdentity);

        DisplayList list = builder.Build();

        Assert.AreEqual(expected, string.Join(' ', list.Commands.ToArray().Select(command => command.Opcode)));
        Assert.IsFalse(builder.IsCommandBudgetSpent);
    }

    [TestMethod]
    public void CommandBudget_Spent_DropsLaterCommandsThatWouldFit()
    {
        DisplayListBuilder builder = new(new SizeF(100, 100)) { CommandBudget = 1 };
        builder.BeginElement("deck");
        builder.EndElement();
        Fill(builder);

        Assert.AreEqual(0, builder.CommandCount);
    }

    [TestMethod]
    public void CommandBudget_Negative_IsRefused()
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DisplayListBuilder(new SizeF(1, 1)) { CommandBudget = -1 });
    }

    [TestMethod]
    public void CloseScopesTo_ClosesEveryKindInnermostFirst()
    {
        DisplayListBuilder builder = new(new SizeF(100, 100));
        builder.BeginArtifact(ArtifactKind.Layout);
        builder.PushTransform(Matrix3x2.CreateScale(2));
        builder.PushLayer(new LayerParams(0f));
        builder.PushLayer(LayerParams.Default);
        builder.PushClip(Square(builder));

        builder.CloseScopesTo(1);
        builder.CloseScopesTo(3);
        Assert.AreEqual(1, builder.ScopeDepth);
        Assert.IsTrue(builder.CurrentTransform.IsIdentity);
        Fill(builder);
        builder.CloseScopesTo(0);

        Assert.AreEqual("BeginArtifact PushTransform PopTransform FillPath EndArtifact", string.Join(' ', builder.Build().Commands.ToArray().Select(command => command.Opcode)));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => builder.CloseScopesTo(-1));
    }

    private static void Draw(DisplayListBuilder builder)
    {
        using (builder.Transform(Matrix3x2.CreateScale(2)))
        using (builder.Element("deck"))
        using (builder.Layer(LayerParams.Default))
        using (builder.Clip(Square(builder)))
        {
            Fill(builder);
        }

        Fill(builder);
    }

    private static void Fill(DisplayListBuilder builder)
    {
        builder.FillPath(Square(builder), builder.AddPaint(new SolidPaint(new ColorF(0, 0, 0, 1))));
    }

    private static PathId Square(DisplayListBuilder builder)
    {
        return builder.AddPath(new PathBuilder().MoveTo(Vector2.Zero).LineTo(new(10, 0)).LineTo(new(10, 10)).Close().ToPath());
    }
}

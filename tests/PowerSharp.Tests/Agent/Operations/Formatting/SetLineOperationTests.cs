// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Operations.Formatting;

/// <summary><c>setLine</c> (T10.16.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-411")]
public sealed class SetLineOperationTests
{
    [TestMethod]
    public void TheNamedMembers_Change_AndTheOthersStay()
    {
        Presentation deck = FormatOps.Run("""{ "op": "setLine", "targets": [ "@S", "@C", "@P" ], "line": { "width": "2pt", "color": "accent2", "dash": "lgDash", "cap": "round", "join": "miter", "tail": { "type": "triangle", "width": "large" } } }""");

        LineProperties line = ((Connector)FormatOps.ShapeOf(deck, "C")).Format.Line!;
        Assert.AreEqual(new Length(25_400), line.Width);
        Assert.AreEqual(Fill.Solid(ColorSpec.FromScheme(SchemeColor.Accent2)), line.Fill);
        Assert.AreEqual(LineDash.Preset(PresetLineDash.LargeDash), line.Dash);
        Assert.AreEqual(LineCap.Round, line.Cap);
        Assert.IsInstanceOfType<MiterJoin>(line.Join);
        Assert.AreEqual(LineEndType.Triangle, line.Tail!.Type);
        Assert.IsNull(line.Head);
        Assert.IsNull(line.Compound);
    }

    [TestMethod]
    public void NoneAndInherit_HideAndRemoveTheLine()
    {
        Assert.AreEqual(Fill.None, ((AutoShape)FormatOps.ShapeOf(FormatOps.Run("""{ "op": "setLine", "targets": [ "@S" ], "line": "none" }"""), "S")).Format.Line!.Fill);

        Presentation deck = FormatOps.Deck();
        _ = FormatOps.Kit.Engine.ApplyJson(deck, FormatOps.Batch("""{ "op": "setLine", "targets": [ "@S" ], "line": { "width": "3pt" } }"""));
        _ = FormatOps.Kit.Engine.ApplyJson(deck, FormatOps.Batch("""{ "op": "setLine", "targets": [ "@S" ], "line": "inherit" }"""));
        Assert.IsNull(((AutoShape)FormatOps.ShapeOf(deck, "S")).Format.Line);
    }

    [TestMethod]
    [DataRow("""{ "op": "setLine", "targets": [ "@G" ], "line": "none" }""", "PSA1008", "/targets/0")]
    [DataRow("""{ "op": "setLine", "targets": [ "@S" ], "line": { "width": "1600pt" } }""", "PSA1005", "/line/width")]
    [DataRow("""{ "op": "setLine", "targets": [ "@S" ], "line": { "dash": "wavy" } }""", "PSA1006", "/line/dash")]
    [DataRow("""{ "op": "setLine", "targets": [ "@S" ], "line": { "dash": [ 4, 0 ] } }""", "PSA1006", "/line/dash")]
    [DataRow("""{ "op": "setLine", "targets": [ "@S" ], "line": { "color": "accent99" } }""", "PSA0405", "/line/color")]
    public void AWrongRequest_IsRefused_WithItsCode(string operation, string code, string at)
    {
        _ = FormatOps.Error(operation, code, at);
    }
}

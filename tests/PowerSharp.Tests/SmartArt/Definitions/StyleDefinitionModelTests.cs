// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.SmartArt.Definitions;

[TestClass]
[Requirement("FR-SMA-076")]
[Requirement("FR-SMA-077")]
public sealed class StyleDefinitionModelTests
{
    [TestMethod]
    public void GetLabel_FindsTheFirstOfAName()
    {
        var first = new ColorStyleLabel { Name = "node1" };
        var colors = new ColorsDefinition { Labels = [new ColorStyleLabel { Name = "node0" }, first, new ColorStyleLabel { Name = "node1" }] };
        var label = new QuickStyleLabel("node1");
        var style = new QuickStyleDefinition { Labels = [label] };

        Assert.AreSame(first, colors.GetLabel("node1"));
        Assert.IsNull(colors.GetLabel("Node1"));
        Assert.AreSame(label, style.GetLabel("node1"));
        Assert.IsNull(style.GetLabel(string.Empty));
        Assert.ThrowsExactly<ArgumentNullException>(() => colors.GetLabel(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => style.GetLabel(null!));
    }

    [TestMethod]
    public void ColorLists_TellAbsentFromEmpty_AndCopyTheirColors()
    {
        var source = new List<ColorSpec> { ColorSpec.FromScheme(SchemeColor.Accent1), ColorSpec.FromScheme(SchemeColor.Accent2) };
        var label = new ColorStyleLabel
        {
            Fill = new ColorList(ColorApplicationMethod.Cycle, HueDirection.CounterClockwise, source),
            Line = new ColorList(ColorApplicationMethod.Span, HueDirection.Clockwise, []),
        };
        source.Clear();

        Assert.HasCount(2, label.Fill.Colors);
        Assert.AreEqual(ColorApplicationMethod.Cycle, label.Fill.Method);
        Assert.AreEqual(HueDirection.CounterClockwise, label.Fill.HueDirection);
        Assert.IsTrue(label.Line.IsDeclared);
        Assert.IsEmpty(label.Line.Colors);
        foreach (ColorList absent in new[] { label.Effect, label.TextLine, label.TextFill, label.TextEffect })
        {
            Assert.IsFalse(absent.IsDeclared);
            Assert.IsEmpty(absent.Colors);
            Assert.AreEqual(ColorApplicationMethod.Span, absent.Method);
        }
    }

    [TestMethod]
    public void QuickStyleLabel_HoldsThe3DMembers_AndKeepsItsStyle()
    {
        var scene = new Scene3D(new Camera3D(PresetCamera.OrthographicFront, null, null, null), new LightRig3D(LightRigType.ThreePoint, LightRigDirection.Top, null), null);
        var style = new ShapeStyleReference { Fill = new StyleMatrixReference(2, null) };
        var label = new QuickStyleLabel("node1", scene, null, new Text3DSpec.Flat(new Length(5)), style);
        var definition = new QuickStyleDefinition { Scene = scene, Labels = [label], Titles = [new LocalizedText("de-DE", "Einfach"), new LocalizedText(string.Empty, "Simple")] };

        style.Fill = new StyleMatrixReference(3, null);
        label.Style!.Fill = new StyleMatrixReference(4, null);

        Assert.AreEqual(2, definition.GetLabel("node1")!.Style!.Fill.Index);
        Assert.AreEqual(scene, definition.Scene);
        Assert.AreEqual(new Text3DSpec.Flat(new Length(5)), label.TextProperties);
        Assert.IsNull(label.Shape3D);
        Assert.HasCount(2, definition.Titles);
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.SmartArt.Editing;

namespace PowerSharp.Tests.SmartArt;

/// <summary>The navigation axes over the data model (T18.10.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-133")]
public sealed class AxisTests
{
    // Three levels: the document point 0, A with B (with its child E) and C, and D. A transition of X is Xp or Xs.
    private const string Outline = "A{B{E} C} D";

    [TestMethod]
    [DataRow("B", AxisType.Self, "B")]
    [DataRow("B", AxisType.None, "B")]
    [DataRow("0", AxisType.Child, "Ap A As Dp D Ds")]
    [DataRow("A", AxisType.Child, "Bp B Bs Cp C Cs")]
    [DataRow("Ap", AxisType.Child, "")]
    [DataRow("A", AxisType.Descendant, "Bp B Ep E Es Bs Cp C Cs")]
    [DataRow("B", AxisType.DescendantOrSelf, "B Ep E Es")]
    [DataRow("E", AxisType.Parent, "B")]
    [DataRow("Cs", AxisType.Parent, "A")]
    [DataRow("0", AxisType.Parent, "")]
    [DataRow("E", AxisType.Ancestor, "B A 0")]
    [DataRow("E", AxisType.AncestorOrSelf, "E B A 0")]
    [DataRow("B", AxisType.FollowingSibling, "Bs Cp C Cs")]
    [DataRow("C", AxisType.PrecedingSibling, "Cp Bs B Bp")]
    [DataRow("0", AxisType.FollowingSibling, "")]
    [DataRow("B", AxisType.Following, "Bs Cp C Cs As Dp D Ds")]
    [DataRow("E", AxisType.Preceding, "Ep Bp Ap")]
    [DataRow("C", AxisType.Preceding, "Cp Bs Es E Ep B Bp Ap")]
    [DataRow("E", AxisType.Root, "0")]
    [DataRow("A", AxisType.Unknown, "")]
    public void Select_FollowsTheAxis(string context, AxisType axis, string expected)
    {
        SmartArtDiagram diagram = EditingDeck.Load(Outline, out Presentation presentation);
        using (presentation)
        {
            var navigator = new DataNavigator(diagram.Data);

            Assert.AreEqual(expected, string.Join(' ', navigator.Select(diagram.Data.FindPoint(context)!, axis).Select(static point => point.ModelId)));
        }
    }

    [TestMethod]
    public void MissingTransitions_AreLeftOut()
    {
        SmartArtDiagram diagram = new SmartArtFrame().Diagram;
        diagram.Data.PointList.Items.AttachLast(new SmartArtPoint("0", PointType.Document));
        diagram.Data.PointList.Items.AttachLast(new SmartArtPoint("A"));
        diagram.Data.ConnectionList.Items.AttachLast(new SmartArtConnection("c", ConnectionType.ParentOf, "0", "A"));
        var navigator = new DataNavigator(diagram.Data);

        Assert.AreEqual("A", string.Join(' ', navigator.ChildSequence(diagram.Data.Points[0]).Select(static point => point.ModelId)));
        Assert.IsEmpty(navigator.Select(new SmartArtPoint("x"), AxisType.Child));
    }
}

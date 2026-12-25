// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.SmartArt;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-020")]
[Requirement("FR-SMA-028")]
public sealed class DataModelTests
{
    private const string NodeGuid = "{0A1B2C3D-0000-4000-8000-00000000000A}";

    // The tokens are the enumerations ST_PtType and ST_CxnType of dml-diagram.xsd.
    [TestMethod]
    [DataRow(null, PointType.Node)]
    [DataRow("node", PointType.Node)]
    [DataRow("asst", PointType.Assistant)]
    [DataRow("doc", PointType.Document)]
    [DataRow("pres", PointType.Presentation)]
    [DataRow("parTrans", PointType.ParentTransition)]
    [DataRow("sibTrans", PointType.SiblingTransition)]
    [DataRow("Node", PointType.Unknown)]
    [DataRow("future", PointType.Unknown)]
    public void PointType_KeepsTheTokenOfTheFile(string? token, PointType expected)
    {
        var point = new SmartArtPoint("1", token);

        Assert.AreEqual(expected, point.Type);
        Assert.AreEqual(token, point.TypeToken);
        if (token is not null && expected != PointType.Unknown)
        {
            // A new point leaves out the token that is the default of the schema (spec 18 section 2.1).
            Assert.AreEqual(expected == PointType.Node ? null : token, new SmartArtPoint("1", expected).TypeToken);
        }
    }

    [TestMethod]
    [DataRow(null, ConnectionType.ParentOf)]
    [DataRow("parOf", ConnectionType.ParentOf)]
    [DataRow("presOf", ConnectionType.PresentationOf)]
    [DataRow("presParOf", ConnectionType.PresentationParentOf)]
    [DataRow("unknownRelationship", ConnectionType.UnknownRelationship)]
    [DataRow("future", ConnectionType.Unknown)]
    public void ConnectionType_KeepsTheTokenOfTheFile(string? token, ConnectionType expected)
    {
        var connection = new SmartArtConnection("5", token, "1", "2");

        Assert.AreEqual(expected, connection.Type);
        Assert.AreEqual(token, connection.TypeToken);
        if (token is not null && expected != ConnectionType.Unknown)
        {
            Assert.AreEqual(expected == ConnectionType.ParentOf ? null : token, new SmartArtConnection("5", expected, "1", "2").TypeToken);
        }
    }

    [TestMethod]
    public void UnknownMembers_HaveNoToken()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SmartArtPoint("1", PointType.Unknown));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SmartArtConnection("1", ConnectionType.Unknown, "1", "2"));
    }

    [TestMethod]
    public void Lookup_ByModelId_IgnoresTheCaseOfGuids_AndKeepsTheFirstHolder()
    {
        SmartArtDataModel data = CreateModel();
        data.PointList.Items.AttachLast(new SmartArtPoint("0", "node"));

        Assert.AreSame(data.Points[1], data.FindPoint(NodeGuid));
        Assert.AreSame(data.Points[1], data.FindPoint(NodeGuid.ToLowerInvariant()));
        Assert.AreSame(data.Points[0], data.FindPoint("0"));
        Assert.IsNull(data.FindPoint("10"), "10 is the ID of a connection.");
        Assert.AreSame(data.Connections[0], data.FindConnection("10"));
        Assert.IsNull(data.FindConnection("99"));
    }

    [TestMethod]
    public void Connections_ResolveTheirEndpoints_InFileOrder()
    {
        SmartArtDataModel data = CreateModel();
        SmartArtConnection parentOf = data.Connections[0];

        Assert.AreSame(data.Points[0], parentOf.Source);
        Assert.AreSame(data.Points[1], parentOf.Destination);
        Assert.AreEqual("10 11", string.Join(' ', data.GetConnectionsFrom("0").Select(static c => c.ModelId)));
        Assert.AreSame(parentOf, data.GetConnectionsTo(NodeGuid).Single());
        Assert.IsNull(data.Connections[1].Destination, "The point 77 does not exist.");
        Assert.IsEmpty(data.GetConnectionsFrom("77"));
        Assert.IsNull(new SmartArtConnection("1", (string?)null, "0", "0").Source);
    }

    [TestMethod]
    public void Transitions_AndTheirConnection_FindEachOther()
    {
        SmartArtDataModel data = CreateModel();
        SmartArtConnection parentOf = data.Connections[0];

        Assert.AreSame(data.Points[2], parentOf.ParentTransition);
        Assert.AreSame(data.Points[3], parentOf.SiblingTransition);
        Assert.AreSame(parentOf, data.Points[2].OwningConnection);
        Assert.AreSame(parentOf, data.Points[3].OwningConnection);
        Assert.IsNull(data.Points[1].OwningConnection);

        // 0 is the schema default for "none" and here also the ID of the document point.
        parentOf.ParentTransitionId = "0";
        Assert.IsNull(parentOf.ParentTransition);
        data.Points[1].ConnectionId = "10";
        Assert.IsNull(data.Points[1].OwningConnection, "Only a transition has an owner.");
    }

    [TestMethod]
    public void Lookup_FollowsEveryChange()
    {
        SmartArtDataModel data = CreateModel();
        SmartArtPoint node = data.FindPoint(NodeGuid)!;
        SmartArtConnection second = data.FindConnection("11")!;

        node.ModelId = "42";
        Assert.AreSame(node, data.FindPoint("42"));
        Assert.IsNull(data.FindPoint(NodeGuid));
        second.DestinationId = "42";
        Assert.AreSame(second, data.GetConnectionsTo("42").Single());
        second.SourceId = "42";
        Assert.HasCount(1, data.GetConnectionsFrom("0"));
        second.ModelId = "12";
        Assert.AreSame(second, data.FindConnection("12"));

        Assert.IsTrue(data.PointList.Items.DetachItem(node));
        Assert.IsNull(data.FindPoint("42"));
        data.PointList.Items.AttachAt(0, node);
        Assert.AreSame(node, data.FindPoint("42"));
        _ = data.PointList.Items.ReplaceAt(0, new SmartArtPoint("43"));
        Assert.IsNull(data.FindPoint("42"));
        Assert.IsNotNull(data.FindPoint("43"));
        data.ConnectionList.Items.DetachAll();
        Assert.IsNull(data.FindConnection("12"));
    }

    [TestMethod]
    public void Lookup_IsRight_AfterARollback()
    {
        using var presentation = Presentation.Create();
        var frame = new SmartArtFrame { Name = "Diagram" };
        SmartArtDataModel data = frame.Diagram.Data;
        Fill(data);
        presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.Add(frame);
        SmartArtPoint node = data.FindPoint(NodeGuid)!;

        using (var transaction = DeckTransaction.Begin(presentation))
        {
            node.ModelId = "42";
            Assert.AreSame(node, data.FindPoint("42"));
            data.PointList.Items.AttachLast(new SmartArtPoint("43"));
            Assert.IsNotNull(data.FindPoint("43"));
            transaction.Rollback();
        }

        Assert.AreEqual(NodeGuid, node.ModelId);
        Assert.AreSame(node, data.FindPoint(NodeGuid));
        Assert.IsNull(data.FindPoint("42"));
        Assert.IsNull(data.FindPoint("43"));
    }

    [TestMethod]
    public void PropertySet_DistinguishesAbsentFromDeclared()
    {
        var set = new PointPropertySet();

        Assert.IsNull(set.StyleIndex);
        Assert.IsNull(set.IsPlaceholder);
        Assert.IsNull(set.CustomPlacement);
        set.StyleIndex = -1;
        set.IsPlaceholder = false;
        set.CustomPlacement = new PointCustomPlacement { ScaleX = 125_000, CustomText = false };
        Assert.AreEqual(-1, set.StyleIndex);
        Assert.IsFalse(set.IsPlaceholder);
        Assert.AreEqual(125_000, set.CustomPlacement.ScaleX);
        Assert.IsFalse(set.CustomPlacement.CustomText);
        Assert.IsNull(set.CustomPlacement.ScaleY);
        set.CustomPlacement = new PointCustomPlacement();
        Assert.IsNull(set.CustomPlacement);
    }

    [TestMethod]
    public void LayoutVariables_KeepOrder_RawValues_AndOmittedValues()
    {
        var variables = new PointLayoutVariables();
        variables.Add(new PointLayoutVariable("dir", null));
        variables.Add(new PointLayoutVariable("hierBranch", "future"));

        Assert.IsNull(variables.Find("dir")!.Value);
        Assert.AreEqual("future", variables.Find("hierBranch")!.Value);
        Assert.IsNull(variables.Find("chMax"));
        Assert.AreEqual("dir hierBranch", string.Join(' ', variables.Variables.Select(static v => v.Name)));
    }

    [TestMethod]
    public void Copy_KeepsEverything_AndSharesNoNode()
    {
        var diagram = new SmartArtFrame();
        SmartArtDataModel data = diagram.Diagram.Data;
        Fill(data);
        data.ConnectionList.IsDeclared = true;
        SmartArtPoint node = data.Points[1];
        node.PropertySet = new PointPropertySet
        {
            PresentationAssociationId = "a",
            PresentationName = "b",
            StyleLabel = "c",
            StyleIndex = 1,
            StyleCount = 2,
            LayoutTypeId = "d",
            LayoutCategoryId = "e",
            QuickStyleTypeId = "f",
            QuickStyleCategoryId = "g",
            ColorsTypeId = "h",
            ColorsCategoryId = "i",
            Coherent3DOff = true,
            PlaceholderText = "j",
            IsPlaceholder = true,
            CustomPlacement = new PointCustomPlacement { Angle = 5 },
            LayoutVariables = new PointLayoutVariables(),
            Style = new ShapeStyleReference(),
        };
        node.PropertySet.LayoutVariables.Add(new PointLayoutVariable("dir", "rev"));
        node.ShapeProperties = new SmartArtShapeProperties
        {
            Transform = new DeclaredTransform(null, null, Angle.Quarter, null, null),
            BlackWhiteModeToken = "future",
        };
        node.ShapeProperties.Format.Fill = PowerSharp.Formatting.Fill.None;
        node.SetTextBody(new TextBody());
        node.TextBody!.SetText("Text");
        ModelNode[] carriers =
        [
            data, data.PointList, data.ConnectionList, node, node.PropertySet, node.PropertySet.LayoutVariables,
            node.PropertySet.LayoutVariables.Variables[0], node.PropertySet.Style!, node.ShapeProperties, node.ShapeProperties.Format, data.Connections[0],
        ];
        foreach (ModelNode carrier in carriers)
        {
            carrier.Preserved.Add(PreservedPayload.CreateRecord(PreservedAnchor.BeforeChild(0), "x", "x"u8));
        }

        SmartArtDataModel copy = diagram.Copy().Diagram.Data;

        Assert.AreNotSame(data, copy);
        Assert.IsTrue(copy.ConnectionList.IsDeclared);
        SmartArtPoint copied = copy.FindPoint(NodeGuid)!;
        PointPropertySet set = copied.PropertySet!;
        Assert.AreEqual(
            ("a", "b", "c", 1, 2, "d", "e", "f"),
            (set.PresentationAssociationId, set.PresentationName, set.StyleLabel, set.StyleIndex, set.StyleCount, set.LayoutTypeId, set.LayoutCategoryId, set.QuickStyleTypeId));
        Assert.AreEqual(
            ("g", "h", "i", true, "j", true, 5),
            (set.QuickStyleCategoryId, set.ColorsTypeId, set.ColorsCategoryId, set.Coherent3DOff, set.PlaceholderText, set.IsPlaceholder, set.CustomPlacement?.Angle));
        Assert.AreEqual("rev", set.LayoutVariables!.Find("dir")!.Value);
        Assert.AreEqual(Angle.Quarter, copied.ShapeProperties!.Transform!.Rotation);
        Assert.AreEqual(BlackWhiteMode.Unknown, copied.ShapeProperties.BlackWhiteMode);
        Assert.AreEqual(PowerSharp.Formatting.Fill.None, copied.ShapeProperties.Fill);
        Assert.AreEqual("Text", copied.TextBody!.GetPlainText());
        Assert.AreNotSame(node.TextBody, copied.TextBody);
        SmartArtConnection connection = copy.Connections[0];
        Assert.AreEqual(("20", "21", "lay", 3u, 4u), (connection.ParentTransitionId, connection.SiblingTransitionId, connection.PresentationId, connection.SourceOrder, connection.DestinationOrder));
        Assert.AreEqual("10", copy.Points[2].ConnectionId);
        ModelNode[] copies =
        [
            copy, copy.PointList, copy.ConnectionList, copied, set, set.LayoutVariables, set.LayoutVariables.Variables[0], set.Style!,
            copied.ShapeProperties, copied.ShapeProperties.Format, connection,
        ];
        for (int i = 0; i < copies.Length; i++)
        {
            Assert.AreNotSame(carriers[i], copies[i]);
            Assert.AreSame(carriers[i].Preserved[0], copies[i].Preserved[0]);
        }
    }

    private static SmartArtDataModel CreateModel()
    {
        var data = new SmartArtDataModel();
        Fill(data);
        return data;
    }

    // A document point with one node, its two transitions and one connection to a point that does not exist.
    private static void Fill(SmartArtDataModel data)
    {
        data.PointList.Items.AttachLast(new SmartArtPoint("0", "doc"));
        data.PointList.Items.AttachLast(new SmartArtPoint(NodeGuid));
        data.PointList.Items.AttachLast(new SmartArtPoint("20", "parTrans") { ConnectionId = "10" });
        data.PointList.Items.AttachLast(new SmartArtPoint("21", "sibTrans") { ConnectionId = "10" });
        data.ConnectionList.Items.AttachLast(
            new SmartArtConnection("10", (string?)null, "0", NodeGuid, 3, 4) { ParentTransitionId = "20", SiblingTransitionId = "21", PresentationId = "lay" });
        data.ConnectionList.Items.AttachLast(new SmartArtConnection("11", "presOf", "0", "77"));
    }
}

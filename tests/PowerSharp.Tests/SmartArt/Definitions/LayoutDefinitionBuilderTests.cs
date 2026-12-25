// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx.SmartArt;
using PowerSharp.Primitives;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.SmartArt;

namespace PowerSharp.Tests.SmartArt.Definitions;

/// <summary>Layout definitions that are built in code (T18.15.07).</summary>
[TestClass]
[Requirement("FR-SMA-080")]
public sealed class LayoutDefinitionBuilderTests
{
    private static readonly XNamespace s_dgm = SmartArtDeck.Dgm;

    [TestMethod]
    public void BasicBlockList_RebuiltInCode_MeansWhatTheLibraryHas()
    {
        LayoutDefinition built = BasicBlockList("urn:microsoft.com/office/officeart/2005/8/layout/default").Build();
        Assert.IsTrue(SmartArtLibrary.BuiltIn.TryGetLayout(SmartArtLayout.BasicBlockList, out LayoutDefinition? library));

        Assert.IsTrue(built.Validate().IsValid);
        Assert.AreEqual(Meaning(library), Meaning(built));

        // The comparison sees a single changed value.
        LayoutDefinition other = BasicBlockList("urn:microsoft.com/office/officeart/2005/8/layout/default", height: 0.5).Build();
        Assert.AreNotEqual(Meaning(library), Meaning(other));
    }

    [TestMethod]
    public void EveryElement_CanBeBuilt_AndIsReadBackTheSame()
    {
        LayoutDefinition built = Everything().Build();

        XElement written = DefinitionXml.Write(built, LayoutDefinitionWriter.Write);
        string[] names = [.. written.DescendantsAndSelf().Select(static element => element.Name.LocalName).Distinct().Order(StringComparer.Ordinal)];

        // Every element of a layout definition in the schema but the data of the galleries and extensions.
        Assert.AreEqual(
            "adj adjLst alg animLvl animOne bulletEnabled cat catLst chMax chPref choose clrData constr constrLst desc dir else forEach hierBranch if layoutDef layoutNode orgChart param presOf resizeHandles rule ruleLst sampData shape styleData title varLst",
            string.Join(' ', names));
        LayoutDefinition read = DefinitionXml.ReadPart(written.ToString(System.Xml.Linq.SaveOptions.DisableFormatting))!;
        Assert.IsTrue(read.Validate().IsValid);
        Assert.AreEqual(Meaning(read), Meaning(built));
    }

    [TestMethod]
    public void Definition_DoesNotChange_WhenTheBuilderGoesOn()
    {
        LayoutDefinitionBuilder builder = new LayoutDefinitionBuilder("urn:test:l").Title("One").Root("root", static _ => { });
        LayoutDefinition first = builder.Build();
        LayoutDefinition second = builder.Title("Two", "de").Description("More").Category("list", 3).DefaultSampleData().Build();

        Assert.AreEqual(("urn:test:l", 1, 0, 0), (first.UniqueId, first.Titles.Count, first.Descriptions.Count, first.Categories.Count));
        Assert.IsNull(first.SampleData);
        Assert.AreEqual((2, "de", 1, 3u, true), (second.Titles.Count, second.Titles[1].Language, second.Descriptions.Count, second.Categories[0].Priority, second.SampleData!.UseDefault));
    }

    [TestMethod]
    public void ListsOfTheCaller_AreCopied()
    {
        var constraints = new List<Constraint> { new(ConstraintType.Width) };
        LayoutDefinition built = new LayoutDefinitionBuilder("urn:test:l").Root("root", root => root.Constraints(constraints)).Build();

        constraints.Clear();

        Assert.HasCount(1, ((ConstraintListElement)built.Root.Children[0]).Constraints);
    }

    [TestMethod]
    public void InvalidDefinition_IsNotBuilt()
    {
        Reports("No layout node has the name 'missing'.", static root => root.Constraints(new Constraint(ConstraintType.Width, ConstraintRelationship.Child, "missing")));
        Reports("The layout node name 'root' is used twice.", static root => root.Node("root", static _ => { }));
        Reports("No forEach has the name 'missing'.", static root => root.ForEachReference("missing"));
        Reports("is not one of the algorithm 'lin'", static root => root.Algorithm(AlgorithmType.Linear, [new(ParameterId.AspectRatio, "1")]));
        Assert.Contains("no root", Assert.ThrowsExactly<InvalidOperationException>(static () => new LayoutDefinitionBuilder("urn:test:l").Build()).Message);

        static void Reports(string message, Action<LayoutContentBuilder> content)
        {
            LayoutDefinitionBuilder builder = new LayoutDefinitionBuilder("urn:test:l").Root("root", content);
            Assert.Contains(message, Assert.ThrowsExactly<InvalidOperationException>(builder.Build).Message);
        }
    }

    [TestMethod]
    public void WrongArguments_AreRefusedAtOnce()
    {
        Assert.ThrowsExactly<ArgumentException>(static () => new LayoutDefinitionBuilder(string.Empty));
        Assert.ThrowsExactly<InvalidOperationException>(static () => new LayoutDefinitionBuilder("urn:test:l").Root("a", static _ => { }).Root("b", static _ => { }));
        Refuses<ArgumentException>(static root => root.Node(string.Empty, static _ => { }));
        Refuses<ArgumentNullException>(static root => root.Node("a", null!));
        Refuses<ArgumentException>(static root => root.Choose(static _ => { }));
        Refuses<ArgumentException>(static root => root.Choose(static choice => choice.Else(static _ => { })));
        Refuses<InvalidOperationException>(static root => root.Choose(static choice => choice.Else(static _ => { }).Else(static _ => { })));
        Refuses<ArgumentException>(static root => root.Algorithm(AlgorithmType.Linear, [default(AlgorithmParameter)]));
        Refuses<ArgumentException>(static root => root.Shape("rect", [new ShapeAdjustment(0, 0.5)]));
        Refuses<ArgumentException>(static root => root.Shape("rect", [new ShapeAdjustment(1, double.NaN)]));

        // Unknown is what a reader gives for a token that the schema does not have.
        Refuses<ArgumentOutOfRangeException>(static root => root.Algorithm(AlgorithmType.Unknown));
        Refuses<ArgumentOutOfRangeException>(static root => root.Algorithm((AlgorithmType)(-1)));
        Refuses<ArgumentOutOfRangeException>(static root => root.PresentationOf(new Iteration([AxisType.Unknown])));
        Refuses<ArgumentOutOfRangeException>(static root => root.PresentationOf(new Iteration(pointType: [ElementTypeFilter.Unknown])));
        Refuses<ArgumentOutOfRangeException>(static root => root.ForEach(new Iteration(count: [-1]), static _ => { }));
        Refuses<ArgumentOutOfRangeException>(static root => root.Constraints(new Constraint(ConstraintType.Unknown)));
        Refuses<ArgumentOutOfRangeException>(static root => root.Rules(new Rule(ConstraintType.Width, ConstraintRelationship.Unknown)));
        Refuses<ArgumentOutOfRangeException>(static root => root.Choose(static choice => choice.If(FunctionType.Unknown, FunctionOperator.Equal, "1", static _ => { })));

        static void Refuses<T>(Action<LayoutContentBuilder> content)
            where T : Exception
        {
            Assert.ThrowsExactly<T>(() => new LayoutDefinitionBuilder("urn:test:l").Root("root", content));
        }
    }

    [TestMethod]
    [Requirement("IR-SMA-005")]
    public void Builders_AreAdvanced()
    {
        foreach (Type type in new[] { typeof(LayoutDefinitionBuilder), typeof(LayoutContentBuilder), typeof(LayoutChoiceBuilder) })
        {
            Assert.AreEqual(EditorBrowsableState.Advanced, type.GetCustomAttribute<EditorBrowsableAttribute>()?.State, type.Name);
        }
    }

    /// <summary>The Basic Block List of the library (src/PowerSharp/SmartArt/Library/Layouts/BasicBlockList.xml).</summary>
    internal static LayoutDefinitionBuilder BasicBlockList(string uniqueId, string title = "Basic Block List", double height = 0.6)
    {
        const ConstraintRelationship Children = ConstraintRelationship.Child;
        return new LayoutDefinitionBuilder(uniqueId)
            .Title(title)
            .Description(string.Empty)
            .Category("list", 1)
            .Root("blockGrid", root => root
                .Variables(new LayoutVariables(Direction: LayoutDirection.Normal, ResizeHandles: ResizeHandles.Exact))
                .Choose(static direction => direction
                    .If(FunctionType.Variable, FunctionOperator.Equal, "norm", static content => Grid(content, "tL"), LayoutVariableKind.Direction, name: "gridFromLeft")
                    .Else(static content => Grid(content, "tR"), "gridFromRight"), "gridDirection")
                .Shape()
                .PresentationOf()
                .Constraints(
                    new Constraint(ConstraintType.PrimaryFontSize, Children, "block", Operator: BoolOperator.Equal, Value: 65),
                    new Constraint(ConstraintType.Width, Children, "block", ReferenceType: ConstraintType.Width),
                    new Constraint(ConstraintType.Height, Children, "block", ReferenceType: ConstraintType.Width, ReferenceFor: Children, ReferenceForName: "block", Factor: height),
                    new Constraint(ConstraintType.Width, Children, "blockGap", ReferenceType: ConstraintType.Width, ReferenceFor: Children, ReferenceForName: "block", Factor: 0.1),
                    new Constraint(ConstraintType.Spacing, ReferenceType: ConstraintType.Width, ReferenceFor: Children, ReferenceForName: "block", Factor: 0.1))
                .Rules()
                .ForEach(new Iteration([AxisType.Child], [ElementTypeFilter.Node]), static each => each
                    .Node("block", static block => block
                        .Variables(new LayoutVariables(BulletEnabled: true))
                        .Algorithm(AlgorithmType.Text)
                        .Shape("rect")
                        .PresentationOf(new Iteration([AxisType.DescendantOrSelf], [ElementTypeFilter.Node]))
                        .Constraints(
                            Margin(ConstraintType.LeftMargin), Margin(ConstraintType.TopMargin), Margin(ConstraintType.RightMargin), Margin(ConstraintType.BottomMargin))
                        .Rules(new Rule(ConstraintType.PrimaryFontSize, Value: 5)), "node1")
                    .ForEach(new Iteration([AxisType.FollowingSibling], [ElementTypeFilter.SiblingTransition], count: [1]), static gap => gap
                        .Node("blockGap", static node => node.Algorithm(AlgorithmType.Space).Shape().PresentationOf().Constraints().Rules()), "eachBlockGap"), "eachBlock"));

        static void Grid(LayoutContentBuilder content, string corner)
        {
            _ = content.Algorithm(
                AlgorithmType.Snake,
                [new(ParameterId.Offset, "ctr"), new(ParameterId.FlowDirection, "row"), new(ParameterId.GrowDirection, corner), new(ParameterId.ContinueDirection, "sameDir")]);
        }

        static Constraint Margin(ConstraintType side)
        {
            return new Constraint(side, ReferenceType: ConstraintType.PrimaryFontSize, Factor: 0.3);
        }
    }

    private static LayoutDefinitionBuilder Everything()
    {
        return new LayoutDefinitionBuilder("urn:test:everything")
            .MinVersion("http://schemas.openxmlformats.org/drawingml/2006/diagram")
            .DefaultStyle("urn:test:style")
            .Title("Everything").Title("Alles", "de")
            .Description("All elements")
            .Category("process", 100).Category("urn:test:own", 0)
            .DefaultSampleData()
            .Root("root", static root => root
                .Variables(new LayoutVariables(true, 5, -1, true, LayoutDirection.Reversed, OrgChartBranchStyle.BothHanging, AnimateOne.Branch, AnimateLevel.Level, ResizeHandles.Relative))
                .Algorithm(AlgorithmType.Linear, [new(ParameterId.LinearDirection, "fromT")], revision: 2)
                .Shape("roundRect", [new ShapeAdjustment(1, 0.25)], Angle.FromDegrees(90), zOrderOffset: -3, hideGeometry: true, lockTextEntry: true, picturePlaceholder: true)
                .PresentationOf(new Iteration([AxisType.Self], [ElementTypeFilter.NonAssistant]))
                .Constraints(new Constraint(ConstraintType.UserA, ConstraintRelationship.Descendant, "item", ElementTypeFilter.Node, ConstraintType.Height, ConstraintRelationship.Child, "item", ElementTypeFilter.Assistant, BoolOperator.LessThanOrEqual, 1.5, 0.75))
                .Rules(new Rule(ConstraintType.Width, ConstraintRelationship.Child, "item", ElementTypeFilter.Node, 10, 0.5, 20))
                .ForEach(
                    new Iteration([AxisType.Child, AxisType.Child], [ElementTypeFilter.Node, ElementTypeFilter.All], [false, true], [1, 2], [0, 3], [1, -1]),
                    static each => each
                        .Choose(static choice => choice
                            .If(FunctionType.Count, FunctionOperator.GreaterThanOrEqual, "2", static many => many.Node("item", static _ => { }, "node1", ChildOrder.Top, "root"), points: new Iteration([AxisType.Child]), name: "many")
                            .If(FunctionType.Variable, FunctionOperator.NotEqual, "rev", static one => one.Node("item", static _ => { }), LayoutVariableKind.Direction)
                            .Else(static none => none.Shape("conn"))),
                    "each")
                .ForEachReference("each", new Iteration([AxisType.Child]), "again"), "vennNode1", ChildOrder.Top);
    }

    // Every member of the model, so that a member which is added later is compared too. What is only kept to be written back has no meaning.
    private static string Meaning(object? value)
    {
        switch (value)
        {
            case null:
                return "null";
            case string text:
                return "\"" + text + "\"";
            case System.Collections.IEnumerable items:
                return "[" + string.Join(", ", items.Cast<object?>().Select(Meaning)) + "]";
            case IFormattable or bool when value.GetType().IsPrimitive || value.GetType().IsEnum || value is Angle:
                return Convert.ToString(value, CultureInfo.InvariantCulture)!;
            default:
                return value.GetType().Name + "{" + string.Join("; ", value.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)
                    .Where(static property => property.Name is not ("Preservation" or "Extensions"))
                    .Select(property => property.Name + "=" + Meaning(property.GetValue(value)))) + "}";
        }
    }
}

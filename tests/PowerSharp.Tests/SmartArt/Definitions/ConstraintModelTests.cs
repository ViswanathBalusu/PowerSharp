// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.SmartArt;

namespace PowerSharp.Tests.SmartArt.Definitions;

[TestClass]
public sealed class ConstraintModelTests
{
    private static string Join<T>(IEnumerable<T> items)
    {
        return string.Join(' ', items);
    }

    [TestMethod]
    public void Constraint_HasTheSchemaDefaults()
    {
        var constraint = new Constraint(ConstraintType.Width);

        Assert.AreEqual(ConstraintRelationship.Self, constraint.For);
        Assert.AreEqual(ConstraintRelationship.Self, constraint.ReferenceFor);
        Assert.AreEqual(ConstraintType.None, constraint.ReferenceType);
        Assert.AreEqual(ElementTypeFilter.All, constraint.PointType);
        Assert.AreEqual(ElementTypeFilter.All, constraint.ReferencePointType);
        Assert.AreEqual(BoolOperator.None, constraint.Operator);
        Assert.AreEqual(0.0, constraint.Value);
        Assert.AreEqual(1.0, constraint.Factor);
        Assert.IsNull(constraint.ForName);
    }

    [TestMethod]
    public void Rule_AbsentValuesAreNaN_AndInfinityParses()
    {
        var rule = new Rule(ConstraintType.PrimaryFontSize);

        Assert.IsTrue(double.IsNaN(rule.Value));
        Assert.IsTrue(double.IsNaN(rule.Factor));
        Assert.IsTrue(double.IsNaN(rule.Max));
        Assert.IsTrue(DiagramTokens.TryParseDouble("INF", out double infinity));
        Assert.AreEqual(double.PositiveInfinity, new Rule(ConstraintType.Width, Value: infinity).Value);
        Assert.IsTrue(DiagramTokens.TryParseDouble("-INF", out double negative));
        Assert.AreEqual(double.NegativeInfinity, negative);
        Assert.IsFalse(DiagramTokens.TryParseDouble("Infinity", out _));
        Assert.IsFalse(DiagramTokens.TryParseDouble("1,5", out _));
    }

    [TestMethod]
    public void Iteration_DefaultsAreSingleEntries()
    {
        foreach (Iteration iteration in new[] { default, new Iteration() })
        {
            Assert.AreEqual("None", Join(iteration.Axis));
            Assert.AreEqual("All", Join(iteration.PointType));
            Assert.AreEqual("True", Join(iteration.HideLastTransition));
            Assert.AreEqual("1", Join(iteration.Start));
            Assert.AreEqual("0", Join(iteration.Count));
            Assert.AreEqual("1", Join(iteration.Step));
        }
    }

    [TestMethod]
    public void Iteration_ParsesOneEntryPerStep()
    {
        var raw = new Dictionary<string, string>(StringComparer.Ordinal);

        var iteration = Iteration.Parse("ch des", "node sibTrans", "false 1", "2 -1", "4294967295 0 3", null, raw);

        Assert.AreEqual("Child Descendant", Join(iteration.Axis));
        Assert.AreEqual("Node SiblingTransition", Join(iteration.PointType));
        Assert.AreEqual("False True", Join(iteration.HideLastTransition));
        Assert.AreEqual("2 -1", Join(iteration.Start));
        Assert.AreEqual("2147483647 0 3", Join(iteration.Count));
        Assert.AreEqual("1", Join(iteration.Step));

        // The count beyond Int32 is capped, so its text is kept.
        Assert.AreEqual("4294967295 0 3", raw.Single().Value);
    }

    [TestMethod]
    public void Iteration_KeepsWhatItCannotExpress()
    {
        var raw = new Dictionary<string, string>(StringComparer.Ordinal);

        var iteration = Iteration.Parse("ch up", null, null, "1 two", "-1", null, raw);

        Assert.AreEqual("Child Unknown", Join(iteration.Axis));
        Assert.AreEqual("1", Join(iteration.Start));
        Assert.AreEqual("ch up", raw["axis"]);
        Assert.AreEqual("1 two", raw["st"]);
        Assert.AreEqual("-1", raw["cnt"]);
    }

    [TestMethod]
    public void Variables_DistinguishNotDeclared()
    {
        var none = new LayoutVariables();
        var declared = new LayoutVariables(OrgChart: false, ChildMax: -1);

        Assert.IsNull(none.OrgChart);
        Assert.IsNull(none.ChildMax);
        Assert.IsNull(none.Direction);
        Assert.IsNull(none.HierarchyBranch);
        Assert.IsNull(none.ResizeHandles);
        Assert.AreEqual(false, declared.OrgChart);
        Assert.AreEqual(-1, declared.ChildMax);
        Assert.AreNotEqual(none, declared);
    }
}

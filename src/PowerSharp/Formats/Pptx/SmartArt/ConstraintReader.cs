// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.SmartArt;

namespace PowerSharp.Formats.Pptx.SmartArt;

/// <summary>Reads <c>dgm:constrLst</c>, <c>dgm:ruleLst</c> and <c>dgm:varLst</c> (SR-SMA-059 to SR-SMA-061).</summary>
internal static class ConstraintReader
{
    public static ConstraintListElement ReadConstraints(DefinitionElementReader parent)
    {
        DefinitionElementReader element = parent.Child();
        var constraints = new List<Constraint>();
        element.Children(name =>
        {
            if (name != "constr")
            {
                return false;
            }

            constraints.Add(ReadConstraint(element));
            return true;
        });
        return new ConstraintListElement { Constraints = constraints, Preservation = element.Close() };
    }

    public static RuleListElement ReadRules(DefinitionElementReader parent)
    {
        DefinitionElementReader element = parent.Child();
        var rules = new List<Rule>();
        element.Children(name =>
        {
            if (name != "rule")
            {
                return false;
            }

            DefinitionElementReader rule = element.Child("type", "for", "forName", "ptType", "val", "fact", "max");
            var result = new Rule(
                rule.Token("type", ConstraintType.Unknown),
                rule.Token("for", ConstraintRelationship.Self),
                rule.Optional("forName"),
                rule.Token("ptType", ElementTypeFilter.All),
                rule.Number("val", double.NaN),
                rule.Number("fact", double.NaN),
                rule.Number("max", double.NaN));
            rule.Leaf();
            rules.Add(result with { Preservation = rule.Close() });
            return true;
        });
        return new RuleListElement { Rules = rules, Preservation = element.Close() };
    }

    public static VariableListElement ReadVariables(DefinitionElementReader parent)
    {
        DefinitionElementReader element = parent.Child();
        var variables = new LayoutVariables();
        element.Children(name =>
        {
            // A declared variable without val has the schema default. A second declaration of one is preserved.
            switch (name)
            {
                case "orgChart" when variables.OrgChart is null:
                    variables = variables with { OrgChart = Variable(element, static v => v.Boolean("val", false, "orgChart/val")) };
                    return true;
                case "chMax" when variables.ChildMax is null:
                    variables = variables with { ChildMax = Variable(element, static v => v.Integer("val", -1, "chMax/val")) };
                    return true;
                case "chPref" when variables.ChildPreferred is null:
                    variables = variables with { ChildPreferred = Variable(element, static v => v.Integer("val", -1, "chPref/val")) };
                    return true;
                case "bulletEnabled" when variables.BulletEnabled is null:
                    variables = variables with { BulletEnabled = Variable(element, static v => v.Boolean("val", false, "bulletEnabled/val")) };
                    return true;
                case "dir" when variables.Direction is null:
                    variables = variables with { Direction = Variable(element, static v => v.Token("val", LayoutDirection.Normal, "dir/val")) };
                    return true;
                case "hierBranch" when variables.HierarchyBranch is null:
                    variables = variables with { HierarchyBranch = Variable(element, static v => v.Token("val", OrgChartBranchStyle.Standard, "hierBranch/val")) };
                    return true;
                case "animOne" when variables.AnimateOne is null:
                    variables = variables with { AnimateOne = Variable(element, static v => v.Token("val", AnimateOne.One, "animOne/val")) };
                    return true;
                case "animLvl" when variables.AnimateLevel is null:
                    variables = variables with { AnimateLevel = Variable(element, static v => v.Token("val", AnimateLevel.None, "animLvl/val")) };
                    return true;
                case "resizeHandles" when variables.ResizeHandles is null:
                    variables = variables with { ResizeHandles = Variable(element, static v => v.Token("val", ResizeHandles.Relative, "resizeHandles/val")) };
                    return true;
                default:
                    return false;
            }
        });
        return new VariableListElement { Variables = variables, Preservation = element.Close() };
    }

    // A variable is an element with a val. It has no object of its own: what it keeps goes to the list, its raw value under name/val.
    private static T Variable<T>(DefinitionElementReader list, System.Func<DefinitionElementReader, T> read)
    {
        list.Attributes("val");
        T value = read(list);
        list.Unknowns(static _ => false);
        return value;
    }

    private static Constraint ReadConstraint(DefinitionElementReader parent)
    {
        DefinitionElementReader element = parent.Child(
            "type", "for", "forName", "ptType", "refType", "refFor", "refForName", "refPtType", "op", "val", "fact");
        var constraint = new Constraint(
            element.Token("type", ConstraintType.Unknown),
            element.Token("for", ConstraintRelationship.Self),
            element.Optional("forName"),
            element.Token("ptType", ElementTypeFilter.All),
            element.Token("refType", ConstraintType.None),
            element.Token("refFor", ConstraintRelationship.Self),
            element.Optional("refForName"),
            element.Token("refPtType", ElementTypeFilter.All),
            element.Token("op", BoolOperator.None),
            element.Number("val", 0),
            element.Number("fact", 1));
        element.Leaf();
        return constraint with { Preservation = element.Close() };
    }
}

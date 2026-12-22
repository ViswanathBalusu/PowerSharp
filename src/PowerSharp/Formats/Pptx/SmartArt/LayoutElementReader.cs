// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Primitives;
using PowerSharp.SmartArt;

namespace PowerSharp.Formats.Pptx.SmartArt;

/// <summary>Reads the layout elements of a definition (SR-SMA-053 to SR-SMA-058). <see cref="DefinitionElementReader.TryNest"/> bounds the depth of the recursion.</summary>
internal static class LayoutElementReader
{
    private const string Axis = "axis";
    private const string PointType = "ptType";
    private const string HideLastTransition = "hideLastTrans";
    private const string Start = "st";
    private const string Count = "cnt";
    private const string Step = "step";

    public static LayoutNode ReadNode(DefinitionElementReader parent)
    {
        DefinitionElementReader element = parent.Child("name", "styleLbl", "chOrder", "moveWith");
        string name = element.Optional("name") ?? string.Empty;
        string? styleLabel = element.Optional("styleLbl");
        ChildOrder childOrder = element.Token("chOrder", ChildOrder.Bottom);
        string? moveWith = element.Optional("moveWith");
        List<LayoutElement> children = ReadChildren(element, allowVariables: true);
        return new LayoutNode
        {
            Name = name,
            StyleLabel = styleLabel,
            ChildOrder = childOrder,
            MoveWith = moveWith,
            Children = children,
            Preservation = element.Close(),
        };
    }

    // The elements that a layout node, a loop and a branch hold. Only a layout node declares variables; extension lists are preserved.
    private static List<LayoutElement> ReadChildren(DefinitionElementReader element, bool allowVariables)
    {
        var children = new List<LayoutElement>();
        if (!element.TryNest())
        {
            return children;
        }

        element.Children(name =>
        {
            LayoutElement? child = name switch
            {
                "alg" => ReadAlgorithm(element),
                "shape" => ReadShape(element),
                "presOf" => ReadPresentationOf(element),
                "constrLst" => ConstraintReader.ReadConstraints(element),
                "ruleLst" => ConstraintReader.ReadRules(element),
                "varLst" when allowVariables => ConstraintReader.ReadVariables(element),
                "forEach" => ReadForEach(element),
                "layoutNode" => ReadNode(element),
                "choose" => ReadChoose(element),
                _ => null,
            };
            if (child is null)
            {
                return false;
            }

            children.Add(child);
            return true;
        });
        return children;
    }

    private static AlgorithmElement ReadAlgorithm(DefinitionElementReader parent)
    {
        DefinitionElementReader element = parent.Child("type", "rev");
        AlgorithmType type = element.Token("type", AlgorithmType.Unknown);
        uint revision = element.Unsigned("rev", 0);
        var parameters = new List<AlgorithmParameter>();
        element.Children(name =>
        {
            if (name != "param")
            {
                return false;
            }

            DefinitionElementReader parameter = element.Child("type", "val");
            ParameterId id = parameter.Token("type", ParameterId.Unknown);
            string value = parameter.Text("val") ?? string.Empty;
            parameter.Leaf();
            parameters.Add(new AlgorithmParameter(id, value) { Preservation = parameter.Close() });
            return true;
        });
        return new AlgorithmElement { Type = type, Revision = revision, Parameters = parameters, Preservation = element.Close() };
    }

    private static ShapeElement ReadShape(DefinitionElementReader parent)
    {
        DefinitionElementReader element = parent.Child("rot", "type", "zOrderOff", "hideGeom", "lkTxEntry", "blipPhldr");
        double degrees = element.Number("rot", 0);
        Angle rotation = default;

        // An angle is a 32-bit count of 1/60,000 degree; a rotation beyond it, or between two units, stays as written.
        if (double.Abs(degrees) <= int.MaxValue / 60000)
        {
            rotation = Angle.FromDegrees(degrees);
        }

        if (!rotation.Degrees.Equals(degrees) && !element.Raw.ContainsKey("rot"))
        {
            element.Raw["rot"] = element.Text("rot")!;
        }

        string type = element.Text("type") ?? "none";
        if (type == "none" && element.Text("type") is not null)
        {
            element.Raw["type"] = type;
        }

        int zOrderOffset = element.Integer("zOrderOff", 0);
        bool hideGeometry = element.Boolean("hideGeom", false);
        bool lockTextEntry = element.Boolean("lkTxEntry", false);
        bool picturePlaceholder = element.Boolean("blipPhldr", false);
        string? blip = element.Reader.GetAttribute("blip", "http://schemas.openxmlformats.org/officeDocument/2006/relationships");
        if (blip is { Length: 0 })
        {
            element.Raw["r:blip"] = blip;
        }

        var adjustments = new List<ShapeAdjustment>();
        bool hasList = false;
        element.Children(name =>
        {
            if (name != "adjLst" || hasList)
            {
                return false;
            }

            hasList = true;
            element.Wrapped("adjLst", child =>
            {
                if (child != "adj")
                {
                    return false;
                }

                DefinitionElementReader adjustment = element.Child("idx", "val");
                int index = adjustment.Integer("idx", 0);
                double value = adjustment.Number("val", 0);
                adjustment.Leaf();
                adjustments.Add(new ShapeAdjustment(index, value) { Preservation = adjustment.Close() });
                return true;
            });
            return true;
        });
        return new ShapeElement
        {
            Type = type,
            Rotation = rotation,
            ZOrderOffset = zOrderOffset,
            HideGeometry = hideGeometry,
            LockTextEntry = lockTextEntry,
            PicturePlaceholder = picturePlaceholder,
            BlipRelationshipId = string.IsNullOrEmpty(blip) ? null : blip,
            Adjustments = adjustments,
            Preservation = element.Close(),
        };
    }

    private static PresentationOfElement ReadPresentationOf(DefinitionElementReader parent)
    {
        DefinitionElementReader element = parent.Child(Axis, PointType, HideLastTransition, Start, Count, Step);
        Iteration iteration = IterationReader.Read(element);
        element.Leaf();
        return new PresentationOfElement { Iteration = iteration, Preservation = element.Close() };
    }

    private static ForEachElement ReadForEach(DefinitionElementReader parent)
    {
        DefinitionElementReader element = parent.Child("name", "ref", Axis, PointType, HideLastTransition, Start, Count, Step);
        string? name = element.Optional("name");
        string? reference = element.Optional("ref");
        Iteration iteration = IterationReader.Read(element);
        List<LayoutElement> children = ReadChildren(element, allowVariables: false);
        return new ForEachElement { Name = name, Ref = reference, Iteration = iteration, Children = children, Preservation = element.Close() };
    }

    private static ChooseElement ReadChoose(DefinitionElementReader parent)
    {
        DefinitionElementReader element = parent.Child("name");
        string? name = element.Optional("name");
        var branches = new List<IfElement>();
        ElseElement? otherwise = null;
        element.Children(child =>
        {
            if (child == "if")
            {
                branches.Add(ReadIf(element));
                return true;
            }

            if (child == "else" && otherwise is null)
            {
                DefinitionElementReader branch = element.Child("name");
                string? branchName = branch.Optional("name");
                List<LayoutElement> children = ReadChildren(branch, allowVariables: false);
                otherwise = new ElseElement { Name = branchName, Children = children, Preservation = branch.Close() };
                return true;
            }

            return false;
        });
        return new ChooseElement { Name = name, Branches = branches, Else = otherwise, Preservation = element.Close() };
    }

    private static IfElement ReadIf(DefinitionElementReader parent)
    {
        DefinitionElementReader element = parent.Child("name", "func", "arg", "op", "val", Axis, PointType, HideLastTransition, Start, Count, Step);
        string? name = element.Optional("name");
        Iteration iteration = IterationReader.Read(element);
        FunctionType function = element.Token("func", FunctionType.Unknown);
        LayoutVariableKind? argument = element.Text("arg") is null ? null : element.Token("arg", LayoutVariableKind.None);
        FunctionOperator comparison = element.Token("op", FunctionOperator.Unknown);
        string value = element.Text("val") ?? string.Empty;
        List<LayoutElement> children = ReadChildren(element, allowVariables: false);
        return new IfElement
        {
            Name = name,
            Iteration = iteration,
            Function = function,
            Argument = argument,
            Operator = comparison,
            Value = value,
            Children = children,
            Preservation = element.Close(),
        };
    }
}

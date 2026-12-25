// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.SmartArt;

namespace PowerSharp.Formats.Pptx.SmartArt;

/// <summary>Writes a layout definition part, <c>dgm:layoutDef</c>, in schema order (SR-SMA-050 to SR-SMA-063).</summary>
internal sealed class LayoutDefinitionWriter
{
    private readonly DefinitionElementWriter _output;
    private bool _usesRelationships;

    private LayoutDefinitionWriter(PptxXmlWriter writer)
    {
        _output = new DefinitionElementWriter(writer);
    }

    /// <summary>Writes the part.</summary>
    /// <param name="writer">The writer of the part, before its root.</param>
    /// <param name="definition">The definition. The IDs of its images are written as they are, so the part keeps the relationships that it was read with.</param>
    public static void Write(PptxXmlWriter writer, LayoutDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        new LayoutDefinitionWriter(writer).Write(definition);
    }

    private void Write(LayoutDefinition definition)
    {
        DefinitionPreservation kept = definition.Preservation;
        _output.Plan(kept);
        _output.PlanHeader(definition.Titles, definition.Descriptions, definition.Categories);
        (string Name, SampleDataModel? Data)[] samples = [("sampData", definition.SampleData), ("styleData", definition.StyleData), ("clrData", definition.ColorData)];
        foreach ((_, SampleDataModel? data) in samples)
        {
            _output.Plan(data?.Preservation ?? DefinitionPreservation.None);
        }

        Plan(definition.Root);
        _output.Root(
            "layoutDef",
            _usesRelationships,
            kept,
            () =>
            {
                _output.String("uniqueId", definition.UniqueId, kept);
                if (definition.MinVersion is { } minVersion)
                {
                    _output.Writer.WriteAttribute("minVer", minVersion);
                }

                _output.String("defStyle", definition.DefaultStyle, kept);
            },
            child =>
            {
                _output.Header(child, definition.Titles, definition.Descriptions, definition.Categories, kept);
                foreach ((string name, SampleDataModel? data) in samples)
                {
                    if (data is not null)
                    {
                        child(() => _output.Element(name, data.Preservation, () => _output.Boolean("useDef", data.UseDefault, false, data.Preservation)));
                    }
                }

                child(() => WriteElement(definition.Root));
            });
    }

    // Announces the kept content of an element and everything in it. The reader bounds the depth.
    private void Plan(LayoutElement element)
    {
        _output.Plan(element.Preservation);
        switch (element)
        {
            case LayoutNode node:
                PlanAll(node.Children);
                break;
            case ForEachElement loop:
                PlanAll(loop.Children);
                break;
            case ChooseElement choose:
                foreach (IfElement branch in choose.Branches)
                {
                    _output.Plan(branch.Preservation);
                    PlanAll(branch.Children);
                }

                if (choose.Else is { } otherwise)
                {
                    _output.Plan(otherwise.Preservation);
                    PlanAll(otherwise.Children);
                }

                break;
            case AlgorithmElement algorithm:
                foreach (AlgorithmParameter parameter in algorithm.Parameters)
                {
                    _output.Plan(parameter.Preservation);
                }

                break;
            case ShapeElement shape:
                // The schema gives r:blip a default, so that a validator puts it on every shape, which it can only do when the part declares the prefix.
                _usesRelationships = true;
                foreach (ShapeAdjustment adjustment in shape.Adjustments)
                {
                    _output.Plan(adjustment.Preservation);
                }

                break;
            case ConstraintListElement constraints:
                foreach (Constraint constraint in constraints.Constraints)
                {
                    _output.Plan(constraint.Preservation);
                }

                break;
            case RuleListElement rules:
                foreach (Rule rule in rules.Rules)
                {
                    _output.Plan(rule.Preservation);
                }

                break;
            default:
                break;
        }

        void PlanAll(IReadOnlyList<LayoutElement> children)
        {
            foreach (LayoutElement child in children)
            {
                Plan(child);
            }
        }
    }

    private void WriteElement(LayoutElement element)
    {
        DefinitionPreservation kept = element.Preservation;
        switch (element)
        {
            case LayoutNode node:
                _output.Element(
                    "layoutNode",
                    kept,
                    () =>
                    {
                        _output.String("name", node.Name, kept);
                        _output.String("styleLbl", node.StyleLabel, kept);
                        _output.Token("chOrder", node.ChildOrder, ChildOrder.Bottom, kept);
                        _output.String("moveWith", node.MoveWith, kept);
                    },
                    Children(node.Children));
                break;
            case AlgorithmElement algorithm:
                WriteAlgorithm(algorithm);
                break;
            case ShapeElement shape:
                WriteShape(shape);
                break;
            case PresentationOfElement presentationOf:
                _output.Element("presOf", kept, () => WriteIteration(presentationOf.Iteration, kept));
                break;
            case ConstraintListElement constraints:
                _output.Element("constrLst", kept, null, child =>
                {
                    foreach (Constraint constraint in constraints.Constraints)
                    {
                        child(() => WriteConstraint(constraint));
                    }
                });
                break;
            case RuleListElement rules:
                _output.Element("ruleLst", kept, null, child =>
                {
                    foreach (Rule rule in rules.Rules)
                    {
                        child(() => WriteRule(rule));
                    }
                });
                break;
            case VariableListElement variables:
                WriteVariables(variables);
                break;
            case ForEachElement loop:
                _output.Element(
                    "forEach",
                    kept,
                    () =>
                    {
                        _output.String("name", loop.Name, kept);
                        _output.String("ref", loop.Ref, kept);
                        WriteIteration(loop.Iteration, kept);
                    },
                    Children(loop.Children));
                break;
            case ChooseElement choose:
                WriteChoose(choose);
                break;
            default:
                throw new ArgumentException("The layout element is of an unknown kind.", nameof(element));
        }
    }

    private DefinitionElementWriter.ChildrenWriter Children(IReadOnlyList<LayoutElement> children)
    {
        return child =>
        {
            foreach (LayoutElement element in children)
            {
                child(() => WriteElement(element));
            }
        };
    }

    private void WriteAlgorithm(AlgorithmElement algorithm)
    {
        DefinitionPreservation kept = algorithm.Preservation;
        _output.Element(
            "alg",
            kept,
            () =>
            {
                _output.Token("type", algorithm.Type, AlgorithmType.Unknown, kept);
                _output.Integer("rev", algorithm.Revision, 0, kept);
            },
            child =>
            {
                foreach (AlgorithmParameter parameter in algorithm.Parameters)
                {
                    child(() => _output.Element("param", parameter.Preservation, () =>
                    {
                        _output.Token("type", parameter.Id, ParameterId.Unknown, parameter.Preservation);
                        _output.Writer.WriteAttribute("val", parameter.Value);
                    }));
                }
            });
    }

    private void WriteShape(ShapeElement shape)
    {
        DefinitionPreservation kept = shape.Preservation;
        _output.Element(
            "shape",
            kept,
            () =>
            {
                _output.Number("rot", shape.Rotation.Degrees, 0, kept);
                _output.String("type", shape.Type == "none" ? null : shape.Type, kept);
                _output.String("r:blip", shape.BlipRelationshipId, kept);
                _output.Integer("zOrderOff", shape.ZOrderOffset, 0, kept);
                _output.Boolean("hideGeom", shape.HideGeometry, false, kept);
                _output.Boolean("lkTxEntry", shape.LockTextEntry, false, kept);
                _output.Boolean("blipPhldr", shape.PicturePlaceholder, false, kept);
            },
            child =>
            {
                if (shape.Adjustments.Count == 0 && !DefinitionElementWriter.Has(kept, "adjLst"))
                {
                    return;
                }

                var items = new Action[shape.Adjustments.Count];
                for (int i = 0; i < items.Length; i++)
                {
                    ShapeAdjustment adjustment = shape.Adjustments[i];
                    items[i] = () => _output.Element("adj", adjustment.Preservation, () =>
                    {
                        _output.Required("idx", adjustment.Index.ToString(CultureInfo.InvariantCulture), adjustment.Preservation);
                        _output.Required("val", DefinitionElementWriter.ToText(adjustment.Value), adjustment.Preservation);
                    });
                }

                child(() => _output.Wrapped(DefinitionElementWriter.Prefix, "adjLst", "adjLst", kept, null, items));
            });
    }

    private void WriteChoose(ChooseElement choose)
    {
        _output.Element("choose", choose.Preservation, () => _output.String("name", choose.Name, choose.Preservation), child =>
        {
            foreach (IfElement branch in choose.Branches)
            {
                DefinitionPreservation kept = branch.Preservation;
                child(() => _output.Element(
                    "if",
                    kept,
                    () =>
                    {
                        _output.String("name", branch.Name, kept);
                        WriteIteration(branch.Iteration, kept);
                        _output.Token("func", branch.Function, FunctionType.Unknown, kept);
                        _output.Token("arg", branch.Argument ?? LayoutVariableKind.None, LayoutVariableKind.None, kept);
                        _output.Token("op", branch.Operator, FunctionOperator.Unknown, kept);
                        _output.Writer.WriteAttribute("val", branch.Value);
                    },
                    Children(branch.Children)));
            }

            if (choose.Else is { } otherwise)
            {
                child(() => _output.Element("else", otherwise.Preservation, () => _output.String("name", otherwise.Name, otherwise.Preservation), Children(otherwise.Children)));
            }
        });
    }

    private void WriteConstraint(Constraint constraint)
    {
        DefinitionPreservation kept = constraint.Preservation;
        _output.Element("constr", kept, () =>
        {
            _output.Token("type", constraint.Type, ConstraintType.Unknown, kept);
            _output.Token("for", constraint.For, ConstraintRelationship.Self, kept);
            _output.String("forName", constraint.ForName, kept);
            _output.Token("ptType", constraint.PointType, ElementTypeFilter.All, kept);
            _output.Token("refType", constraint.ReferenceType, ConstraintType.None, kept);
            _output.Token("refFor", constraint.ReferenceFor, ConstraintRelationship.Self, kept);
            _output.String("refForName", constraint.ReferenceForName, kept);
            _output.Token("refPtType", constraint.ReferencePointType, ElementTypeFilter.All, kept);
            _output.Token("op", constraint.Operator, BoolOperator.None, kept);
            _output.Number("val", constraint.Value, 0, kept);
            _output.Number("fact", constraint.Factor, 1, kept);
        });
    }

    private void WriteRule(Rule rule)
    {
        DefinitionPreservation kept = rule.Preservation;
        _output.Element("rule", kept, () =>
        {
            _output.Token("type", rule.Type, ConstraintType.Unknown, kept);
            _output.Token("for", rule.For, ConstraintRelationship.Self, kept);
            _output.String("forName", rule.ForName, kept);
            _output.Token("ptType", rule.PointType, ElementTypeFilter.All, kept);
            _output.Number("val", rule.Value, double.NaN, kept);
            _output.Number("fact", rule.Factor, double.NaN, kept);
            _output.Number("max", rule.Max, double.NaN, kept);
        });
    }

    // The variables are written in schema order. An element that is there has its val left out only when the file left it out.
    private void WriteVariables(VariableListElement element)
    {
        LayoutVariables variables = element.Variables;
        DefinitionPreservation kept = element.Preservation;
        _output.Element("varLst", kept, null, child =>
        {
            Add("orgChart", variables.OrgChart, value => _output.Boolean("val", value, false, kept, "orgChart/val"));
            Add("chMax", variables.ChildMax, value => _output.Integer("val", value, -1, kept, "chMax/val"));
            Add("chPref", variables.ChildPreferred, value => _output.Integer("val", value, -1, kept, "chPref/val"));
            Add("bulletEnabled", variables.BulletEnabled, value => _output.Boolean("val", value, false, kept, "bulletEnabled/val"));
            Add("dir", variables.Direction, value => _output.Token("val", value, LayoutDirection.Normal, kept, "dir/val"));
            Add("hierBranch", variables.HierarchyBranch, value => _output.Token("val", value, OrgChartBranchStyle.Standard, kept, "hierBranch/val"));
            Add("animOne", variables.AnimateOne, value => _output.Token("val", value, AnimateOne.One, kept, "animOne/val"));
            Add("animLvl", variables.AnimateLevel, value => _output.Token("val", value, AnimateLevel.None, kept, "animLvl/val"));
            Add("resizeHandles", variables.ResizeHandles, value => _output.Token("val", value, ResizeHandles.Relative, kept, "resizeHandles/val"));

            void Add<T>(string name, T? value, Action<T> write)
                where T : struct
            {
                if (value is { } declared)
                {
                    child(() => _output.Wrapped(DefinitionElementWriter.Prefix, name, name, kept, () => write(declared)));
                }
            }
        });
    }

    private void WriteIteration(Iteration iteration, DefinitionPreservation kept)
    {
        List("axis", iteration.DeclaredAxis, DiagramTokens.ToToken);
        List("ptType", iteration.DeclaredPointType, DiagramTokens.ToToken);
        List("hideLastTrans", iteration.DeclaredHideLastTransition, static value => value ? "1" : "0");
        List("st", iteration.DeclaredStart, static value => value.ToString(CultureInfo.InvariantCulture));
        List("cnt", iteration.DeclaredCount, static value => value.ToString(CultureInfo.InvariantCulture));
        List("step", iteration.DeclaredStep, static value => value.ToString(CultureInfo.InvariantCulture));

        void List<T>(string name, IReadOnlyList<T>? values, Func<T, string> toText)
        {
            if (kept.RawValues.TryGetValue(name, out string? raw))
            {
                _output.Writer.WriteAttribute(name, raw);
            }
            else if (values is not null)
            {
                string[] texts = new string[values.Count];
                for (int i = 0; i < texts.Length; i++)
                {
                    texts[i] = toText(values[i]);
                }

                _output.Writer.WriteAttribute(name, string.Join(' ', texts));
            }
        }
    }
}

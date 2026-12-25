// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using PowerSharp.Primitives;

namespace PowerSharp.SmartArt;

/// <summary>Builds a layout definition in code (FR-SMA-080), for <see cref="SmartArtLibrary.With"/>, <c>AddSmartArt</c> and <c>SetLayout</c>.</summary>
/// <remarks>
/// <para>Each method adds one element of ECMA-376 Part 1 section 21.4 and returns the builder. An argument that is left out is the default of the schema.</para>
/// <para>A builder is not safe to use from several threads; the definitions that it builds are immutable.</para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class LayoutDefinitionBuilder
{
    private static readonly SampleDataModel s_defaultData = new() { UseDefault = true };

    private readonly string _uniqueId;
    private readonly List<LocalizedText> _titles = [];
    private readonly List<LocalizedText> _descriptions = [];
    private readonly List<DefinitionCategory> _categories = [];
    private string? _minVersion;
    private string? _defaultStyle;
    private bool _usesDefaultData;
    private LayoutNode? _root;

    /// <summary>Begins a definition.</summary>
    /// <param name="uniqueId">The identifier (<c>@uniqueId</c>), such as <c>urn:example:layout/steps</c>.</param>
    /// <exception cref="ArgumentException"><paramref name="uniqueId"/> is empty.</exception>
    public LayoutDefinitionBuilder(string uniqueId)
    {
        ArgumentException.ThrowIfNullOrEmpty(uniqueId);
        _uniqueId = uniqueId;
    }

    /// <summary>Adds a title (<c>dgm:title</c>), which the gallery of PowerPoint shows.</summary>
    /// <param name="value">The text.</param>
    /// <param name="language">The language tag; empty for every language.</param>
    /// <returns>This builder.</returns>
    public LayoutDefinitionBuilder Title(string value, string language = "")
    {
        _titles.Add(Text(value, language));
        return this;
    }

    /// <summary>Adds a description (<c>dgm:desc</c>).</summary>
    /// <param name="value">The text.</param>
    /// <param name="language">The language tag; empty for every language.</param>
    /// <returns>This builder.</returns>
    public LayoutDefinitionBuilder Description(string value, string language = "")
    {
        _descriptions.Add(Text(value, language));
        return this;
    }

    /// <summary>Adds a category (<c>dgm:cat</c>). The first one is that of the entry in the library.</summary>
    /// <param name="type">The category, such as <c>list</c>, <c>process</c> or a URI of the caller.</param>
    /// <param name="priority">The place in the category; the lowest number is first.</param>
    /// <returns>This builder.</returns>
    public LayoutDefinitionBuilder Category(string type, uint priority)
    {
        ArgumentException.ThrowIfNullOrEmpty(type);
        _categories.Add(new DefinitionCategory(type, priority));
        return this;
    }

    /// <summary>Sets the minimum version of the application (<c>@minVer</c>).</summary>
    /// <param name="value">The version as the schema has it, a URI.</param>
    /// <returns>This builder.</returns>
    public LayoutDefinitionBuilder MinVersion(string value)
    {
        ArgumentException.ThrowIfNullOrEmpty(value);
        _minVersion = value;
        return this;
    }

    /// <summary>Sets the default quick style (<c>@defStyle</c>).</summary>
    /// <param name="value">The identifier of the quick style.</param>
    /// <returns>This builder.</returns>
    public LayoutDefinitionBuilder DefaultStyle(string value)
    {
        ArgumentException.ThrowIfNullOrEmpty(value);
        _defaultStyle = value;
        return this;
    }

    /// <summary>Lets the galleries show the layout with the default data of the application (<c>dgm:sampData</c>, <c>dgm:styleData</c> and <c>dgm:clrData</c> with <c>useDef</c>).</summary>
    /// <returns>This builder.</returns>
    /// <remarks>Data of the caller has no method: it is for the galleries of PowerPoint only, and the model does not interpret it (FR-SMA-078).</remarks>
    public LayoutDefinitionBuilder DefaultSampleData()
    {
        _usesDefaultData = true;
        return this;
    }

    /// <summary>Sets the root layout node.</summary>
    /// <param name="name">The name of the node.</param>
    /// <param name="content">Adds the children.</param>
    /// <param name="styleLabel">The style label (<c>@styleLbl</c>).</param>
    /// <param name="childOrder">The z-order of the children (<c>@chOrder</c>).</param>
    /// <returns>This builder.</returns>
    /// <exception cref="InvalidOperationException">The definition has a root already.</exception>
    public LayoutDefinitionBuilder Root(string name, Action<LayoutContentBuilder> content, string? styleLabel = null, ChildOrder childOrder = ChildOrder.Bottom)
    {
        if (_root is not null)
        {
            throw new InvalidOperationException("A layout definition has one root layout node.");
        }

        _root = LayoutContentBuilder.CreateNode(name, content, styleLabel, childOrder, moveWith: null);
        return this;
    }

    /// <summary>Makes the definition. The builder can be used again.</summary>
    /// <returns>The definition, which <see cref="LayoutDefinition.Validate"/> finds valid.</returns>
    /// <exception cref="InvalidOperationException">There is no root, or the definition is not valid; the message has each finding.</exception>
    public LayoutDefinition Build()
    {
        SampleDataModel? data = _usesDefaultData ? s_defaultData : null;
        var definition = new LayoutDefinition(_root ?? throw new InvalidOperationException("The layout definition has no root layout node."))
        {
            UniqueId = _uniqueId,
            MinVersion = _minVersion,
            DefaultStyle = _defaultStyle,
            Titles = _titles,
            Descriptions = _descriptions,
            Categories = _categories,
            SampleData = data,
            StyleData = data,
            ColorData = data,
        };
        DefinitionValidationResult result = definition.Validate();
        return result.IsValid
            ? definition
            : throw new InvalidOperationException("The layout definition is not valid. " + string.Join(' ', result.Findings.Select(static finding => finding.Path + ": " + finding.Message)));
    }

    private static LocalizedText Text(string value, string language)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(language);
        return new LocalizedText(language, value);
    }
}

/// <summary>Adds the children of a layout node, a loop or a branch of a choice to a definition that is being built (<see cref="LayoutDefinitionBuilder"/>).</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class LayoutContentBuilder
{
    private readonly List<LayoutElement> _children = [];

    private LayoutContentBuilder()
    {
    }

    /// <summary>Adds a layout node (<c>dgm:layoutNode</c>).</summary>
    /// <param name="name">The name, by which constraints find the node; unique among the nodes that exist together.</param>
    /// <param name="content">Adds the children.</param>
    /// <param name="styleLabel">The style label (<c>@styleLbl</c>), such as <c>node1</c>.</param>
    /// <param name="childOrder">The z-order of the children (<c>@chOrder</c>).</param>
    /// <param name="moveWith">The name of the node that this one moves with (<c>@moveWith</c>).</param>
    /// <returns>This builder.</returns>
    public LayoutContentBuilder Node(string name, Action<LayoutContentBuilder> content, string? styleLabel = null, ChildOrder childOrder = ChildOrder.Bottom, string? moveWith = null)
    {
        return Add(CreateNode(name, content, styleLabel, childOrder, moveWith));
    }

    /// <summary>Adds the variables of the node (<c>dgm:varLst</c>).</summary>
    /// <param name="variables">The variables; the members that are <see langword="null"/> are not declared.</param>
    /// <returns>This builder.</returns>
    public LayoutContentBuilder Variables(LayoutVariables variables)
    {
        ArgumentNullException.ThrowIfNull(variables);
        CheckKnown(variables.Direction ?? default, nameof(variables));
        CheckKnown(variables.HierarchyBranch ?? default, nameof(variables));
        CheckKnown(variables.AnimateOne ?? default, nameof(variables));
        CheckKnown(variables.AnimateLevel ?? default, nameof(variables));
        CheckKnown(variables.ResizeHandles ?? default, nameof(variables));
        return Add(new VariableListElement { Variables = variables });
    }

    /// <summary>Adds the algorithm of the node (<c>dgm:alg</c>).</summary>
    /// <param name="type">The algorithm.</param>
    /// <param name="parameters">The parameters (<c>dgm:param</c>).</param>
    /// <param name="revision">The revision of the algorithm (<c>@rev</c>).</param>
    /// <returns>This builder.</returns>
    public LayoutContentBuilder Algorithm(AlgorithmType type, IReadOnlyList<AlgorithmParameter>? parameters = null, uint revision = 0)
    {
        CheckKnown(type, nameof(type));
        foreach (AlgorithmParameter parameter in parameters ?? [])
        {
            CheckKnown(parameter.Id, nameof(parameters));
            if (parameter.Value is null)
            {
                throw new ArgumentException("The parameter " + parameter.Id + " has no value.", nameof(parameters));
            }
        }

        return Add(new AlgorithmElement { Type = type, Revision = revision, Parameters = parameters ?? [] });
    }

    /// <summary>Adds the shape of the node (<c>dgm:shape</c>).</summary>
    /// <param name="type">A preset geometry, <c>none</c> for no shape, or <c>conn</c> for a connector.</param>
    /// <param name="adjustments">The adjustments of the geometry (<c>dgm:adj</c>).</param>
    /// <param name="rotation">The rotation (<c>@rot</c>).</param>
    /// <param name="zOrderOffset">The offset of the z-order (<c>@zOrderOff</c>).</param>
    /// <param name="hideGeometry">Whether the geometry is hidden (<c>@hideGeom</c>).</param>
    /// <param name="lockTextEntry">Whether text entry is locked (<c>@lkTxEntry</c>).</param>
    /// <param name="picturePlaceholder">Whether the shape is a picture placeholder (<c>@blipPhldr</c>).</param>
    /// <returns>This builder.</returns>
    /// <remarks>A picture of the definition itself (<c>@r:blip</c>) cannot be given: it names a relationship of a part, which a new definition does not have.</remarks>
    public LayoutContentBuilder Shape(
        string type = "none",
        IReadOnlyList<ShapeAdjustment>? adjustments = null,
        Angle rotation = default,
        int zOrderOffset = 0,
        bool hideGeometry = false,
        bool lockTextEntry = false,
        bool picturePlaceholder = false)
    {
        ArgumentException.ThrowIfNullOrEmpty(type);
        foreach (ShapeAdjustment adjustment in adjustments ?? [])
        {
            if (adjustment is not { Index: >= 1 } || !double.IsFinite(adjustment.Value))
            {
                throw new ArgumentException("An adjustment has an index from 1 and a finite value.", nameof(adjustments));
            }
        }

        return Add(new ShapeElement
        {
            Type = type,
            Adjustments = adjustments ?? [],
            Rotation = rotation,
            ZOrderOffset = zOrderOffset,
            HideGeometry = hideGeometry,
            LockTextEntry = lockTextEntry,
            PicturePlaceholder = picturePlaceholder,
        });
    }

    /// <summary>Adds what the node presents (<c>dgm:presOf</c>).</summary>
    /// <param name="points">The data points; <see langword="default"/> for none.</param>
    /// <returns>This builder.</returns>
    public LayoutContentBuilder PresentationOf(Iteration points = default)
    {
        CheckIteration(points, nameof(points));
        return Add(new PresentationOfElement { Iteration = points });
    }

    /// <summary>Adds the constraints of the node (<c>dgm:constrLst</c>).</summary>
    /// <param name="constraints">The constraints; they are used in this order.</param>
    /// <returns>This builder.</returns>
    public LayoutContentBuilder Constraints(params IReadOnlyList<Constraint> constraints)
    {
        ArgumentNullException.ThrowIfNull(constraints);
        foreach (Constraint constraint in constraints)
        {
            ArgumentNullException.ThrowIfNull(constraint, nameof(constraints));
            CheckKnown(constraint.Type, nameof(constraints));
            CheckKnown(constraint.For, nameof(constraints));
            CheckKnown(constraint.PointType, nameof(constraints));
            CheckKnown(constraint.ReferenceType, nameof(constraints));
            CheckKnown(constraint.ReferenceFor, nameof(constraints));
            CheckKnown(constraint.ReferencePointType, nameof(constraints));
            CheckKnown(constraint.Operator, nameof(constraints));
        }

        return Add(new ConstraintListElement { Constraints = constraints });
    }

    /// <summary>Adds the rules of the node (<c>dgm:ruleLst</c>).</summary>
    /// <param name="rules">The rules; they are used in this order.</param>
    /// <returns>This builder.</returns>
    public LayoutContentBuilder Rules(params IReadOnlyList<Rule> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        foreach (Rule rule in rules)
        {
            ArgumentNullException.ThrowIfNull(rule, nameof(rules));
            CheckKnown(rule.Type, nameof(rules));
            CheckKnown(rule.For, nameof(rules));
            CheckKnown(rule.PointType, nameof(rules));
        }

        return Add(new RuleListElement { Rules = rules });
    }

    /// <summary>Adds a loop over data points (<c>dgm:forEach</c>).</summary>
    /// <param name="points">The data points.</param>
    /// <param name="content">Adds what is made for each point.</param>
    /// <param name="name">The name, by which <see cref="ForEachReference"/> finds the loop.</param>
    /// <returns>This builder.</returns>
    public LayoutContentBuilder ForEach(Iteration points, Action<LayoutContentBuilder> content, string? name = null)
    {
        CheckIteration(points, nameof(points));
        return Add(new ForEachElement { Name = name, Iteration = points, Children = Collect(content) });
    }

    /// <summary>Adds a loop that does what another one does (<c>dgm:forEach</c> with <c>@ref</c>), as recursive layouts need it.</summary>
    /// <param name="reference">The name of the other loop, which may contain this one.</param>
    /// <param name="points">The data points.</param>
    /// <param name="name">The name of this loop.</param>
    /// <returns>This builder.</returns>
    public LayoutContentBuilder ForEachReference(string reference, Iteration points = default, string? name = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(reference);
        CheckIteration(points, nameof(points));
        return Add(new ForEachElement { Name = name, Ref = reference, Iteration = points });
    }

    /// <summary>Adds a choice between branches (<c>dgm:choose</c>).</summary>
    /// <param name="branches">Adds the branches, at least one with a condition.</param>
    /// <param name="name">The name.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentException"><paramref name="branches"/> adds no branch with a condition.</exception>
    public LayoutContentBuilder Choose(Action<LayoutChoiceBuilder> branches, string? name = null)
    {
        ArgumentNullException.ThrowIfNull(branches);
        var choice = new LayoutChoiceBuilder();
        branches(choice);
        return Add(choice.Build(name, nameof(branches)));
    }

    internal static LayoutNode CreateNode(string name, Action<LayoutContentBuilder> content, string? styleLabel, ChildOrder childOrder, string? moveWith)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        CheckKnown(childOrder, nameof(childOrder));
        return new LayoutNode { Name = name, StyleLabel = styleLabel, ChildOrder = childOrder, MoveWith = moveWith, Children = Collect(content) };
    }

    internal static IReadOnlyList<LayoutElement> Collect(Action<LayoutContentBuilder> content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var builder = new LayoutContentBuilder();
        content(builder);
        return builder._children;
    }

    // Unknown stands for a token of a file; a new definition would be written without the attribute.
    internal static void CheckKnown<TEnum>(TEnum value, string parameter)
        where TEnum : unmanaged, Enum
    {
        if ((uint)Unsafe.As<TEnum, int>(ref value) >= (uint)DiagramTokens.Tokens<TEnum>().Count)
        {
            throw new ArgumentOutOfRangeException(parameter, value, string.Create(CultureInfo.InvariantCulture, $"{value} is no {typeof(TEnum).Name} of the schema."));
        }
    }

    internal static void CheckIteration(Iteration points, string parameter)
    {
        foreach (AxisType axis in points.Axis)
        {
            CheckKnown(axis, parameter);
        }

        foreach (ElementTypeFilter type in points.PointType)
        {
            CheckKnown(type, parameter);
        }

        if (points.Count.Any(static count => count < 0))
        {
            throw new ArgumentOutOfRangeException(parameter, "A count is 0, for all points, or more.");
        }
    }

    private LayoutContentBuilder Add(LayoutElement element)
    {
        _children.Add(element);
        return this;
    }
}

/// <summary>Adds the branches of a choice to a definition that is being built (<see cref="LayoutContentBuilder.Choose"/>).</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class LayoutChoiceBuilder
{
    private readonly List<IfElement> _branches = [];
    private ElseElement? _else;

    internal LayoutChoiceBuilder()
    {
    }

    /// <summary>Adds a branch with a condition (<c>dgm:if</c>). The first branch whose condition holds is taken.</summary>
    /// <param name="function">What is looked at.</param>
    /// <param name="comparison">The comparison.</param>
    /// <param name="value">The value that it is compared with, as the file has it: an integer, a boolean or a token.</param>
    /// <param name="content">Adds the children.</param>
    /// <param name="variable">The variable that <see cref="FunctionType.Variable"/> reads.</param>
    /// <param name="points">The data points that the function looks at.</param>
    /// <param name="name">The name.</param>
    /// <returns>This builder.</returns>
    public LayoutChoiceBuilder If(
        FunctionType function,
        FunctionOperator comparison,
        string value,
        Action<LayoutContentBuilder> content,
        LayoutVariableKind? variable = null,
        Iteration points = default,
        string? name = null)
    {
        LayoutContentBuilder.CheckKnown(function, nameof(function));
        LayoutContentBuilder.CheckKnown(comparison, nameof(comparison));
        ArgumentException.ThrowIfNullOrEmpty(value);
        LayoutContentBuilder.CheckKnown(variable ?? LayoutVariableKind.None, nameof(variable));
        LayoutContentBuilder.CheckIteration(points, nameof(points));
        _branches.Add(new IfElement
        {
            Name = name,
            Function = function,
            Operator = comparison,
            Value = value,
            Argument = variable,
            Iteration = points,
            Children = LayoutContentBuilder.Collect(content),
        });
        return this;
    }

    /// <summary>Sets the branch that is taken when no condition holds (<c>dgm:else</c>).</summary>
    /// <param name="content">Adds the children.</param>
    /// <param name="name">The name.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="InvalidOperationException">The choice has such a branch already.</exception>
    public LayoutChoiceBuilder Else(Action<LayoutContentBuilder> content, string? name = null)
    {
        if (_else is not null)
        {
            throw new InvalidOperationException("A choice has one branch without a condition.");
        }

        _else = new ElseElement { Name = name, Children = LayoutContentBuilder.Collect(content) };
        return this;
    }

    internal ChooseElement Build(string? name, string parameter)
    {
        return _branches.Count == 0
            ? throw new ArgumentException("A choice needs a branch with a condition.", parameter)
            : new ChooseElement { Name = name, Branches = _branches, Else = _else };
    }
}

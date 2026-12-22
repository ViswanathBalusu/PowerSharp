// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.SmartArt;
using PowerSharp.Tests.SmartArt.Editing;

namespace PowerSharp.Tests.SmartArt;

/// <summary>Short forms of layout elements for the tests of the presentation tree.</summary>
internal static class LayoutKit
{
    /// <summary>Writes a tree as <c>name@context[presOf](children)</c>.</summary>
    public static string Write(PresentationInstance instance)
    {
        string text = instance.LayoutNode.Name + "@" + instance.Context.ModelId;
        if (instance.PresentationOf.Count > 0)
        {
            text += "[" + string.Join(' ', instance.PresentationOf.Select(static point => point.ModelId)) + "]";
        }

        return instance.Children.Count == 0 ? text : text + "(" + string.Join(' ', instance.Children.Select(Write)) + ")";
    }

    public static LayoutNode Node(string name, params LayoutElement[] children)
    {
        return new LayoutNode { Name = name, Children = children };
    }

    public static LayoutNode Leaf(string name)
    {
        return Node(name, new ShapeElement { Type = "rect" }, Of(On("self", "all")));
    }

    public static LayoutNode Shown(string name, Iteration iteration, params LayoutElement[] more)
    {
        return Node(name, [new AlgorithmElement { Type = AlgorithmType.Text }, new ShapeElement { Type = "rect" }, Of(iteration), .. more]);
    }

    public static ChooseElement Choose(LayoutElement? otherwise, params IfElement[] branches)
    {
        return new ChooseElement { Branches = branches, Else = otherwise is null ? null : new ElseElement { Children = [otherwise] } };
    }

    public static IfElement If(Iteration iteration, FunctionType function, FunctionOperator comparison, string value, params LayoutElement[] children)
    {
        return new IfElement { Iteration = iteration, Function = function, Operator = comparison, Value = value, Children = children };
    }

    public static IfElement If(LayoutVariableKind variable, string value, params LayoutElement[] children)
    {
        return new IfElement { Function = FunctionType.Variable, Argument = variable, Operator = FunctionOperator.Equal, Value = value, Children = children };
    }

    public static VariableListElement Declare(LayoutVariables variables)
    {
        return new VariableListElement { Variables = variables };
    }

    public static PresentationOfElement Of(Iteration iteration = default)
    {
        return new PresentationOfElement { Iteration = iteration };
    }

    public static ForEachElement Each(Iteration iteration, params LayoutElement[] children)
    {
        return new ForEachElement { Iteration = iteration, Children = children };
    }

    public static ForEachElement Each(string name, Iteration iteration, params LayoutElement[] children)
    {
        return new ForEachElement { Name = name, Iteration = iteration, Children = children };
    }

    public static ForEachElement Ref(string name, Iteration iteration = default)
    {
        return new ForEachElement { Ref = name, Iteration = iteration };
    }

    public static Iteration On(string axis, string pointType, string? hide = null, string? start = null, string? count = null, string? step = null)
    {
        var raw = new Dictionary<string, string>();
        var iteration = Iteration.Parse(axis, pointType, hide, start, count, step, raw);
        Assert.IsEmpty(raw);
        return iteration;
    }

    public sealed class Deck : IDisposable
    {
        private readonly Presentation _presentation;

        public Deck(string outline)
        {
            Diagram = EditingDeck.Load(outline, out _presentation);
        }

        public Deck(string outline, LayoutNode root)
            : this(outline)
        {
            Use(root);
        }

        public SmartArtDiagram Diagram { get; }

        public Presentation Presentation => _presentation;

        public SmartArtDataModel Data => Diagram.Data;

        public void Use(LayoutNode root)
        {
            var layout = new LayoutDefinition(root) { UniqueId = "urn:test:layout" };
            Diagram.Definitions = new SmartArtDefinitions(() => layout, static () => null, static () => null);
        }

        public void Dispose()
        {
            _presentation.Dispose();
        }
    }
}

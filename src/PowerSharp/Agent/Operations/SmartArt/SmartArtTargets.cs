// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;

namespace PowerSharp.AgentInterface.Operations.SmartArt;

/// <summary>The targets, names and node trees that the SmartArt operations share.</summary>
internal static class SmartArtTargets
{
    internal const int MaxNodes = 500;
    internal const int MaxLevels = 10;
    internal const int MaxText = 4_000;

    private const string Primary = "primary";
    private const string AllShapes = "all";

    // The frame or the node that a ref names: PSA1801 for another target, PSA1802 for a node that the diagram does not have.
    internal static bool TryResolve(ValidationContext context, string target, string pointer, [NotNullWhen(true)] out SmartArtFrame? frame, out SmartArtNode? node)
    {
        frame = null;
        node = null;
        if (context.Aliases.Expand(target, context.OperationIndex, context.JsonPointerFor(pointer), out string text) is null
            && RefAliases.TryNormalize(context.Presentation, text, out ElementRef? reference))
        {
            int step = 0;
            while (step < reference.Steps.Count && reference.Steps[step].Kind != RefStepKind.Node)
            {
                step++;
            }

            if (step < reference.Steps.Count
                && context.Resolver.TryResolve(context.Presentation, new ElementRef(reference.Scope, [.. reference.Steps.Take(step)]), out object? parent, out _))
            {
                if (parent is not SmartArtFrame holder)
                {
                    SmartArtErrors.Report(context, SmartArtErrors.NotAFrame, pointer, target: target);
                    return false;
                }

                if (!context.Resolver.TryResolve(context.Presentation, reference, out object? named, out _) || named is not SmartArtNode found)
                {
                    SmartArtErrors.Report(context, SmartArtErrors.NodeNotFound, pointer, target: target);
                    return false;
                }

                frame = holder;
                node = found;
                return true;
            }
        }

        if (!context.TryResolveTarget(target, pointer, out ElementRef? resolved, out object? value))
        {
            return false;
        }

        frame = value as SmartArtFrame;
        if (frame is null)
        {
            SmartArtErrors.Report(context, SmartArtErrors.NotAFrame, pointer, target: resolved.ToString(), found: value is Shape shape ? shape.Kind.ToString() : value.GetType().Name);
        }

        return frame is not null;
    }

    internal static bool TryFrame(ValidationContext context, string target, [NotNullWhen(true)] out SmartArtFrame? frame)
    {
        if (!TryResolve(context, target, "/target", out frame, out SmartArtNode? node))
        {
            return false;
        }

        if (node is not null)
        {
            SmartArtErrors.Report(context, SmartArtErrors.NotAFrame, "/target", "The target is a node.", target, ["a frame"], "node");
            frame = null;
        }

        return frame is not null;
    }

    internal static bool TryNode(ValidationContext context, string target, [NotNullWhen(true)] out SmartArtNode? node)
    {
        if (!TryResolve(context, target, "/target", out _, out node))
        {
            return false;
        }

        if (node is null)
        {
            SmartArtErrors.Report(context, SmartArtErrors.NodeNotFound, "/target", "The target is the frame.", target, ["a node"], "frame");
        }

        return node is not null;
    }

    // A layout of the built-in library by its member name, its identifier or the last segment of it.
    internal static SmartArtLayout Layout(ValidationContext context, string? text, string pointer)
    {
        if (text is null)
        {
            return SmartArtLayout.BasicBlockList;
        }

        SmartArtLayoutInfo[] available = [.. SmartArtLibrary.BuiltIn.Layouts.Where(static info => info.IsAvailable)];
        foreach (SmartArtLayoutInfo info in available)
        {
            string identifier = info.UniqueId;
            if (string.Equals(text, info.Layout.ToString(), StringComparison.Ordinal)
                || string.Equals(text, identifier, StringComparison.Ordinal)
                || string.Equals(text, identifier[(identifier.LastIndexOf('/') + 1)..], StringComparison.Ordinal))
            {
                return info.Layout;
            }
        }

        string[] closest = [.. available.Select(static info => info.Layout.ToString()).OrderByDescending(name => Shared(name, text)).ThenBy(static name => name, StringComparer.Ordinal).Take(5)];
        SmartArtErrors.Report(context, SmartArtErrors.UnknownLayout, pointer, "'" + MessageText.Sanitize(text) + "' is not a layout of the library with a definition.", expected: closest, found: string.Join(", ", closest));
        return SmartArtLayout.BasicBlockList;
    }

    internal const string Auto = "auto";

    // The nodes that nodes or outline give; null when neither is there, and when something is wrong with them, which is reported.
    internal static IReadOnlyList<SmartArtNodeSpecJson>? Tree(ValidationContext context, IReadOnlyList<SmartArtNodeSpecJson>? nodes, string? outline, SmartArtDiagram? existing, out bool ok)
    {
        ok = true;
        if (outline is null)
        {
            ok = nodes is null || CheckTree(context, nodes, "/nodes", 0, 0, existing);
            return ok ? nodes : null;
        }

        ok = false;
        if (nodes is not null)
        {
            context.Report(PsaCodes.SchemaViolation, "/outline", "nodes and outline are exclusive.", null, ["one of them"], "both", "Leave one out.");
        }
        else if (!SmartArtNodeSpec.TryReadOutline(outline, out IReadOnlyList<SmartArtNodeSpec>? read, out int line))
        {
            if (line == 0)
            {
                SmartArtErrors.Report(context, SmartArtErrors.InvalidTree, "/outline", "A diagram has at most " + Number(MaxNodes) + " nodes.");
            }
            else
            {
                SmartArtErrors.Report(context, SmartArtErrors.InconsistentOutline, "/outline", "Line " + Number(line) + ".", expected: ["one unit per level"], found: "line " + Number(line));
            }
        }
        else
        {
            IReadOnlyList<SmartArtNodeSpecJson> specs = Json(read, 1);
            ok = CheckTree(context, specs, "/outline", 0, 0, existing);
            return ok ? specs : null;
        }

        return null;
    }

    // What the choice of a layout tells the agent (FR-SMA-262).
    internal static JsonElement Data(IReadOnlyList<LayoutRecommendation> ranked)
    {
        var alternatives = new JsonArray();
        foreach (LayoutRecommendation other in ranked.Skip(1).Take(2))
        {
            alternatives.Add((JsonNode)new JsonObject { ["layout"] = other.Layout.ToString(), ["reasons"] = Strings(other.Reasons) });
        }

        return JsonElement.Parse(new JsonObject { ["layout"] = ranked[0].Layout.ToString(), ["reasons"] = Strings(ranked[0].Reasons), ["alternatives"] = alternatives }.ToJsonString());

        static JsonArray Strings(IReadOnlyList<string> texts)
        {
            return new JsonArray([.. texts.Select(static text => (JsonNode)text)]);
        }
    }

    // A level more than the limit is enough for CheckTree to refuse the tree; no deeper.
    private static IReadOnlyList<SmartArtNodeSpecJson> Json(IReadOnlyList<SmartArtNodeSpec> specs, int level)
    {
        return [.. specs.Select(spec => new SmartArtNodeSpecJson
        {
            Text = spec.Text ?? string.Empty,
            Children = level <= MaxLevels && spec.Children is { } children ? Json(children, level + 1) : null,
        })];
    }

    internal static SmartArtColorStyle? ColorStyle(ValidationContext context, string? text)
    {
        return Style<SmartArtColorStyle>(context, text, "/colorStyle", static style => SmartArtLibrary.BuiltIn.TryGetColors(style, out _));
    }

    internal static SmartArtQuickStyle? QuickStyle(ValidationContext context, string? text)
    {
        return Style<SmartArtQuickStyle>(context, text, "/quickStyle", static style => SmartArtLibrary.BuiltIn.TryGetQuickStyle(style, out _));
    }

    internal static bool CheckText(ValidationContext context, string? text, string pointer, int max = MaxText, string code = SmartArtErrors.InvalidTree)
    {
        if (text is null)
        {
            return true;
        }

        if (text.Length > max)
        {
            string limit = "up to " + Number(max) + " characters";
            if (code == SmartArtErrors.InvalidTree)
            {
                SmartArtErrors.Report(context, code, pointer, "The text is too long.", expected: [limit], found: Number(text.Length) + " characters");
            }
            else
            {
                context.Report(PsaCodes.ValueOutOfRange, pointer, "The text is too long.", null, [limit], Number(text.Length) + " characters", "Shorten the text.");
            }

            return false;
        }

        for (int i = 0; i < text.Length; i++)
        {
            if (char.IsSurrogatePair(text, i))
            {
                i++;
            }
            else if (!System.Xml.XmlConvert.IsXmlChar(text[i]))
            {
                context.Report(PsaCodes.ValueOutOfRange, pointer, "The text holds a character that a presentation cannot store.", null, ["XML characters"], "U+" + ((int)text[i]).ToString("X4", CultureInfo.InvariantCulture), "Remove control characters and unpaired surrogates.");
                return false;
            }
        }

        return true;
    }

    // The tree that an operation gives below a node of level parentLevel (0 for the diagram): size, depth, text, assistants and ids.
    internal static bool CheckTree(ValidationContext context, IReadOnlyList<SmartArtNodeSpecJson> nodes, string pointer, int parentLevel, int present, SmartArtDiagram? existing)
    {
        int count = present;
        var ids = new HashSet<long>();
        var open = new Stack<(IReadOnlyList<SmartArtNodeSpecJson> Nodes, string Pointer, int Level)>();
        open.Push((nodes, pointer, parentLevel + 1));
        bool ok = true;
        while (ok && open.TryPop(out (IReadOnlyList<SmartArtNodeSpecJson> Nodes, string Pointer, int Level) level))
        {
            for (int i = 0; ok && i < level.Nodes.Count; i++)
            {
                string at = level.Pointer + "/" + Number(i);
                SmartArtNodeSpecJson? spec = level.Nodes[i];
                if (spec is null)
                {
                    context.Report(PsaCodes.SchemaViolation, at, "A node must not be null.", null, ["a node"], "null", "Leave the entry out.");
                    return false;
                }

                if (++count > MaxNodes)
                {
                    SmartArtErrors.Report(context, SmartArtErrors.InvalidTree, at, "A diagram has at most " + Number(MaxNodes) + " nodes.");
                    return false;
                }

                if (level.Level > MaxLevels)
                {
                    SmartArtErrors.Report(context, SmartArtErrors.InvalidTree, at, "A diagram has at most " + Number(MaxLevels) + " levels.");
                    return false;
                }

                if (spec.IsAssistant == true && level.Level == 1)
                {
                    SmartArtErrors.Report(context, SmartArtErrors.InvalidTree, at + "/isAssistant", "A node of the top level cannot be an assistant.");
                    ok = false;
                }

                ok &= CheckText(context, spec.Text, at + "/text");
                if (spec.Id is { } id)
                {
                    if (existing is null)
                    {
                        context.Report(PsaCodes.SchemaViolation, at + "/id", "Only setSmartArtNodes takes ids.", null, ["no id"], Number(id), "Leave id out.");
                        ok = false;
                    }
                    else if (!ids.Add(id))
                    {
                        SmartArtErrors.Report(context, SmartArtErrors.DuplicateId, at + "/id", found: Number(id));
                        ok = false;
                    }
                    else if (existing.FindNode(new SmartArtNodeKey(id)) is null)
                    {
                        SmartArtErrors.Report(context, SmartArtErrors.NodeNotFound, at + "/id", found: Number(id));
                        ok = false;
                    }
                }

                if (spec.Children is { Count: > 0 } children)
                {
                    open.Push((children, at + "/children", level.Level + 1));
                }
            }
        }

        return ok;
    }

    internal static SmartArtNodeSpec[] SpecsOf(IReadOnlyList<SmartArtNodeSpecJson> nodes)
    {
        // CheckTree bounded the depth.
        return [.. nodes.Select(static node => new SmartArtNodeSpec(
            node.Text,
            node.Children is { } children ? SpecsOf(children) : null,
            node.IsAssistant == true,
            node.Id is { } id ? new SmartArtNodeKey(id) : null))];
    }

    // The levels of the subtree of a node, at least 1.
    internal static int Height(SmartArtNode node)
    {
        return 1 + node.Children.Select(Height).DefaultIfEmpty(0).Max();
    }

    internal static IReadOnlyList<SmartArtShapeFormat>? Shapes(SmartArtNode node, string? name)
    {
        if (name is AllShapes)
        {
            IReadOnlyList<SmartArtShapeFormat> all = node.Format.Shapes;
            return all.Count > 0 ? all : null;
        }

        SmartArtShapeFormat? shape = name is null or Primary ? node.Format.FindPrimary() : node.Format.GetShape(name);
        return shape is null ? null : [shape];
    }

    internal static string Number(long value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private static T? Style<T>(ValidationContext context, string? text, string pointer, Func<T, bool> available)
        where T : struct, Enum
    {
        if (text is null)
        {
            return null;
        }

        if (Enum.TryParse(text, out T style) && string.Equals(style.ToString(), text, StringComparison.Ordinal) && available(style))
        {
            return style;
        }

        SmartArtErrors.Report(context, SmartArtErrors.UnknownStyle, pointer, expected: [.. Enum.GetValues<T>().Where(available).Select(static value => value.ToString())], found: MessageText.Sanitize(text));
        return null;
    }

    private static int Shared(string name, string text)
    {
        int best = 0;
        for (int start = 0; start < text.Length; start++)
        {
            for (int length = best + 1; start + length <= text.Length && name.Contains(text.Substring(start, length), StringComparison.OrdinalIgnoreCase); length++)
            {
                best = length;
            }
        }

        return best;
    }
}

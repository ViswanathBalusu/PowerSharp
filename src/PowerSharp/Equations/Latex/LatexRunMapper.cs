// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;

namespace PowerSharp.Equations;

/// <summary>
/// Maps the commands that set the look of runs: the font commands, the text commands, the spacing commands that are not symbols, and the
/// colour commands of the LaTeX syntax tree (spec 19 section 6.3; T19.06.05, FR-MTH-115, FR-MTH-116, FR-MTH-117, FR-MTH-120). Unicode
/// characters in the input (FR-MTH-121) are runs already, as <see cref="LatexStructureMapper"/> maps them. It works for
/// <see cref="LatexStructureMapper"/>, which hands it every command it does not map itself and takes its nodes back into the sequence under
/// construction.
/// </summary>
/// <remarks>
/// <para>
/// A font command sets the style and the alphabet of every run inside it that has neither declared (<c>\mathrm</c> upright, <c>\mathbf</c>
/// bold, <c>\mathit</c> italic, <c>\boldsymbol</c> and <c>\bm</c> bold italic; <c>\mathsf</c>, <c>\mathtt</c>, <c>\mathcal</c> and
/// <c>\mathscr</c>, <c>\mathfrak</c> and <c>\mathbb</c> an upright run of the sans-serif, monospace, script, fraktur and double-struck
/// alphabet, as PowerPoint writes them). The commands are mapped from the inside out and never override a run that an inner command already
/// set, so the innermost command wins, as in LaTeX; normal-text runs keep the font of the text around the equation.
/// </para>
/// <para>
/// <c>\text</c>, <c>\textrm</c> and <c>\mbox</c> make normal-text runs; <c>\textbf</c> and <c>\textit</c> add the bold and the italic style, and
/// the two together make a bold italic one when they nest. Math written in <c>$…$</c> inside text is mapped as math. The spacing commands that
/// are in the symbol table (<c>\,</c> <c>\:</c> <c>\;</c> <c>\quad</c> <c>\enspace</c> and <c>~</c>) are runs of their Unicode space like any
/// symbol; this mapper maps <c>\&gt;</c> to U+205F, <c>\qquad</c> to two U+2003 and the control space to U+0020, and drops <c>\!</c> with a warning.
/// </para>
/// <para>
/// <c>\color</c> is a switch, as in LaTeX: it colours the rest of the group it stands in, which the structure mapper hands to
/// <see cref="MapColorSwitch"/>. <c>\textcolor</c> colours its argument. A colour is a CSS colour name (case-insensitive) or <c>[HTML]{RRGGBB}</c>.
/// A colour becomes the solid fill of the run properties of each run.
/// </para>
/// </remarks>
internal sealed class LatexRunMapper
{
    private static readonly FrozenDictionary<string, PresetColor> s_colourNames = BuildColourNames();

    private readonly LatexStructureMapper _owner;

    // The nodes in which every run has a colour. An outer colour passes them, so that switches in operators inside operators do not walk the same nodes once for each level.
    private HashSet<MathNode>? _coloured;

    /// <summary>Initializes the mapper of one structure mapper.</summary>
    /// <param name="owner">The structure mapper that hands over the commands and takes the nodes.</param>
    internal LatexRunMapper(LatexStructureMapper owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        _owner = owner;
    }

    /// <summary>Gets the solid fill that a colour command gave to a run, or <see langword="null"/> when none did.</summary>
    /// <param name="run">A run of the mapped formula.</param>
    /// <returns>The colour of the run.</returns>
    internal static ColorSpec? FillOf(MathRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return (run.DeclaredDrawingProperties?.Fill as SolidFill)?.Color;
    }

    /// <summary>Finds out whether a colour command gave a run a solid fill; such a run is never merged into the plain text around it.</summary>
    /// <param name="run">A run of the mapped formula.</param>
    /// <returns><see langword="true"/> when the run has a fill.</returns>
    internal static bool HasFill(MathRun run)
    {
        return run.DeclaredDrawingProperties?.Fill is not null;
    }

    /// <summary>Maps a command of the font, text, spacing or colour family and adds its node to the sequence under construction.</summary>
    /// <param name="command">The command, as it is in the command table.</param>
    /// <param name="sink">The sequence under construction.</param>
    /// <returns><see langword="true"/> when the command belongs to this mapper and was mapped; <see langword="false"/> when it is another mapper's.</returns>
    /// <exception cref="MathParseException">A colour is not known (PSA1901) or uses a model that is not supported (PSA1902), text holds a character that math text cannot hold (PSA1901), or the node nests too deep (PSA1906).</exception>
    internal bool TryMapCommand(LatexCommand command, LatexStructureMapper.NodeSink sink)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(sink);
        switch (command.Name)
        {
            case "mathrm":
                MapFont(command, sink, MathStyle.Plain, null);
                return true;
            case "mathbf":
                MapFont(command, sink, MathStyle.Bold, null);
                return true;
            case "mathit":
                MapFont(command, sink, MathStyle.Italic, null);
                return true;
            case "boldsymbol" or "bm":
                MapFont(command, sink, MathStyle.BoldItalic, null);
                return true;
            case "mathsf":
                MapFont(command, sink, MathStyle.Plain, MathScript.SansSerif);
                return true;
            case "mathtt":
                MapFont(command, sink, MathStyle.Plain, MathScript.Monospace);
                return true;
            case "mathcal" or "mathscr":
                MapFont(command, sink, MathStyle.Plain, MathScript.Script);
                return true;
            case "mathfrak":
                MapFont(command, sink, MathStyle.Plain, MathScript.Fraktur);
                return true;
            case "mathbb":
                MapFont(command, sink, MathStyle.Plain, MathScript.DoubleStruck);
                return true;
            case "text" or "textrm" or "mbox":
                sink.AddRange(MapText((LatexText)command.Arguments[0]!, bold: false, italic: false));
                return true;
            case "textbf":
                sink.AddRange(MapText((LatexText)command.Arguments[0]!, bold: true, italic: false));
                return true;
            case "textit":
                sink.AddRange(MapText((LatexText)command.Arguments[0]!, bold: false, italic: true));
                return true;
            case ">":
                sink.AddText(" ");
                return true;
            case "!":
                _owner.Warn(command, "the negative thin space \\! has no counterpart and was dropped");
                return true;
            case " ":
                sink.AddText(" ");
                return true;
            case "qquad":
                sink.AddText("  ");
                return true;
            case "textcolor":
                MapTextColor(command, sink);
                return true;
            case "color":
                // A switch colours the items after it, which only the structure mapper can see; this is one that stands where it has none.
                ParseColor(command);
                _owner.Warn(command, "the colour switch \\color has nothing after it in its group to colour and was dropped");
                return true;
            default:
                return false;
        }
    }

    /// <summary>Maps a <c>\color</c> switch and everything after it in its group.</summary>
    /// <param name="items">The items of the group.</param>
    /// <param name="index">The index of the switch.</param>
    /// <param name="end">The index after the last item that is available.</param>
    /// <param name="command">The <c>\color</c> command, <c>items[index]</c>.</param>
    /// <param name="sink">The sequence under construction.</param>
    /// <returns>The index of the first item that was not used, which is <paramref name="end"/>.</returns>
    /// <exception cref="MathParseException">The colour is not known (PSA1901) or uses a model that is not supported (PSA1902), or the equation nests too deep (PSA1906).</exception>
    internal int MapColorSwitch(IReadOnlyList<LatexSyntax> items, int index, int end, LatexCommand command, LatexStructureMapper.NodeSink sink)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(sink);

        // The next switch of the group ends the colour of this one. Each stretch is mapped and coloured once, not again for every switch before it. A
        // switch still counts as a level of the rest of its group, so a chain of them stays bounded by the nesting limit.
        ColorSpec color = ParseColor(command);
        index++;
        int levels = 0;
        while (true)
        {
            if (index < end)
            {
                _owner.Enter(items[index]);
                levels++;
            }

            LatexCommand? next = null;
            var stretch = new LatexStructureMapper.NodeSink();
            while (index < end)
            {
                next = items[index] as LatexCommand;
                if (next is { Kind: LatexCommandKind.Command, Name: "color" })
                {
                    break;
                }

                next = null;
                index = _owner.MapTerm(items, index, end, stretch);
            }

            List<MathNode> nodes = stretch.Finish();
            ApplyColor(nodes, color);
            AddAll(nodes, sink);
            if (next is null)
            {
                for (; levels > 0; levels--)
                {
                    _owner.Leave();
                }

                return end;
            }

            color = ParseColor(next);
            index++;
        }
    }

    /// <summary>Maps the text argument of a text command to normal-text runs, with the math inside <c>$…$</c> mapped as math.</summary>
    /// <param name="text">The argument.</param>
    /// <returns>The nodes of the text.</returns>
    /// <exception cref="MathParseException">The text holds a character that math text cannot hold (PSA1901), or nests too deep (PSA1906).</exception>
    internal List<MathNode> MapText(LatexText text)
    {
        return MapText(text, bold: false, italic: false);
    }

    // ------------------------------------------------------------------ fonts

    private void MapFont(LatexCommand command, LatexStructureMapper.NodeSink sink, MathStyle style, MathScript? script)
    {
        List<MathNode> content = _owner.MapGroup(LatexStructureMapper.ArgumentGroup(command, 0));
        foreach (MathRun run in RunsOf(content))
        {
            // The innermost font command has set its runs already; a normal-text run keeps the font of the text around the equation.
            if (run.DeclaredProperties is { Style: null, Script: null } declared && declared.NormalText != true)
            {
                run.Properties.Style = style;
                if (script is not null)
                {
                    run.Properties.Script = script;
                }
            }
        }

        sink.AddRange(content);
    }

    // ------------------------------------------------------------------ text

    private List<MathNode> MapText(LatexText text, bool bold, bool italic)
    {
        var sink = new LatexStructureMapper.NodeSink();
        var writer = new RunTextWriter(sink);
        AppendText(text, bold, italic, writer);
        writer.Flush();
        return sink.Finish();
    }

    private void AppendText(LatexText text, bool bold, bool italic, RunTextWriter writer)
    {
        foreach (LatexSyntax part in text.Parts)
        {
            switch (part)
            {
                case LatexTextSpan span:
                    if (span.Text.Length > 0)
                    {
                        _owner.CheckRunText(span, span.Text);
                        writer.Append(span.Text, StyleOf(bold, italic));
                    }

                    break;
                case LatexGroup math:
                    writer.Flush();
                    writer.Sink.AddRange(_owner.MapGroup(math));
                    break;
                case LatexCommand { Kind: LatexCommandKind.Command } nested when nested.Arguments is [LatexText argument]:
                    switch (nested.Name)
                    {
                        case "textbf":
                            AppendText(argument, bold: true, italic, writer);
                            break;
                        case "textit":
                            AppendText(argument, bold, italic: true, writer);
                            break;
                        default:
                            AppendText(argument, bold, italic, writer);
                            break;
                    }

                    break;
                default:
                    _owner.Fail(LatexErrorCodes.Unsupported, part, null, "the construct is not supported inside text");
                    break;
            }
        }
    }

    private static MathStyle? StyleOf(bool bold, bool italic)
    {
        if (bold)
        {
            return italic ? MathStyle.BoldItalic : MathStyle.Bold;
        }

        return italic ? MathStyle.Italic : null;
    }

    // Gathers neighbouring text of the same style into one normal-text run.
    private sealed class RunTextWriter
    {
        private readonly StringBuilder _text = new();
        private MathStyle? _style;

        internal RunTextWriter(LatexStructureMapper.NodeSink sink)
        {
            Sink = sink;
        }

        internal LatexStructureMapper.NodeSink Sink { get; }

        internal void Append(string text, MathStyle? style)
        {
            if (_text.Length > 0 && _style != style)
            {
                Flush();
            }

            _style = style;
            _text.Append(text);
        }

        internal void Flush()
        {
            if (_text.Length == 0)
            {
                return;
            }

            MathRun run = MathBuilder.Normal(_text.ToString());
            if (_style is { } style)
            {
                // A file has no m:sty beside m:nor (section 6.3), so that bold and italic are formatting of the characters.
                RunProperties drawing = run.GetOrCreateDrawingProperties();
                drawing.Bold = style is MathStyle.Bold or MathStyle.BoldItalic ? true : null;
                drawing.Italic = style is MathStyle.Italic or MathStyle.BoldItalic ? true : null;
            }

            Sink.Add(run);
            _text.Clear();
        }
    }

    // ------------------------------------------------------------------ colour

    private void MapTextColor(LatexCommand command, LatexStructureMapper.NodeSink sink)
    {
        ColorSpec color = ParseColor(command);
        List<MathNode> content = _owner.MapGroup(LatexStructureMapper.ArgumentGroup(command, 2));
        ApplyColor(content, color);
        AddAll(content, sink);
    }

    // The runs keep their identity: a run with a fill is not merged with plain text around it.
    private static void AddAll(List<MathNode> nodes, LatexStructureMapper.NodeSink sink)
    {
        foreach (MathNode node in nodes)
        {
            sink.Add(node);
        }
    }

    // Colours the runs inside that no inner colour command has coloured, which is the innermost colour of LaTeX.
    private void ApplyColor(List<MathNode> nodes, ColorSpec color)
    {
        _coloured ??= new HashSet<MathNode>(ReferenceEqualityComparer.Instance);
        foreach (MathRun run in RunsOf(nodes, _coloured))
        {
            if (!HasFill(run))
            {
                run.GetOrCreateDrawingProperties().Fill = Fill.Solid(color);
            }
        }

        _coloured.UnionWith(nodes);
    }

    // \color{red}, \color[HTML]{FF0000}, \textcolor{red}{x}: the optional model and the colour are the first two arguments.
    private ColorSpec ParseColor(LatexCommand command)
    {
        var model = command.Arguments[0] as LatexRaw;
        var colour = (LatexRaw)command.Arguments[1]!;
        string value = colour.Value.Trim();
        LatexSyntax at = value.Length == 0 ? command : colour;
        if (model is null)
        {
            if (s_colourNames.TryGetValue(value, out PresetColor preset))
            {
                return ColorSpec.FromSrgb(PresetColors.GetRgb(preset));
            }

            _owner.Fail(LatexErrorCodes.Syntax, at, "a CSS colour name such as red, or [HTML]{RRGGBB}", "the colour is not a known CSS colour name");
            throw new UnreachableException();
        }

        string modelName = model.Value.Trim();
        if (!string.Equals(modelName, "HTML", StringComparison.Ordinal))
        {
            _owner.Fail(LatexErrorCodes.Unsupported, model, "the colour model HTML", "the colour model is not supported; use a CSS colour name or [HTML]{RRGGBB}");
            throw new UnreachableException();
        }

        if (!IsSixHexDigits(value))
        {
            _owner.Fail(LatexErrorCodes.Syntax, at, "six hexadecimal digits, RRGGBB", "the colour is not six hexadecimal digits");
            throw new UnreachableException();
        }

        return ColorSpec.FromHex(value);
    }

    private static bool IsSixHexDigits(string value)
    {
        if (value.Length != 6)
        {
            return false;
        }

        foreach (char c in value)
        {
            if (!char.IsAsciiHexDigit(c))
            {
                return false;
            }
        }

        return true;
    }

    // The tokens of the schema colours are the CSS colour names in camel case (aliceBlue); LaTeX users write them in any case.
    private static FrozenDictionary<string, PresetColor> BuildColourNames()
    {
        var names = new Dictionary<string, PresetColor>(StringComparer.OrdinalIgnoreCase);
        foreach (PresetColor preset in Enum.GetValues<PresetColor>())
        {
            if (preset != PresetColor.Unknown)
            {
                names.Add(PresetColors.GetToken(preset), preset);
            }
        }

        return names.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    // ------------------------------------------------------------------ helpers

    // Every run in the nodes and in the arguments of their structures, depth first and in document order. The tree is at most
    // MathMaxNestingDepth deep, and a stack keeps the walk from recursing.
    private static List<MathRun> RunsOf(List<MathNode> nodes, HashSet<MathNode>? except = null)
    {
        var runs = new List<MathRun>();
        var pending = new Stack<MathNode>();
        var arguments = new List<MathArgument>();
        for (int i = nodes.Count - 1; i >= 0; i--)
        {
            pending.Push(nodes[i]);
        }

        while (pending.Count > 0)
        {
            MathNode node = pending.Pop();
            if (except?.Contains(node) == true)
            {
                continue;
            }

            if (node is MathRun run)
            {
                runs.Add(run);
                continue;
            }

            arguments.Clear();
            node.CollectArguments(arguments);
            for (int a = arguments.Count - 1; a >= 0; a--)
            {
                IReadOnlyList<MathNode> children = arguments[a].Nodes;
                for (int c = children.Count - 1; c >= 0; c--)
                {
                    pending.Push(children[c]);
                }
            }
        }

        return runs;
    }
}

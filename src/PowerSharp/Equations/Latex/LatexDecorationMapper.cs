// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace PowerSharp.Equations;

/// <summary>
/// Maps the delimiters, accents, bars, braces, stacked limits, extensible arrows, boxes, cancels and phantoms of the LaTeX syntax tree to math
/// nodes (spec 19 section 6.3; T19.06.03, FR-MTH-110, FR-MTH-114). It works for <see cref="LatexStructureMapper"/>, which hands it every
/// construct it does not map itself and takes its nodes back into the sequence under construction.
/// </summary>
/// <remarks>
/// <para>
/// <c>\left … \middle … \right</c> becomes one growing delimiter with one argument for each part. The begin and end characters are declared as
/// <see cref="MathBuilder.Delimited"/> declares them; the separator is declared when it is not U+007C, the default, and when the input has
/// several <c>\middle</c> delimiters that differ, the first one counts and a warning reports the others, because a delimiter holds one
/// separator. A delimiter must be one of the characters the delimiter table accepts (<see cref="DelimiterForms"/>) or <c>.</c>, which means no
/// delimiter and is the empty character of the model. The sizes <c>\big</c>, <c>\Big</c>, <c>\bigg</c> and <c>\Bigg</c>, each with the suffixes
/// <c>l</c>, <c>r</c> and <c>m</c>, are dropped with a warning and keep the plain delimiter character.
/// </para>
/// <para>
/// An accent command makes an accent with the combining character of the accent table (<see cref="AccentForms"/>). The over and under braces,
/// brackets and parentheses make a grouping character around the content; with scripts, the script on the side of the character becomes the
/// limit next to it (<c>\overbrace{a}^{t}</c> is a limit above the grouped base, as in LaTeX) and the script on the other side a limit on the
/// far side of the base. An extensible arrow is a grouping character, the arrow above the lower text, under a limit with the upper text; an
/// empty upper text leaves out the limit. A cancel is a border box that hides every side and strikes the diagonal or both. A smash with the
/// optional argument <c>[t]</c> or <c>[b]</c> removes only the ascent or only the descent, as in LaTeX.
/// </para>
/// </remarks>
internal sealed class LatexDecorationMapper
{
    private const string TopBrace = "⏞";
    private const string BottomBrace = "⏟";
    private const string TopBracket = "⎴";
    private const string BottomBracket = "⎵";
    private const string TopParenthesis = "⏜";
    private const string BottomParenthesis = "⏝";
    private const string RightArrow = "→";
    private const string LeftArrow = "←";

    private readonly LatexStructureMapper _owner;

    /// <summary>Initializes the mapper of one structure mapper.</summary>
    /// <param name="owner">The structure mapper that hands over the constructs and takes the nodes.</param>
    internal LatexDecorationMapper(LatexStructureMapper owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        _owner = owner;
    }

    /// <summary>Finds out whether a command is one of the braces that take their limit from the scripts written after them.</summary>
    /// <param name="command">The command.</param>
    /// <returns><see langword="true"/> for <c>\overbrace</c>, <c>\underbrace</c>, <c>\overbracket</c>, <c>\underbracket</c>, <c>\overparen</c> and <c>\underparen</c>.</returns>
    internal static bool IsBraceCommand(LatexCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        return command.Kind == LatexCommandKind.Command && TryGetBrace(command.Name, out _, out _);
    }

    /// <summary>Maps a delimited group, <c>\left … \right</c>.</summary>
    /// <param name="delimited">The group.</param>
    /// <returns>The delimiter node.</returns>
    /// <exception cref="MathParseException">A delimiter is not one that the delimiter table accepts (PSA1901), or the node nests too deep (PSA1906).</exception>
    internal MathDelimiter MapDelimited(LatexDelimited delimited)
    {
        ArgumentNullException.ThrowIfNull(delimited);
        string open = DelimiterCharacter(delimited.Open);
        string? separator = null;
        for (int i = 0; i < delimited.Middles.Count; i++)
        {
            string middle = DelimiterCharacter(delimited.Middles[i]);
            if (separator is null)
            {
                separator = middle;
            }
            else if (!string.Equals(separator, middle, StringComparison.Ordinal))
            {
                _owner.Warn(delimited.Middles[i], "a delimiter holds one separator, so this \\middle delimiter was mapped to the first one");
            }
        }

        string close = DelimiterCharacter(delimited.Close);
        var parts = new MathSpec[delimited.Parts.Count];
        for (int i = 0; i < parts.Length; i++)
        {
            parts[i] = LatexStructureMapper.Spec(_owner.MapGroup(delimited.Parts[i]));
        }

        MathDelimiter node = _owner.Build(delimited, () => MathBuilder.Delimited(open, close, parts));
        if (separator is not null && !string.Equals(separator, MathDelimiter.DefaultSeparatorCharacter, StringComparison.Ordinal))
        {
            node.SeparatorCharacter = separator;
        }

        return node;
    }

    /// <summary>Maps one of the over and under braces, brackets and parentheses, with the scripts written after it when there are any.</summary>
    /// <param name="command">The brace command (<see cref="IsBraceCommand"/>).</param>
    /// <param name="scripts">The scripts that follow the command, or <see langword="null"/>.</param>
    /// <returns>The grouping character, inside the limits that the scripts make.</returns>
    /// <exception cref="MathParseException">The node nests too deep (PSA1906).</exception>
    internal MathNode MapBrace(LatexCommand command, LatexScripts? scripts)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!TryGetBrace(command.Name, out string character, out bool above))
        {
            throw new ArgumentException("The command is not a brace command.", nameof(command));
        }

        List<MathNode> content = _owner.MapGroup(LatexStructureMapper.ArgumentGroup(command, 0));
        MathGroupCharacter group = above
            ? _owner.Build(command, () => MathBuilder.GroupAbove(LatexStructureMapper.Spec(content), character))
            : _owner.Build(command, () => MathBuilder.GroupBelow(LatexStructureMapper.Spec(content), character));
        if (scripts is null)
        {
            return group;
        }

        if (scripts.Limits != LatexLimitsModifier.None)
        {
            _owner.Warn(scripts, "a limits modifier only applies to a large operator and was dropped");
        }

        List<MathNode>? lower = scripts.Subscript is null ? null : _owner.MapGroup(scripts.Subscript);
        List<MathNode>? upper = _owner.SuperscriptOf(scripts);

        // The limit on the side of the character comes first, so that it stands next to the character; the other one stands on the far side.
        MathNode result = group;
        if (above)
        {
            result = upper is null ? result : Limit(scripts, result, upper, above: true);
            result = lower is null ? result : Limit(scripts, result, lower, above: false);
        }
        else
        {
            result = lower is null ? result : Limit(scripts, result, lower, above: false);
            result = upper is null ? result : Limit(scripts, result, upper, above: true);
        }

        return result;
    }

    /// <summary>Maps a command of the decoration family and adds its node to the sequence under construction.</summary>
    /// <param name="command">The command, as it is in the command table.</param>
    /// <param name="sink">The sequence under construction.</param>
    /// <returns><see langword="true"/> when the command belongs to this mapper and was mapped; <see langword="false"/> when it is another mapper's.</returns>
    /// <exception cref="MathParseException">A delimiter after a size command is not one that the delimiter table accepts (PSA1901), the construct is not supported (PSA1902), or it nests too deep (PSA1906).</exception>
    internal bool TryMapCommand(LatexCommand command, LatexStructureMapper.NodeSink sink)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(sink);
        string name = command.Name;
        if (AccentForms.TryGetByCommand(name, out AccentForm accent) && accent.Position == AccentPosition.Over)
        {
            string character = char.ConvertFromUtf32(accent.Combining);
            List<MathNode> content = Content(command, 0);
            sink.Add(_owner.Build(command, () => MathBuilder.Accent(LatexStructureMapper.Spec(content), character)));
            return true;
        }

        if (TryGetBrace(name, out _, out _))
        {
            sink.Add(MapBrace(command, null));
            return true;
        }

        if (IsDelimiterSize(name))
        {
            DropSize(command, sink);
            return true;
        }

        switch (name)
        {
            case "overline":
                List<MathNode> overlined = Content(command, 0);
                sink.Add(_owner.Build(command, () => MathBuilder.Overbar(LatexStructureMapper.Spec(overlined))));
                return true;
            case "underline":
                List<MathNode> underlined = Content(command, 0);
                sink.Add(_owner.Build(command, () => MathBuilder.Underbar(LatexStructureMapper.Spec(underlined))));
                return true;
            case "overset" or "stackrel":
                sink.Add(Stacked(command, above: true));
                return true;
            case "underset":
                sink.Add(Stacked(command, above: false));
                return true;
            case "xrightarrow":
                sink.Add(ExtensibleArrow(command, RightArrow));
                return true;
            case "xleftarrow":
                sink.Add(ExtensibleArrow(command, LeftArrow));
                return true;
            case "boxed":
                List<MathNode> boxed = Content(command, 0);
                sink.Add(_owner.Build(command, () => MathBuilder.Boxed(LatexStructureMapper.Spec(boxed))));
                return true;
            case "fbox":
                List<MathNode> text = MapText((LatexText)command.Arguments[0]!);
                sink.Add(_owner.Build(command, () => MathBuilder.Boxed(LatexStructureMapper.Spec(text))));
                return true;
            case "cancel":
                sink.Add(Cancel(command, bottomLeftToTopRight: true, topLeftToBottomRight: false));
                return true;
            case "bcancel":
                sink.Add(Cancel(command, bottomLeftToTopRight: false, topLeftToBottomRight: true));
                return true;
            case "xcancel":
                sink.Add(Cancel(command, bottomLeftToTopRight: true, topLeftToBottomRight: true));
                return true;
            case "phantom":
                sink.Add(Phantom(command, 0, zeroWidth: false, zeroAscent: false, zeroDescent: false, show: false));
                return true;
            case "hphantom":
                sink.Add(Phantom(command, 0, zeroWidth: false, zeroAscent: true, zeroDescent: true, show: false));
                return true;
            case "vphantom":
                sink.Add(Phantom(command, 0, zeroWidth: true, zeroAscent: false, zeroDescent: false, show: false));
                return true;
            case "smash":
                sink.Add(Smash(command));
                return true;
            default:
                return false;
        }
    }

    // ------------------------------------------------------------------ delimiters

    // The character of a delimiter token of \left, \middle, \right or a size command: "" for ".", otherwise a character of the delimiter table.
    private string DelimiterCharacter(LatexSyntax delimiter)
    {
        int codePoint = delimiter switch
        {
            LatexCharacter character => character.CodePoint,
            LatexCommand { Kind: LatexCommandKind.Symbol } symbol => symbol.CodePoint,
            _ => -1,
        };
        if (codePoint == '.' && delimiter is LatexCharacter)
        {
            return string.Empty;
        }

        if (codePoint >= 0 && DelimiterForms.TryGet(codePoint, out _))
        {
            return char.ConvertFromUtf32(codePoint);
        }

        _owner.Fail(LatexErrorCodes.Syntax, delimiter, "a delimiter such as '(', '[', '|', \\{, \\langle or '.' for none", "the token is not a delimiter");
        throw new UnreachableException();
    }

    // \bigl( and the other sizes: the size is dropped, the delimiter stays as plain text.
    private void DropSize(LatexCommand command, LatexStructureMapper.NodeSink sink)
    {
        string delimiter = DelimiterCharacter(command.Arguments[0]!);
        _owner.Warn(command, "the delimiter size \\" + command.Name + " has no counterpart and was dropped; the delimiter stays at its plain size");
        sink.AddText(delimiter);
    }

    // big, Big, bigg and Bigg, each with an optional l, r or m.
    private static bool IsDelimiterSize(string name)
    {
        ReadOnlySpan<char> baseName = name;
        if (baseName.Length > 3 && (baseName[^1] is 'l' or 'r' or 'm') && IsSizeBase(baseName[..^1]))
        {
            return true;
        }

        return IsSizeBase(baseName);
    }

    private static bool IsSizeBase(ReadOnlySpan<char> name)
    {
        return name.SequenceEqual("big") || name.SequenceEqual("Big") || name.SequenceEqual("bigg") || name.SequenceEqual("Bigg");
    }

    // ------------------------------------------------------------------ braces, stacked limits and arrows

    // The grouping character of a brace command and whether it stands above its content.
    private static bool TryGetBrace(string name, out string character, out bool above)
    {
        (string Character, bool Above)? brace = name switch
        {
            "overbrace" => (TopBrace, true),
            "underbrace" => (BottomBrace, false),
            "overbracket" => (TopBracket, true),
            "underbracket" => (BottomBracket, false),
            "overparen" => (TopParenthesis, true),
            "underparen" => (BottomParenthesis, false),
            _ => null,
        };
        character = brace?.Character ?? string.Empty;
        above = brace?.Above ?? false;
        return brace is not null;
    }

    // \overset{t}{a}, \stackrel{t}{a} and \underset{t}{a}: the base is the second argument, the limit the first.
    private MathNode Stacked(LatexCommand command, bool above)
    {
        List<MathNode> limit = Content(command, 0);
        List<MathNode> content = Content(command, 1);
        return above
            ? _owner.Build(command, () => MathBuilder.Above(LatexStructureMapper.Spec(content), LatexStructureMapper.Spec(limit)))
            : _owner.Build(command, () => MathBuilder.Below(LatexStructureMapper.Spec(content), LatexStructureMapper.Spec(limit)));
    }

    // \xrightarrow[b]{t}: the arrow is a grouping character above b; t is a limit above it, left out when it is empty.
    private MathNode ExtensibleArrow(LatexCommand command, string arrow)
    {
        List<MathNode> below = command.Arguments[0] is LatexGroup group ? _owner.MapGroup(group) : [];
        List<MathNode> upperText = Content(command, 1);
        MathGroupCharacter arrowGroup = _owner.Build(command, () => MathBuilder.GroupAbove(LatexStructureMapper.Spec(below), arrow));
        return upperText.Count == 0 ? arrowGroup : Limit(command, arrowGroup, upperText, above: true);
    }

    private MathNode Limit(LatexSyntax at, MathNode content, List<MathNode> limit, bool above)
    {
        return above
            ? _owner.Build(at, () => MathBuilder.Above(MathSpec.FromNode(content), LatexStructureMapper.Spec(limit)))
            : _owner.Build(at, () => MathBuilder.Below(MathSpec.FromNode(content), LatexStructureMapper.Spec(limit)));
    }

    // ------------------------------------------------------------------ boxes, cancels and phantoms

    // \cancel strikes from the bottom left to the top right, \bcancel from the top left to the bottom right, \xcancel both; no side is drawn.
    private MathBorderBox Cancel(LatexCommand command, bool bottomLeftToTopRight, bool topLeftToBottomRight)
    {
        List<MathNode> content = Content(command, 0);
        MathBorderBox box = _owner.Build(command, () => MathBuilder.Boxed(LatexStructureMapper.Spec(content)));
        box.HideTop = true;
        box.HideBottom = true;
        box.HideLeft = true;
        box.HideRight = true;
        if (bottomLeftToTopRight)
        {
            box.StrikeBottomLeftToTopRight = true;
        }

        if (topLeftToBottomRight)
        {
            box.StrikeTopLeftToBottomRight = true;
        }

        return box;
    }

    private MathPhantom Phantom(LatexCommand command, int argument, bool zeroWidth, bool zeroAscent, bool zeroDescent, bool show)
    {
        List<MathNode> content = Content(command, argument);
        MathPhantom phantom = _owner.Build(command, () => MathBuilder.Phantom(LatexStructureMapper.Spec(content), show));
        if (zeroWidth)
        {
            phantom.ZeroWidth = true;
        }

        if (zeroAscent)
        {
            phantom.ZeroAscent = true;
        }

        if (zeroDescent)
        {
            phantom.ZeroDescent = true;
        }

        return phantom;
    }

    // \smash shows its content without ascent and descent; \smash[t] removes only the ascent and \smash[b] only the descent.
    private MathPhantom Smash(LatexCommand command)
    {
        bool zeroAscent = true;
        bool zeroDescent = true;
        if (command.Arguments[0] is LatexRaw option)
        {
            switch (option.Value.Trim())
            {
                case "t":
                    zeroDescent = false;
                    break;
                case "b":
                    zeroAscent = false;
                    break;
                case "tb" or "bt" or "":
                    break;
                default:
                    _owner.Fail(LatexErrorCodes.Syntax, option, "'t' or 'b' as the option of \\smash", "the option is not supported");
                    break;
            }
        }

        return Phantom(command, 1, zeroWidth: false, zeroAscent, zeroDescent, show: true);
    }

    // ------------------------------------------------------------------ helpers

    private List<MathNode> Content(LatexCommand command, int argument)
    {
        return _owner.MapGroup(LatexStructureMapper.ArgumentGroup(command, argument));
    }

    // The text argument of \fbox as normal-text runs, with the math inside $…$ mapped as math. A text command inside belongs to the text mapper.
    private List<MathNode> MapText(LatexText text)
    {
        var sink = new LatexStructureMapper.NodeSink();
        foreach (LatexSyntax part in text.Parts)
        {
            switch (part)
            {
                case LatexTextSpan span:
                    if (span.Text.Length > 0)
                    {
                        _owner.CheckRunText(span, span.Text);
                        sink.Add(MathBuilder.Normal(span.Text));
                    }

                    break;
                case LatexGroup group:
                    sink.AddRange(_owner.MapGroup(group));
                    break;
                default:
                    _owner.Fail(LatexErrorCodes.Unsupported, part, null, "a text command inside \\fbox is not supported by the decoration mapper");
                    break;
            }
        }

        return sink.Finish();
    }
}

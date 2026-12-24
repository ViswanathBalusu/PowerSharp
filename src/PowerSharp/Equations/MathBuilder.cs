// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Equations;

/// <summary>
/// Factories that build detached, fully formed math nodes, one for every structure of spec 19 section 3.3 (FR-MTH-090), so that an
/// equation is written as the formula reads.
/// </summary>
/// <remarks>
/// <para>
/// Every method returns a node or a zone that has no owner; insert it into a zone, an argument or a math item. The arguments of a
/// factory are <see cref="MathSpec"/> values, which convert implicitly from strings (one run), nodes and zones, so
/// <c>Fraction("1", Sqrt("2"))</c> needs no further construction. Optional properties are left undeclared (FR-MTH-095): a factory
/// declares only what its name or its arguments say, such as the position of an overbar, the operator of an n-ary structure or the
/// hidden degree of a square root. The defaults of spec 19 section 6.1 apply to the rest.
/// </para>
/// <para>
/// A factory validates everything before it takes anything: an argument that is <see langword="null"/>, a node that already has an
/// owner (<see cref="InvalidOperationException"/>, naming the owner), a node that appears twice, or a result that would nest deeper
/// than <c>MathMaxNestingDepth</c> (FR-MTH-008) throws, and then none of the nodes passed in has moved. An empty content
/// (<c>default(MathSpec)</c>) leaves an argument without nodes.
/// </para>
/// <para>
/// The factories need no presentation and record no change: a node is created detached, and inserting it records one change, as for
/// any other node (FR-MTH-010).
/// </para>
/// </remarks>
public static class MathBuilder
{
    /// <summary>The character of <see cref="MathGroupCharacter"/> when nothing is declared, U+23DF BOTTOM CURLY BRACKET (FR-MTH-028).</summary>
    private const string DefaultGroupCharacter = "\u23DF";

    /// <summary>The character that <see cref="GroupAbove"/> declares by default, U+23DE TOP CURLY BRACKET.</summary>
    private const string TopGroupCharacter = "\u23DE";

    /// <summary>Creates a detached zone holding <paramref name="nodes"/>, in the given order.</summary>
    /// <param name="nodes">The detached nodes; none gives an empty zone.</param>
    /// <returns>The zone.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="nodes"/> or one of its items is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// A node has an owner (the message names it), appears twice, or would nest the equation deeper than <c>MathMaxNestingDepth</c>. No node moves.
    /// </exception>
    public static MathZone Zone(params MathNode[] nodes)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        var zone = new MathZone();
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        foreach (MathNode node in nodes)
        {
            CheckNode(zone, node, seen, nameof(nodes));
        }

        foreach (MathNode node in nodes)
        {
            zone.Add(node);
        }

        return zone;
    }

    /// <summary>Creates detached display math holding <paramref name="zones"/>, in the given order.</summary>
    /// <param name="zones">The detached zones, one for each line; none gives a paragraph with one empty zone (FR-MTH-002).</param>
    /// <returns>The paragraph, which declares no justification.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="zones"/> or one of its items is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A zone has an owner (the message names it) or appears twice. No zone moves.</exception>
    public static MathParagraph Display(params MathZone[] zones)
    {
        ArgumentNullException.ThrowIfNull(zones);
        var paragraph = new MathParagraph();
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        foreach (MathZone zone in zones)
        {
            ArgumentNullException.ThrowIfNull(zone, nameof(zones));
            zone.ThrowIfCannotAttachTo(paragraph);
            if (!seen.Add(zone))
            {
                throw Twice(zone);
            }
        }

        foreach (MathZone zone in zones)
        {
            paragraph.AddZone(zone);
        }

        // The paragraph's own empty zone leaves, now that it holds the caller's zones.
        if (zones.Length > 0)
        {
            paragraph.RemoveZoneAt(0);
        }

        return paragraph;
    }

    /// <summary>Creates a math run that declares only the math font of FR-MTH-054, and the style and alphabet when they are given.</summary>
    /// <param name="text">The run text; it may be empty.</param>
    /// <param name="style">The style (<c>m:sty</c>), or <see langword="null"/> to declare none and leave it to the content.</param>
    /// <param name="script">The alphabet (<c>m:scr</c>), or <see langword="null"/> to declare none (roman).</param>
    /// <returns>The run.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> is not valid math run text, or <paramref name="style"/> or <paramref name="script"/> is <c>Unknown</c>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="style"/> or <paramref name="script"/> is not a member of its enumeration.</exception>
    public static MathRun Text(string text, MathStyle? style = null, MathScript? script = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        var run = new MathRun(text);
        if (style is not null)
        {
            run.Properties.Style = style;
        }

        if (script is not null)
        {
            run.Properties.Script = script;
        }

        return run;
    }

    /// <summary>Creates a run of normal text (<c>m:nor</c>): text in the font of the surrounding text, without math styling.</summary>
    /// <param name="text">The run text; it may be empty.</param>
    /// <returns>The run.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> is not valid math run text.</exception>
    public static MathRun Normal(string text)
    {
        MathRun run = Text(text);
        run.Properties.NormalText = true;
        return run;
    }

    /// <summary>Creates a fraction.</summary>
    /// <param name="numerator">The numerator.</param>
    /// <param name="denominator">The denominator.</param>
    /// <param name="kind">
    /// The kind. The default, a bar, is left undeclared because it is what an undeclared kind means; another kind is declared.
    /// </param>
    /// <returns>The fraction.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a member of <see cref="MathFractionKind"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="kind"/> is <see cref="MathFractionKind.Unknown"/>.</exception>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathFraction Fraction(MathSpec numerator, MathSpec denominator, MathFractionKind kind = MathFractionKind.Bar)
    {
        var fraction = new MathFraction();
        if (kind != MathFractionKind.Bar)
        {
            fraction.Kind = kind;
        }

        Fill(new Slot(fraction.Numerator, numerator, nameof(numerator)), new Slot(fraction.Denominator, denominator, nameof(denominator)));
        return fraction;
    }

    /// <summary>Creates a square root: a radical that declares its degree hidden (SR-MTH-034).</summary>
    /// <param name="radicand">The content under the radical sign.</param>
    /// <returns>The radical.</returns>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathRadical Sqrt(MathSpec radicand)
    {
        var radical = new MathRadical { HideDegree = true };
        Fill(new Slot(radical.Base, radicand, nameof(radicand)));
        return radical;
    }

    /// <summary>Creates a radical with a degree, such as a cube root.</summary>
    /// <param name="degree">The degree.</param>
    /// <param name="radicand">The content under the radical sign.</param>
    /// <returns>The radical, which shows its degree.</returns>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathRadical Root(MathSpec degree, MathSpec radicand)
    {
        var radical = new MathRadical();
        Fill(new Slot(radical.Degree, degree, nameof(degree)), new Slot(radical.Base, radicand, nameof(radicand)));
        return radical;
    }

    /// <summary>Creates a base with a subscript.</summary>
    /// <param name="base">The base.</param>
    /// <param name="subscript">The subscript.</param>
    /// <returns>The structure.</returns>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathSubscript Sub(MathSpec @base, MathSpec subscript)
    {
        var scripts = new MathSubscript();
        Fill(new Slot(scripts.Base, @base, nameof(@base)), new Slot(scripts.Subscript, subscript, nameof(subscript)));
        return scripts;
    }

    /// <summary>Creates a base with a superscript.</summary>
    /// <param name="base">The base.</param>
    /// <param name="superscript">The superscript.</param>
    /// <returns>The structure.</returns>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathSuperscript Sup(MathSpec @base, MathSpec superscript)
    {
        var scripts = new MathSuperscript();
        Fill(new Slot(scripts.Base, @base, nameof(@base)), new Slot(scripts.Superscript, superscript, nameof(superscript)));
        return scripts;
    }

    /// <summary>Creates a base with a subscript and a superscript to its right.</summary>
    /// <param name="base">The base.</param>
    /// <param name="subscript">The subscript.</param>
    /// <param name="superscript">The superscript.</param>
    /// <returns>The structure.</returns>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathSubSuperscript SubSup(MathSpec @base, MathSpec subscript, MathSpec superscript)
    {
        var scripts = new MathSubSuperscript();
        Fill(
            new Slot(scripts.Base, @base, nameof(@base)),
            new Slot(scripts.Subscript, subscript, nameof(subscript)),
            new Slot(scripts.Superscript, superscript, nameof(superscript)));
        return scripts;
    }

    /// <summary>Creates a base with a subscript and a superscript to its left.</summary>
    /// <param name="base">The base.</param>
    /// <param name="subscript">The subscript.</param>
    /// <param name="superscript">The superscript.</param>
    /// <returns>The structure.</returns>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathPreSubSuperscript PreSubSup(MathSpec @base, MathSpec subscript, MathSpec superscript)
    {
        var scripts = new MathPreSubSuperscript();
        Fill(
            new Slot(scripts.Base, @base, nameof(@base)),
            new Slot(scripts.Subscript, subscript, nameof(subscript)),
            new Slot(scripts.Superscript, superscript, nameof(superscript)));
        return scripts;
    }

#pragma warning disable RS0026 // The overloads of Nary and of Integral differ in the type of the first argument and take the limit location as an optional last parameter by spec 19 section 3.4.
    /// <summary>Creates an n-ary structure: an operator with limits and a body, such as a sum or a product.</summary>
    /// <param name="op">The operator character: one Unicode code point, declared as given; the empty string declares an operator without a glyph. The operators of <see cref="MathNaryOperator"/> have their own overload.</param>
    /// <param name="lower">The lower limit, or <see langword="null"/> for none, which declares the lower limit hidden.</param>
    /// <param name="upper">The upper limit, or <see langword="null"/> for none, which declares the upper limit hidden.</param>
    /// <param name="body">The operand.</param>
    /// <param name="limits">Where the limits stand, or <see langword="null"/> to declare nothing and leave it to the operator (spec 19 section 6.1).</param>
    /// <returns>The structure.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="op"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="op"/> has more than one code point or is not XML text, or <paramref name="limits"/> is <c>Unknown</c>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="limits"/> is not a member of <see cref="MathLimitLocation"/>.</exception>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathNary Nary(string op, MathSpec? lower, MathSpec? upper, MathSpec body, MathLimitLocation? limits = null)
    {
        ArgumentNullException.ThrowIfNull(op);
        var nary = new MathNary { Operator = op };
        if (limits is not null)
        {
            nary.LimitLocation = limits;
        }

        if (lower is null)
        {
            nary.HideSubscript = true;
        }

        if (upper is null)
        {
            nary.HideSuperscript = true;
        }

        Fill(
            new Slot(nary.Subscript, lower.GetValueOrDefault(), nameof(lower)),
            new Slot(nary.Superscript, upper.GetValueOrDefault(), nameof(upper)),
            new Slot(nary.Base, body, nameof(body)));
        return nary;
    }

    /// <summary>Creates an n-ary structure with an operator of the catalogue, such as a sum or a product.</summary>
    /// <param name="op">The operator; its character is declared (FR-MTH-093).</param>
    /// <param name="lower">The lower limit, or <see langword="null"/> for none, which declares the lower limit hidden.</param>
    /// <param name="upper">The upper limit, or <see langword="null"/> for none, which declares the upper limit hidden.</param>
    /// <param name="body">The operand.</param>
    /// <param name="limits">Where the limits stand, or <see langword="null"/> to declare nothing and leave it to the operator (spec 19 section 6.1).</param>
    /// <returns>The structure.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="op"/> is not a member of <see cref="MathNaryOperator"/>, or <paramref name="limits"/> is not a member of <see cref="MathLimitLocation"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="limits"/> is <c>Unknown</c>.</exception>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathNary Nary(MathNaryOperator op, MathSpec? lower, MathSpec? upper, MathSpec body, MathLimitLocation? limits = null)
    {
        return Nary(op.ToCharacter(), lower, upper, body, limits);
    }
    /// <summary>Creates an integral (U+222B) with limits and a body; the other integral operators are made with <see cref="Integral(MathIntegralKind, MathSpec?, MathSpec?, MathSpec, MathLimitLocation?)"/>.</summary>
    /// <param name="lower">The lower limit, or <see langword="null"/> for none, which declares the lower limit hidden.</param>
    /// <param name="upper">The upper limit, or <see langword="null"/> for none, which declares the upper limit hidden.</param>
    /// <param name="body">The integrand.</param>
    /// <param name="limits">Where the limits stand, or <see langword="null"/> to leave it to the operator, which sets them beside the sign.</param>
    /// <returns>The structure.</returns>
    /// <exception cref="ArgumentException"><paramref name="limits"/> is <c>Unknown</c>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="limits"/> is not a member of <see cref="MathLimitLocation"/>.</exception>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathNary Integral(MathSpec? lower, MathSpec? upper, MathSpec body, MathLimitLocation? limits = null)
    {
        return Nary(MathNary.DefaultOperator, lower, upper, body, limits);
    }

    /// <summary>Creates an integral of the given kind with limits and a body.</summary>
    /// <param name="kind">The kind of integral; its character is declared (FR-MTH-093).</param>
    /// <param name="lower">The lower limit, or <see langword="null"/> for none, which declares the lower limit hidden.</param>
    /// <param name="upper">The upper limit, or <see langword="null"/> for none, which declares the upper limit hidden.</param>
    /// <param name="body">The integrand.</param>
    /// <param name="limits">Where the limits stand, or <see langword="null"/> to leave it to the operator, which sets them beside the sign.</param>
    /// <returns>The structure.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a member of <see cref="MathIntegralKind"/>, or <paramref name="limits"/> is not a member of <see cref="MathLimitLocation"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="limits"/> is <c>Unknown</c>.</exception>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathNary Integral(MathIntegralKind kind, MathSpec? lower, MathSpec? upper, MathSpec body, MathLimitLocation? limits = null)
    {
        return Nary(kind.ToCharacter(), lower, upper, body, limits);
    }
#pragma warning restore RS0026
    /// <summary>Creates delimiters around parts that the separator character divides.</summary>
    /// <param name="open">The opening character: one Unicode code point, declared as given; the empty string for none.</param>
    /// <param name="close">The closing character: one Unicode code point, declared as given; the empty string for none.</param>
    /// <param name="parts">The parts, one argument each; none gives one empty argument. The separator stays undeclared (U+007C).</param>
    /// <returns>The delimiter.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="open"/>, <paramref name="close"/> or <paramref name="parts"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="open"/> or <paramref name="close"/> has more than one code point or is not XML text.</exception>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathDelimiter Delimited(string open, string close, params MathSpec[] parts)
    {
        ArgumentNullException.ThrowIfNull(open);
        ArgumentNullException.ThrowIfNull(close);
        ArgumentNullException.ThrowIfNull(parts);
        var delimiter = new MathDelimiter { BeginCharacter = open, EndCharacter = close };
        var slots = new Slot[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            MathArgument argument = i == 0 ? delimiter.Arguments[0] : delimiter.AddArgument();
            slots[i] = new Slot(argument, parts[i], nameof(parts));
        }

        Fill(slots);
        return delimiter;
    }

    /// <summary>Creates a function applied to an argument, with its name as run text, such as <c>sin x</c>.</summary>
    /// <param name="name">The function name.</param>
    /// <param name="argument">The argument of the function.</param>
    /// <returns>The function.</returns>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathFunction Function(MathSpec name, MathSpec argument)
    {
        var function = new MathFunction();
        Fill(new Slot(function.Name, name, nameof(name)), new Slot(function.Base, argument, nameof(argument)));
        return function;
    }

    /// <summary>
    /// Creates a function applied to an argument with a name of the catalogue, such as <c>sin x</c>. The name is one math run with
    /// the text of the name and no declared style: names in a function name argument render upright (spec 19 section 6.6.3). For a
    /// limit-taking name, give the name its limit with <see cref="Below"/> and pass the result to <see cref="Function(MathSpec, MathSpec)"/>.
    /// </summary>
    /// <param name="name">The function name (FR-MTH-094).</param>
    /// <param name="argument">The argument of the function.</param>
    /// <returns>The function.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="name"/> is not a member of <see cref="MathFunctionName"/>.</exception>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathFunction Function(MathFunctionName name, MathSpec argument)
    {
        return Function(MathSpec.FromText(name.ToText()), argument);
    }
    /// <summary>Creates a base with an accent character above it.</summary>
    /// <param name="base">The base.</param>
    /// <param name="accent">The accent: one Unicode code point (combining or spacing), declared as given.</param>
    /// <returns>The accent.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="accent"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="accent"/> has more than one code point or is not XML text.</exception>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathAccent Accent(MathSpec @base, string accent)
    {
        ArgumentNullException.ThrowIfNull(accent);
        var node = new MathAccent { Character = accent };
        Fill(new Slot(node.Base, @base, nameof(@base)));
        return node;
    }

    /// <summary>Creates a bar over a base; it declares its position as top.</summary>
    /// <param name="base">The base.</param>
    /// <returns>The bar.</returns>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathBar Overbar(MathSpec @base)
    {
        var bar = new MathBar { Position = MathVerticalPosition.Top };
        Fill(new Slot(bar.Base, @base, nameof(@base)));
        return bar;
    }

    /// <summary>Creates a bar under a base; the bottom position is the default and stays undeclared.</summary>
    /// <param name="base">The base.</param>
    /// <returns>The bar.</returns>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathBar Underbar(MathSpec @base)
    {
        var bar = new MathBar();
        Fill(new Slot(bar.Base, @base, nameof(@base)));
        return bar;
    }

    /// <summary>Creates a grouping character below a base, such as an underbrace.</summary>
    /// <param name="base">The base.</param>
    /// <param name="character">
    /// The grouping character: one Unicode code point. The default, U+23DF, is left undeclared because it is what an undeclared
    /// character means; another one is declared. The position, bottom, is the default and stays undeclared.
    /// </param>
    /// <returns>The structure.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="character"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="character"/> has more than one code point or is not XML text.</exception>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathGroupCharacter GroupBelow(MathSpec @base, string character = DefaultGroupCharacter)
    {
        ArgumentNullException.ThrowIfNull(character);
        var group = new MathGroupCharacter();
        if (!string.Equals(character, DefaultGroupCharacter, StringComparison.Ordinal))
        {
            group.Character = character;
        }

        Fill(new Slot(group.Base, @base, nameof(@base)));
        return group;
    }

    /// <summary>Creates a grouping character above a base, such as an overbrace; it declares its position as top.</summary>
    /// <param name="base">The base.</param>
    /// <param name="character">The grouping character: one Unicode code point, declared as given unless it is the default U+23DF.</param>
    /// <returns>The structure.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="character"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="character"/> has more than one code point or is not XML text.</exception>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathGroupCharacter GroupAbove(MathSpec @base, string character = TopGroupCharacter)
    {
        ArgumentNullException.ThrowIfNull(character);
        var group = new MathGroupCharacter { Position = MathVerticalPosition.Top };
        if (!string.Equals(character, DefaultGroupCharacter, StringComparison.Ordinal))
        {
            group.Character = character;
        }

        Fill(new Slot(group.Base, @base, nameof(@base)));
        return group;
    }

    /// <summary>Creates a base with a limit below it, such as <c>lim</c> with its approach.</summary>
    /// <param name="base">The base.</param>
    /// <param name="limit">The limit.</param>
    /// <returns>The structure.</returns>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathLowerLimit Below(MathSpec @base, MathSpec limit)
    {
        var node = new MathLowerLimit();
        Fill(new Slot(node.Base, @base, nameof(@base)), new Slot(node.Limit, limit, nameof(limit)));
        return node;
    }

    /// <summary>Creates a base with a limit above it.</summary>
    /// <param name="base">The base.</param>
    /// <param name="limit">The limit.</param>
    /// <returns>The structure.</returns>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathUpperLimit Above(MathSpec @base, MathSpec limit)
    {
        var node = new MathUpperLimit();
        Fill(new Slot(node.Base, @base, nameof(@base)), new Slot(node.Limit, limit, nameof(limit)));
        return node;
    }

    /// <summary>Creates a matrix; no property is declared and no column declares an alignment.</summary>
    /// <param name="rows">The number of rows, at least 1.</param>
    /// <param name="columns">The number of columns, at least 1.</param>
    /// <param name="cells">
    /// Gives the content of the cell at a zero-based row and column, called once for each cell in row-major order, or
    /// <see langword="null"/> for empty cells.
    /// </param>
    /// <returns>The matrix.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="rows"/> or <paramref name="columns"/> is less than 1, or the matrix would have more than 10,000 cells
    /// (<c>MathMaxMatrixCells</c>); <paramref name="cells"/> is not called.
    /// </exception>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathMatrix Matrix(int rows, int columns, Func<int, int, MathSpec>? cells = null)
    {
        var matrix = new MathMatrix(rows, columns);
        if (cells is null)
        {
            return matrix;
        }

        var slots = new Slot[rows * columns];
        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < columns; column++)
            {
                slots[(row * columns) + column] = new Slot(matrix[row, column], cells(row, column), nameof(cells));
            }
        }

        Fill(slots);
        return matrix;
    }

    /// <summary>Creates equations stacked in rows, one argument for each row.</summary>
    /// <param name="rows">The rows; none gives one empty row (FR-MTH-073). The alignment points are the rows' own.</param>
    /// <returns>The equation array.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="rows"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathEquationArray Equations(params MathSpec[] rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var array = new MathEquationArray();
        var slots = new Slot[rows.Length];
        for (int i = 0; i < rows.Length; i++)
        {
            MathArgument row = i == 0 ? array.Rows[0] : array.InsertRow(i);
            slots[i] = new Slot(row, rows[i], nameof(rows));
        }

        Fill(slots);
        return array;
    }

    /// <summary>Creates a box (<c>m:box</c>) around content: a unit that does not break, with no property declared.</summary>
    /// <param name="content">The content.</param>
    /// <returns>The box.</returns>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathBox Box(MathSpec content)
    {
        var box = new MathBox();
        Fill(new Slot(box.Base, content, nameof(content)));
        return box;
    }

    /// <summary>Creates a border box around content; all four sides show and no strike line is declared.</summary>
    /// <param name="content">The content.</param>
    /// <returns>The border box; set its flags to hide sides or add strike lines.</returns>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathBorderBox Boxed(MathSpec content)
    {
        var box = new MathBorderBox();
        Fill(new Slot(box.Base, content, nameof(content)));
        return box;
    }

    /// <summary>Creates a phantom: content that takes its space and is not drawn, unless <paramref name="show"/> is set.</summary>
    /// <param name="content">The content.</param>
    /// <param name="show">
    /// <see langword="false"/> hides the content, which declares <see cref="MathPhantom.Show"/> as <see langword="false"/>;
    /// <see langword="true"/> leaves it undeclared, because showing is what an undeclared flag means.
    /// </param>
    /// <returns>The phantom.</returns>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathPhantom Phantom(MathSpec content, bool show = false)
    {
        var phantom = new MathPhantom();
        if (!show)
        {
            phantom.Show = false;
        }

        Fill(new Slot(phantom.Base, content, nameof(content)));
        return phantom;
    }

    // Checks every slot, then moves the content of each into its argument. The checks cover everything the insertions check, so no
    // insertion fails halfway and a refused call leaves every input where it was.
    internal static void Fill(params ReadOnlySpan<Slot> slots)
    {
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        int added = 0;
        foreach (Slot slot in slots)
        {
            if (slot.Spec.Node is { } node)
            {
                CheckNode(slot.Target, node, seen, slot.ParameterName);
                if (MathNodeCount.IsCounted(slot.Target))
                {
                    added += MathNodeCount.Of(node);
                    MathNodeCount.ThrowIfTooMany(slot.Target, added);
                }
            }
            else if (slot.Spec.Zone is { } zone)
            {
                zone.ThrowIfCannotAttachTo(slot.Target);
                if (!seen.Add(zone))
                {
                    throw Twice(zone);
                }

                foreach (MathNode member in zone.Nodes)
                {
                    MathNesting.ThrowIfTooDeep(slot.Target, member);
                }

                if (MathNodeCount.IsCounted(slot.Target))
                {
                    added += MathNodeCount.Of(zone);
                    MathNodeCount.ThrowIfTooMany(slot.Target, added);
                }
            }
        }

        foreach (Slot slot in slots)
        {
            if (slot.Spec.Node is { } node)
            {
                AddTo(slot.Target, node);
            }
            else if (slot.Spec.Zone is { } zone)
            {
                var members = new MathNode[zone.Nodes.Count];
                for (int i = 0; i < members.Length; i++)
                {
                    members[i] = zone.Nodes[i];
                }

                zone.Clear();
                foreach (MathNode member in members)
                {
                    AddTo(slot.Target, member);
                }
            }
        }
    }

    private static void CheckNode(ModelNode owner, MathNode? node, HashSet<object> seen, string parameterName)
    {
        ArgumentNullException.ThrowIfNull(node, parameterName);
        node.ThrowIfCannotAttachTo(owner);
        if (!seen.Add(node))
        {
            throw Twice(node);
        }

        MathNesting.ThrowIfTooDeep(owner, node);
    }

    private static InvalidOperationException Twice(ModelNode node)
    {
        return new InvalidOperationException(
            "Cannot use the same " + node.DiagnosticName + " twice in one equation: a node has a single owner. Pass a clone for the second place.");
    }

    private static void AddTo(ModelNode target, MathNode node)
    {
        if (target is MathZone zone)
        {
            zone.Add(node);
        }
        else
        {
            ((MathArgument)target).Add(node);
        }
    }

    // One argument of the structure under construction (or a zone, for the fluent joins) and the content that goes into it.
    internal readonly record struct Slot(ModelNode Target, MathSpec Spec, string ParameterName);
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Equations;

#pragma warning disable RS0026 // The optional parameters follow spec 19 section 3.4; the overloads for a zone mirror those for a node.
/// <summary>
/// Fluent extensions on <see cref="MathNode"/> and <see cref="MathZone"/> that wrap the receiver in a structure of
/// <see cref="MathBuilder"/> (FR-MTH-092), so that a formula is written in the order it reads:
/// <c>Text("x").Sup("2").Over("2")</c> is the fraction of x squared over 2.
/// </summary>
/// <remarks>
/// <para>
/// Every method does what the factory of the same name does with the receiver as the base, the body, the operand or the first
/// argument, and returns the new structure (or, for <c>Then</c>, a zone). The receiver and the other arguments follow the rules of
/// <see cref="MathBuilder"/>: the receiver must be detached (a receiver that has an owner throws <see cref="InvalidOperationException"/>,
/// naming the owner), a node may appear only once, the result must stay within <c>Math.MaxNestingDepth</c> (FR-MTH-008), and a call that
/// throws leaves the receiver and every argument where they were. A zone as the receiver gives the structure all its nodes and is empty
/// afterwards. Optional properties stay undeclared (FR-MTH-095). Extensions on a text are not offered: make a run with
/// <see cref="MathBuilder.Text(string, MathStyle?, MathScript?)"/> first.
/// </para>
/// <para>
/// Use the extensions of a node for one node and the extensions of a zone for several, which <see cref="Then(MathNode, MathSpec)"/>
/// collects: <c>Text("a").Then("+").Then(Sqrt("b")).Over("c")</c>.
/// </para>
/// </remarks>
public static class MathFluent
{
    /// <summary>The character that <c>GroupBelow</c> declares by default, U+23DF BOTTOM CURLY BRACKET (FR-MTH-028).</summary>
    private const string BelowCharacter = "⏟";

    /// <summary>The character that <c>GroupAbove</c> declares by default, U+23DE TOP CURLY BRACKET.</summary>
    private const string AboveCharacter = "⏞";

    // ---- Joining ----

    /// <summary>Joins the receiver and <paramref name="next"/> into one new zone, in that order.</summary>
    /// <param name="node">The first node; it must have no owner.</param>
    /// <param name="next">What follows: a node, the nodes of a zone, a text (one run) or nothing.</param>
    /// <returns>A detached zone that holds the receiver and then the content of <paramref name="next"/>; chain <c>Then</c> to add more.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathZone Then(this MathNode node, MathSpec next)
    {
        MathSpec first = node;
        var zone = new MathZone();
        MathBuilder.Fill(new MathBuilder.Slot(zone, first, nameof(node)), new MathBuilder.Slot(zone, next, nameof(next)));
        return zone;
    }

    /// <summary>Appends <paramref name="next"/> to the end of the receiver.</summary>
    /// <param name="zone">The zone that grows. When it belongs to a document, each node added records one change (FR-MTH-010).</param>
    /// <param name="next">What follows: a node, the nodes of a detached zone, a text (one run) or nothing.</param>
    /// <returns>The receiver itself, so that the calls chain.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="zone"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// A node has an owner (the message names it), appears twice, is the receiver itself, or would nest too deep. No node moves.
    /// </exception>
    public static MathZone Then(this MathZone zone, MathSpec next)
    {
        ArgumentNullException.ThrowIfNull(zone);
        MathBuilder.Fill(new MathBuilder.Slot(zone, next, nameof(next)));
        return zone;
    }

    // ---- Fractions ----

    /// <summary>Divides the receiver by <paramref name="denominator"/>: the receiver is the numerator.</summary>
    /// <param name="node">The numerator.</param>
    /// <param name="denominator">The denominator.</param>
    /// <param name="kind">The kind; a bar is left undeclared, another kind is declared.</param>
    /// <returns>The fraction.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a member of <see cref="MathFractionKind"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="kind"/> is <see cref="MathFractionKind.Unknown"/>.</exception>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathFraction Over(this MathNode node, MathSpec denominator, MathFractionKind kind = MathFractionKind.Bar)
    {
        return MathBuilder.Fraction(node, denominator, kind);
    }

    /// <inheritdoc cref="Over(MathNode, MathSpec, MathFractionKind)"/>
    /// <param name="zone">The numerator: the nodes of the zone.</param>
    /// <param name="denominator">The denominator.</param>
    /// <param name="kind">The kind; a bar is left undeclared, another kind is declared.</param>
    public static MathFraction Over(this MathZone zone, MathSpec denominator, MathFractionKind kind = MathFractionKind.Bar)
    {
        return MathBuilder.Fraction(zone, denominator, kind);
    }

    // ---- Delimiters ----

    /// <summary>Puts the receiver in parentheses, U+0028 and U+0029, both declared.</summary>
    /// <param name="node">The content.</param>
    /// <returns>The delimiter.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), or the result would nest too deep. No node moves.</exception>
    public static MathDelimiter InParentheses(this MathNode node)
    {
        return MathBuilder.Delimited("(", ")", node);
    }

    /// <inheritdoc cref="InParentheses(MathNode)"/>
    /// <param name="zone">The content: the nodes of the zone.</param>
    public static MathDelimiter InParentheses(this MathZone zone)
    {
        return MathBuilder.Delimited("(", ")", zone);
    }

    /// <summary>Puts the receiver between the given characters.</summary>
    /// <param name="node">The content.</param>
    /// <param name="open">The opening character: one Unicode code point, declared as given; the empty string for none.</param>
    /// <param name="close">The closing character: one Unicode code point, declared as given; the empty string for none.</param>
    /// <returns>The delimiter.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/>, <paramref name="open"/> or <paramref name="close"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="open"/> or <paramref name="close"/> has more than one code point or is not XML text.</exception>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), or the result would nest too deep. No node moves.</exception>
    public static MathDelimiter InDelimiters(this MathNode node, string open, string close)
    {
        return MathBuilder.Delimited(open, close, node);
    }

    /// <inheritdoc cref="InDelimiters(MathNode, string, string)"/>
    /// <param name="zone">The content: the nodes of the zone.</param>
    /// <param name="open">The opening character: one Unicode code point, declared as given; the empty string for none.</param>
    /// <param name="close">The closing character: one Unicode code point, declared as given; the empty string for none.</param>
    public static MathDelimiter InDelimiters(this MathZone zone, string open, string close)
    {
        return MathBuilder.Delimited(open, close, zone);
    }

    // ---- Functions ----

    /// <summary>Applies a function of the catalogue to the receiver: the receiver is the argument, such as the <c>x</c> of <c>sin x</c>.</summary>
    /// <param name="node">The argument of the function.</param>
    /// <param name="name">The function name (FR-MTH-094). A limit-taking name is applied without its limit; use the overload with a limit to give it one.</param>
    /// <returns>The function.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="name"/> is not a member of <see cref="MathFunctionName"/>.</exception>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), or the result would nest too deep. No node moves.</exception>
    public static MathFunction AsArgumentOf(this MathNode node, MathFunctionName name)
    {
        return MathBuilder.Function(name, node);
    }

    /// <inheritdoc cref="AsArgumentOf(MathNode, MathFunctionName)"/>
    /// <param name="zone">The argument of the function: the nodes of the zone.</param>
    /// <param name="name">The function name (FR-MTH-094).</param>
    public static MathFunction AsArgumentOf(this MathZone zone, MathFunctionName name)
    {
        return MathBuilder.Function(name, zone);
    }

    /// <summary>Applies a function with any name to the receiver: the receiver is the argument.</summary>
    /// <param name="node">The argument of the function.</param>
    /// <param name="name">The function name: a text (one run) or any structure, such as <c>Below("lim", "x")</c>.</param>
    /// <returns>The function.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathFunction AsArgumentOf(this MathNode node, MathSpec name)
    {
        return MathBuilder.Function(name, node);
    }

    /// <inheritdoc cref="AsArgumentOf(MathNode, MathSpec)"/>
    /// <param name="zone">The argument of the function: the nodes of the zone.</param>
    /// <param name="name">The function name: a text (one run) or any structure.</param>
    public static MathFunction AsArgumentOf(this MathZone zone, MathSpec name)
    {
        return MathBuilder.Function(name, zone);
    }

    /// <summary>
    /// Applies a limit-taking function of the catalogue to the receiver and gives its limit: the base of <c>log</c> as a subscript, or the
    /// approach or condition of <c>lim</c>, <c>min</c>, <c>max</c>, <c>sup</c> and <c>inf</c> below the name (FR-MTH-094).
    /// </summary>
    /// <param name="node">The argument of the function.</param>
    /// <param name="name">A limit-taking name: <see cref="MathFunctionName.Log"/>, <see cref="MathFunctionName.Lim"/>, <see cref="MathFunctionName.Min"/>, <see cref="MathFunctionName.Max"/>, <see cref="MathFunctionName.Sup"/> or <see cref="MathFunctionName.Inf"/>.</param>
    /// <param name="limit">The base or the limit.</param>
    /// <returns>The function; its name is a subscript structure for <c>log</c> and a lower limit for the others.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="name"/> is not a member of <see cref="MathFunctionName"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> takes no limit.</exception>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathFunction AsArgumentOf(this MathNode node, MathFunctionName name, MathSpec limit)
    {
        MathSpec argument = node;
        return LimitTaking(argument, name, limit, nameof(name));
    }

    /// <inheritdoc cref="AsArgumentOf(MathNode, MathFunctionName, MathSpec)"/>
    /// <param name="zone">The argument of the function: the nodes of the zone.</param>
    /// <param name="name">A limit-taking name.</param>
    /// <param name="limit">The base or the limit.</param>
    public static MathFunction AsArgumentOf(this MathZone zone, MathFunctionName name, MathSpec limit)
    {
        MathSpec argument = zone;
        return LimitTaking(argument, name, limit, nameof(name));
    }

    // ---- Scripts ----

    /// <summary>Puts <paramref name="subscript"/> below and to the right of the receiver, which is the base.</summary>
    /// <param name="node">The base.</param>
    /// <param name="subscript">The subscript.</param>
    /// <returns>The structure.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathSubscript Sub(this MathNode node, MathSpec subscript)
    {
        return MathBuilder.Sub(node, subscript);
    }

    /// <inheritdoc cref="Sub(MathNode, MathSpec)"/>
    /// <param name="zone">The base: the nodes of the zone.</param>
    /// <param name="subscript">The subscript.</param>
    public static MathSubscript Sub(this MathZone zone, MathSpec subscript)
    {
        return MathBuilder.Sub(zone, subscript);
    }

    /// <summary>Puts <paramref name="superscript"/> above and to the right of the receiver, which is the base.</summary>
    /// <param name="node">The base.</param>
    /// <param name="superscript">The superscript.</param>
    /// <returns>The structure.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathSuperscript Sup(this MathNode node, MathSpec superscript)
    {
        return MathBuilder.Sup(node, superscript);
    }

    /// <inheritdoc cref="Sup(MathNode, MathSpec)"/>
    /// <param name="zone">The base: the nodes of the zone.</param>
    /// <param name="superscript">The superscript.</param>
    public static MathSuperscript Sup(this MathZone zone, MathSpec superscript)
    {
        return MathBuilder.Sup(zone, superscript);
    }

    /// <summary>Puts a subscript and a superscript to the right of the receiver, which is the base.</summary>
    /// <param name="node">The base.</param>
    /// <param name="subscript">The subscript.</param>
    /// <param name="superscript">The superscript.</param>
    /// <returns>The structure.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathSubSuperscript SubSup(this MathNode node, MathSpec subscript, MathSpec superscript)
    {
        return MathBuilder.SubSup(node, subscript, superscript);
    }

    /// <inheritdoc cref="SubSup(MathNode, MathSpec, MathSpec)"/>
    /// <param name="zone">The base: the nodes of the zone.</param>
    /// <param name="subscript">The subscript.</param>
    /// <param name="superscript">The superscript.</param>
    public static MathSubSuperscript SubSup(this MathZone zone, MathSpec subscript, MathSpec superscript)
    {
        return MathBuilder.SubSup(zone, subscript, superscript);
    }

    /// <summary>Puts a subscript and a superscript to the left of the receiver, which is the base.</summary>
    /// <param name="node">The base.</param>
    /// <param name="subscript">The subscript.</param>
    /// <param name="superscript">The superscript.</param>
    /// <returns>The structure.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathPreSubSuperscript PreSubSup(this MathNode node, MathSpec subscript, MathSpec superscript)
    {
        return MathBuilder.PreSubSup(node, subscript, superscript);
    }

    /// <inheritdoc cref="PreSubSup(MathNode, MathSpec, MathSpec)"/>
    /// <param name="zone">The base: the nodes of the zone.</param>
    /// <param name="subscript">The subscript.</param>
    /// <param name="superscript">The superscript.</param>
    public static MathPreSubSuperscript PreSubSup(this MathZone zone, MathSpec subscript, MathSpec superscript)
    {
        return MathBuilder.PreSubSup(zone, subscript, superscript);
    }

    // ---- Radicals ----

    /// <summary>Puts the receiver under a square root sign (the degree is declared hidden).</summary>
    /// <param name="node">The radicand.</param>
    /// <returns>The radical.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), or the result would nest too deep. No node moves.</exception>
    public static MathRadical Sqrt(this MathNode node)
    {
        return MathBuilder.Sqrt(node);
    }

    /// <inheritdoc cref="Sqrt(MathNode)"/>
    /// <param name="zone">The radicand: the nodes of the zone.</param>
    public static MathRadical Sqrt(this MathZone zone)
    {
        return MathBuilder.Sqrt(zone);
    }

    /// <summary>Puts the receiver under a radical sign with the given degree, such as a cube root.</summary>
    /// <param name="node">The radicand.</param>
    /// <param name="degree">The degree.</param>
    /// <returns>The radical, which shows its degree.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathRadical Root(this MathNode node, MathSpec degree)
    {
        return MathBuilder.Root(degree, node);
    }

    /// <inheritdoc cref="Root(MathNode, MathSpec)"/>
    /// <param name="zone">The radicand: the nodes of the zone.</param>
    /// <param name="degree">The degree.</param>
    public static MathRadical Root(this MathZone zone, MathSpec degree)
    {
        return MathBuilder.Root(degree, zone);
    }

    // ---- Limits ----

    /// <summary>Puts a limit below the receiver, which is the base, as under <c>lim</c>.</summary>
    /// <param name="node">The base.</param>
    /// <param name="limit">The limit.</param>
    /// <returns>The structure.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathLowerLimit WithLimitBelow(this MathNode node, MathSpec limit)
    {
        return MathBuilder.Below(node, limit);
    }

    /// <inheritdoc cref="WithLimitBelow(MathNode, MathSpec)"/>
    /// <param name="zone">The base: the nodes of the zone.</param>
    /// <param name="limit">The limit.</param>
    public static MathLowerLimit WithLimitBelow(this MathZone zone, MathSpec limit)
    {
        return MathBuilder.Below(zone, limit);
    }

    /// <summary>Puts a limit above the receiver, which is the base.</summary>
    /// <param name="node">The base.</param>
    /// <param name="limit">The limit.</param>
    /// <returns>The structure.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathUpperLimit WithLimitAbove(this MathNode node, MathSpec limit)
    {
        return MathBuilder.Above(node, limit);
    }

    /// <inheritdoc cref="WithLimitAbove(MathNode, MathSpec)"/>
    /// <param name="zone">The base: the nodes of the zone.</param>
    /// <param name="limit">The limit.</param>
    public static MathUpperLimit WithLimitAbove(this MathZone zone, MathSpec limit)
    {
        return MathBuilder.Above(zone, limit);
    }

    // ---- N-ary operators and integrals ----

    /// <summary>Makes the receiver the operand of an n-ary operator of the catalogue, such as a sum or a product.</summary>
    /// <param name="node">The operand, the body of the structure.</param>
    /// <param name="op">The operator; its character is declared (FR-MTH-093).</param>
    /// <param name="lower">The lower limit, or <see langword="null"/> for none, which declares the lower limit hidden.</param>
    /// <param name="upper">The upper limit, or <see langword="null"/> for none, which declares the upper limit hidden.</param>
    /// <param name="limits">Where the limits stand, or <see langword="null"/> to declare nothing and leave it to the operator.</param>
    /// <returns>The structure.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="op"/> is not a member of <see cref="MathNaryOperator"/>, or <paramref name="limits"/> is not a member of <see cref="MathLimitLocation"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="limits"/> is <c>Unknown</c>.</exception>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathNary Nary(this MathNode node, MathNaryOperator op, MathSpec? lower, MathSpec? upper, MathLimitLocation? limits = null)
    {
        return MathBuilder.Nary(op, lower, upper, node, limits);
    }

    /// <inheritdoc cref="Nary(MathNode, MathNaryOperator, MathSpec?, MathSpec?, MathLimitLocation?)"/>
    /// <param name="zone">The operand: the nodes of the zone.</param>
    /// <param name="op">The operator.</param>
    /// <param name="lower">The lower limit, or <see langword="null"/> for none.</param>
    /// <param name="upper">The upper limit, or <see langword="null"/> for none.</param>
    /// <param name="limits">Where the limits stand, or <see langword="null"/> to declare nothing.</param>
    public static MathNary Nary(this MathZone zone, MathNaryOperator op, MathSpec? lower, MathSpec? upper, MathLimitLocation? limits = null)
    {
        return MathBuilder.Nary(op, lower, upper, zone, limits);
    }

    /// <summary>Makes the receiver the operand of an n-ary operator with any character.</summary>
    /// <param name="node">The operand, the body of the structure.</param>
    /// <param name="op">The operator character: one Unicode code point, declared as given; the empty string declares an operator without a glyph.</param>
    /// <param name="lower">The lower limit, or <see langword="null"/> for none, which declares the lower limit hidden.</param>
    /// <param name="upper">The upper limit, or <see langword="null"/> for none, which declares the upper limit hidden.</param>
    /// <param name="limits">Where the limits stand, or <see langword="null"/> to declare nothing and leave it to the operator.</param>
    /// <returns>The structure.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> or <paramref name="op"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="op"/> has more than one code point or is not XML text, or <paramref name="limits"/> is <c>Unknown</c>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="limits"/> is not a member of <see cref="MathLimitLocation"/>.</exception>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathNary Nary(this MathNode node, string op, MathSpec? lower, MathSpec? upper, MathLimitLocation? limits = null)
    {
        return MathBuilder.Nary(op, lower, upper, node, limits);
    }

    /// <inheritdoc cref="Nary(MathNode, string, MathSpec?, MathSpec?, MathLimitLocation?)"/>
    /// <param name="zone">The operand: the nodes of the zone.</param>
    /// <param name="op">The operator character.</param>
    /// <param name="lower">The lower limit, or <see langword="null"/> for none.</param>
    /// <param name="upper">The upper limit, or <see langword="null"/> for none.</param>
    /// <param name="limits">Where the limits stand, or <see langword="null"/> to declare nothing.</param>
    public static MathNary Nary(this MathZone zone, string op, MathSpec? lower, MathSpec? upper, MathLimitLocation? limits = null)
    {
        return MathBuilder.Nary(op, lower, upper, zone, limits);
    }

    /// <summary>Makes the receiver the integrand of an integral (U+222B) with limits.</summary>
    /// <param name="node">The integrand, the body of the structure.</param>
    /// <param name="lower">The lower limit, or <see langword="null"/> for none, which declares the lower limit hidden.</param>
    /// <param name="upper">The upper limit, or <see langword="null"/> for none, which declares the upper limit hidden.</param>
    /// <param name="limits">Where the limits stand, or <see langword="null"/> to leave it to the operator, which sets them beside the sign.</param>
    /// <returns>The structure.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="limits"/> is <c>Unknown</c>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="limits"/> is not a member of <see cref="MathLimitLocation"/>.</exception>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathNary Integral(this MathNode node, MathSpec? lower, MathSpec? upper, MathLimitLocation? limits = null)
    {
        return MathBuilder.Integral(lower, upper, node, limits);
    }

    /// <inheritdoc cref="Integral(MathNode, MathSpec?, MathSpec?, MathLimitLocation?)"/>
    /// <param name="zone">The integrand: the nodes of the zone.</param>
    /// <param name="lower">The lower limit, or <see langword="null"/> for none.</param>
    /// <param name="upper">The upper limit, or <see langword="null"/> for none.</param>
    /// <param name="limits">Where the limits stand, or <see langword="null"/> to leave it to the operator.</param>
    public static MathNary Integral(this MathZone zone, MathSpec? lower, MathSpec? upper, MathLimitLocation? limits = null)
    {
        return MathBuilder.Integral(lower, upper, zone, limits);
    }

    /// <summary>Makes the receiver the integrand of an integral of the given kind with limits.</summary>
    /// <param name="node">The integrand, the body of the structure.</param>
    /// <param name="kind">The kind of integral; its character is declared (FR-MTH-093).</param>
    /// <param name="lower">The lower limit, or <see langword="null"/> for none, which declares the lower limit hidden.</param>
    /// <param name="upper">The upper limit, or <see langword="null"/> for none, which declares the upper limit hidden.</param>
    /// <param name="limits">Where the limits stand, or <see langword="null"/> to leave it to the operator, which sets them beside the sign.</param>
    /// <returns>The structure.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a member of <see cref="MathIntegralKind"/>, or <paramref name="limits"/> is not a member of <see cref="MathLimitLocation"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="limits"/> is <c>Unknown</c>.</exception>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathNary Integral(this MathNode node, MathIntegralKind kind, MathSpec? lower, MathSpec? upper, MathLimitLocation? limits = null)
    {
        return MathBuilder.Integral(kind, lower, upper, node, limits);
    }

    /// <inheritdoc cref="Integral(MathNode, MathIntegralKind, MathSpec?, MathSpec?, MathLimitLocation?)"/>
    /// <param name="zone">The integrand: the nodes of the zone.</param>
    /// <param name="kind">The kind of integral.</param>
    /// <param name="lower">The lower limit, or <see langword="null"/> for none.</param>
    /// <param name="upper">The upper limit, or <see langword="null"/> for none.</param>
    /// <param name="limits">Where the limits stand, or <see langword="null"/> to leave it to the operator.</param>
    public static MathNary Integral(this MathZone zone, MathIntegralKind kind, MathSpec? lower, MathSpec? upper, MathLimitLocation? limits = null)
    {
        return MathBuilder.Integral(kind, lower, upper, zone, limits);
    }

    // ---- Accents, bars and grouping characters ----

    /// <summary>Puts an accent character above the receiver, which is the base.</summary>
    /// <param name="node">The base.</param>
    /// <param name="accent">The accent: one Unicode code point (combining or spacing), declared as given.</param>
    /// <returns>The accent structure.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> or <paramref name="accent"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="accent"/> has more than one code point or is not XML text.</exception>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), or the result would nest too deep. No node moves.</exception>
    public static MathAccent Accent(this MathNode node, string accent)
    {
        return MathBuilder.Accent(node, accent);
    }

    /// <inheritdoc cref="Accent(MathNode, string)"/>
    /// <param name="zone">The base: the nodes of the zone.</param>
    /// <param name="accent">The accent: one Unicode code point, declared as given.</param>
    public static MathAccent Accent(this MathZone zone, string accent)
    {
        return MathBuilder.Accent(zone, accent);
    }

    /// <summary>Draws a bar over the receiver; the bar declares its position as top.</summary>
    /// <param name="node">The base.</param>
    /// <returns>The bar.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), or the result would nest too deep. No node moves.</exception>
    public static MathBar Overbar(this MathNode node)
    {
        return MathBuilder.Overbar(node);
    }

    /// <inheritdoc cref="Overbar(MathNode)"/>
    /// <param name="zone">The base: the nodes of the zone.</param>
    public static MathBar Overbar(this MathZone zone)
    {
        return MathBuilder.Overbar(zone);
    }

    /// <summary>Draws a bar under the receiver; the bottom position is the default and stays undeclared.</summary>
    /// <param name="node">The base.</param>
    /// <returns>The bar.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), or the result would nest too deep. No node moves.</exception>
    public static MathBar Underbar(this MathNode node)
    {
        return MathBuilder.Underbar(node);
    }

    /// <inheritdoc cref="Underbar(MathNode)"/>
    /// <param name="zone">The base: the nodes of the zone.</param>
    public static MathBar Underbar(this MathZone zone)
    {
        return MathBuilder.Underbar(zone);
    }

    /// <summary>Puts a grouping character, by default an underbrace, below the receiver.</summary>
    /// <param name="node">The base.</param>
    /// <param name="character">The grouping character: one Unicode code point. The default, U+23DF, is left undeclared; another one is declared.</param>
    /// <returns>The structure.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> or <paramref name="character"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="character"/> has more than one code point or is not XML text.</exception>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), or the result would nest too deep. No node moves.</exception>
    public static MathGroupCharacter GroupBelow(this MathNode node, string character = BelowCharacter)
    {
        return MathBuilder.GroupBelow(node, character);
    }

    /// <inheritdoc cref="GroupBelow(MathNode, string)"/>
    /// <param name="zone">The base: the nodes of the zone.</param>
    /// <param name="character">The grouping character: one Unicode code point.</param>
    public static MathGroupCharacter GroupBelow(this MathZone zone, string character = BelowCharacter)
    {
        return MathBuilder.GroupBelow(zone, character);
    }

    /// <summary>Puts a grouping character, by default an overbrace, above the receiver; the structure declares its position as top.</summary>
    /// <param name="node">The base.</param>
    /// <param name="character">The grouping character: one Unicode code point, declared as given unless it is U+23DF.</param>
    /// <returns>The structure.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> or <paramref name="character"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="character"/> has more than one code point or is not XML text.</exception>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), or the result would nest too deep. No node moves.</exception>
    public static MathGroupCharacter GroupAbove(this MathNode node, string character = AboveCharacter)
    {
        return MathBuilder.GroupAbove(node, character);
    }

    /// <inheritdoc cref="GroupAbove(MathNode, string)"/>
    /// <param name="zone">The base: the nodes of the zone.</param>
    /// <param name="character">The grouping character: one Unicode code point.</param>
    public static MathGroupCharacter GroupAbove(this MathZone zone, string character = AboveCharacter)
    {
        return MathBuilder.GroupAbove(zone, character);
    }

    // ---- Boxes and arrays ----

    /// <summary>Draws a border around the receiver; all four sides show and no strike line is declared.</summary>
    /// <param name="node">The content.</param>
    /// <returns>The border box; set its flags to hide sides or add strike lines.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), or the result would nest too deep. No node moves.</exception>
    public static MathBorderBox Boxed(this MathNode node)
    {
        return MathBuilder.Boxed(node);
    }

    /// <inheritdoc cref="Boxed(MathNode)"/>
    /// <param name="zone">The content: the nodes of the zone.</param>
    public static MathBorderBox Boxed(this MathZone zone)
    {
        return MathBuilder.Boxed(zone);
    }

    /// <summary>Puts the receiver in a box (<c>m:box</c>): a unit that does not break, with no property declared.</summary>
    /// <param name="node">The content.</param>
    /// <returns>The box.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), or the result would nest too deep. No node moves.</exception>
    public static MathBox Box(this MathNode node)
    {
        return MathBuilder.Box(node);
    }

    /// <inheritdoc cref="Box(MathNode)"/>
    /// <param name="zone">The content: the nodes of the zone.</param>
    public static MathBox Box(this MathZone zone)
    {
        return MathBuilder.Box(zone);
    }

    /// <summary>Makes the receiver the first row of an equation array; further rows follow it.</summary>
    /// <param name="node">The first row.</param>
    /// <param name="additionalRows">The rows after the first, one argument each; none gives an array of one row.</param>
    /// <returns>The equation array.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> or <paramref name="additionalRows"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A node has an owner (the message names it), appears twice, or would nest too deep. No node moves.</exception>
    public static MathEquationArray ToEquationArray(this MathNode node, params MathSpec[] additionalRows)
    {
        return MathBuilder.Equations(Rows(node, additionalRows));
    }

    /// <inheritdoc cref="ToEquationArray(MathNode, MathSpec[])"/>
    /// <param name="zone">The first row: the nodes of the zone.</param>
    /// <param name="additionalRows">The rows after the first, one argument each.</param>
    public static MathEquationArray ToEquationArray(this MathZone zone, params MathSpec[] additionalRows)
    {
        return MathBuilder.Equations(Rows(zone, additionalRows));
    }

    // ---- Helpers ----

    private static MathSpec[] Rows(MathSpec first, MathSpec[] additionalRows)
    {
        ArgumentNullException.ThrowIfNull(additionalRows);
        var rows = new MathSpec[additionalRows.Length + 1];
        rows[0] = first;
        additionalRows.CopyTo(rows, 1);
        return rows;
    }

    // Builds the function with the name structure in place first, so that the nesting check counts the levels the name adds, and
    // then moves the argument, the name text and the limit in one validated step: a refusal moves nothing.
    private static MathFunction LimitTaking(MathSpec argument, MathFunctionName name, MathSpec limit, string nameParameter)
    {
        if (!name.IsLimitTaking())
        {
            throw new ArgumentException(
                "The function name " + name.ToText() + " takes no limit; use AsArgumentOf(name) for it.", nameParameter);
        }

        var function = new MathFunction();
        MathArgument nameBase;
        MathArgument limitArgument;
        if (name.TakesLimitBelow())
        {
            var shell = new MathLowerLimit();
            function.Name.Add(shell);
            nameBase = shell.Base;
            limitArgument = shell.Limit;
        }
        else
        {
            var shell = new MathSubscript();
            function.Name.Add(shell);
            nameBase = shell.Base;
            limitArgument = shell.Subscript;
        }

        MathBuilder.Fill(
            new MathBuilder.Slot(nameBase, MathSpec.FromText(name.ToText()), nameParameter),
            new MathBuilder.Slot(limitArgument, limit, "limit"),
            new MathBuilder.Slot(function.Base, argument, "node"));
        return function;
    }
}

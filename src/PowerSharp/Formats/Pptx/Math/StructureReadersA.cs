// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Equations;

namespace PowerSharp.Formats.Pptx.Omml;

/// <summary>
/// Reads the Office Math structures from accent to group character (ECMA-376-1 section 22.1.2; spec 19 section 5.2, SR-MTH-020 to SR-MTH-028): <c>m:acc</c>,
/// <c>m:bar</c>, <c>m:borderBox</c>, <c>m:box</c>, <c>m:d</c>, <c>m:eqArr</c>, <c>m:f</c>, <c>m:func</c> and <c>m:groupChr</c>.
/// </summary>
/// <remarks>
/// <para>
/// Each structure reads its property element and its arguments through <see cref="StructureReadSupport"/>: the properties declare exactly what the file holds, so the
/// defaults of section 5.2 come from the <c>Effective</c> members of the model (U+0302, <c>bot</c>, all flags off, <c>m:noBreak</c> on, <c>(</c>, U+007C, <c>)</c>,
/// grow on, <c>centered</c>, <c>center</c>, <c>bar</c>, U+23DF and <c>top</c>). <c>m:val=""</c> on a delimiter character declares that there is no character
/// (SR-MTH-024). A token outside the schema is kept as <c>Unknown</c> with PS1907; an <c>ST_Char</c> longer than one code point keeps its first with PS1907
/// (SR-MTH-055).
/// </para>
/// <para>
/// <c>m:d</c> and <c>m:eqArr</c> take one argument for each <c>m:e</c>; without one they keep the single empty argument they are created with, reported with PS1907
/// (SR-MTH-038).
/// </para>
/// </remarks>
internal static class StructureReadersA
{
    /// <summary>Reads the structure element that the reader is on when it is one of this reader's; the caller entered a nesting level for it.</summary>
    /// <param name="state">The state of the read, whose reader is on an element of the math namespace.</param>
    /// <param name="node">The detached structure, or <see langword="null"/> when the element is not one of this reader's.</param>
    /// <returns><see langword="true"/> when the element was read.</returns>
    /// <remarks>On return the reader is on the end tag of the element, or on its start tag when it is empty or not read.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="state"/> is <see langword="null"/>.</exception>
    internal static bool TryRead(MathReadState state, out MathNode? node)
    {
        ArgumentNullException.ThrowIfNull(state);
        node = state.Reader.LocalName switch
        {
            "acc" => ReadAccent(state),
            "bar" => ReadBar(state),
            "borderBox" => ReadBorderBox(state),
            "box" => ReadBox(state),
            "d" => ReadDelimiter(state),
            "eqArr" => ReadEquationArray(state),
            "f" => ReadFraction(state),
            "func" => ReadFunction(state),
            "groupChr" => ReadGroupCharacter(state),
            _ => null,
        };
        return node is not null;
    }

    // m:acc (CT_Acc): m:accPr (m:chr, m:ctrlPr), m:e (SR-MTH-020).
    private static MathAccent ReadAccent(MathReadState state)
    {
        var accent = new MathAccent();
        StructureReadSupport.Read(state, accent, "accPr", current =>
        {
            if (current.Reader.LocalName != "chr")
            {
                return false;
            }

            if (MathValueReader.TryReadCharacter(current, out string? character))
            {
                accent.Character = character;
            }

            return true;
        }, ("e", accent.Base));
        return accent;
    }

    // m:bar (CT_Bar): m:barPr (m:pos, m:ctrlPr), m:e (SR-MTH-021).
    private static MathBar ReadBar(MathReadState state)
    {
        var bar = new MathBar();
        StructureReadSupport.Read(state, bar, "barPr", current =>
        {
            if (current.Reader.LocalName != "pos")
            {
                return false;
            }

            MathValueReader.ReadToken(current, MathTokens.VerticalPositions, bar.SetPositionFromToken);
            return true;
        }, ("e", bar.Base));
        return bar;
    }

    // m:borderBox (CT_BorderBox): m:borderBoxPr (four hide flags, four strike flags, m:ctrlPr), m:e (SR-MTH-022).
    private static MathBorderBox ReadBorderBox(MathReadState state)
    {
        var box = new MathBorderBox();
        StructureReadSupport.Read(state, box, "borderBoxPr", current =>
        {
            switch (current.Reader.LocalName)
            {
                case "hideTop":
                    box.HideTop = OnOffValue.Read(current);
                    return true;
                case "hideBot":
                    box.HideBottom = OnOffValue.Read(current);
                    return true;
                case "hideLeft":
                    box.HideLeft = OnOffValue.Read(current);
                    return true;
                case "hideRight":
                    box.HideRight = OnOffValue.Read(current);
                    return true;
                case "strikeH":
                    box.StrikeHorizontal = OnOffValue.Read(current);
                    return true;
                case "strikeV":
                    box.StrikeVertical = OnOffValue.Read(current);
                    return true;
                case "strikeBLTR":
                    box.StrikeBottomLeftToTopRight = OnOffValue.Read(current);
                    return true;
                case "strikeTLBR":
                    box.StrikeTopLeftToBottomRight = OnOffValue.Read(current);
                    return true;
                default:
                    return false;
            }
        }, ("e", box.Base));
        return box;
    }

    // m:box (CT_Box): m:boxPr (m:opEmu, m:noBreak, m:diff, m:brk, m:aln, m:ctrlPr), m:e (SR-MTH-023).
    private static MathBox ReadBox(MathReadState state)
    {
        var box = new MathBox();
        StructureReadSupport.Read(state, box, "boxPr", current =>
        {
            switch (current.Reader.LocalName)
            {
                case "opEmu":
                    box.OperatorEmulator = OnOffValue.Read(current);
                    return true;
                case "noBreak":
                    box.NoBreak = OnOffValue.Read(current);
                    return true;
                case "diff":
                    box.Differential = OnOffValue.Read(current);
                    return true;
                case "brk":
                    box.Break = MathValueReader.ReadBreak(current);
                    return true;
                case "aln":
                    box.AlignmentPoint = OnOffValue.Read(current);
                    return true;
                default:
                    return false;
            }
        }, ("e", box.Base));
        return box;
    }

    // m:d (CT_D): m:dPr (m:begChr, m:sepChr, m:endChr, m:grow, m:shp, m:ctrlPr), m:e+ (SR-MTH-024).
    private static MathDelimiter ReadDelimiter(MathReadState state)
    {
        var delimiter = new MathDelimiter();
        StructureReadSupport.ReadRepeated(state, delimiter, "dPr", current =>
        {
            string? character;
            switch (current.Reader.LocalName)
            {
                case "begChr":
                    if (MathValueReader.TryReadCharacter(current, out character))
                    {
                        delimiter.BeginCharacter = character;
                    }

                    return true;
                case "sepChr":
                    if (MathValueReader.TryReadCharacter(current, out character))
                    {
                        delimiter.SeparatorCharacter = character;
                    }

                    return true;
                case "endChr":
                    if (MathValueReader.TryReadCharacter(current, out character))
                    {
                        delimiter.EndCharacter = character;
                    }

                    return true;
                case "grow":
                    delimiter.Grow = OnOffValue.Read(current);
                    return true;
                case "shp":
                    MathValueReader.ReadToken(current, MathTokens.DelimiterShapes, delimiter.SetShapeFromToken);
                    return true;
                default:
                    return false;
            }
        }, "e", index => index == 0 ? delimiter.Arguments[0] : delimiter.AddArgument());
        return delimiter;
    }

    // m:eqArr (CT_EqArr): m:eqArrPr (m:baseJc, m:maxDist, m:objDist, m:rSpRule, m:rSp, m:ctrlPr), m:e+ (SR-MTH-025).
    private static MathEquationArray ReadEquationArray(MathReadState state)
    {
        var array = new MathEquationArray();
        StructureReadSupport.ReadRepeated(state, array, "eqArrPr", current =>
        {
            switch (current.Reader.LocalName)
            {
                case "baseJc":
                    MathValueReader.ReadToken(current, MathTokens.VerticalAlignments, array.SetBaseJustificationFromToken);
                    return true;
                case "maxDist":
                    array.MaximumDistribution = OnOffValue.Read(current);
                    return true;
                case "objDist":
                    array.ObjectDistribution = OnOffValue.Read(current);
                    return true;
                case "rSpRule":
                    MathValueReader.ReadSpacingRule(current, array.SetRowSpacingRuleFromToken);
                    return true;
                case "rSp":
                    if (MathValueReader.TryReadInteger(current, 0, int.MaxValue, out int spacing))
                    {
                        array.RowSpacing = spacing;
                    }

                    return true;
                default:
                    return false;
            }
        }, "e", index => index == 0 ? array.Rows[0] : array.InsertRow(index));
        return array;
    }

    // m:f (CT_F): m:fPr (m:type, m:ctrlPr), m:num, m:den (SR-MTH-026).
    private static MathFraction ReadFraction(MathReadState state)
    {
        var fraction = new MathFraction();
        StructureReadSupport.Read(state, fraction, "fPr", current =>
        {
            if (current.Reader.LocalName != "type")
            {
                return false;
            }

            MathValueReader.ReadToken(current, MathTokens.FractionKinds, fraction.SetKindFromToken);
            return true;
        }, ("num", fraction.Numerator), ("den", fraction.Denominator));
        return fraction;
    }

    // m:func (CT_Func): m:funcPr (m:ctrlPr), m:fName, m:e (SR-MTH-027).
    private static MathFunction ReadFunction(MathReadState state)
    {
        var function = new MathFunction();
        StructureReadSupport.Read(state, function, "funcPr", properties: null, ("fName", function.Name), ("e", function.Base));
        return function;
    }

    // m:groupChr (CT_GroupChr): m:groupChrPr (m:chr, m:pos, m:vertJc, m:ctrlPr), m:e (SR-MTH-028).
    private static MathGroupCharacter ReadGroupCharacter(MathReadState state)
    {
        var group = new MathGroupCharacter();
        StructureReadSupport.Read(state, group, "groupChrPr", current =>
        {
            switch (current.Reader.LocalName)
            {
                case "chr":
                    if (MathValueReader.TryReadCharacter(current, out string? character))
                    {
                        group.Character = character;
                    }

                    return true;
                case "pos":
                    MathValueReader.ReadToken(current, MathTokens.VerticalPositions, group.SetPositionFromToken);
                    return true;
                case "vertJc":
                    MathValueReader.ReadToken(current, MathTokens.VerticalPositions, group.SetVerticalJustificationFromToken);
                    return true;
                default:
                    return false;
            }
        }, ("e", group.Base));
        return group;
    }
}

/// <summary>
/// The reading that the structure readers share (spec 19 section 5.2): the property element with its control properties, the arguments by name, the repair of a
/// missing argument (SR-MTH-038) and the content that a structure element holds besides.
/// </summary>
/// <remarks>
/// <para>
/// <b>Properties.</b> The property element (<c>m:accPr</c> and the like) is read once; a second one is dropped with PS1907. Its <c>m:ctrlPr</c> becomes the
/// <see cref="MathNode.ControlProperties"/> of the structure (<see cref="MathReader.ReadControlProperties"/>); its other children go to the handler of the structure
/// through <see cref="MathValueReader.ReadPropertyChildren"/>.
/// </para>
/// <para>
/// <b>Arguments.</b> The arguments are found by name, in whatever order the file holds them, and read with <see cref="MathReader.ReadArgument"/> into the arguments
/// that the structure owns. A second argument of one name is dropped with PS1907. An argument that the file lacks stays empty and is reported with PS1907 once for
/// each structure name and argument name (SR-MTH-038), unless a limit stopped the read.
/// </para>
/// <para>
/// <b>Other children.</b> A child that is neither the property element nor an argument is kept verbatim on the structure with PS1901 at
/// <see cref="PreservedAnchor.BeforeChild"/> of the number of arguments read before it: the arguments are the known children of a structure, in the order of
/// <c>MathNode.CollectArguments</c>. It counts as a node against <c>Math.MaxNodesPerItem</c>.
/// </para>
/// </remarks>
internal static class StructureReadSupport
{
    /// <summary>Reads a structure with fixed arguments: the property element and each argument by name. See the remarks of the class.</summary>
    /// <param name="state">The state of the read, whose reader is on the structure element.</param>
    /// <param name="node">The structure, which owns the arguments.</param>
    /// <param name="propertiesName">The local name of the property element.</param>
    /// <param name="properties">Reads a child of the property element other than <c>m:ctrlPr</c>; <see langword="false"/> for a name it does not know. <see langword="null"/> when there is none.</param>
    /// <param name="arguments">The local names of the arguments, in schema order, with the arguments that receive them.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static void Read(MathReadState state, MathNode node, string propertiesName, Func<MathReadState, bool>? properties, params (string Name, MathArgument Target)[] arguments)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(propertiesName);
        ArgumentNullException.ThrowIfNull(arguments);
        bool[] seen = new bool[arguments.Length];
        ReadChildren(state, node, propertiesName, properties, current =>
        {
            string name = current.Reader.LocalName;
            for (int i = 0; i < arguments.Length; i++)
            {
                if (string.Equals(arguments[i].Name, name, StringComparison.Ordinal))
                {
                    if (current.Claim(ref seen[i]))
                    {
                        MathReader.ReadArgument(current, arguments[i].Target);
                    }

                    return true;
                }
            }

            return false;
        });

        if (state.Exceeded)
        {
            return;
        }

        for (int i = 0; i < arguments.Length; i++)
        {
            if (!seen[i])
            {
                ReportMissing(state, arguments[i].Name);
            }
        }
    }

    /// <summary>
    /// Reads a structure with one or more arguments of one name (<c>m:d</c>, <c>m:eqArr</c>): the property element and an argument for each element of the name, in
    /// document order. See the remarks of the class.
    /// </summary>
    /// <param name="state">The state of the read, whose reader is on the structure element.</param>
    /// <param name="node">The structure, which owns the arguments.</param>
    /// <param name="propertiesName">The local name of the property element.</param>
    /// <param name="properties">Reads a child of the property element other than <c>m:ctrlPr</c>; <see langword="false"/> for a name it does not know.</param>
    /// <param name="argumentName">The local name of the arguments.</param>
    /// <param name="argumentAt">Gives the argument at a position: the one the structure is created with for 0, a new last one for the others.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static void ReadRepeated(MathReadState state, MathNode node, string propertiesName, Func<MathReadState, bool>? properties, string argumentName, Func<int, MathArgument> argumentAt)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(argumentName);
        ArgumentNullException.ThrowIfNull(argumentAt);
        int count = 0;
        ReadChildren(state, node, propertiesName, properties, current =>
        {
            if (!string.Equals(current.Reader.LocalName, argumentName, StringComparison.Ordinal))
            {
                return false;
            }

            MathReader.ReadArgument(current, argumentAt(count));
            count++;
            return true;
        });

        if (count == 0 && !state.Exceeded)
        {
            ReportMissing(state, argumentName);
        }
    }

    /// <summary>
    /// Reads the children of the structure element that the reader is on: the property element (once), the elements of the math namespace that
    /// <paramref name="argument"/> takes, and the rest as preserved content of the structure. See the remarks of the class.
    /// </summary>
    /// <param name="state">The state of the read.</param>
    /// <param name="node">The structure.</param>
    /// <param name="propertiesName">The local name of the property element.</param>
    /// <param name="properties">Reads a child of the property element other than <c>m:ctrlPr</c>, or <see langword="null"/>.</param>
    /// <param name="argument">Reads the child of the math namespace that the reader is on when it is an argument of the structure, and then returns <see langword="true"/>.</param>
    /// <param name="grid">
    /// Receives the other children instead of the structure, with the number of arguments in front of them, for a matrix, whose anchors count its cells, which are only known once
    /// the grid is final (<see cref="MathPreservation.PlaceGridContent"/>); <see langword="null"/> for the other structures.
    /// </param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static void ReadChildren(MathReadState state, MathNode node, string propertiesName, Func<MathReadState, bool>? properties, Func<MathReadState, bool> argument, List<GridKept>? grid = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(propertiesName);
        ArgumentNullException.ThrowIfNull(argument);
        bool hasProperties = false;
        int arguments = 0;
        _ = MathPreservation.KeepAttributes(state, node);
        MathReader.ReadChildren(state, current =>
        {
            PptxPartReader reader = current.Reader;
            if (MathReader.IsMathElement(reader, propertiesName))
            {
                if (current.Claim(ref hasProperties))
                {
                    ReadProperties(current, node, properties);
                }
            }
            else if (MathReader.IsMathNamespace(reader.NamespaceURI) && argument(current))
            {
                arguments++;
            }
            else if (MathPreservation.ReadUnknownChild(current) is { } payload)
            {
                if (grid is null)
                {
                    node.Preserved.Add(payload.WithAnchor(PreservedAnchor.BeforeChild(arguments)));
                }
                else
                {
                    grid.Add(new GridKept(payload, arguments, -1));
                }
            }
        });
    }

    /// <summary>Reads the property element of a structure that the reader is on: its <c>m:ctrlPr</c> into the control properties of the structure, its other children through <paramref name="properties"/>.</summary>
    /// <param name="state">The state of the read.</param>
    /// <param name="node">The structure.</param>
    /// <param name="properties">Reads a child other than <c>m:ctrlPr</c>, or <see langword="null"/>.</param>
    private static void ReadProperties(MathReadState state, MathNode node, Func<MathReadState, bool>? properties)
    {
        MathPreservation.ReportUnknownAttributes(state, allowValue: false);
        MathValueReader.ReadPropertyChildren(state, current =>
        {
            if (string.Equals(current.Reader.LocalName, MathValueReader.ControlPropertiesName, StringComparison.Ordinal))
            {
                MathReader.ReadControlProperties(current, node.ControlProperties!);
                return true;
            }

            return properties is not null && properties(current);
        }, node);
    }

    // Reports PS1907 for an argument that the structure element lacks: it keeps the empty argument it was created with (SR-MTH-038).
    private static void ReportMissing(MathReadState state, string argumentName)
    {
        state.ReportRepaired("missing m:" + argumentName);
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Equations;

namespace PowerSharp.Rendering.Equations.Layout;

/// <summary>One atom of the text of a run: its place in the text and its atom class (chapter 19 §6.6.2).</summary>
/// <param name="Start">The index of the first UTF-16 code unit of the atom in the text.</param>
/// <param name="Length">The number of UTF-16 code units of the atom.</param>
/// <param name="AtomClass">The atom class before the re-classing of <see cref="MathAtomClass.Bin"/> atoms.</param>
internal readonly record struct AtomToken(int Start, int Length, MathAtomClass AtomClass);

/// <summary>
/// The atom classes of runs and structures and the space between adjacent atoms (FR-MTH-183, chapter 19 §6.6.2). A run's characters get
/// the class of their Unicode MathClass; fractions, delimiters and matrices are <see cref="MathAtomClass.Inner"/>, n-ary operators and
/// functions are <see cref="MathAtomClass.Op"/>, and a scripted node takes the class of its base. A <see cref="MathAtomClass.Bin"/> that
/// has no left operand or no right operand becomes <see cref="MathAtomClass.Ord"/> (<see cref="ReclassifyBinaryOperators"/>). The space
/// between two atoms is the cell of the table of §6.6.2 in mu, an eighteenth of the em of the style (<see cref="GetSpacingMu"/>).
/// </summary>
/// <remarks>
/// <para>
/// The calibration constant <c>MathSpacing</c> of §6.6.2 (S19.21) scales the table against PowerPoint renders and is applied by the
/// caller of <see cref="GetSpacing"/>; this type holds the table itself.
/// </para>
/// <para>
/// The Unicode data lists a few characters whose class is by position: a fence (class F, for example <c>|</c>) opens a group where an
/// opening delimiter would stand and closes it elsewhere. <see cref="Tokenize"/> decides this from the atom before; a caller that
/// classifies single characters gives the position itself.
/// </para>
/// </remarks>
internal static class AtomSpacing
{
    /// <summary>The number of mu in one em (chapter 19 §6.6.2).</summary>
    public const int MuPerEm = 18;

    /// <summary>The thin space in mu.</summary>
    public const int ThinMu = 3;

    /// <summary>The medium space in mu.</summary>
    public const int MediumMu = 4;

    /// <summary>The thick space in mu.</summary>
    public const int ThickMu = 5;

    private const int AtomClassCount = 8;

    // The table of §6.6.2 as one entry per cell, rows by left atom and columns by right atom in the order Ord, Op, Bin, Rel, Open,
    // Close, Punct, Inner. A positive entry is the space in mu; a negative entry is the space (minus the sign) that is inserted in
    // display and text style only (the values in parentheses); Impossible marks the cells that stand for "cannot occur".
    private const sbyte Impossible = sbyte.MaxValue;

    private static ReadOnlySpan<sbyte> Table =>
    [
        // Ord
        0, 3, -4, -5, 0, 0, 0, -3,

        // Op
        3, 3, Impossible, -5, 0, 0, 0, -3,

        // Bin
        -4, -4, Impossible, Impossible, -4, Impossible, Impossible, -4,

        // Rel
        -5, -5, Impossible, 0, -5, 0, 0, -5,

        // Open
        0, 0, Impossible, 0, 0, 0, 0, 0,

        // Close
        0, 3, -4, -5, 0, 0, 0, -3,

        // Punct
        -3, -3, Impossible, -3, -3, -3, -3, -3,

        // Inner
        -3, 3, -4, -5, -3, 0, -3, -3,
    ];

    /// <summary>Gets the atom class of one character: its Unicode MathClass mapped by the rule of §6.6.2.</summary>
    /// <param name="codePoint">The code point, 0 to 0x10FFFF; a value outside that range has no class and reads as an ordinary atom.</param>
    /// <param name="fenceOpens">For a character of class F only: <see langword="true"/> when it stands where an opening delimiter does, <see langword="false"/> when it closes.</param>
    /// <returns>The atom class; never <see cref="MathAtomClass.Inner"/>.</returns>
    public static MathAtomClass GetCharacterClass(int codePoint, bool fenceOpens = true)
    {
        if (codePoint is < 0 or > 0x10FFFF)
        {
            return MathAtomClass.Ord;
        }

        // The hyphen of a formula is a minus sign, which is how it is drawn.
        return MathClass.GetAtomClass(codePoint == '-' ? 0x2212 : codePoint, fenceOpens);
    }

    /// <summary>
    /// Splits the text of a run into atoms and gives each its class. A normal-text run (<c>m:nor</c>) is one ordinary atom, a function name
    /// is one operator atom, a sequence of digits with an inner decimal point is one ordinary atom, and every other character is one atom
    /// with the class of its Unicode MathClass (chapter 19 §6.5.2 and §6.6.2).
    /// </summary>
    /// <param name="text">The text of the run; it may be empty.</param>
    /// <param name="isNormalText"><see langword="true"/> for a run with <c>m:nor</c>, which renders as text and is one ordinary atom.</param>
    /// <param name="isFunctionName"><see langword="true"/> for the text of a function name (<c>m:fName</c>), which is one operator atom; it wins over <paramref name="isNormalText"/>.</param>
    /// <param name="previous">The class of the atom before the first one of the text, or <see langword="null"/> at the start of a zone or argument; it decides whether a fence opens.</param>
    /// <param name="tokens">The list that receives the atoms in text order; it is not cleared.</param>
    /// <exception cref="ArgumentNullException"><paramref name="tokens"/> is <see langword="null"/>.</exception>
    public static void Tokenize(ReadOnlySpan<char> text, bool isNormalText, bool isFunctionName, MathAtomClass? previous, List<AtomToken> tokens)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        if (text.IsEmpty)
        {
            return;
        }

        if (isFunctionName || isNormalText)
        {
            tokens.Add(new AtomToken(0, text.Length, isFunctionName ? MathAtomClass.Op : MathAtomClass.Ord));
            return;
        }

        int index = 0;
        while (index < text.Length)
        {
            int length = ReadAtom(text, index, previous, out MathAtomClass atomClass);
            tokens.Add(new AtomToken(index, length, atomClass));
            previous = atomClass;
            index += length;
        }
    }

    /// <summary>Gets the atom class of a run as one atom: the class of its only atom, or ordinary when the run holds several (a sub-formula is an ordinary atom).</summary>
    /// <param name="run">The run.</param>
    /// <param name="fenceOpens">See <see cref="GetCharacterClass"/>.</param>
    /// <returns>The atom class; <see cref="MathAtomClass.Ord"/> for an empty run and for a normal-text run.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="run"/> is <see langword="null"/>.</exception>
    public static MathAtomClass GetRunClass(MathRun run, bool fenceOpens = true)
    {
        ArgumentNullException.ThrowIfNull(run);
        string text = run.Text;
        if (text.Length == 0 || run.DeclaredProperties.EffectiveNormalText)
        {
            return MathAtomClass.Ord;
        }

        int length = ReadAtom(text, 0, fenceOpens ? null : MathAtomClass.Ord, out MathAtomClass atomClass);
        return length == text.Length ? atomClass : MathAtomClass.Ord;
    }

    /// <summary>
    /// Gets the atom class of a node as one atom: a run by <see cref="GetRunClass"/>; a fraction, delimiter or matrix is inner; an n-ary
    /// operator or a function is an operator; a scripted node (sub-, super-, sub-superscript, pre-scripts, lower and upper limit) takes the
    /// class of its base; every other structure is ordinary.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="fenceOpens">See <see cref="GetCharacterClass"/>.</param>
    /// <returns>The atom class.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// The class of an n-ary operator or a function is that of its operator or name: the table is applied between that atom and the body
    /// by the layout of the structure, and the atom that follows the whole node is spaced from the body's last atom.
    /// A base of several nodes (or none) is a sub-formula and an ordinary atom. Radicals, accents, bars, group characters, boxes, phantoms,
    /// border boxes, equation arrays and preserved nodes are ordinary: chapter 19 §6.6.2 does not list them.
    /// </remarks>
    public static MathAtomClass GetNodeClass(MathNode node, bool fenceOpens = true)
    {
        ArgumentNullException.ThrowIfNull(node);
        MathNode current = node;
        MathArgument? scriptBase = GetScriptBase(current);
        while (scriptBase is not null)
        {
            if (scriptBase.Nodes.Count != 1)
            {
                return MathAtomClass.Ord;
            }

            current = scriptBase.Nodes[0];
            scriptBase = GetScriptBase(current);
        }

        return current switch
        {
            MathRun run => GetRunClass(run, fenceOpens),
            MathFraction or MathDelimiter or MathMatrix => MathAtomClass.Inner,
            MathNary or MathFunction => MathAtomClass.Op,
            _ => MathAtomClass.Ord,
        };
    }

    /// <summary>
    /// Re-classes binary operators that lack an operand, in place (§6.6.2): a <see cref="MathAtomClass.Bin"/> becomes
    /// <see cref="MathAtomClass.Ord"/> when it starts the sequence or follows a Bin, Op, Rel, Open or Punct, or precedes a Rel, Close or Punct.
    /// The atoms are taken from left to right and the class of an atom that was re-classed counts as its new class, as in TeX, so in a run
    /// of operators every other one stays binary.
    /// </summary>
    /// <param name="classes">The classes of the atoms of one zone or argument, in order; the first one starts the zone.</param>
    public static void ReclassifyBinaryOperators(Span<MathAtomClass> classes)
    {
        for (int i = 0; i < classes.Length; i++)
        {
            MathAtomClass current = classes[i];
            if (current == MathAtomClass.Bin)
            {
                if (i == 0 || classes[i - 1] is MathAtomClass.Bin or MathAtomClass.Op or MathAtomClass.Rel or MathAtomClass.Open or MathAtomClass.Punct)
                {
                    classes[i] = MathAtomClass.Ord;
                }
            }
            else if ((current is MathAtomClass.Rel or MathAtomClass.Close or MathAtomClass.Punct) && i > 0 && classes[i - 1] == MathAtomClass.Bin)
            {
                classes[i - 1] = MathAtomClass.Ord;
            }
        }
    }

    /// <summary>Tells whether a pair of atom classes is one of the cells of the table that cannot occur once binary operators are re-classed.</summary>
    /// <param name="left">The class of the left atom.</param>
    /// <param name="right">The class of the right atom.</param>
    /// <returns><see langword="true"/> for the cells marked with a dash in §6.6.2.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A class is not a defined value.</exception>
    public static bool IsImpossible(MathAtomClass left, MathAtomClass right)
    {
        return GetCell(left, right) == Impossible;
    }

    /// <summary>Gets the space between two adjacent atoms in mu (1 mu is an eighteenth of the em of the style).</summary>
    /// <param name="left">The class of the left atom, after <see cref="ReclassifyBinaryOperators"/>.</param>
    /// <param name="right">The class of the right atom, after <see cref="ReclassifyBinaryOperators"/>.</param>
    /// <param name="style">The style of the atoms: the values in parentheses in the table apply in display and text style only, so script and script-script style give 0 for them.</param>
    /// <returns>0, <see cref="ThinMu"/>, <see cref="MediumMu"/> or <see cref="ThickMu"/>; 0 for the cells that cannot occur (<see cref="IsImpossible"/>).</returns>
    /// <exception cref="ArgumentOutOfRangeException">A class is not a defined value.</exception>
    public static int GetSpacingMu(MathAtomClass left, MathAtomClass right, MathStyleLevel style)
    {
        sbyte cell = GetCell(left, right);
        if (cell == Impossible)
        {
            return 0;
        }

        if (cell >= 0)
        {
            return cell;
        }

        return style.Style is MathLayoutStyle.Display or MathLayoutStyle.Text ? -cell : 0;
    }

    /// <summary>Gets the space between two adjacent atoms in the unit of the font size.</summary>
    /// <param name="left">The class of the left atom, after <see cref="ReclassifyBinaryOperators"/>.</param>
    /// <param name="right">The class of the right atom, after <see cref="ReclassifyBinaryOperators"/>.</param>
    /// <param name="style">The style of the atoms.</param>
    /// <param name="emSize">The size of the em at the style, in the unit the result is wanted in (usually points).</param>
    /// <returns>The space from <see cref="GetSpacingMu"/> times <paramref name="emSize"/> divided by <see cref="MuPerEm"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A class is not a defined value, or <paramref name="emSize"/> is negative, infinite or not a number.</exception>
    public static float GetSpacing(MathAtomClass left, MathAtomClass right, MathStyleLevel style, float emSize)
    {
        if (!float.IsFinite(emSize) || emSize < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(emSize), emSize, "The em size must be finite and not negative.");
        }

        return GetSpacingMu(left, right, style) * emSize / MuPerEm;
    }

    private static sbyte GetCell(MathAtomClass left, MathAtomClass right)
    {
        if ((uint)left >= AtomClassCount)
        {
            throw new ArgumentOutOfRangeException(nameof(left), left, "The atom class is not defined.");
        }

        if ((uint)right >= AtomClassCount)
        {
            throw new ArgumentOutOfRangeException(nameof(right), right, "The atom class is not defined.");
        }

        return Table[((int)left * AtomClassCount) + (int)right];
    }

    private static MathArgument? GetScriptBase(MathNode node)
    {
        return node switch
        {
            MathSubscript subscript => subscript.Base,
            MathSuperscript superscript => superscript.Base,
            MathSubSuperscript subSuperscript => subSuperscript.Base,
            MathPreSubSuperscript preScripts => preScripts.Base,
            MathLowerLimit lowerLimit => lowerLimit.Base,
            MathUpperLimit upperLimit => upperLimit.Base,
            _ => null,
        };
    }

    // Reads the atom that starts at start and returns its length in UTF-16 code units: a sequence of digits with an inner decimal point
    // (digit, '.', digit) or one character. A fence is an opening delimiter at the start and after an atom that wants an operand
    // (Bin, Rel, Op, Open, Punct) and a closing one after an operand.
    private static int ReadAtom(ReadOnlySpan<char> text, int start, MathAtomClass? previous, out MathAtomClass atomClass)
    {
        Rune.DecodeFromUtf16(text[start..], out Rune rune, out int consumed);
        int end = start + consumed;
        if (Rune.IsDigit(rune))
        {
            bool hasPoint = false;
            while (end < text.Length)
            {
                Rune.DecodeFromUtf16(text[end..], out Rune next, out int nextLength);
                if (Rune.IsDigit(next))
                {
                    end += nextLength;
                }
                else if (!hasPoint && next.Value == '.' && end + 1 < text.Length && IsDigitAt(text, end + 1))
                {
                    hasPoint = true;
                    end++;
                }
                else
                {
                    break;
                }
            }

            atomClass = MathAtomClass.Ord;
            return end - start;
        }

        bool fenceOpens = previous is null or MathAtomClass.Bin or MathAtomClass.Rel or MathAtomClass.Op or MathAtomClass.Open or MathAtomClass.Punct;
        atomClass = GetCharacterClass(rune.Value, fenceOpens);
        return consumed;
    }

    private static bool IsDigitAt(ReadOnlySpan<char> text, int index)
    {
        Rune.DecodeFromUtf16(text[index..], out Rune rune, out _);
        return Rune.IsDigit(rune);
    }
}

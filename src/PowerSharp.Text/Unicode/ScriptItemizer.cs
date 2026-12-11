// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;
using PowerSharp.Primitives.Unicode;

namespace PowerSharp.Text.Unicode;

/// <summary>
/// Splits text into runs of one script (UAX #24, chapter 12 section 6.3, FR-LYT-108).
/// </summary>
/// <remarks>
/// <para>
/// The itemization uses Script_Extensions, not only Script. A character of a specific script (any script but Common, Inherited
/// and Unknown) belongs to a run while the intersection of the Script_Extensions sets of the run's characters stays non-empty;
/// the run takes the script that remains (a character that several scripts share, such as U+30FC, stays in a run of either).
/// </para>
/// <para>
/// Characters of the script Common and Unknown (digits, white space, punctuation, symbols, unassigned and private-use code
/// points) take the script of the run they are in. Between two runs they stay with the preceding run, except that a Common
/// character whose Script_Extensions name the following run's script but not the preceding one (for example U+3001, U+300C and
/// U+060C) joins the following run, and every character after it stays there too. A character of the script Inherited
/// (combining marks and variation selectors) always stays with the character before it; text that has no character of a
/// specific script is one run of <see cref="UnicodeScript.Common"/>. Leading Common and Inherited characters take the script of
/// the first run.
/// </para>
/// <para>
/// Paired punctuation keeps the script of its opening character: a closing bracket that matches an open one (Bidi_Paired_Bracket,
/// with canonical equivalents such as U+2329 and U+3008, at most 64 open brackets deep) takes the script of the run that its
/// opening bracket is in, so a parenthesis that opens in Latin text and closes after a Greek quotation closes in Latin. Characters
/// after the closing bracket follow it.
/// </para>
/// <para>
/// Runs partition the text, are never empty and are at least one code point long; adjacent runs have different scripts. A
/// surrogate that is not part of a pair counts as U+FFFD. Itemization by bidi level, font slot, size and the other criteria of
/// FR-LYT-191 is the layout's job; it refines these runs.
/// </para>
/// </remarks>
public static class ScriptItemizer
{
    private const int MaxPairDepth = 64;

    /// <summary>Splits text into script runs.</summary>
    /// <param name="text">The text, UTF-16.</param>
    /// <returns>The runs in text order; empty for empty text.</returns>
    public static IReadOnlyList<ScriptRun> Itemize(ReadOnlySpan<char> text)
    {
        List<ScriptRun> runs = [];
        Itemize(text, runs);
        return runs;
    }

    /// <summary>Splits text into script runs.</summary>
    /// <param name="text">The text, UTF-16.</param>
    /// <param name="runs">Receives the runs in text order; it is cleared first, so a caller can reuse one list.</param>
    /// <exception cref="ArgumentNullException"><paramref name="runs"/> is <see langword="null"/>.</exception>
    public static void Itemize(ReadOnlySpan<char> text, List<ScriptRun> runs)
    {
        ArgumentNullException.ThrowIfNull(runs);
        runs.Clear();
        if (text.IsEmpty)
        {
            return;
        }

        List<CoreRun> cores = FindCoreRuns(text);
        if (cores.Count == 0)
        {
            runs.Add(new ScriptRun(0, text.Length, UnicodeScript.Common));
            return;
        }

        Assign(text, cores, runs);
    }

    /// <summary>Finds the runs of the characters of specific scripts: from the first to the last of their characters, including the neutral characters between.</summary>
    private static List<CoreRun> FindCoreRuns(ReadOnlySpan<char> text)
    {
        List<CoreRun> cores = [];
        ScriptSet candidates = default;
        UcdScript primary = default;
        bool open = false;
        int runStart = 0;
        int runEnd = 0;
        for (int i = 0; i < text.Length;)
        {
            int codePoint = Decode(text, i, out int length);
            if (Classify(codePoint, out ScriptSet set, out UcdScript script) == CharKind.Strong)
            {
                ScriptSet common = candidates.Intersect(set);
                if (open && !common.IsEmpty)
                {
                    candidates = common;
                }
                else
                {
                    if (open)
                    {
                        cores.Add(new CoreRun(runStart, runEnd, Resolve(candidates, primary)));
                    }

                    open = true;
                    candidates = set;
                    primary = script;
                    runStart = i;
                }

                runEnd = i + length;
            }

            i += length;
        }

        if (open)
        {
            cores.Add(new CoreRun(runStart, runEnd, Resolve(candidates, primary)));
        }

        return cores;
    }

    /// <summary>Assigns every character to a run, gives the neutral ones and the closing brackets their script and merges neighbours of one script.</summary>
    private static void Assign(ReadOnlySpan<char> text, List<CoreRun> cores, List<ScriptRun> runs)
    {
        Span<int> closers = stackalloc int[MaxPairDepth];
        Span<int> openerRuns = stackalloc int[MaxPairDepth];
        int depth = 0;
        int run = -1;      // the last core run that starts at or before the character
        int previous = 0;  // the core run the previous character was assigned to
        for (int i = 0; i < text.Length;)
        {
            int codePoint = Decode(text, i, out int length);
            while (run + 1 < cores.Count && cores[run + 1].Start <= i)
            {
                run++;
            }

            CharKind kind = Classify(codePoint, out ScriptSet set, out _);
            int assigned;
            if (kind == CharKind.Strong)
            {
                assigned = run;
            }
            else
            {
                bool leading = run < 0;
                bool inside = !leading && i < cores[run].End;
                UcdBidiPairedBracketType bracket = kind == CharKind.Inherited ? UcdBidiPairedBracketType.None : UnicodeTables.GetBidiPairedBracketType(codePoint);
                int match = -1;
                if (bracket == UcdBidiPairedBracketType.Close)
                {
                    int key = Canonical(codePoint);
                    for (int j = depth - 1; j >= 0 && match < 0; j--)
                    {
                        if (closers[j] == key)
                        {
                            match = j;
                        }
                    }
                }

                if (match >= 0)
                {
                    assigned = openerRuns[match];
                    depth = match;
                }
                else
                {
                    assigned = leading ? 0 : inside ? run : previous;
                    if (kind == CharKind.WeakSet && !leading && !inside && previous == run && run + 1 < cores.Count
                        && !set.Contains(cores[run].Script) && set.Contains(cores[run + 1].Script))
                    {
                        assigned = run + 1;
                    }

                    if (bracket == UcdBidiPairedBracketType.Open && UnicodeTables.TryGetBidiPairedBracket(codePoint, out int pair))
                    {
                        if (depth == MaxPairDepth)
                        {
                            closers[1..].CopyTo(closers);
                            openerRuns[1..].CopyTo(openerRuns);
                            depth--;
                        }

                        closers[depth] = Canonical(pair);
                        openerRuns[depth] = assigned;
                        depth++;
                    }
                }
            }

            previous = assigned;
            Append(runs, i, length, (UnicodeScript)(byte)cores[assigned].Script);
            i += length;
        }
    }

    private static void Append(List<ScriptRun> runs, int start, int length, UnicodeScript script)
    {
        if (runs.Count > 0 && runs[^1].Script == script)
        {
            ScriptRun last = runs[^1];
            runs[^1] = last with { Length = last.Length + length };
        }
        else
        {
            runs.Add(new ScriptRun(start, length, script));
        }
    }

    /// <summary>Decodes the code point at an index; a surrogate without its partner is U+FFFD of length 1.</summary>
    private static int Decode(ReadOnlySpan<char> text, int index, out int length)
    {
        Rune.DecodeFromUtf16(text[index..], out Rune rune, out length);
        return rune.Value;
    }

    /// <summary>Gets the canonical equivalent that a bracket is compared by (UAX #9 rule BD16).</summary>
    private static int Canonical(int codePoint)
    {
        if (UnicodeTables.GetDecompositionType(codePoint) == UcdDecompositionType.Canonical
            && UnicodeTables.TryGetDecomposition(codePoint, out ReadOnlySpan<int> mapping)
            && mapping.Length == 1)
        {
            return mapping[0];
        }

        return codePoint;
    }

    private static CharKind Classify(int codePoint, out ScriptSet set, out UcdScript script)
    {
        set = default;
        script = UnicodeTables.GetScript(codePoint);
        if (script == UcdScript.Inherited)
        {
            return CharKind.Inherited;
        }

        if (script == UcdScript.Unknown)
        {
            return CharKind.Neutral;
        }

        ReadOnlySpan<UcdScript> extensions = UnicodeTables.GetScriptExtensions(codePoint);
        foreach (UcdScript extension in extensions)
        {
            if (extension is not (UcdScript.Common or UcdScript.Inherited or UcdScript.Unknown))
            {
                set.Add(extension);
            }
        }

        if (script == UcdScript.Common)
        {
            return set.IsEmpty ? CharKind.Neutral : CharKind.WeakSet;
        }

        if (set.IsEmpty)
        {
            set.Add(script);
        }

        return CharKind.Strong;
    }

    /// <summary>Picks the script of a run whose characters leave several: the script of its first character when it is among them, else the first by the order of the Script values.</summary>
    private static UcdScript Resolve(ScriptSet candidates, UcdScript primary)
    {
        return candidates.Contains(primary) ? primary : candidates.First();
    }

    private enum CharKind : byte
    {
        /// <summary>A character of a specific script: it decides the script of its run.</summary>
        Strong,

        /// <summary>A character of the script Common that Script_Extensions limits to some scripts.</summary>
        WeakSet,

        /// <summary>A character of the script Inherited: it stays with the character before it.</summary>
        Inherited,

        /// <summary>A character of the script Common without Script_Extensions, or of the script Unknown.</summary>
        Neutral,
    }

    private readonly struct CoreRun
    {
        public CoreRun(int start, int end, UcdScript script)
        {
            Start = start;
            End = end;
            Script = script;
        }

        public int Start { get; }

        public int End { get; }

        public UcdScript Script { get; }
    }

    /// <summary>A set of scripts: one bit for each of the at most 192 values of <see cref="UcdScript"/>.</summary>
    private struct ScriptSet
    {
        private ulong _low;
        private ulong _middle;
        private ulong _high;

        public readonly bool IsEmpty => (_low | _middle | _high) == 0;

        public void Add(UcdScript script)
        {
            int value = (int)script;
            ulong bit = 1UL << (value & 63);
            switch (value >> 6)
            {
                case 0:
                    _low |= bit;
                    break;
                case 1:
                    _middle |= bit;
                    break;
                default:
                    _high |= bit;
                    break;
            }
        }

        public readonly bool Contains(UcdScript script)
        {
            int value = (int)script;
            ulong bit = 1UL << (value & 63);
            return (value >> 6) switch
            {
                0 => (_low & bit) != 0,
                1 => (_middle & bit) != 0,
                _ => (_high & bit) != 0,
            };
        }

        public readonly ScriptSet Intersect(ScriptSet other)
        {
            return new ScriptSet { _low = _low & other._low, _middle = _middle & other._middle, _high = _high & other._high };
        }

        public readonly UcdScript First()
        {
            if (_low != 0)
            {
                return (UcdScript)BitOperations.TrailingZeroCount(_low);
            }

            if (_middle != 0)
            {
                return (UcdScript)(64 + BitOperations.TrailingZeroCount(_middle));
            }

            return (UcdScript)(128 + BitOperations.TrailingZeroCount(_high));
        }
    }
}

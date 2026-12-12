// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Primitives.Unicode;

namespace PowerSharp.Text.Fonts;

/// <summary>
/// A stretch of text that has one font slot and one script (<see cref="FontSlotClassifier.Itemize(ReadOnlySpan{char}, string?, string?, bool)"/>).
/// </summary>
/// <param name="Start">The index of the first UTF-16 code unit of the run.</param>
/// <param name="Length">The number of UTF-16 code units of the run; at least 1.</param>
/// <param name="Slot">The font slot of every character of the run.</param>
/// <param name="Script">
/// The script that the theme script map looks up (chapter 12 section 6.4.3): the Script of the characters of the run, where a character
/// of the script Common or Inherited counts as a character of the script of the nearest preceding character that has one, else of the
/// nearest following one; <see cref="UnicodeScript.Common"/> for a run without any such character.
/// </param>
internal readonly record struct FontSlotRun(int Start, int Length, FontSlot Slot, UnicodeScript Script);

/// <summary>
/// Assigns the characters of a run to the font slots Latin, East Asian, complex script and symbol (chapter 12 section 6.4.2,
/// FR-LYT-060) and cuts text into stretches of one slot and one script, the units to which section 6.4.1 gives a typeface.
/// </summary>
/// <remarks>
/// <para>
/// The six rules of the section live in <see cref="CoreUnicode.ClassifyFontSlots"/> (the document core needs them without this
/// assembly, spec 12 section 6.3, "core subset"); this class does not decide anything again. It adds what the font resolution needs on
/// top: the script that belongs to each character, so that the theme script map (<see cref="ThemeScriptMap"/>) can pick the typeface
/// of a script, and the cut into runs.
/// </para>
/// <para>
/// A character that has no script of its own (Common and Inherited: digits, punctuation, marks) takes the script of the nearest
/// preceding character that has one, in the same way as it takes its slot (rule 5), else of the nearest following one. A character that
/// rule 1 or rule 6 moved to another slot keeps that rule: its slot is the one of the rule, its script the one of its neighbours.
/// </para>
/// </remarks>
internal static class FontSlotClassifier
{
    private const int StackLimit = 256;

    /// <summary>Classifies every character of a run (chapter 12 section 6.4.2).</summary>
    /// <param name="text">The text of one run, UTF-16.</param>
    /// <param name="slots">Receives the slot of each UTF-16 code unit; both units of a surrogate pair get the same slot. It must be at least as long as <paramref name="text"/>.</param>
    /// <param name="language">The run language (<c>lang</c>), a BCP 47 tag, or <see langword="null"/>.</param>
    /// <param name="alternateLanguage">The alternate run language (<c>altLang</c>), or <see langword="null"/>.</param>
    /// <param name="hasSymbolFont">Whether the run has an effective <c>a:sym</c> typeface (rule 1).</param>
    /// <exception cref="ArgumentException"><paramref name="slots"/> is shorter than <paramref name="text"/>.</exception>
    internal static void Classify(ReadOnlySpan<char> text, Span<FontSlot> slots, string? language = null, string? alternateLanguage = null, bool hasSymbolFont = false)
    {
        CoreUnicode.ClassifyFontSlots(text, slots, language, alternateLanguage, hasSymbolFont);
    }

    /// <summary>Cuts text into runs of one slot and one script, in text order.</summary>
    /// <param name="text">The text, UTF-16.</param>
    /// <param name="language">The run language (<c>lang</c>), a BCP 47 tag, or <see langword="null"/>.</param>
    /// <param name="alternateLanguage">The alternate run language (<c>altLang</c>), or <see langword="null"/>.</param>
    /// <param name="hasSymbolFont">Whether the run has an effective <c>a:sym</c> typeface.</param>
    /// <returns>The runs, which partition the text and are never empty; no run for empty text.</returns>
    internal static IReadOnlyList<FontSlotRun> Itemize(ReadOnlySpan<char> text, string? language = null, string? alternateLanguage = null, bool hasSymbolFont = false)
    {
        List<FontSlotRun> runs = [];
        Itemize(text, runs, language, alternateLanguage, hasSymbolFont);
        return runs;
    }

    /// <summary>Cuts text into runs of one slot and one script, in text order.</summary>
    /// <param name="text">The text, UTF-16.</param>
    /// <param name="runs">Receives the runs; it is cleared first, so that a caller can reuse one list.</param>
    /// <param name="language">The run language (<c>lang</c>), a BCP 47 tag, or <see langword="null"/>.</param>
    /// <param name="alternateLanguage">The alternate run language (<c>altLang</c>), or <see langword="null"/>.</param>
    /// <param name="hasSymbolFont">Whether the run has an effective <c>a:sym</c> typeface.</param>
    /// <exception cref="ArgumentNullException"><paramref name="runs"/> is <see langword="null"/>.</exception>
    internal static void Itemize(ReadOnlySpan<char> text, List<FontSlotRun> runs, string? language = null, string? alternateLanguage = null, bool hasSymbolFont = false)
    {
        ArgumentNullException.ThrowIfNull(runs);
        runs.Clear();
        if (text.IsEmpty)
        {
            return;
        }

        FontSlot[]? rented = null;
        Span<FontSlot> slots = text.Length <= StackLimit
            ? stackalloc FontSlot[StackLimit]
            : (rented = ArrayPool<FontSlot>.Shared.Rent(text.Length));
        try
        {
            slots = slots[..text.Length];
            CoreUnicode.ClassifyFontSlots(text, slots, language, alternateLanguage, hasSymbolFont);
            Cut(text, slots, runs);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<FontSlot>.Shared.Return(rented);
            }
        }
    }

    private static void Cut(ReadOnlySpan<char> text, ReadOnlySpan<FontSlot> slots, List<FontSlotRun> runs)
    {
        // Characters before the first one that has a script take that script: find it first.
        UnicodeScript current = UnicodeScript.Common;
        for (int i = 0; i < text.Length;)
        {
            _ = Rune.DecodeFromUtf16(text[i..], out Rune rune, out int length);
            UnicodeScript script = CoreUnicode.GetScript(rune.Value);
            if (HasOwnScript(script))
            {
                current = script;
                break;
            }

            i += length;
        }

        int start = 0;
        FontSlot runSlot = slots[0];
        UnicodeScript runScript = current;
        for (int i = 0; i < text.Length;)
        {
            _ = Rune.DecodeFromUtf16(text[i..], out Rune rune, out int length);
            UnicodeScript script = CoreUnicode.GetScript(rune.Value);
            if (HasOwnScript(script))
            {
                current = script;
            }

            FontSlot slot = slots[i];
            if (i > start && (slot != runSlot || current != runScript))
            {
                runs.Add(new FontSlotRun(start, i - start, runSlot, runScript));
                start = i;
                runSlot = slot;
                runScript = current;
            }

            i += length;
        }

        runs.Add(new FontSlotRun(start, text.Length - start, runSlot, runScript));
    }

    private static bool HasOwnScript(UnicodeScript script)
    {
        return script is not (UnicodeScript.Common or UnicodeScript.Inherited or UnicodeScript.Unknown);
    }
}

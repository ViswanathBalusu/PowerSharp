// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Text;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>A run of paragraphs with the same formatting.</summary>
/// <param name="Length">The number of characters, with the end of each paragraph.</param>
/// <param name="Level">The level, from 0 to 4.</param>
/// <param name="Values">What the text states.</param>
internal readonly record struct ParagraphRun(int Length, int Level, TextPFException Values);

/// <summary>A run of characters with the same formatting.</summary>
/// <param name="Length">The number of characters.</param>
/// <param name="Values">What the text states.</param>
/// <param name="Extension">The formatting that is in the extensions of the shape.</param>
internal readonly record struct CharacterRun(int Length, TextCFException Values, CharacterExtension Extension);

/// <summary>The formatting of a run that <c>StyleTextProp9Atom</c> and <c>StyleTextProp10Atom</c> have.</summary>
/// <param name="Bullet">The bullet of the paragraph.</param>
/// <param name="ComplexScriptFont">The index of the font plus one, or 0 for none.</param>
internal readonly record struct CharacterExtension(BulletExtension Bullet, int ComplexScriptFont);

/// <summary>A run of characters with the same language.</summary>
/// <param name="Length">The number of characters.</param>
/// <param name="Info">The language and the state of the spelling.</param>
internal readonly record struct LanguageRun(int Length, SpecialInfo Info);

/// <summary>The language of a run and the state of its spelling.</summary>
/// <param name="HasSpellingError">Whether the word is marked as wrong.</param>
/// <param name="Language">The LCID, or <see langword="null"/> for the default of the document.</param>
/// <param name="AlternateLanguage">The LCID of the other language, or <see langword="null"/>.</param>
/// <param name="Original">The bytes of a file that was read when they still say the same, else <see langword="null"/>.</param>
internal readonly record struct SpecialInfo(bool HasSpellingError, ushort? Language, ushort? AlternateLanguage, ReadOnlyMemory<byte>? Original);

/// <summary>
/// Writes the runs of a text: <c>StyleTextPropAtom</c>, <c>TextSpecialInfoAtom</c> and the two extensions of the shape data (FR-PPT-319).
/// </summary>
/// <remarks>
/// <b>Extensions.</b> The items of <c>StyleTextProp9Atom</c> belong to the runs of characters by a number of four bits in the style of the run: a new number means the next item. The
/// writer starts an item where the numbers, pictures or complex script fonts change, so that the item <c>n</c> has the number <c>n</c> modulo 16. The same number is the
/// <c>pp10runid</c> that ties the items of <c>StyleTextProp10Atom</c>.
/// </remarks>
internal static class StyleTextPropWriter
{
    private const int GroupShift = 10;
    private const uint RunIdBit = 1u << 20;
    private const uint ComplexScriptBit = 1u << 25;
    private const uint SpellFlag = 1;
    private const uint LanguageFlag = 2;
    private const uint AlternateLanguageFlag = 4;

    // What PowerPoint 16.0 writes for the default: the spelling is checked.
    private const ushort SpellingChecked = 2;

    /// <summary>Gives each run of characters the number of its item in the extensions.</summary>
    /// <param name="runs">The runs; their styles change.</param>
    /// <returns>The items, or none when no run has an extension.</returns>
    internal static List<CharacterExtension> AssignExtensions(List<CharacterRun> runs)
    {
        ArgumentNullException.ThrowIfNull(runs);
        var items = new List<CharacterExtension>();
        if (!runs.Exists(static run => run.Extension != default))
        {
            return items;
        }

        for (int i = 0; i < runs.Count; i++)
        {
            CharacterRun run = runs[i];
            if (i == 0 || run.Extension != runs[i - 1].Extension)
            {
                items.Add(run.Extension);
            }

            int group = ((items.Count - 1) % StyleTextProp9Mapper.GroupCount) << GroupShift;
            runs[i] = run with
            {
                Values = run.Values with
                {
                    Masks = (CFMasks)((uint)(run.Values.Masks & ~CFMasks.HasStyle) | (uint)group),
                    FontStyle = (ushort)((run.Values.FontStyle & ~(int)CFMasks.HasStyle) | group),
                },
            };
        }

        return items;
    }

    /// <summary>Writes the <c>StyleTextPropAtom</c>.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="paragraphs">The runs of paragraphs, which cover the text and its end.</param>
    /// <param name="characters">The runs of characters, which cover the same.</param>
    internal static void WriteRuns(RecordWriter writer, IReadOnlyList<ParagraphRun> paragraphs, IReadOnlyList<CharacterRun> characters)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(paragraphs);
        ArgumentNullException.ThrowIfNull(characters);
        writer.BeginAtom((ushort)RecordType.StyleTextPropAtom);
        foreach (ParagraphRun run in paragraphs)
        {
            writer.WriteUInt32((uint)run.Length);
            writer.WriteUInt16((ushort)run.Level);
            run.Values.Write(writer);
        }

        foreach (CharacterRun run in characters)
        {
            writer.WriteUInt32((uint)run.Length);
            run.Values.Write(writer);
        }

        writer.EndAtom();
    }

    /// <summary>Writes the <c>TextSpecialInfoAtom</c>.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="runs">The runs, which cover the text and its end.</param>
    internal static void WriteLanguages(RecordWriter writer, IReadOnlyList<LanguageRun> runs)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(runs);
        writer.BeginAtom((ushort)RecordType.TextSpecialInfoAtom);
        foreach ((int length, SpecialInfo info) in runs)
        {
            writer.WriteUInt32((uint)length);
            if (info.Original is { } original)
            {
                writer.Write(original.Span);
                continue;
            }

            writer.WriteUInt32(SpellFlag | (info.Language is null ? 0 : LanguageFlag) | (info.AlternateLanguage is null ? 0 : AlternateLanguageFlag));
            writer.WriteUInt16(info.HasSpellingError ? (ushort)1 : (ushort)0);
            if (info.Language is { } language)
            {
                writer.WriteUInt16(language);
            }

            if (info.AlternateLanguage is { } alternate)
            {
                writer.WriteUInt16(alternate);
            }
        }

        writer.EndAtom();
    }

    /// <summary>Writes the body of the <c>TextSpecialInfoDefaultAtom</c>.</summary>
    /// <param name="writer">The writer, in the atom.</param>
    /// <param name="language">The LCID, or 0.</param>
    internal static void WriteDefaultLanguage(RecordWriter writer, ushort language)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteUInt32(SpellFlag | LanguageFlag | AlternateLanguageFlag);
        writer.WriteUInt16(SpellingChecked);
        writer.WriteUInt16(language);
        writer.WriteUInt16(0);
    }

    /// <summary>Writes the <c>StyleTextProp9Atom</c>.</summary>
    /// <param name="writer">The writer, in the data of the <c>___PPT9</c> tag of a shape.</param>
    /// <param name="items">The items of the text.</param>
    internal static void WriteExtensions9(RecordWriter writer, IReadOnlyList<CharacterExtension> items)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(items);
        bool hasRunIds = HasComplexScript(items);
        writer.BeginAtom((ushort)RecordType.StyleTextProp9Atom);
        for (int i = 0; i < items.Count; i++)
        {
            items[i].Bullet.Write(writer);
            writer.WriteUInt32(hasRunIds ? RunIdBit : 0);
            if (hasRunIds)
            {
                writer.WriteUInt32((uint)(i % StyleTextProp9Mapper.GroupCount));
            }

            writer.WriteUInt32(0);
        }

        writer.EndAtom();
    }

    /// <summary>Writes the <c>StyleTextProp10Atom</c>.</summary>
    /// <param name="writer">The writer, in the data of the <c>___PPT10</c> tag of a shape.</param>
    /// <param name="items">The items of the text.</param>
    internal static void WriteExtensions10(RecordWriter writer, IReadOnlyList<CharacterExtension> items)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(items);
        writer.BeginAtom((ushort)RecordType.StyleTextProp10Atom);
        foreach (CharacterExtension item in items)
        {
            WriteCharacterExtension(writer, item.ComplexScriptFont == 0 ? FontTableBuilder.NoFont : (ushort)(item.ComplexScriptFont - 1));
        }

        writer.EndAtom();
    }

    /// <summary>Gets whether an item has a font for complex scripts, so that the shape needs a <c>StyleTextProp10Atom</c>.</summary>
    /// <param name="items">The items.</param>
    /// <returns><see langword="true"/> when one has.</returns>
    internal static bool HasComplexScript(IReadOnlyList<CharacterExtension> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        foreach (CharacterExtension item in items)
        {
            if (item.ComplexScriptFont != 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Writes a <c>TextCFException10</c>.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="complexScriptFont">The index of the font, or <see cref="FontTableBuilder.NoFont"/>.</param>
    internal static void WriteCharacterExtension(RecordWriter writer, ushort complexScriptFont)
    {
        ArgumentNullException.ThrowIfNull(writer);
        bool has = complexScriptFont != FontTableBuilder.NoFont;
        writer.WriteUInt32(has ? ComplexScriptBit : 0);
        if (has)
        {
            writer.WriteUInt16(complexScriptFont);
        }
    }
}

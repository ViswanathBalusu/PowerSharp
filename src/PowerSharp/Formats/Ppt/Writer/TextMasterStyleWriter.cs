// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Formats.Ppt.Text;
using PowerSharp.Globalization;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>The formatting that the text of a master gets in the file from the master, for each text type and level: what a text need not repeat.</summary>
internal sealed class TextStyleLevels
{
    /// <summary>The levels that the format has.</summary>
    internal const int LevelCount = StyleTextPropReader.LevelCount;

    private readonly (ParagraphValues Paragraph, CharacterValues Characters)[] _values =
        new (ParagraphValues, CharacterValues)[TextTables.TextTypeCount * LevelCount];

    /// <summary>Gives the values of a type, one for each level.</summary>
    /// <param name="type">The text type.</param>
    internal Span<(ParagraphValues Paragraph, CharacterValues Characters)> this[PptTextType type] => _values.AsSpan((int)type * LevelCount, LevelCount);
}

/// <summary>
/// Writes the text styles of a master (FR-PPT-320): <c>TextMasterStyleAtom</c> with the effective formatting of five levels, and the numbers, pictures and fonts for complex scripts
/// that later versions added as <c>TextMasterStyle9Atom</c> and <c>TextMasterStyle10Atom</c>. It also writes the defaults of the document environment.
/// </summary>
/// <remarks>
/// <para>
/// <b>Types.</b> Title, body and other text come from the text styles of the slide master, notes text from the notes master. The four derived types come from the layouts, as a reader of
/// the old format has nothing else: center title and center body from the first title layout, half and quarter body from the first placeholder of that size. A type without
/// such a placeholder adds nothing to its base type.
/// </para>
/// <para>
/// <b>Values.</b> The first level of a base type states every value, and each further level what differs from the level before (measured in the files of PowerPoint 16.0). A level of a
/// derived type states what differs from the same level of its base type. Levels six to nine are only in the round-trip records.
/// </para>
/// </remarks>
internal sealed class TextMasterStyleWriter
{
    // The text of a notes page in a file without a notes master (measured): 12 points with 30 % of a line before each paragraph.
    private const int NotesPoints = 12;
    private const int NotesSpaceBefore = 30_000;

    private static readonly PptTextType[] s_types =
    [
        PptTextType.Title, PptTextType.Body, PptTextType.Notes, PptTextType.Other,
        PptTextType.CenterBody, PptTextType.CenterTitle, PptTextType.HalfBody, PptTextType.QuarterBody,
    ];

    private readonly TextValueConverter _converter;
    private readonly Presentation _presentation;

    /// <summary>Initializes a new instance of the <see cref="TextMasterStyleWriter"/> class.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="converter">Converts the values.</param>
    internal TextMasterStyleWriter(Presentation presentation, TextValueConverter converter)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(converter);
        _presentation = presentation;
        _converter = converter;
    }

    /// <summary>Works out what the text of a master inherits in the file.</summary>
    /// <param name="master">The master.</param>
    /// <returns>The values.</returns>
    internal TextStyleLevels Create(SlideMaster master)
    {
        ArgumentNullException.ThrowIfNull(master);
        var result = new TextStyleLevels();
        Fill(result[PptTextType.Title], TextScope.OfPage(master, master.TextStyles.Title));
        Fill(result[PptTextType.Body], TextScope.OfPage(master, master.TextStyles.Body));
        Fill(result[PptTextType.Other], TextScope.OfPage(master, master.TextStyles.Other));
        Fill(result[PptTextType.Notes], CreateNotesScope(master));
        for (PptTextType type = PptTextType.CenterBody; type <= PptTextType.QuarterBody; type++)
        {
            if (FindSource(master, type) is { } body)
            {
                Fill(result[type], TextScope.Of(body));
            }
            else
            {
                result[TextTables.GetBaseType(type)].CopyTo(result[type]);
            }
        }

        return result;
    }

    /// <summary>Works out the default text style of the presentation, which the document environment has.</summary>
    /// <returns>The values, of the type <see cref="PptTextType.Other"/> only.</returns>
    internal TextStyleLevels CreateDefaults()
    {
        var result = new TextStyleLevels();
        Fill(result[PptTextType.Other], CreateDefaultScope(new ListStyle()));
        return result;
    }

    /// <summary>Writes the <c>TextMasterStyleAtom</c> of every type.</summary>
    /// <param name="writer">The writer, in the master.</param>
    /// <param name="levels">The values of the master.</param>
    internal static void WriteStyles(RecordWriter writer, TextStyleLevels levels)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(levels);
        foreach (PptTextType type in s_types)
        {
            WriteStyle(writer, levels, type);
        }
    }

    /// <summary>Writes the <c>TextMasterStyleAtom</c> of a type.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="levels">The values.</param>
    /// <param name="type">The type.</param>
    internal static void WriteStyle(RecordWriter writer, TextStyleLevels levels, PptTextType type)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(levels);
        ReadOnlySpan<(ParagraphValues Paragraph, CharacterValues Characters)> values = levels[type];
        PptTextType baseType = TextTables.GetBaseType(type);
        bool derived = baseType != type;

        // A title has one level.
        int count = type == PptTextType.CenterTitle ? 1 : values.Length;
        writer.BeginAtom((ushort)RecordType.TextMasterStyleAtom, instance: (ushort)type);
        writer.WriteUInt16((ushort)count);
        for (int level = 0; level < count; level++)
        {
            (ParagraphValues paragraph, CharacterValues characters) = values[level];
            if (derived)
            {
                writer.WriteUInt16((ushort)level);
            }
            else if (level == 0)
            {
                paragraph.Values.Write(writer);
                characters.Values.Write(writer);
                continue;
            }

            (ParagraphValues inheritedParagraph, CharacterValues inheritedCharacters) = derived ? levels[baseType][level] : values[level - 1];
            PFMasks forced = paragraph.Bullet != inheritedParagraph.Bullet ? PFMasks.HasBullet | PFMasks.BulletChar : PFMasks.None;
            TextValueConverter.Reduce(paragraph.Values, inheritedParagraph.Values, forced).Write(writer);
            TextValueConverter.Reduce(characters.Values, inheritedCharacters.Values, CFMasks.None).Write(writer);
        }

        writer.EndAtom();
    }

    /// <summary>Writes the <c>TextMasterStyle9Atom</c> of each type that has numbers or pictures as bullets.</summary>
    /// <param name="writer">The writer, in the data of a <c>___PPT9</c> tag.</param>
    /// <param name="levels">The values.</param>
    internal static void WriteExtensions9(RecordWriter writer, TextStyleLevels levels)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(levels);
        foreach (PptTextType type in s_types)
        {
            ReadOnlySpan<(ParagraphValues Paragraph, CharacterValues Characters)> values = levels[type];
            int count = 0;
            for (int level = 0; level < values.Length; level++)
            {
                count = values[level].Paragraph.Bullet != default ? level + 1 : count;
            }

            if (count == 0)
            {
                continue;
            }

            writer.BeginAtom((ushort)RecordType.TextMasterStyle9Atom, instance: (ushort)type);
            writer.WriteUInt16((ushort)count);
            foreach ((ParagraphValues paragraph, _) in values[..count])
            {
                paragraph.Bullet.Write(writer);
                writer.WriteUInt32(0);
            }

            writer.EndAtom();
        }
    }

    /// <summary>Writes the <c>TextMasterStyle10Atom</c> of each type that has a font for complex scripts.</summary>
    /// <param name="writer">The writer, in the data of a <c>___PPT10</c> tag.</param>
    /// <param name="levels">The values.</param>
    internal static void WriteExtensions10(RecordWriter writer, TextStyleLevels levels)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(levels);
        foreach (PptTextType type in s_types)
        {
            ReadOnlySpan<(ParagraphValues Paragraph, CharacterValues Characters)> values = levels[type];
            int count = 0;
            for (int level = 0; level < values.Length; level++)
            {
                count = values[level].Characters.ComplexScriptFont != FontTableBuilder.NoFont ? level + 1 : count;
            }

            if (count == 0)
            {
                continue;
            }

            writer.BeginAtom((ushort)RecordType.TextMasterStyle10Atom, instance: (ushort)type);
            writer.WriteUInt16((ushort)count);
            foreach ((_, CharacterValues characters) in values[..count])
            {
                StyleTextPropWriter.WriteCharacterExtension(writer, characters.ComplexScriptFont);
            }

            writer.EndAtom();
        }
    }

    /// <summary>Writes the text records of the document environment behind the font collection.</summary>
    /// <param name="writer">The writer, in the environment.</param>
    /// <param name="defaults">The default text style.</param>
    internal void WriteEnvironment(RecordWriter writer, TextStyleLevels defaults)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(defaults);
        ReadOnlySpan<(ParagraphValues Paragraph, CharacterValues Characters)> levels = defaults[PptTextType.Other];

        // A reader takes these for all levels, over the default style. A value that is not the same in all of them would change that style.
        CFMasks characters = CFMasks.Kumi | CFMasks.AnsiTypeface;
        PFMasks paragraph = PFMasks.Align | PFMasks.AnyWrapFlag | PFMasks.TextDirection;
        foreach ((ParagraphValues own, CharacterValues run) in levels[1..])
        {
            characters &= ~TextValueConverter.Reduce(run.Values, levels[0].Characters.Values, CFMasks.None).Masks;
            paragraph &= ~TextValueConverter.Reduce(own.Values, levels[0].Paragraph.Values, PFMasks.None).Masks;
        }

        writer.BeginAtom((ushort)RecordType.TextCharFormatExceptionAtom);
        (levels[0].Characters.Values with { Masks = characters, FontStyle = (ushort)(levels[0].Characters.Values.FontStyle & (ushort)CFMasks.Kumi) }).Write(writer);
        writer.EndAtom();
        writer.BeginAtom((ushort)RecordType.TextParagraphFormatExceptionAtom);
        writer.WriteUInt16(0);
        (levels[0].Paragraph.Values with { Masks = paragraph }).Write(writer);
        writer.EndAtom();
        writer.BeginAtom((ushort)RecordType.TextSpecialInfoDefaultAtom);
        StyleTextPropWriter.WriteDefaultLanguage(writer, GetLanguage(_presentation.TextOptions.DefaultLanguage));
        writer.EndAtom();
        WriteStyle(writer, defaults, PptTextType.Other);
    }

    /// <summary>Gives the number of a language.</summary>
    /// <param name="tag">The BCP 47 tag, or <see langword="null"/>.</param>
    /// <returns>The LCID, or 0 for a language that has none.</returns>
    internal static ushort GetLanguage(string? tag)
    {
        return tag is not null && LcidTable.TryGetLcid(tag, out ushort lcid) ? lcid : (ushort)0;
    }

    // The first placeholder in the order of the layouts whose text has the type.
    private static TextBody? FindSource(SlideMaster master, PptTextType type)
    {
        foreach (SlideLayout layout in master.Layouts)
        {
            foreach (Shape shape in layout.Shapes.Shapes)
            {
                if (shape is ITextBodyOwner { TextBody: { } body } && shape.Placeholder is not null && PptTextWriter.GetTextType(shape, PageKind.Layout) == type)
                {
                    return body;
                }
            }
        }

        return null;
    }

    private void Fill(Span<(ParagraphValues Paragraph, CharacterValues Characters)> target, TextScope scope)
    {
        for (int level = 0; level < target.Length; level++)
        {
            target[level] = _converter.ToLevel(scope, level);
        }
    }

    private TextScope CreateNotesScope(SlideMaster master)
    {
        if (_presentation.NotesMaster is { } notes)
        {
            return TextScope.OfPage(notes, notes.NotesStyle);
        }

        var style = new ListStyle();
        for (int level = 0; level < TextStyleLevels.LevelCount; level++)
        {
            ParagraphProperties properties = style.GetOrCreateLevel(level);
            properties.SpaceBefore = TextSpacing.FromPercent(new Ratio(NotesSpaceBefore));
            properties.DefaultRunProperties.Size = new Length(NotesPoints * Length.EmuPerPoint);
        }

        return TextScope.OfPage(master, style);
    }

    private TextScope CreateDefaultScope(ListStyle empty)
    {
        return _presentation.Masters.Count > 0
            ? TextScope.OfPage(_presentation.Masters[0], empty)
            : new TextScope { DefaultTextStyle = _presentation.DefaultTextStyle, Language = _presentation.TextOptions.DefaultLanguage ?? TextDefaults.Language };
    }
}

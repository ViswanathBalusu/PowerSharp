// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Pictures;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Ppt.Text;

/// <summary>The text styles of a master, or those that the document gives every master.</summary>
internal sealed class MasterTextStyleSet
{
    private readonly List<TextMasterStyleLevel>?[] _styles = new List<TextMasterStyleLevel>?[TextTables.TextTypeCount];
    private readonly byte[]?[] _styles9 = new byte[]?[TextTables.TextTypeCount];
    private readonly byte[]?[] _styles10 = new byte[]?[TextTables.TextTypeCount];

    /// <summary>Initializes a set without styles.</summary>
    /// <param name="table">The levels that text builds on.</param>
    internal MasterTextStyleSet(TextStyleTable table)
    {
        Table = table;
    }

    /// <summary>Gets the margins and bullets of the levels.</summary>
    internal TextStyleTable Table { get; }

    /// <summary>Tells whether the set has a style for a type.</summary>
    /// <param name="type">The text type.</param>
    /// <returns><see langword="true"/> when it has.</returns>
    internal bool Has(PptTextType type)
    {
        // The number comes from the file, which can be damaged.
        return (uint)type < (uint)_styles.Length && _styles[(int)type] is not null;
    }

    /// <summary>Takes a <c>TextMasterStyleAtom</c>, <c>TextMasterStyle9Atom</c> or <c>TextMasterStyle10Atom</c>; the first of a type counts.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="record">The record.</param>
    internal void Add(RecordReader reader, in RecordEntry record)
    {
        uint instance = record.Header.Instance;
        if (!TextTables.IsTextType(instance))
        {
            return;
        }

        switch (record.Header.Type)
        {
            case (ushort)RecordType.TextMasterStyleAtom:
                _styles[instance] ??= TextMasterStyleMapper.Read(TextAtomCursor.ToSpan(reader.Body(record)), (PptTextType)instance);
                break;
            case (ushort)RecordType.TextMasterStyle9Atom:
                _styles9[instance] ??= reader.Body(record).ToArray();
                break;
            case (ushort)RecordType.TextMasterStyle10Atom:
                _styles10[instance] ??= reader.Body(record).ToArray();
                break;
            default:
                break;
        }
    }

    /// <summary>Takes the styles in the PP9 and PP10 programmable tags of a container.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="tags">The <c>ProgTags</c> container.</param>
    internal void AddTags(RecordReader reader, in RecordEntry tags)
    {
        foreach (RecordEntry record in TextExtensionMapper.ReadTags(reader, tags))
        {
            Add(reader, record);
        }
    }

    /// <summary>Takes the PP9 and PP10 styles of another set where this one has none.</summary>
    /// <param name="defaults">The styles of the document.</param>
    internal void Inherit(MasterTextStyleSet defaults)
    {
        for (int i = 0; i < _styles.Length; i++)
        {
            _styles9[i] ??= defaults._styles9[i];
            _styles10[i] ??= defaults._styles10[i];
        }
    }

    /// <summary>Declares the style of a type.</summary>
    /// <param name="type">The text type.</param>
    /// <param name="target">The list style.</param>
    /// <param name="context">The context of the load.</param>
    /// <param name="pictures">Gives a picture bullet.</param>
    internal void Apply(PptTextType type, ListStyle target, TextMappingContext context, Func<int, ImageReference?>? pictures)
    {
        if (_styles[(int)type] is not { } levels)
        {
            return;
        }

        TextMasterStyleMapper.Apply(levels, type, target, Table, context);
        if (_styles9[(int)type] is { } data9)
        {
            TextMasterStyleMapper.Apply9(data9, type, target, Table, pictures);
        }

        if (_styles10[(int)type] is { } data10)
        {
            TextMasterStyleMapper.Apply10(data10, target, context);
        }
    }

    /// <summary>Computes the levels of all types, for a master whose styles no list style shows.</summary>
    /// <param name="context">The context of the load.</param>
    /// <param name="pictures">Gives the picture bullets, or <see langword="null"/>.</param>
    internal void CompleteTable(TextMappingContext context, Func<int, ImageReference?>? pictures)
    {
        for (PptTextType type = PptTextType.Title; type < PptTextType.CenterBody; type++)
        {
            Apply(type, new ListStyle(), context, pictures);
        }

        CompleteTable(context);
    }

    /// <summary>Brings the levels of the types 5 to 8 up to date, whose styles differ from those of the title and body.</summary>
    /// <param name="context">The context of the load.</param>
    internal void CompleteTable(TextMappingContext context)
    {
        Table.InheritBaseTypes();
        for (int type = (int)PptTextType.CenterBody; type < _styles.Length; type++)
        {
            if (_styles[type] is { } levels)
            {
                TextMasterStyleMapper.Apply(levels, (PptTextType)type, null, Table, context);
            }
        }
    }
}

/// <summary>The text defaults of the document.</summary>
/// <param name="Styles">The styles that masters inherit.</param>
/// <param name="Pictures">Gives the picture bullet of an index.</param>
internal sealed record DocumentTextDefaults(MasterTextStyleSet Styles, Func<int, ImageReference?>? Pictures);

/// <summary>
/// Maps the text defaults of the <c>DocumentTextInfoContainer</c> to the default text style of the presentation (T22.07.01, FR-PPT-041): the style of
/// other text, then the default paragraph and character formatting, which override it on every level, the default ruler and the default language.
/// </summary>
internal static class TextDefaultsMapper
{
    /// <summary>Reads the defaults.</summary>
    /// <param name="reader">The reader of the document container.</param>
    /// <param name="environment">The environment, or <see langword="null"/>.</param>
    /// <param name="documentTags">The PP9 and PP10 data of the document, in which its master styles are.</param>
    /// <param name="target">The default text style of the presentation.</param>
    /// <param name="context">The context of the load.</param>
    /// <param name="pictures">Gives a picture bullet.</param>
    /// <returns>The defaults for the masters.</returns>
    internal static DocumentTextDefaults Apply(
        RecordReader reader,
        RecordEntry? environment,
        DocInfoList documentTags,
        ListStyle target,
        TextMappingContext context,
        Func<int, ImageReference?>? pictures)
    {
        var styles = new MasterTextStyleSet(new TextStyleTable());
        var defaults = new DocumentTextDefaults(styles, pictures);
        foreach (string tag in TextExtensionMapper.TagNames)
        {
            if (documentTags.FindTag(tag)?.Data is { } data)
            {
                foreach (RecordEntry record in reader.Walk(data.BodyOffset, data.EndOffset))
                {
                    styles.Add(reader, record);
                }
            }
        }

        if (environment is not { } container)
        {
            return defaults;
        }

        TextPFException? paragraph = null;
        TextCFException? characters = null;
        TextSpecialInfo? special = null;
        TextRuler? ruler = null;
        foreach (RecordEntry record in reader.Children(container))
        {
            switch (record.Header.Type)
            {
                case (ushort)RecordType.TextMasterStyleAtom:
                    styles.Add(reader, record);
                    break;
                case (ushort)RecordType.TextCharFormatExceptionAtom:
                    var characterCursor = new TextAtomCursor(TextAtomCursor.ToSpan(reader.Body(record)));
                    characters = TextCFException.Read(ref characterCursor);
                    break;
                case (ushort)RecordType.TextParagraphFormatExceptionAtom:
                    var paragraphCursor = new TextAtomCursor(TextAtomCursor.ToSpan(reader.Body(record)));
                    _ = paragraphCursor.ReadUInt16();
                    paragraph = TextPFException.Read(ref paragraphCursor);
                    break;
                case (ushort)RecordType.TextSpecialInfoDefaultAtom:
                    var specialCursor = new TextAtomCursor(TextAtomCursor.ToSpan(reader.Body(record)));
                    special = TextSpecialInfo.Read(ref specialCursor);
                    break;
                case (ushort)RecordType.DefaultRulerAtom:
                    ruler = TextRuler.Read(TextAtomCursor.ToSpan(reader.Body(record)));
                    break;
                default:
                    break;
            }
        }

        styles.Apply(PptTextType.Other, target, context, pictures);
        Span<TextLevelState> levels = styles.Table[PptTextType.Other];
        if (ruler is not null)
        {
            TextRulerMapper.Apply(ruler, target, levels);
        }

        for (int level = 0; level < levels.Length; level++)
        {
            if (paragraph is null && characters is null && special is null)
            {
                break;
            }

            ParagraphProperties properties = target.GetOrCreateLevel(level);
            if (paragraph is { } pf)
            {
                TextPFExceptionMapper.Apply(pf, properties, ref levels[level], context);
            }

            if (characters is { } cf)
            {
                TextCFExceptionMapper.Apply(cf, properties.DefaultRunProperties, context);
            }

            if (special is not null)
            {
                SpecialInfoMapper.Apply(special, properties.DefaultRunProperties);
            }
        }

        return defaults;
    }
}

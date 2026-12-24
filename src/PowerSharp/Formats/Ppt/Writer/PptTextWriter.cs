// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Equations;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Formats.Ppt.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>
/// Turns the text of shapes into the records of the client text box (FR-PPT-319).
/// </summary>
/// <remarks>
/// <para>
/// <b>Place.</b> The text of every shape, placeholders included, is in the client text box of the shape, as PowerPoint 16.0 writes it: none of the measured files has text in the slide
/// list or an <c>OutlineTextRefAtom</c>. [MS-PPT] allows both.
/// </para>
/// <para>
/// <b>Formatting.</b> The runs state what differs from the text styles of the master in the same file, and what they declare themselves. So the text looks the same for a reader
/// that knows only those styles, also where the formatting comes from a layout or the shape.
/// </para>
/// <para>
/// <b>Margins and tabs.</b> [MS-PPT] does not allow them in the runs. The ruler of the text has them, one indent for each level and one set of tab stops for the whole text; when paragraphs
/// of a level differ, the first one counts.
/// </para>
/// </remarks>
internal sealed class PptTextWriter
{
    /// <summary>What stands for a field in the text; the reader puts the value of the field there.</summary>
    internal const char MetaCharacter = '*';

    private const int MaxLevel = TextStyleLevels.LevelCount - 1;
    private const ushort NoProofing = 0x0400;
    private const int CustomFormatBytes = 128;

    private readonly TextValueConverter _converter;
    private readonly PptContentStage _stage;
    private readonly Func<MathItem, string> _math;

    /// <summary>Initializes a new instance of the <see cref="PptTextWriter"/> class.</summary>
    /// <param name="converter">Converts the formatting.</param>
    /// <param name="stage">Writes the actions of links.</param>
    /// <param name="math">Gives the text of an equation.</param>
    internal PptTextWriter(TextValueConverter converter, PptContentStage stage, Func<MathItem, string> math)
    {
        ArgumentNullException.ThrowIfNull(converter);
        ArgumentNullException.ThrowIfNull(stage);
        ArgumentNullException.ThrowIfNull(math);
        _converter = converter;
        _stage = stage;
        _math = math;
    }

    /// <summary>Gives the type of the text of a shape.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="page">The kind of its page.</param>
    /// <returns>The type.</returns>
    internal static PptTextType GetTextType(Shape shape, PageKind page)
    {
        ArgumentNullException.ThrowIfNull(shape);
        if (shape.Placeholder is not { } marker)
        {
            return PptTextType.Other;
        }

        if (page is PageKind.NotesSlide or PageKind.NotesMaster)
        {
            return marker.Type == PlaceholderType.Body ? PptTextType.Notes : PptTextType.Other;
        }

        return marker.Type switch
        {
            PlaceholderType.CenteredTitle => PptTextType.CenterTitle,
            PlaceholderType.Subtitle => PptTextType.CenterBody,
            _ => PlaceholderChain.GetTextStyleClass(marker.Type) switch
            {
                TextStyleClass.Title => PptTextType.Title,
                TextStyleClass.Body when page == PageKind.Master => PptTextType.Body,
                TextStyleClass.Body => marker.Size switch
                {
                    PlaceholderSize.Half => PptTextType.HalfBody,
                    PlaceholderSize.Quarter => PptTextType.QuarterBody,
                    _ => PptTextType.Body,
                },
                _ => PptTextType.Other,
            },
        };
    }

    /// <summary>Works out the records of a text.</summary>
    /// <param name="body">The text.</param>
    /// <param name="type">Its type.</param>
    /// <param name="styles">What the master gives the text.</param>
    /// <param name="page">The kind of the page.</param>
    /// <returns>The text, ready to be written.</returns>
    internal PptShapeText Create(TextBody body, PptTextType type, TextStyleLevels styles, PageKind page)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(styles);
        var builder = new Builder(_converter, body, styles[type].ToArray(), page, _math);
        builder.Read();
        return builder.ToText(type, _stage);
    }

    private static RunProperties? PropertiesOf(InlineItem item)
    {
        return item switch
        {
            Run run => run.Properties,
            TextField field => field.Properties,
            LineBreak lineBreak => lineBreak.Properties,
            _ => null,
        };
    }

    private sealed class Builder
    {
        private readonly TextValueConverter _converter;
        private readonly TextBody _body;
        private readonly (ParagraphValues Paragraph, CharacterValues Characters)[] _styles;
        private readonly PageKind _page;
        private readonly Func<MathItem, string> _math;
        private readonly StringBuilder _text = new();
        private readonly List<ParagraphRun> _paragraphs = [];
        private readonly List<CharacterRun> _characters = [];
        private readonly List<LanguageRun> _languages = [];
        private readonly List<MetaRecord> _meta = [];
        private readonly List<LinkRange> _links = [];
        private readonly (short Left, short Indent)?[] _margins = new (short, short)?[TextStyleLevels.LevelCount];
        private ushort? _defaultTabSize;
        private PptTabStop[]? _tabStops;

        internal Builder(TextValueConverter converter, TextBody body, (ParagraphValues Paragraph, CharacterValues Characters)[] styles, PageKind page, Func<MathItem, string> math)
        {
            _converter = converter;
            _body = body;
            _styles = styles;
            _page = page;
            _math = math;
        }

        internal void Read()
        {
            for (int i = 0; i < _body.Paragraphs.Count; i++)
            {
                Read(_body.Paragraphs[i], isLast: i == _body.Paragraphs.Count - 1);
            }

            if (_paragraphs.Count == 0)
            {
                Add(new ParagraphRun(1, 0, default));
                Add(new CharacterRun(1, default, default));
                Add(new LanguageRun(1, default));
            }
        }

        internal PptShapeText ToText(PptTextType type, PptContentStage stage)
        {
            // Only the levels whose margins differ from the style need the ruler.
            for (int level = 0; level < _margins.Length; level++)
            {
                TextPFException known = _styles[level].Paragraph.Values;
                if (_margins[level] == (known.LeftMargin, known.Indent))
                {
                    _margins[level] = null;
                }
            }

            return new PptShapeText(stage)
            {
                Type = type,
                IsMasterBody = _page == PageKind.Master ? type is PptTextType.Title or PptTextType.Body : _page == PageKind.NotesMaster && type == PptTextType.Notes,
                Text = _text.ToString(),
                Extensions = StyleTextPropWriter.AssignExtensions(_characters),
                Paragraphs = _paragraphs,
                Characters = _characters,
                Languages = _languages,
                Meta = _meta,
                Links = _links,
                Margins = _margins,
                DefaultTabSize = _defaultTabSize,
                TabStops = _tabStops,
                Bookmarks = FindBookmarks(),
                SmartTags = PreservedRecords.Find(_body, TextExtensionMapper.Style11RecordName),
            };
        }

        private List<ReadOnlyMemory<byte>> FindBookmarks()
        {
            var result = new List<ReadOnlyMemory<byte>>();
            if (_body.PreservedOrNull is { } preserved)
            {
                foreach (PreservedPayload payload in preserved)
                {
                    if (payload.Format == PreservedFormat.Ppt && payload.LocalName == TextBodyFiller.BookmarkRecordName)
                    {
                        result.Add(payload.Data);
                    }
                }
            }

            return result;
        }

        private void Read(Paragraph paragraph, bool isLast)
        {
            int start = _text.Length;
            int level = Math.Min(paragraph.Level, MaxLevel);
            (ParagraphValues inherited, _) = _styles[level];
            var query = TextQuery.Of(paragraph, null);
            ParagraphValues values = _converter.ToParagraph(query, BulletResolver.Resolve(paragraph, query));
            PFMasks declared = TextValueConverter.GetDeclared(paragraph.Properties);
            if (values.Bullet != inherited.Bullet)
            {
                declared |= PFMasks.HasBullet | PFMasks.BulletChar;
            }

            TextPFException written = TextValueConverter.Reduce(values.Values, inherited.Values, declared);
            ReadRuler(values.Values, inherited.Values, level);
            written = written with { Masks = written.Masks & ~TextValueConverter.RulerBits };

            // A bullet character in the runs would replace the number of the style, so the number goes with it.
            BulletExtension bullet = written.Has(PFMasks.HasBullet | PFMasks.BulletChar) ? values.Bullet : default;
            RunProperties? last = null;
            foreach (InlineItem item in paragraph.Items)
            {
                int position = _text.Length;
                Append(item);
                if (_text.Length == position)
                {
                    continue;
                }

                RunProperties? properties = PropertiesOf(item);
                last = item is Run ? properties : null;
                AddCharacters(_text.Length - position, query, properties, level, bullet);
                AddLinks(position, properties);
            }

            // PowerPoint gives the end of a paragraph the formatting of its last run.
            AddCharacters(1, query, last ?? paragraph.EndProperties, level, bullet);
            Add(new ParagraphRun(_text.Length - start + 1, level, written));
            if (!isLast)
            {
                _ = _text.Append('\r');
            }
        }

        private void ReadRuler(in TextPFException values, in TextPFException inherited, int level)
        {
            _margins[level] ??= (values.LeftMargin, values.Indent);
            if (_defaultTabSize is null && values.DefaultTabSize != inherited.DefaultTabSize)
            {
                _defaultTabSize = values.DefaultTabSize;
            }

            if (_tabStops is null && !(values.TabStops ?? []).AsSpan().SequenceEqual(inherited.TabStops ?? []))
            {
                _tabStops = values.TabStops;
            }
        }

        private void AddCharacters(int length, TextQuery query, RunProperties? properties, int level, BulletExtension bullet)
        {
            // The color and the underline of a link are not formatting of the run: every reader adds them again.
            RunProperties? formatting = properties;
            if (properties?.ClickHyperlink is not null || properties?.HoverHyperlink is not null)
            {
                formatting = properties.Clone();
                formatting.ClickHyperlink = null;
                formatting.HoverHyperlink = null;
            }

            bool? emboss = properties is not null && PreservedRecords.Find(properties, TextCFExceptionMapper.EmbossRecordName) is { Length: > 0 } data ? data.Span[0] != 0 : null;
            EffectiveRunProperties effective = RunChains.Resolve(query.WithRun(formatting));
            CharacterValues values = _converter.ToCharacters(effective, query.Scope.Theme, emboss == true);
            CharacterValues inherited = _styles[level].Characters;
            CFMasks declared = (formatting is null ? CFMasks.None : TextValueConverter.GetDeclared(formatting)) | (emboss is null ? CFMasks.None : CFMasks.Emboss);
            TextCFException written = TextValueConverter.Reduce(values.Values, inherited.Values, declared);
            int font = values.ComplexScriptFont != FontTableBuilder.NoFont && (values.ComplexScriptFont != inherited.ComplexScriptFont || properties?.ComplexScript is not null)
                ? values.ComplexScriptFont + 1
                : 0;
            Add(new CharacterRun(length, written, new CharacterExtension(bullet, font)));
            Add(new LanguageRun(length, GetLanguage(query, effective, properties)));
        }

        private static SpecialInfo GetLanguage(TextQuery query, EffectiveRunProperties effective, RunProperties? properties)
        {
            ushort? language = null;
            if (effective.NoProof)
            {
                language = NoProofing;
            }
            else if (properties?.Language is not null || !string.Equals(effective.Language, query.Scope.Language, StringComparison.OrdinalIgnoreCase))
            {
                language = TextMasterStyleWriter.GetLanguage(effective.Language) is not 0 and ushort value ? value : null;
            }

            ushort? alternate = TextMasterStyleWriter.GetLanguage(effective.AlternateLanguage) is not 0 and ushort other ? other : null;
            bool error = properties?.SpellingError == true;
            if (properties is not null && PreservedRecords.Find(properties, SpecialInfoMapper.RecordName) is { } original)
            {
                var cursor = new TextAtomCursor(original.Span);
                var read = TextSpecialInfo.Read(ref cursor);
                if (read.Language == language && read.AlternateLanguage == alternate && ((read.Spelling ?? 0) & 1) == (error ? 1 : 0))
                {
                    return new SpecialInfo(error, language, alternate, original);
                }
            }

            return new SpecialInfo(error, language, alternate, null);
        }

        private void Append(InlineItem item)
        {
            switch (item)
            {
                case Run run:
                    _ = _text.Append(run.Text);
                    break;
                case LineBreak:
                    _ = _text.Append('\v');
                    break;
                case TextField field when TryCreateMeta(field) is { } meta:
                    _meta.Add(meta);
                    _ = _text.Append(MetaCharacter);
                    break;
                case TextField field:
                    _ = _text.Append(TextBodyFiller.ToRunText(field.CachedText));
                    break;
                case MathItem math:
                    _ = _text.Append(TextBodyFiller.ToRunText(_math(math)));
                    break;
                default:
                    var text = new StringBuilder();
                    item.AppendAgentText(text);
                    _ = _text.Append(TextBodyFiller.ToRunText(text.ToString()));
                    break;
            }
        }

        private MetaRecord? TryCreateMeta(TextField field)
        {
            int position = _text.Length;
            bool isMaster = _page is PageKind.Master or PageKind.Layout or PageKind.NotesMaster or PageKind.HandoutMaster;
            switch (field.Type.Kind)
            {
                case FieldKind.SlideNumber:
                    return new MetaRecord(RecordType.SlideNumberMetaCharAtom, position, null);
                case FieldKind.Header when isMaster:
                    return new MetaRecord(RecordType.HeaderMetaCharAtom, position, null);
                case FieldKind.Footer when isMaster:
                    return new MetaRecord(RecordType.FooterMetaCharAtom, position, null);
                case FieldKind.DateTime:
                    if (PreservedRecords.Find(field, MetaCharacterMapper.CustomFormatRecordName) is { } custom)
                    {
                        byte[] format = new byte[CustomFormatBytes];
                        custom.Span[..Math.Min(custom.Length, CustomFormatBytes - 2)].CopyTo(format);
                        return new MetaRecord(RecordType.RtfDateTimeMetaCharAtom, position, format);
                    }

                    // The date of a master follows the header and footer settings of the document, which have the format of the figure date.
                    if (isMaster && field.Type.DateTimeFormatNumber is null)
                    {
                        return new MetaRecord(RecordType.GenericDateMetaCharAtom, position, null);
                    }

                    int index = field.Type.DateTimeFormatNumber is { } number and >= 1 and <= MetaCharacterMapper.DateFormatCount ? number - 1 : MetaCharacterMapper.DateFormatCount;
                    return new MetaRecord(RecordType.DateTimeMetaCharAtom, position, [(byte)index, 0, 0, 0]);
                default:
                    return null;
            }
        }

        private void AddLinks(int position, RunProperties? properties)
        {
            AddLink(position, properties?.ClickHyperlink, isHover: false);
            AddLink(position, properties?.HoverHyperlink, isHover: true);
        }

        private void AddLink(int position, Hyperlink? link, bool isHover)
        {
            if (link is null)
            {
                return;
            }

            int previous = _links.FindLastIndex(range => range.IsHover == isHover);
            if (previous >= 0 && _links[previous].End == position && _links[previous].Link.Equals(link))
            {
                _links[previous] = _links[previous] with { End = _text.Length };
            }
            else
            {
                _links.Add(new LinkRange(position, _text.Length, link, isHover));
            }
        }

        private void Add(ParagraphRun run)
        {
            if (_paragraphs.Count > 0 && _paragraphs[^1] is var last && last.Level == run.Level && HasSameBytes(last.Values, run.Values))
            {
                _paragraphs[^1] = last with { Length = last.Length + run.Length };
            }
            else
            {
                _paragraphs.Add(run);
            }
        }

        private void Add(CharacterRun run)
        {
            if (_characters.Count > 0 && _characters[^1] is var last && last.Extension == run.Extension && HasSameBytes(last.Values, run.Values))
            {
                _characters[^1] = last with { Length = last.Length + run.Length };
            }
            else
            {
                _characters.Add(run);
            }
        }

        private void Add(LanguageRun run)
        {
            if (_languages.Count > 0 && _languages[^1] is var last && last.Info == run.Info)
            {
                _languages[^1] = last with { Length = last.Length + run.Length };
            }
            else
            {
                _languages.Add(run);
            }
        }

        // The values have more than their masks name, and only the named ones are written.
        private static bool HasSameBytes(in TextPFException a, in TextPFException b)
        {
            return a.Masks == b.Masks && TextValueConverter.Reduce(a, b, PFMasks.None) is var difference && (difference.Masks & a.Masks) == PFMasks.None;
        }

        private static bool HasSameBytes(in TextCFException a, in TextCFException b)
        {
            return a.Masks == b.Masks && (TextValueConverter.Reduce(a, b, CFMasks.None).Masks & a.Masks) == CFMasks.None;
        }
    }
}

/// <summary>A meta character of a text: its record and what follows the position in it.</summary>
internal readonly record struct MetaRecord(RecordType Type, int Position, byte[]? Data);

/// <summary>The characters that have a link.</summary>
internal readonly record struct LinkRange(int Begin, int End, Hyperlink Link, bool IsHover);

/// <summary>The records of the text of a shape: <see cref="WriteTextBox"/> writes the client text box, and <see cref="WriteTags"/> what belongs to the shape data before it.</summary>
internal sealed class PptShapeText
{
    private readonly PptContentStage _stage;

    internal PptShapeText(PptContentStage stage)
    {
        _stage = stage;
    }

    internal required PptTextType Type { get; init; }

    internal required bool IsMasterBody { get; init; }

    internal required string Text { get; init; }

    internal required List<CharacterExtension> Extensions { get; init; }

    internal required List<ParagraphRun> Paragraphs { get; init; }

    internal required List<CharacterRun> Characters { get; init; }

    internal required List<LanguageRun> Languages { get; init; }

    internal required List<MetaRecord> Meta { get; init; }

    internal required List<LinkRange> Links { get; init; }

    internal required (short Left, short Indent)?[] Margins { get; init; }

    internal required ushort? DefaultTabSize { get; init; }

    internal required PptTabStop[]? TabStops { get; init; }

    internal required List<ReadOnlyMemory<byte>> Bookmarks { get; init; }

    internal required ReadOnlyMemory<byte>? SmartTags { get; init; }

    /// <summary>Gets a value indicating whether <see cref="WriteTags"/> writes records.</summary>
    internal bool HasTags => Extensions.Count > 0 || SmartTags is not null;

    /// <summary>Writes the <c>ProgBinaryTag</c> containers of the text extensions.</summary>
    /// <param name="writer">The writer, in the <c>ProgTags</c> of the client data.</param>
    internal void WriteTags(RecordWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (Extensions.Count > 0)
        {
            ProgTagWriter.BeginBinary(writer, ProgTagWriter.Tag9);
            StyleTextPropWriter.WriteExtensions9(writer, Extensions);
            ProgTagWriter.EndBinary(writer);
            if (StyleTextPropWriter.HasComplexScript(Extensions))
            {
                ProgTagWriter.BeginBinary(writer, ProgTagWriter.Tag10);
                StyleTextPropWriter.WriteExtensions10(writer, Extensions);
                ProgTagWriter.EndBinary(writer);
            }
        }

        if (SmartTags is { } smartTags)
        {
            ProgTagWriter.BeginBinary(writer, ProgTagWriter.Tag11);
            writer.WriteAtom((ushort)RecordType.StyleTextProp11Atom, smartTags.Span);
            ProgTagWriter.EndBinary(writer);
        }
    }

    /// <summary>Writes the <c>OfficeArtClientTextbox</c>.</summary>
    /// <param name="writer">The writer, in the container of the shape.</param>
    internal void WriteTextBox(RecordWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.BeginContainer((ushort)RecordType.OfficeArtClientTextbox);
        Span<byte> number = stackalloc byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32LittleEndian(number, (uint)Type);
        writer.WriteAtom((ushort)RecordType.TextHeaderAtom, number);
        WriteCharacters(writer);
        if (HasRuns())
        {
            StyleTextPropWriter.WriteRuns(writer, Paragraphs, Characters);
        }
        else if (IsMasterBody && Text.Length > 0)
        {
            writer.BeginAtom((ushort)RecordType.MasterTextPropAtom);
            foreach (ParagraphRun run in Paragraphs)
            {
                writer.WriteUInt32((uint)run.Length);
                writer.WriteUInt16((ushort)run.Level);
            }

            writer.EndAtom();
        }

        foreach (MetaRecord meta in Meta)
        {
            writer.BeginAtom((ushort)meta.Type);
            writer.WriteUInt32((uint)meta.Position);
            writer.Write(meta.Data ?? []);
            writer.EndAtom();
        }

        foreach (ReadOnlyMemory<byte> bookmark in Bookmarks)
        {
            writer.WriteAtom((ushort)RecordType.TextBookmarkAtom, bookmark.Span);
        }

        if (Text.Length > 0 || Languages.Exists(static run => run.Info != default))
        {
            StyleTextPropWriter.WriteLanguages(writer, Languages);
        }

        WriteLinks(writer);
        WriteRuler(writer);
        writer.EndContainer();
    }

    // The characters up to U+00FF have one byte each when no other is in the text.
    private void WriteCharacters(RecordWriter writer)
    {
        if (Text.Length == 0)
        {
            return;
        }

        bool narrow = Text.AsSpan().IndexOfAnyExceptInRange('\0', '\u00FF') < 0;
        writer.BeginAtom((ushort)(narrow ? RecordType.TextBytesAtom : RecordType.TextCharsAtom));
        foreach (char c in Text)
        {
            if (narrow)
            {
                writer.WriteByte((byte)c);
            }
            else
            {
                writer.WriteUInt16(c);
            }
        }

        writer.EndAtom();
    }

    private bool HasRuns()
    {
        return Characters.Exists(static run => run.Values.Masks != CFMasks.None)
            || Paragraphs.Exists(run => run.Values.Masks != PFMasks.None || (run.Level > 0 && !IsMasterBody));
    }

    private void WriteLinks(RecordWriter writer)
    {
        foreach (LinkRange link in Links)
        {
            ushort instance = link.IsHover ? (ushort)1 : (ushort)0;
            if (_stage.WriteInteractiveInfo(writer, link.Link, link.IsHover))
            {
                writer.BeginAtom((ushort)RecordType.TextInteractiveInfoAtom, instance: instance);
                writer.WriteUInt32((uint)link.Begin);
                writer.WriteUInt32((uint)link.End);
                writer.EndAtom();
            }
        }
    }

    private void WriteRuler(RecordWriter writer)
    {
        uint flags = (DefaultTabSize is null ? 0u : 1u) | (TabStops is null ? 0u : 4u);
        for (int level = 0; level < Margins.Length; level++)
        {
            flags |= Margins[level] is null ? 0u : (1u << (3 + level)) | (1u << (8 + level));
        }

        if (flags == 0)
        {
            return;
        }

        writer.BeginAtom((ushort)RecordType.TextRulerAtom);
        writer.WriteUInt32(flags);
        if (DefaultTabSize is { } size)
        {
            writer.WriteUInt16(size);
        }

        if (TabStops is { } tabs)
        {
            PptTabStop.WriteAll(writer, tabs);
        }

        foreach ((short Left, short Indent)? margin in Margins)
        {
            if (margin is { } value)
            {
                writer.WriteInt16(value.Left);
                writer.WriteInt16(value.Indent);
            }
        }

        writer.EndAtom();
    }
}

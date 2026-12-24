// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Xml;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Values;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Pptx.Text;

/// <summary>What <see cref="RunPropertiesReader.Read"/> read that <see cref="RunProperties"/> cannot hold.</summary>
/// <param name="ClickExtensions">
/// The <c>a:ext</c> elements of <c>a:hlinkClick/a:extLst</c> that the hyperlink mapping does not model, each as the raw XML of the file in file order (see
/// <see cref="HyperlinkRead.Extensions"/>); empty when there is no click link or it has none. A <see cref="Hyperlink"/> has no place for them, so the caller that owns the
/// run keeps them and gives them back to the writer (AP2).
/// </param>
/// <param name="HoverExtensions">The same for <c>a:hlinkMouseOver</c>.</param>
internal readonly record struct RunPropertiesReadResult(ImmutableArray<string> ClickExtensions, ImmutableArray<string> HoverExtensions)
{
    /// <summary>Gets the result of properties whose hyperlinks have no extensions to keep.</summary>
    public static RunPropertiesReadResult None => new([], []);
}

/// <summary>
/// Reads <c>a:rPr</c>, <c>a:defRPr</c> and <c>a:endParaRPr</c> (<c>CT_TextCharacterProperties</c>) into a <see cref="RunProperties"/> (spec 11 section 5.3, SR-TXT-080 to SR-TXT-093,
/// SR-TXT-096, SR-TXT-098 to SR-TXT-103, SR-TXT-162 to SR-TXT-164, SR-TXT-167). One reader serves the three element names, as the one model type does.
/// </summary>
/// <remarks>
/// <para>
/// <b>Position.</b> <see cref="Read"/> is called with the reader on the start tag of the element, whatever its name, and returns with the reader on its end tag, or on its start tag
/// when the element is empty. <see cref="CreateElementReader"/> gives the reader of <c>a:defRPr</c> in the shape that <see cref="ParagraphPropertiesReader"/> takes
/// (<see cref="RunPropertiesElementReader"/>).
/// </para>
/// <para>
/// <b>Attributes.</b> The 19 attributes map as spec 11 section 5.3 says; an attribute that is not there stays undeclared (<see langword="null"/>, so that the value is inherited, and the
/// schema default of <c>dirty</c>, <c>err</c>, <c>smtClean</c> and <c>smtId</c> is not written into the model), and a value that is not of its type is reported by the value reader and left
/// undeclared. <c>lang</c>, <c>altLang</c> and <c>bmk</c> keep the text of the file as it is (SR-TXT-081, FR-TXT-210). A value outside the range of its type is clamped with PS1103
/// (SR-TXT-162), and its lexical value is kept for the writer (<see cref="TextValueForms"/>): <c>sz</c> into 100 to 400000, <c>kern</c> into 0 to 400000, <c>spc</c> into -400000 to 400000 (1/100 point; <c>spc</c> also reads a universal measure such as <c>2pt</c>, as
/// the value reader does) and <c>smtId</c> into 0 to 4294967295. <c>baseline</c> keeps any <c>ST_Percentage</c> (FR-TXT-084), as an integer of 1/1,000 percent or a percent string. A
/// token of <c>u</c>, <c>strike</c> or <c>cap</c> that is not in the schema is kept as the unknown member with its token and reported with PS1103 (SR-TXT-167).
/// </para>
/// <para>
/// <b>Children.</b> <c>a:highlight</c> (one colour choice, read with the colour reader of chapter 04), the four fonts <c>a:latin</c>, <c>a:ea</c>, <c>a:cs</c> and <c>a:sym</c>
/// (<see cref="TextReadSupport.ReadFont"/>: a negative <c>charset</c> or <c>pitchFamily</c> has 256 added, a missing <c>typeface</c> reads as empty with PS1103), the two hyperlinks
/// <c>a:hlinkClick</c> and <c>a:hlinkMouseOver</c> (through <see cref="HyperlinkMapper"/>) and <c>a:rtl</c> (<c>&lt;a:rtl/&gt;</c> is true) are mapped. A second element of one of these is a
/// duplicate: the first stays and the second is dropped with PS1103. The children may stand in any order; the writer puts them in the order of SR-TXT-094.
/// </para>
/// <para>
/// <b>Formatting.</b> The outline, the fill, the effects and the underline line and fill are mapped by <see cref="RunFormattingMapper"/>, each choice once. Every other unknown child and every unknown attribute is kept
/// as raw XML at the position among the mapped children where it stood (SR-TXT-163, SR-TXT-164); <c>a:extLst</c> is read by the extension list handler (SR-TXT-103). All of this needs a recorder and is dropped without one.
/// </para>
/// <para>
/// <b>Hyperlink extensions.</b> The extensions of a hyperlink that the mapping does not model are returned in <see cref="RunPropertiesReadResult"/>, because
/// <see cref="RunProperties"/> has no slot for them. The reader that <see cref="CreateElementReader"/> gives cannot return them and drops them.
/// </para>
/// </remarks>
internal static class RunPropertiesReader
{
    private const long MinSizeCentipoints = 100;
    private const long MaxSizeCentipoints = 400_000;
    private const long MaxPointMagnitudeCentipoints = 400_000;

    private static readonly FrozenSet<string> s_attributes = new[]
    {
        "kumimoji", "lang", "altLang", "sz", "b", "i", "u", "strike", "kern", "cap", "spc", "normalizeH", "baseline", "noProof", "dirty", "err", "smtClean", "smtId", "bmk",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>Reads the run property element that the reader is on.</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of the element. On return it is on the end tag of the element, or on its start tag when the element is empty.</param>
    /// <param name="target">The properties that receive the declared values; the members that the element does not declare keep their value.</param>
    /// <param name="host">The part that holds the element, for its hyperlinks: its relationships and what they lead to.</param>
    /// <param name="recorder">The recorder of the part, which keeps what no mapper reads on <paramref name="target"/>, or <see langword="null"/> to drop it.</param>
    /// <param name="images">The part that holds the element, for the images of its fill and effects, or <see langword="null"/> to keep an element that names one as raw XML.</param>
    /// <returns>What the properties cannot hold.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/>, <paramref name="reader"/>, <paramref name="target"/> or <paramref name="host"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The reader is not on the start tag of an element.</exception>
    public static RunPropertiesReadResult Read(
        PptxReadContext context,
        PptxPartReader reader,
        RunProperties target,
        IHyperlinkReadHost host,
        PreservedXmlRecorder? recorder = null,
        IBlipReadHost? images = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(host);
        return ReadOrKeepLinks(context, reader, target, host, recorder, images);
    }

    /// <summary>Reads the element as <see cref="Read"/> does; without a host its two hyperlinks are kept as raw XML, as an unknown child is.</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of the element.</param>
    /// <param name="target">The properties that receive the declared values.</param>
    /// <param name="host">The part that holds the element, for its hyperlinks, or <see langword="null"/>.</param>
    /// <param name="recorder">The recorder of the part, or <see langword="null"/>.</param>
    /// <param name="images">The part that holds the element, for the images of its fill and effects, or <see langword="null"/> to keep an element that names one as raw XML.</param>
    /// <returns>What the model cannot hold of the hyperlinks.</returns>
    internal static RunPropertiesReadResult ReadOrKeepLinks(PptxReadContext context, PptxPartReader reader, RunProperties target, IHyperlinkReadHost? host, PreservedXmlRecorder? recorder, IBlipReadHost? images = null)
    {
        _ = reader.MoveToElement();
        if (reader.NodeType != XmlNodeType.Element)
        {
            throw new ArgumentException("The reader must be on the start tag of a run property element.", nameof(reader));
        }

        int depth = reader.Depth;
        bool isEmpty = reader.IsEmptyElement;
        var parent = new TextReadSupport.ParentElement(reader.NamespaceURI, reader.LocalName);
        var values = new PptxValueReader(context, reader);
        ReadAttributes(context, reader, values, target);

        TextReadSupport.ChildTracker? tracker = isEmpty ? null : new TextReadSupport.ChildTracker();
        using PreservedXmlRecorder.FrameScope frame = recorder is null ? default : recorder.Enter(target, tracker is null ? TextReadSupport.ChildTracker.Empty : tracker.Map);
        _ = recorder?.RecordUnknownAttributes(static (ns, local) => ns.Length == 0 && s_attributes.Contains(local));
        if (tracker is null)
        {
            return RunPropertiesReadResult.None;
        }

        var children = new ChildState(context, reader, values, target, host, images, recorder, parent, tracker);
        int index = 0;
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                break;
            }

            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            int childDepth = reader.Depth;
            children.ReadChild(index);
            TextReadSupport.FinishChild(reader, childDepth);
            index++;
        }

        return children.Result;
    }

    /// <summary>Gives the reader of <c>a:defRPr</c> for <see cref="ParagraphPropertiesReader.Read"/>, over the hyperlink host of the part.</summary>
    /// <param name="host">The part that holds the element, for its hyperlinks.</param>
    /// <param name="images">The part that holds the element, for the images of its fill and effects, or <see langword="null"/> to keep an element that names one as raw XML.</param>
    /// <returns>The reader, which drops the extensions of a hyperlink that the mapping does not model (see <see cref="RunPropertiesReadResult"/>).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="host"/> is <see langword="null"/>.</exception>
    public static RunPropertiesElementReader CreateElementReader(IHyperlinkReadHost host, IBlipReadHost? images = null)
    {
        ArgumentNullException.ThrowIfNull(host);
        return (context, reader, recorder, target) => _ = Read(context, reader, target, host, recorder, images);
    }

    private static void ReadAttributes(PptxReadContext context, PptxPartReader reader, PptxValueReader values, RunProperties target)
    {
        if (values.TryReadBoolean("kumimoji", out bool kumimoji))
        {
            target.Kumimoji = kumimoji;
        }

        // lang, altLang and bmk are xsd:string: what the file holds is kept as it is, with no check and no case normalization (SR-TXT-081, FR-TXT-210).
        if (reader.GetAttribute("lang") is { } language)
        {
            target.SetLanguageFromFile(language);
        }

        if (reader.GetAttribute("altLang") is { } alternateLanguage)
        {
            target.SetAlternateLanguageFromFile(alternateLanguage);
        }

        if (TextValueForms.TryReadInteger(context, reader, values, "sz", MinSizeCentipoints, MaxSizeCentipoints, out long size, new(target, "sz")))
        {
            target.Size = Length.FromCentipoints(size);
        }

        if (values.TryReadBoolean("b", out bool bold))
        {
            target.Bold = bold;
        }

        if (values.TryReadBoolean("i", out bool italic))
        {
            target.Italic = italic;
        }

        ReadUnderline(context, reader, target);
        ReadStrike(context, reader, target);

        if (TextValueForms.TryReadInteger(context, reader, values, "kern", 0, MaxPointMagnitudeCentipoints, out long kerning, new(target, "kern")))
        {
            target.KerningMinSize = Length.FromCentipoints(kerning);
        }

        ReadCaps(context, reader, target);

        if (TryReadCharacterSpacing(context, reader, values, target, out long spacing))
        {
            target.Spacing = Length.FromCentipoints(spacing);
        }

        if (values.TryReadBoolean("normalizeH", out bool normalizeHeight))
        {
            target.NormalizeHeight = normalizeHeight;
        }

        if (values.TryReadPercentage("baseline", PercentageType.Percentage, out Ratio baseline))
        {
            target.SetBaselineFromFile(baseline);
        }

        if (values.TryReadBoolean("noProof", out bool noProof))
        {
            target.NoProof = noProof;
        }

        if (values.TryReadBoolean("dirty", out bool dirty))
        {
            target.Dirty = dirty;
        }

        if (values.TryReadBoolean("err", out bool spellingError))
        {
            target.SpellingError = spellingError;
        }

        if (values.TryReadBoolean("smtClean", out bool smartTagClean))
        {
            target.SmartTagClean = smartTagClean;
        }

        if (TextValueForms.TryReadInteger(context, reader, values, "smtId", 0, uint.MaxValue, out long smartTagId, new(target, "smtId")))
        {
            target.SmartTagId = (uint)smartTagId;
        }

        if (reader.GetAttribute("bmk") is { } bookmark)
        {
            target.Bookmark = bookmark;
        }
    }

    private static void ReadUnderline(PptxReadContext context, PptxPartReader reader, RunProperties target)
    {
        if (TextReadSupport.ReadToken(context, reader, "u") is not { } token)
        {
            return;
        }

        TextUnderline underline = TextTokens.Underline.Parse(token);
        if (TextTokens.Underline.IsKnown(underline))
        {
            target.Underline = underline;
        }
        else
        {
            TextReadSupport.ReportInvalidValue(context, reader, "u");
            target.SetUnknownUnderline(token);
        }
    }

    private static void ReadStrike(PptxReadContext context, PptxPartReader reader, RunProperties target)
    {
        if (TextReadSupport.ReadToken(context, reader, "strike") is not { } token)
        {
            return;
        }

        TextStrike strike = TextTokens.Strike.Parse(token);
        if (TextTokens.Strike.IsKnown(strike))
        {
            target.Strike = strike;
        }
        else
        {
            TextReadSupport.ReportInvalidValue(context, reader, "strike");
            target.SetUnknownStrike(token);
        }
    }

    private static void ReadCaps(PptxReadContext context, PptxPartReader reader, RunProperties target)
    {
        if (TextReadSupport.ReadToken(context, reader, "cap") is not { } token)
        {
            return;
        }

        TextCaps caps = TextTokens.Caps.Parse(token);
        if (TextTokens.Caps.IsKnown(caps))
        {
            target.Caps = caps;
        }
        else
        {
            TextReadSupport.ReportInvalidValue(context, reader, "cap");
            target.SetUnknownCaps(token);
        }
    }

    // ST_TextPoint is an integer count of 1/100 point, or in either class a universal measure ("2pt"), which the value reader converts. An integer outside the
    // range is clamped with PS1103 as the other values of this reader are; a measure outside it is clamped by the value reader with PS0411.
    private static bool TryReadCharacterSpacing(PptxReadContext context, PptxPartReader reader, PptxValueReader values, RunProperties target, out long value)
    {
        value = 0;
        string? text = reader.GetAttribute("spc");
        if (text is null)
        {
            return false;
        }

        ReadOnlySpan<char> trimmed = text.AsSpan().TrimEnd(" \t\r\n");
        if (trimmed.Length > 0 && char.IsAsciiLetter(trimmed[^1]))
        {
            if (values.TryReadTextPoint("spc", out int points))
            {
                value = points;
                return true;
            }

            return false;
        }

        return TextValueForms.TryReadInteger(context, reader, values, "spc", -MaxPointMagnitudeCentipoints, MaxPointMagnitudeCentipoints, out value, new(target, "spc"));
    }

    // The state of the walk over the children of one run property element: which of the single children were taken, and what the children are read into.
    private sealed class ChildState
    {
        private readonly PptxReadContext _context;
        private readonly PptxPartReader _reader;
        private readonly PptxValueReader _values;
        private readonly RunProperties _target;
        private readonly IHyperlinkReadHost? _host;
        private readonly IBlipReadHost? _images;
        private readonly PreservedXmlRecorder? _recorder;
        private readonly TextReadSupport.ParentElement _parent;
        private readonly TextReadSupport.ChildTracker _tracker;

        // One bit for each slot.
        private int _hasFormatting;
        private bool _hasHighlight;
        private bool _hasLatin;
        private bool _hasEastAsian;
        private bool _hasComplexScript;
        private bool _hasSymbol;
        private bool _hasClickLink;
        private bool _hasHoverLink;
        private bool _hasRightToLeft;
        private ImmutableArray<string> _clickExtensions = [];
        private ImmutableArray<string> _hoverExtensions = [];

        public ChildState(
            PptxReadContext context,
            PptxPartReader reader,
            PptxValueReader values,
            RunProperties target,
            IHyperlinkReadHost? host,
            IBlipReadHost? images,
            PreservedXmlRecorder? recorder,
            TextReadSupport.ParentElement parent,
            TextReadSupport.ChildTracker tracker)
        {
            _context = context;
            _reader = reader;
            _values = values;
            _target = target;
            _host = host;
            _images = images;
            _recorder = recorder;
            _parent = parent;
            _tracker = tracker;
        }

        public RunPropertiesReadResult Result => new(_clickExtensions, _hoverExtensions);

        // Reads the child that the reader is on, the index-th element child; the caller moves the reader to its end.
        public void ReadChild(int index)
        {
            if (TextReadSupport.IsDrawingMl(_reader))
            {
                switch (_reader.LocalName)
                {
                    case "highlight":
                        ReadHighlight(index);
                        return;
                    case "latin":
                        ReadFontSlot(index, ref _hasLatin, static (target, font) => target.Latin = font);
                        return;
                    case "ea":
                        ReadFontSlot(index, ref _hasEastAsian, static (target, font) => target.EastAsian = font);
                        return;
                    case "cs":
                        ReadFontSlot(index, ref _hasComplexScript, static (target, font) => target.ComplexScript = font);
                        return;
                    case "sym":
                        ReadFontSlot(index, ref _hasSymbol, static (target, font) => target.Symbol = font);
                        return;
                    case "hlinkClick" when _host is not null:
                        ReadLink(index, isClick: true);
                        return;
                    case "hlinkMouseOver" when _host is not null:
                        ReadLink(index, isClick: false);
                        return;
                    case "rtl":
                        ReadRightToLeft(index);
                        return;
                    case "extLst":
                        if (_recorder is not null)
                        {
                            _ = ExtensionListHandler.Default.Read(_context, _reader, _recorder, _parent.Namespace, _parent.LocalName, _target);
                            return;
                        }

                        break;
                    default:
                        if (RunFormattingMapper.SlotOf(_reader) is { } slot)
                        {
                            ReadFormatting(index, slot);
                            return;
                        }

                        break;
                }
            }

            TextReadSupport.Preserve(_recorder, _reader, _parent, index);
        }

        // Claims a single child for the element that the reader is on. A second element is a duplicate: it is dropped with PS1103.
        private bool Claim(ref bool taken)
        {
            if (taken)
            {
                TextReadSupport.ReportInvalidElement(_context, _reader, "duplicate");
                return false;
            }

            taken = true;
            return true;
        }

        private void ReadFormatting(int index, RunFormattingSlot slot)
        {
            bool taken = (_hasFormatting & (1 << (int)slot)) != 0;
            _hasFormatting |= 1 << (int)slot;
            if (!Claim(ref taken))
            {
                return;
            }

            Action? keep = _recorder is null ? null : () => TextReadSupport.Preserve(_recorder, _reader, _parent, index);
            if (RunFormattingMapper.Read(_context, _reader, _target, _images, keep))
            {
                _tracker.Add(index);
            }
        }

        private void ReadHighlight(int index)
        {
            if (!Claim(ref _hasHighlight))
            {
                return;
            }

            if (DrawingColorReader.ReadChoice(_reader, _values) is { } color)
            {
                _target.Highlight = color;
                _tracker.Add(index);
            }
            else
            {
                TextReadSupport.ReportInvalidElement(_context, _reader, "empty");
            }
        }

        private void ReadFontSlot(int index, ref bool taken, Action<RunProperties, TextFont> assign)
        {
            if (!Claim(ref taken))
            {
                return;
            }

            assign(_target, TextReadSupport.ReadFont(_context, _reader, _values));
            _tracker.Add(index);
        }

        private void ReadLink(int index, bool isClick)
        {
            if (!Claim(ref isClick ? ref _hasClickLink : ref _hasHoverLink))
            {
                return;
            }

            HyperlinkRead read = HyperlinkMapper.Read(_context, _reader, _values, _host!);
            if (isClick)
            {
                _target.ClickHyperlink = read.Link;
                _clickExtensions = read.Extensions;
            }
            else
            {
                _target.HoverHyperlink = read.Link;
                _hoverExtensions = read.Extensions;
            }

            _tracker.Add(index);
        }

        // CT_Boolean: an absent val is true, so that <a:rtl/> declares right to left (SR-TXT-102).
        private void ReadRightToLeft(int index)
        {
            if (!Claim(ref _hasRightToLeft))
            {
                return;
            }

            string? text = _reader.GetAttribute("val");
            if (text is null)
            {
                _target.RightToLeft = true;
            }
            else if (text.Length == 0)
            {
                TextReadSupport.ReportInvalidValue(_context, _reader, "val");
                return;
            }
            else if (_values.TryReadBoolean("val", out bool rightToLeft))
            {
                _target.RightToLeft = rightToLeft;
            }
            else
            {
                return;
            }

            _tracker.Add(index);
        }
    }
}

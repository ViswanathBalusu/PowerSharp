// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Values;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Pptx.Text;

/// <summary>
/// Reads the element that holds the default run properties of a paragraph property set (<c>a:defRPr</c>) into <paramref name="target"/>: the seam through which the reader
/// of run properties (T11.02.05) serves <see cref="ParagraphPropertiesReader"/>.
/// </summary>
/// <param name="context">The read context of the load.</param>
/// <param name="reader">The reader, on the start tag of <c>a:defRPr</c>. On return it is on the end tag of the element, or on its start tag when the element is empty.</param>
/// <param name="recorder">The recorder of the part, or <see langword="null"/>.</param>
/// <param name="target">The default run properties of the paragraph property set that receive the values.</param>
internal delegate void RunPropertiesElementReader(PptxReadContext context, PptxPartReader reader, PreservedXmlRecorder? recorder, RunProperties target);

/// <summary>
/// Reads <c>a:pPr</c>, <c>a:defPPr</c> and <c>a:lvl1pPr</c> to <c>a:lvl9pPr</c> (<c>CT_TextParagraphProperties</c>) into a <see cref="ParagraphProperties"/> (spec 11 section 5.2,
/// SR-TXT-040 to SR-TXT-050, SR-TXT-052 to SR-TXT-064, SR-TXT-162 to SR-TXT-164).
/// </summary>
/// <remarks>
/// <para>
/// <b>Position.</b> <see cref="Read"/> is called with the reader on the start tag of the element, whatever its name, and returns with the reader on its end tag, or on its start
/// tag when the element is empty. The same reader serves a paragraph (<c>a:pPr</c>) and the nine levels and the default of a list style.
/// </para>
/// <para>
/// <b>Attributes.</b> The 11 attributes map as spec 11 section 5.2 says; an attribute that is not there stays undeclared and a value that is not of its type is reported by the value
/// reader and left undeclared. A value outside the range of its type is clamped with PS1103 (SR-TXT-162): <c>marL</c> and <c>marR</c> into 0 to 51206400 EMU and <c>indent</c> into
/// -51206400 to 51206400 EMU; the lexical value of the file of every clamped value, <c>lvl</c> included, is kept for the writer (<see cref="TextValueForms"/>). A <c>lvl</c> above 8
/// is clamped to 8 with PS1102 (SR-TXT-041); a <c>lvl</c> below 0 is clamped to 0 with PS1103. <c>lvl</c> is read on every element name, and has no effect on the inheritance inside a list style. A negative <c>defTabSz</c> is kept and reported with PS1103 (FR-TXT-047). A token that is not in the schema is kept as an
/// unknown member with its token and reported with PS1103 (SR-TXT-167).
/// </para>
/// <para>
/// <b>Spacing.</b> <c>a:lnSpc</c>, <c>a:spcBef</c> and <c>a:spcAft</c> hold one <c>a:spcPct</c> (integer thousandths or a percent string, 0 % to 13200 %) or one <c>a:spcPts</c> (1/100 point,
/// 0 to 158400) and keep the form that the file declared (SR-TXT-050). A second child is dropped with PS1103; an element without a usable child declares nothing.
/// </para>
/// <para>
/// <b>Bullets.</b> The four groups (colour, size, typeface, kind) are read independently (FR-TXT-060). When two choices of one group are present the first stays and the others are dropped with
/// PS1103 (SR-TXT-064). A colour is read with the colour reader of chapter 04; <c>a:buAutoNum</c> without <c>type</c>, <c>a:buChar</c> without <c>char</c> and a bullet size without <c>val</c> are not usable and
/// declare nothing (PS1103 or PS0410). <c>a:buBlip</c> becomes <see cref="Bullet.Picture"/> when the caller passes the image host of the part: the image is the one that the relationship of <c>a:blip@r:embed</c> leads to, and the element is kept as raw XML in the state of the bullet, so that the effects and extensions inside the blip are written back (see <see cref="PictureBulletMapping"/>); an identifier that leads to no image is reported with the missing-image diagnostic of the host (PS1003 by default) and the element is kept as raw XML as an unknown child. Without a host the element is kept as raw XML with its relationship reference. In every case it takes the place of the kind group, so that a later choice of the group is a duplicate.
/// </para>
/// <para>
/// <b>Tabs.</b> <c>a:tabLst</c> is a declared list, empty for <c>&lt;a:tabLst/&gt;</c>, and absent means <see langword="null"/> (SR-TXT-053). An absent <c>pos</c> reads as 0 and an absent <c>algn</c> as left; the
/// declared order is kept, more than 32 tabs stay in the model and are reported with PS1104 (SR-TXT-054).
/// </para>
/// <para>
/// <b>Default run properties.</b> <c>a:defRPr</c> is read by the <see cref="RunPropertiesElementReader"/> that the caller passes, into
/// <see cref="ParagraphProperties.DefaultRunProperties"/>. Without one the element is kept as raw XML, as an unknown child.
/// </para>
/// <para>
/// <b>Preservation.</b> Unknown attributes, unknown children and <c>a:extLst</c> are kept as <see cref="TextBodyProperties"/> keeps them (see <see cref="BodyPropertiesReader"/>): at the position among the
/// mapped children where they stood (SR-TXT-056, SR-TXT-163, SR-TXT-164); they need a recorder and are dropped without one.
/// </para>
/// </remarks>
internal static class ParagraphPropertiesReader
{
    /// <summary>The slot of <c>a:buSzPct@val</c> on the paragraph properties, for its lexical value (<see cref="TextValueForms"/>).</summary>
    internal const string BulletSizePercentSlot = "buSzPct@val";

    /// <summary>The slot of <c>a:buSzPts@val</c> on the paragraph properties, for its lexical value (<see cref="TextValueForms"/>).</summary>
    internal const string BulletSizePointsSlot = "buSzPts@val";

    /// <summary>The slot of <c>a:buAutoNum@startAt</c> on the paragraph properties, for its lexical value (<see cref="TextValueForms"/>).</summary>
    internal const string StartAtSlot = "buAutoNum@startAt";

    private const long MaxMargin = 51_206_400;

    private static readonly FrozenSet<string> s_attributes = new[]
    {
        "marL", "marR", "lvl", "indent", "algn", "defTabSz", "rtl", "eaLnBrk", "fontAlgn", "latinLnBrk", "hangingPunct",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>Reads the paragraph property element that the reader is on.</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of the element. On return it is on the end tag of the element, or on its start tag when the element is empty.</param>
    /// <param name="target">The properties that receive the declared values; the members that the element does not declare keep their value.</param>
    /// <param name="recorder">The recorder of the part, which keeps what no mapper reads on <paramref name="target"/>, or <see langword="null"/> to drop it.</param>
    /// <param name="defaultRunProperties">The reader of <c>a:defRPr</c>, or <see langword="null"/> to keep the element as raw XML.</param>
    /// <param name="images">The part that holds the element, for the image of a picture bullet (<c>a:buBlip</c>), or <see langword="null"/> to keep <c>a:buBlip</c> as raw XML.</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/>, <paramref name="reader"/> or <paramref name="target"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The reader is not on the start tag of an element.</exception>
    public static void Read(
        PptxReadContext context,
        PptxPartReader reader,
        ParagraphProperties target,
        PreservedXmlRecorder? recorder = null,
        RunPropertiesElementReader? defaultRunProperties = null,
        IBlipReadHost? images = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(target);
        _ = reader.MoveToElement();
        if (reader.NodeType != XmlNodeType.Element)
        {
            throw new ArgumentException("The reader must be on the start tag of a paragraph property element.", nameof(reader));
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
            return;
        }

        var children = new ChildState(context, reader, values, target, recorder, defaultRunProperties, images, parent, tracker);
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
    }

    /// <summary>Gives the slot of the value of a spacing element on the paragraph properties, for its lexical value (<see cref="TextValueForms"/>).</summary>
    /// <param name="element">The local name of the spacing element: <c>lnSpc</c>, <c>spcBef</c> or <c>spcAft</c>.</param>
    /// <param name="unit">The form of the spacing: <c>a:spcPct</c> or <c>a:spcPts</c>.</param>
    /// <returns>The name of the slot.</returns>
    internal static string SpacingSlot(string element, TextSpacingUnit unit)
    {
        return string.Concat(element, unit == TextSpacingUnit.Points ? "/spcPts@val" : "/spcPct@val");
    }

    private static void ReadAttributes(PptxReadContext context, PptxPartReader reader, PptxValueReader values, ParagraphProperties target)
    {
        if (TextValueForms.TryReadLength(context, reader, values, "marL", 0, MaxMargin, out Length marginLeft, new(target, "marL")))
        {
            target.MarginLeft = marginLeft;
        }

        if (TextValueForms.TryReadLength(context, reader, values, "marR", 0, MaxMargin, out Length marginRight, new(target, "marR")))
        {
            target.MarginRight = marginRight;
        }

        ReadLevel(context, reader, values, target);

        if (TextValueForms.TryReadLength(context, reader, values, "indent", -MaxMargin, MaxMargin, out Length indent, new(target, "indent")))
        {
            target.Indent = indent;
        }

        if (TextReadSupport.ReadToken(context, reader, "algn") is { } alignment)
        {
            TextReadSupport.NoteUnknownToken(context, reader, "algn", TextTokens.Alignment, alignment);
            target.SetAlignmentToken(alignment);
        }

        // A negative default tab size is kept as the file declares it and reported (FR-TXT-047).
        if (values.TryReadCoordinate("defTabSz", CoordinateType.Coordinate32, out Length defaultTabSize))
        {
            if (defaultTabSize.Emu < 0)
            {
                TextReadSupport.ReportInvalidValue(context, reader, "defTabSz");
            }

            target.LoadDefaultTabSize(defaultTabSize);
        }

        if (values.TryReadBoolean("rtl", out bool rightToLeft))
        {
            target.RightToLeft = rightToLeft;
        }

        if (values.TryReadBoolean("eaLnBrk", out bool eastAsianLineBreak))
        {
            target.EastAsianLineBreak = eastAsianLineBreak;
        }

        if (TextReadSupport.ReadToken(context, reader, "fontAlgn") is { } fontAlignment)
        {
            TextReadSupport.NoteUnknownToken(context, reader, "fontAlgn", TextTokens.FontAlign, fontAlignment);
            target.SetFontAlignmentToken(fontAlignment);
        }

        if (values.TryReadBoolean("latinLnBrk", out bool latinLineBreak))
        {
            target.LatinLineBreak = latinLineBreak;
        }

        if (values.TryReadBoolean("hangingPunct", out bool hangingPunctuation))
        {
            target.HangingPunctuation = hangingPunctuation;
        }
    }

    // ST_TextIndentLevelType is 0 to 8. A level above 8 is PS1102 and 8; a negative level is PS1103 and 0. The lexical value of a clamped level is kept (SR-TXT-162).
    private static void ReadLevel(PptxReadContext context, PptxPartReader reader, PptxValueReader values, ParagraphProperties target)
    {
        if (!values.TryReadInteger("lvl", int.MinValue, int.MaxValue, out long level))
        {
            return;
        }

        var slot = new TextValueForms.ValueSlot(target, "lvl");
        long declared = level;
        if (level > 8)
        {
            context.Scope.Diagnostics.Report(DiagnosticDescriptors.ParagraphLevelAbove8, reader.CurrentLocation("lvl"), default, string.Concat(reader.LocalName, "@lvl"));
            level = 8;
        }
        else if (level < 0)
        {
            TextReadSupport.ReportInvalidValue(context, reader, "lvl");
            level = 0;
        }

        if (level != declared && reader.GetAttribute("lvl") is { } token)
        {
            TextValueForms.KeepOriginal(slot, token, declared, level);
        }
        else
        {
            TextValueForms.Forget(slot);
        }

        target.Level = (int)level;
    }

    // The state of the walk over the children of one paragraph property element: which choice of each group is taken, and what the children are read into.
    private sealed class ChildState
    {
        private readonly PptxReadContext _context;
        private readonly PptxPartReader _reader;
        private readonly PptxValueReader _values;
        private readonly ParagraphProperties _target;
        private readonly PreservedXmlRecorder? _recorder;
        private readonly RunPropertiesElementReader? _defaultRunProperties;
        private readonly IBlipReadHost? _images;
        private readonly TextReadSupport.ParentElement _parent;
        private readonly TextReadSupport.ChildTracker _tracker;

        private bool _hasLineSpacing;
        private bool _hasSpaceBefore;
        private bool _hasSpaceAfter;
        private bool _hasColor;
        private bool _hasSize;
        private bool _hasFont;
        private bool _hasKind;
        private bool _hasTabs;
        private bool _hasDefaultRunProperties;

        public ChildState(
            PptxReadContext context,
            PptxPartReader reader,
            PptxValueReader values,
            ParagraphProperties target,
            PreservedXmlRecorder? recorder,
            RunPropertiesElementReader? defaultRunProperties,
            IBlipReadHost? images,
            TextReadSupport.ParentElement parent,
            TextReadSupport.ChildTracker tracker)
        {
            _context = context;
            _reader = reader;
            _values = values;
            _target = target;
            _recorder = recorder;
            _defaultRunProperties = defaultRunProperties;
            _images = images;
            _parent = parent;
            _tracker = tracker;
        }

        // Reads the child that the reader is on, the index-th element child; the caller moves the reader to its end.
        public void ReadChild(int index)
        {
            if (TextReadSupport.IsDrawingMl(_reader))
            {
                switch (_reader.LocalName)
                {
                    case "lnSpc":
                        ReadSpacingChoice(index, "lnSpc", ref _hasLineSpacing, static (target, spacing) => target.LineSpacing = spacing);
                        return;
                    case "spcBef":
                        ReadSpacingChoice(index, "spcBef", ref _hasSpaceBefore, static (target, spacing) => target.SpaceBefore = spacing);
                        return;
                    case "spcAft":
                        ReadSpacingChoice(index, "spcAft", ref _hasSpaceAfter, static (target, spacing) => target.SpaceAfter = spacing);
                        return;
                    case "buClrTx":
                    case "buClr":
                        ReadColorGroup(index);
                        return;
                    case "buSzTx":
                    case "buSzPct":
                    case "buSzPts":
                        ReadSizeGroup(index);
                        return;
                    case "buFontTx":
                    case "buFont":
                        ReadFontGroup(index);
                        return;
                    case "buNone":
                    case "buAutoNum":
                    case "buChar":
                    case "buBlip":
                        ReadKindGroup(index);
                        return;
                    case "tabLst":
                        ReadTabs(index);
                        return;
                    case "defRPr":
                        ReadDefaultRunProperties(index);
                        return;
                    case "extLst":
                        if (_recorder is not null)
                        {
                            _ = ExtensionListHandler.Default.Read(_context, _reader, _recorder, _parent.Namespace, _parent.LocalName, _target);
                            return;
                        }

                        break;
                    default:
                        break;
                }
            }

            TextReadSupport.Preserve(_recorder, _reader, _parent, index);
        }

        // Claims a group for the element that the reader is on. A second element of the group is a duplicate choice: it is dropped with PS1103.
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

        private void ReadSpacingChoice(int index, string element, ref bool taken, Action<ParagraphProperties, TextSpacing> assign)
        {
            if (!Claim(ref taken))
            {
                return;
            }

            if (ReadSpacing(element) is { } spacing)
            {
                assign(_target, spacing);
                _tracker.Add(index);
            }
        }

        // The reader is on a:lnSpc, a:spcBef or a:spcAft, whose name is element: the first child is the choice, a later one is a duplicate.
        private TextSpacing? ReadSpacing(string element)
        {
            int depth = _reader.Depth;
            if (_reader.IsEmptyElement)
            {
                TextReadSupport.ReportInvalidElement(_context, _reader, "empty");
                return null;
            }

            TextSpacing? spacing = null;
            bool hasChoice = false;
            while (_reader.Read())
            {
                if (_reader.NodeType == XmlNodeType.EndElement && _reader.Depth == depth)
                {
                    break;
                }

                if (_reader.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                int childDepth = _reader.Depth;
                if (hasChoice)
                {
                    TextReadSupport.ReportInvalidElement(_context, _reader, "duplicate");
                }
                else
                {
                    hasChoice = true;
                    if (TextReadSupport.IsDrawingMl(_reader, "spcPct"))
                    {
                        if (TextValueForms.TryReadPercentage(
                                _context,
                                _reader,
                                _values,
                                "val",
                                "ST_TextSpacingPercentOrPercentString",
                                0,
                                TextValueChecks.MaxSpacingPercentUnits,
                                out Ratio percent,
                                new(_target, SpacingSlot(element, TextSpacingUnit.Percent)),
                                required: true))
                        {
                            spacing = TextSpacing.FromPercent(percent);
                        }
                    }
                    else if (TextReadSupport.IsDrawingMl(_reader, "spcPts"))
                    {
                        if (TextValueForms.TryReadInteger(
                                _context, _reader, _values, "val", 0, TextValueChecks.MaxSpacingCentipoints, out long centipoints, new(_target, SpacingSlot(element, TextSpacingUnit.Points)), required: true))
                        {
                            spacing = TextSpacing.FromPoints(Length.FromCentipoints(centipoints));
                        }
                    }
                    else
                    {
                        TextReadSupport.ReportInvalidElement(_context, _reader, "choice");
                    }
                }

                TextReadSupport.FinishChild(_reader, childDepth);
            }

            if (!hasChoice)
            {
                TextReadSupport.ReportInvalidElement(_context, _reader, "empty");
            }

            return spacing;
        }

        private void ReadColorGroup(int index)
        {
            if (!Claim(ref _hasColor))
            {
                return;
            }

            if (TextReadSupport.IsDrawingMl(_reader, "buClrTx"))
            {
                _target.BulletColor = new BulletColor.FollowText();
                _tracker.Add(index);
            }
            else if (DrawingColorReader.ReadChoice(_reader, _values) is { } color)
            {
                _target.BulletColor = new BulletColor.Explicit(color);
                _tracker.Add(index);
            }
            else
            {
                TextReadSupport.ReportInvalidElement(_context, _reader, "empty");
            }
        }

        private void ReadSizeGroup(int index)
        {
            if (!Claim(ref _hasSize))
            {
                return;
            }

            BulletSize? size = null;
            if (TextReadSupport.IsDrawingMl(_reader, "buSzTx"))
            {
                size = new BulletSize.FollowText();
            }
            else if (TextReadSupport.IsDrawingMl(_reader, "buSzPct"))
            {
                if (TextValueForms.TryReadPercentage(
                        _context,
                        _reader,
                        _values,
                        "val",
                        "ST_TextBulletSizePercent",
                        TextValueChecks.MinBulletSizePercentUnits,
                        TextValueChecks.MaxBulletSizePercentUnits,
                        out Ratio percent,
                        new(_target, BulletSizePercentSlot),
                        required: true))
                {
                    size = new BulletSize.Percent(percent);
                }
            }
            else if (TextValueForms.TryReadInteger(
                _context,
                _reader,
                _values,
                "val",
                TextValueChecks.MinBulletSizeCentipoints,
                TextValueChecks.MaxBulletSizeCentipoints,
                out long centipoints,
                new(_target, BulletSizePointsSlot),
                required: true))
            {
                size = new BulletSize.Points(Length.FromCentipoints(centipoints));
            }

            if (size is not null)
            {
                _target.BulletSize = size;
                _tracker.Add(index);
            }
        }

        private void ReadFontGroup(int index)
        {
            if (!Claim(ref _hasFont))
            {
                return;
            }

            _target.BulletFont = TextReadSupport.IsDrawingMl(_reader, "buFontTx")
                ? new BulletTypeface.FollowText()
                : new BulletTypeface.Explicit(TextReadSupport.ReadFont(_context, _reader, _values));
            _tracker.Add(index);
        }

        private void ReadKindGroup(int index)
        {
            if (!Claim(ref _hasKind))
            {
                return;
            }

            Bullet? bullet = null;
            if (TextReadSupport.IsDrawingMl(_reader, "buNone"))
            {
                bullet = new Bullet.None();
            }
            else if (TextReadSupport.IsDrawingMl(_reader, "buChar"))
            {
                bullet = ReadCharacterBullet();
            }
            else if (TextReadSupport.IsDrawingMl(_reader, "buAutoNum"))
            {
                bullet = ReadAutoNumber();
            }
            else if (_images is not null)
            {
                ReadPictureBullet(index, _images);
                return;
            }
            else
            {
                // a:buBlip without a host that knows the images of the part: the element is kept as raw XML with its relationship reference.
                TextReadSupport.Preserve(_recorder, _reader, _parent, index);
                return;
            }

            if (bullet is not null)
            {
                _target.Bullet = bullet;
                _tracker.Add(index);
            }
        }

        // a:buBlip with a host: the image of its blip becomes Bullet.Picture. The element is first kept as raw XML as an unknown child would be, which the bullet then takes over (it holds the
        // raw XML in its state); an element whose image leads nowhere stays kept and the bullet is not set.
        private void ReadPictureBullet(int index, IBlipReadHost images)
        {
            string? xml;
            PreservedPayload? kept = null;
            if (_recorder is null)
            {
                xml = _reader.ReadRawElement(out _);
            }
            else
            {
                int before = _target.PreservedOrNull?.Count ?? 0;
                TextReadSupport.Preserve(_recorder, _reader, _parent, index);
                if (_target.PreservedOrNull is { } content && content.Count > before)
                {
                    kept = content[content.Count - 1];
                }

                xml = kept?.Text;
            }

            if (xml is null)
            {
                return;
            }

            if (PictureBulletMapping.Read(xml, images, _target, out string? embedId) is { } picture)
            {
                if (kept is not null)
                {
                    _ = _target.Preserved.Remove(kept);
                }

                _target.Bullet = picture;
                _tracker.Add(index);
                return;
            }

            _reader.Report(images.MissingImageDescriptor, default, string.Concat("blip-embed:", embedId ?? string.Empty));
        }

        private Bullet.Character? ReadCharacterBullet()
        {
            string? text = _reader.GetAttribute("char");
            if (string.IsNullOrEmpty(text) || TextValueChecks.FindInvalidXmlCharacter(text) >= 0)
            {
                TextReadSupport.ReportInvalidValue(_context, _reader, "char");
                return null;
            }

            return new Bullet.Character(text);
        }

        private Bullet.AutoNumber? ReadAutoNumber()
        {
            string? token = TextReadSupport.ReadToken(_context, _reader, "type");
            if (token is null)
            {
                // type is required; without it there is no scheme to number with.
                if (_reader.GetAttribute("type") is null)
                {
                    TextReadSupport.ReportInvalidValue(_context, _reader, "type");
                }

                return null;
            }

            int startAt = TextValueChecks.MinStartAt;
            if (TextValueForms.TryReadInteger(
                    _context, _reader, _values, "startAt", TextValueChecks.MinStartAt, TextValueChecks.MaxStartAt, out long declared, new(_target, StartAtSlot)))
            {
                startAt = (int)declared;
            }

            AutoNumberScheme scheme = TextTokens.AutoNumber.Parse(token);
            if (TextTokens.AutoNumber.IsKnown(scheme))
            {
                return new Bullet.AutoNumber(scheme, startAt);
            }

            // Once per token and load (FR-TXT-070): without a part in the location, the token is the whole de-duplication key.
            _context.Scope.Diagnostics.Report(DiagnosticDescriptors.UnknownEnumerationTokenKeptAsUnknown, null, default, token);
            return new Bullet.AutoNumber(AutoNumberScheme.Unknown, startAt, token);
        }

        private void ReadTabs(int index)
        {
            if (!Claim(ref _hasTabs))
            {
                return;
            }

            var tabs = new List<TabStop>();
            int depth = _reader.Depth;
            if (!_reader.IsEmptyElement)
            {
                while (_reader.Read())
                {
                    if (_reader.NodeType == XmlNodeType.EndElement && _reader.Depth == depth)
                    {
                        break;
                    }

                    if (_reader.NodeType != XmlNodeType.Element)
                    {
                        continue;
                    }

                    int childDepth = _reader.Depth;
                    if (TextReadSupport.IsDrawingMl(_reader, "tab"))
                    {
                        tabs.Add(ReadTab());
                    }

                    TextReadSupport.FinishChild(_reader, childDepth);
                }
            }

            if (tabs.Count > TabStopList.MaxCount)
            {
                _reader.Report(DiagnosticDescriptors.MoreThan32TabStops, default, string.Concat(_parent.LocalName, ":tabLst"));
            }

            _target.LoadTabStops(tabs);
            _tracker.Add(index);
        }

        // The reader is on a:tab: an absent pos is 0 and an absent algn is left (SR-TXT-052).
        private TabStop ReadTab()
        {
            Length position = Length.Zero;
            if (_values.TryReadCoordinate("pos", CoordinateType.Coordinate32, out Length declared))
            {
                position = declared;
            }

            string? token = TextReadSupport.ReadToken(_context, _reader, "algn");
            if (token is null)
            {
                return new TabStop(position, TabAlignment.Left);
            }

            TabAlignment alignment = TextTokens.TabAlign.Parse(token);
            if (TextTokens.TabAlign.IsKnown(alignment))
            {
                return new TabStop(position, alignment);
            }

            TextReadSupport.ReportInvalidValue(_context, _reader, "algn");
            return new TabStop(position, TabAlignment.Unknown, token);
        }

        private void ReadDefaultRunProperties(int index)
        {
            if (!Claim(ref _hasDefaultRunProperties))
            {
                return;
            }

            if (_defaultRunProperties is null)
            {
                TextReadSupport.Preserve(_recorder, _reader, _parent, index);
                return;
            }

            RunProperties run = _target.DefaultRunProperties;
            _defaultRunProperties(_context, _reader, _recorder, run);

            // An a:defRPr that declares nothing is written back (the reader of a list style has marked it with its hyperlink extensions already).
            if (!ListStyleMapper.WasRead(run))
            {
                ListStyleMapper.MarkRead(run);
            }

            _tracker.Add(index);
        }
    }
}

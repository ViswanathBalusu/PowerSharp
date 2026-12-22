// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Pptx.Text;

/// <summary>
/// What the writers of the DrawingML text properties share (spec 11 section 5, SR-TXT-019, SR-TXT-051, SR-TXT-099, SR-TXT-163, SR-TXT-164, SR-TXT-167): the token of an enumeration
/// attribute, the <c>CT_TextFont</c> element, the walk that puts preserved content back at its anchors between the mapped children, and the extension list. It is the counterpart of
/// <see cref="TextReadSupport"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Anchors.</b> The readers keep what no mapper reads at <c>BeforeChild(k)</c>, where k counts the children in front of it that they mapped into the model
/// (<see cref="TextReadSupport.ChildTracker"/>). A writer counts the mapped children it writes the same way: <see cref="ChildGaps.BeforeChild"/> is called in front of each one and
/// puts the preserved content of the gap there, and <see cref="ChildGaps.Finish"/> writes what is left behind the last one. A child that the model no longer holds (a warp that was
/// removed) shifts the later children down by one, and the preserved content that was anchored behind it stays in front of the same neighbours, as the anchors of spec 01 section 6.4
/// say; content anchored behind the last child that is written is written at the end, so that none is lost.
/// </para>
/// </remarks>
internal static class TextWriteSupport
{
    private static readonly PptxAttributeOrder s_fontOrder = new("typeface", "panose", "pitchFamily", "charset");

    /// <summary>Gets the token of a declared enumeration value: the schema token of a member, or the raw token that was read for the <c>Unknown</c> member (SR-TXT-167).</summary>
    /// <typeparam name="TEnum">The enumeration.</typeparam>
    /// <param name="tokens">The token table of the enumeration.</param>
    /// <param name="value">The declared member.</param>
    /// <param name="rawToken">The raw token of an <c>Unknown</c> member.</param>
    /// <returns>The token, or <see langword="null"/> for an <c>Unknown</c> member without a raw token, which the model does not produce.</returns>
    internal static string? TokenOf<TEnum>(TextEnumTokens<TEnum> tokens, TEnum value, string? rawToken)
        where TEnum : unmanaged, Enum
    {
        return tokens.IsKnown(value) ? tokens.ToToken(value) : rawToken;
    }

    /// <summary>Writes an enumeration attribute when the property is declared, with the raw token of an unknown member (SR-TXT-167).</summary>
    /// <typeparam name="TEnum">The enumeration.</typeparam>
    /// <param name="writer">The part writer, in the start tag of the element.</param>
    /// <param name="attribute">The attribute name.</param>
    /// <param name="tokens">The token table of the enumeration.</param>
    /// <param name="value">The declared member, or <see langword="null"/> when undeclared.</param>
    /// <param name="rawToken">The raw token of an <c>Unknown</c> member.</param>
    internal static void WriteToken<TEnum>(PptxXmlWriter writer, string attribute, TextEnumTokens<TEnum> tokens, TEnum? value, string? rawToken)
        where TEnum : unmanaged, Enum
    {
        if (value is { } member && TokenOf(tokens, member, rawToken) is { } token)
        {
            writer.WriteAttribute(attribute, token);
        }
    }

    /// <summary>
    /// Writes a <c>CT_TextFont</c> element (<c>a:buFont</c>, and the font elements of run properties): <c>typeface</c> always, <c>panose</c>, <c>pitchFamily</c> and <c>charset</c> when
    /// declared. <c>pitchFamily</c> and <c>charset</c> are <c>xsd:byte</c>: a value above 127 is written as the value minus 256 (SR-TXT-099).
    /// </summary>
    /// <param name="writer">The part writer, with the parent element open.</param>
    /// <param name="prefix">The prefix of the DrawingML namespace.</param>
    /// <param name="element">The local name of the element.</param>
    /// <param name="font">The font.</param>
    internal static void WriteFont(PptxXmlWriter writer, string prefix, string element, TextFont font)
    {
        writer.StartElement(prefix, element, s_fontOrder);
        writer.WriteAttribute("typeface", font.Typeface);
        if (font.Panose is { } panose)
        {
            writer.WriteAttribute("panose", panose);
        }

        if (font.PitchFamily is { } pitchFamily)
        {
            writer.WriteInt32("pitchFamily", ToSignedByte(pitchFamily));
        }

        if (font.Charset is { } charset)
        {
            writer.WriteInt32("charset", ToSignedByte(charset));
        }

        writer.EndElement();
    }

    /// <summary>
    /// Writes the extension list of an element: the preserved extensions in their order, with the extensions of the model owner after them (FR-PPTX-104, SR-TXT-028, SR-TXT-056). Without
    /// an emitter nothing preserved is written.
    /// </summary>
    /// <param name="writer">The part writer, inside the element.</param>
    /// <param name="prefix">The prefix of the DrawingML namespace.</param>
    /// <param name="parentLocalName">The local name of the element that carries the list.</param>
    /// <param name="owner">The model node that owns the list.</param>
    /// <param name="emitter">The emitter of the part, or <see langword="null"/> to drop preserved content.</param>
    /// <param name="layout">The order of the extensions as read, or <see langword="null"/>.</param>
    /// <param name="namespaceUri">The namespace of the element and its list.</param>
    internal static void WriteExtensions(
        PptxXmlWriter writer,
        string prefix,
        string parentLocalName,
        ModelNode owner,
        PreservedXmlEmitter? emitter,
        ExtensionListLayout? layout,
        string namespaceUri = PptxNames.DrawingMl)
    {
        IEnumerable<PreservedPayload> preserved = emitter is not null && owner.PreservedOrNull is { } content ? content : [];
        PptxPreservedPayloadWriter writePayload = emitter is null ? DropPayload : emitter.WritePreserved;
        _ = ExtensionListHandler.Default.Write(writer, prefix, namespaceUri, parentLocalName, owner, preserved, layout, writePayload);
    }

    // Used without an emitter, when no payload is written; only the extensions of the owner are.
    private static void DropPayload(PptxXmlWriter writer, PreservedPayload payload)
    {
    }

    private static int ToSignedByte(byte value)
    {
        return value > sbyte.MaxValue ? value - 256 : value;
    }

    /// <summary>
    /// The walk of a writer over the mapped children of one element: it puts the preserved content of the gap in front of each child there, and what is left behind the last one
    /// (see the remarks of <see cref="TextWriteSupport"/>). Without an emitter it writes nothing.
    /// </summary>
    internal sealed class ChildGaps
    {
        private readonly PptxXmlWriter _writer;
        private readonly PreservedXmlEmitter? _emitter;
        private readonly ModelNode _node;
        private readonly Func<PreservedPayload, bool>? _intercept;
        private int _nextGap;
        private int _children;
        private bool _ahead;
        private Func<PreservedPayload, bool>? _except;

        /// <summary>Initializes the walk.</summary>
        /// <param name="writer">The part writer, in the content of the element (after its attributes).</param>
        /// <param name="emitter">The emitter of the part, or <see langword="null"/> to drop preserved content.</param>
        /// <param name="node">The node that carries the preserved content of the element.</param>
        /// <param name="intercept">
        /// Writes a payload of a gap in place of the emitter and returns <see langword="true"/>, or returns <see langword="false"/> to let the emitter write it; <see langword="null"/>
        /// to let the emitter write every payload (the markup-compatibility blocks of a paragraph, <see cref="TextPreservation"/>).
        /// </param>
        public ChildGaps(PptxXmlWriter writer, PreservedXmlEmitter? emitter, ModelNode node, Func<PreservedPayload, bool>? intercept = null)
        {
            _writer = writer;
            _emitter = emitter;
            _node = node;
            _intercept = intercept;
        }

        /// <summary>
        /// Hands over what markup compatibility kept in front of the first mapped child, before the children that the element writes without this walk: a block in that gap can stand
        /// in place of one of them (<c>a:bodyPr</c> of a text body, <c>a:pPr</c> of a paragraph). The emitter writes each at its place (<see cref="PreservedXmlEmitter.IsAhead"/>); the walk passes over them.
        /// </summary>
        /// <param name="except">Tells which of them stay with the walk, or <see langword="null"/> for none.</param>
        public void Ahead(Func<PreservedPayload, bool>? except = null)
        {
            if (_emitter is null || !_node.HasPreserved)
            {
                return;
            }

            _except = except;
            _emitter.IsAhead = true;
            try
            {
                foreach (PreservedPayload payload in _node.Preserved.GetInGap(0))
                {
                    if (IsHandedOverAhead(payload))
                    {
                        _ = _emitter.WritePayload(_writer.Writer, payload);
                    }
                }
            }
            finally
            {
                _emitter.IsAhead = false;
            }

            _ahead = true;
        }

        /// <summary>Writes the preserved content that sits in front of the mapped child that is about to be written. Calling it again for the same child writes nothing more.</summary>
        public void BeforeChild()
        {
            Through(_children);
        }

        /// <summary>Counts a mapped child that was written.</summary>
        public void ChildWritten()
        {
            _children++;
        }

        /// <summary>Writes the preserved content behind the last mapped child, up to the last gap that any payload names.</summary>
        public void Finish()
        {
            if (_emitter is null)
            {
                return;
            }

            Through(Math.Max(_children, LastGap()));
        }

        private bool IsHandedOverAhead(PreservedPayload payload)
        {
            return (payload.Kind == PreservedKind.AlternateContent || payload.Mce?.Placement is { IsIgnored: true }) && _except?.Invoke(payload) != true;
        }

        private int LastGap()
        {
            int last = 0;
            if (_node.PreservedOrNull is { } content)
            {
                foreach (PreservedPayload payload in content)
                {
                    PreservedAnchor anchor = payload.Anchor;
                    if (anchor.Kind == PreservedAnchorKind.BeforeChild)
                    {
                        last = Math.Max(last, anchor.ChildIndex);
                    }
                    else if (anchor.Kind == PreservedAnchorKind.AfterChild)
                    {
                        last = Math.Max(last, anchor.ChildIndex + 1);
                    }
                }
            }

            return last;
        }

        private void Through(int gap)
        {
            if (_emitter is null)
            {
                return;
            }

            while (_nextGap <= gap)
            {
                if (_intercept is null && !(_ahead && _nextGap == 0))
                {
                    _ = _emitter.WriteGap(_writer.Writer, _node, _nextGap);
                }
                else
                {
                    foreach (PreservedPayload payload in _node.Preserved.GetInGap(_nextGap))
                    {
                        if (payload.Kind != PreservedKind.Attribute && !(_ahead && _nextGap == 0 && IsHandedOverAhead(payload)) && _intercept?.Invoke(payload) != true)
                        {
                            _ = _emitter.WritePayload(_writer.Writer, payload);
                        }
                    }
                }

                _nextGap++;
            }
        }
    }
}

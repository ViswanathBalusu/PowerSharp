// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Runtime.CompilerServices;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Mce;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Pptx.Text;

/// <summary>
/// Markup-compatibility content inside a paragraph (spec 11 section 5.6, SR-TXT-165): an <c>mc:AlternateContent</c> block among the inline items of <c>a:p</c> is kept as a payload
/// with all its branches, while the reader maps the content of its selected branch into inline items. This binds those items to the block, so that the writer writes the block once:
/// as it was read, without the items again, while the items are unchanged; or, once they changed, with the content of the model in place of the stale branches.
/// </summary>
/// <remarks>
/// <para>
/// <b>Reading.</b> The markup-compatibility reader delivers the block to the recorder of the paragraph when it moves onto the first element of the selected branch, and then shows the
/// elements of that branch as children of <c>a:p</c>. <see cref="ParagraphAlternates"/> sees the block arrive among the payloads of the paragraph, counts the elements of its selected
/// branch from its text, and binds the items that the next that many children of <c>a:p</c> produce. A block whose branch has no element binds nothing and is written as recorded. A
/// block nested in a branch, and a branch element that produces no inline item (an <c>a:pPr</c> or <c>a:endParaRPr</c> inside a branch), leave the block untracked. When the paragraph
/// is complete, the canonical hash of the bound items is kept beside the block (<see cref="TextBodyWriter.CanonicalHash"/>): SHA-256 over their serialization with every optional
/// element written, so that it does not depend on what the reader saw present.
/// </para>
/// <para>
/// <b>Writing</b> (<see cref="ParagraphAlternateWrite"/>), as the strategy of spec 21 section 6.3 does for the blocks of a part. When the items in front of which the block stands
/// still hash as they did, the block is written as recorded, byte for byte, and those items are not written again (step 4). Otherwise the bound items that the paragraph still holds are
/// written in the selected <c>mc:Choice</c> with its <c>Requires</c>, the stale branches dropped, or, when the fallback was selected, without the block (step 6, PS2112 and PS0654 from the
/// markup-compatibility writer); a block none of whose items is left is dropped (step 7). An untracked block is dropped and its content written as any other content, with PS2112: written
/// as recorded, it would repeat what the paragraph maps. A copied paragraph shares the payload, and the binding with it, but not the items: its block is written as recorded when the
/// items at its place hash as the bound ones did, and dropped otherwise.
/// </para>
/// </remarks>
internal static class TextPreservation
{
    // The binding of each block, keyed by the markup-compatibility context of its payload, which every copy of the payload (WithAnchor, a cloned node) shares and no other payload has.
    private static readonly ConditionalWeakTable<PreservedMceContext, AlternateBinding> s_bindings = new();

    private static readonly XmlReaderSettings s_shapeSettings = new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        CheckCharacters = false,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
        IgnoreWhitespace = true,
    };

    /// <summary>Counts the elements of the selected branch of a block (SR-TXT-165).</summary>
    /// <param name="rawXml">The text of the <c>mc:AlternateContent</c> element.</param>
    /// <param name="selectedChoice">The index of the selected <c>mc:Choice</c>, <see cref="PreservedMceContext.FallbackChoice"/> or <see cref="PreservedMceContext.NoChoice"/>.</param>
    /// <returns>The number of child elements of the selected branch; 0 when no branch was selected or the text is not well-formed.</returns>
    internal static int CountBranchElements(string rawXml, int selectedChoice)
    {
        ArgumentNullException.ThrowIfNull(rawXml);
        if (selectedChoice == PreservedMceContext.NoChoice)
        {
            return 0;
        }

        int choices = 0;
        int fallbacks = 0;
        int count = 0;
        bool inSelected = false;
        try
        {
            using var reader = XmlReader.Create(new StringReader(rawXml), s_shapeSettings);
            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                if (reader.Depth == 1)
                {
                    bool isMce = string.Equals(reader.NamespaceURI, PptxNames.MarkupCompatibility, StringComparison.Ordinal);
                    inSelected = false;
                    if (isMce && string.Equals(reader.LocalName, "Choice", StringComparison.Ordinal))
                    {
                        inSelected = choices == selectedChoice;
                        choices++;
                    }
                    else if (isMce && string.Equals(reader.LocalName, "Fallback", StringComparison.Ordinal))
                    {
                        inSelected = fallbacks == 0 && selectedChoice == PreservedMceContext.FallbackChoice;
                        fallbacks++;
                    }
                }
                else if (reader.Depth == 2 && inSelected)
                {
                    count++;
                }
            }
        }
        catch (XmlException)
        {
            // The recorder kept well-formed text; a payload that is not binds nothing and is written as recorded.
            return 0;
        }

        return count;
    }

    // The number of branches that regenerating a block drops: the other choices and the fallbacks, or every choice when the fallback was selected.
    private static int StaleBranchCount(string rawXml, int selectedChoice)
    {
        int choices = 0;
        int fallbacks = 0;
        try
        {
            using var reader = XmlReader.Create(new StringReader(rawXml), s_shapeSettings);
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element && reader.Depth == 1 && string.Equals(reader.NamespaceURI, PptxNames.MarkupCompatibility, StringComparison.Ordinal))
                {
                    if (string.Equals(reader.LocalName, "Choice", StringComparison.Ordinal))
                    {
                        choices++;
                    }
                    else if (string.Equals(reader.LocalName, "Fallback", StringComparison.Ordinal))
                    {
                        fallbacks++;
                    }
                }
            }
        }
        catch (XmlException)
        {
            return 0;
        }

        return selectedChoice >= 0 ? Math.Max(0, choices - 1) + fallbacks : choices;
    }

    private static int GapOf(PreservedAnchor anchor)
    {
        return anchor.Kind switch
        {
            PreservedAnchorKind.BeforeChild => anchor.ChildIndex,
            PreservedAnchorKind.AfterChild => anchor.ChildIndex + 1,
            _ => -1,
        };
    }

    private static bool Contains(List<PreservedPayload> payloads, PreservedPayload payload)
    {
        foreach (PreservedPayload candidate in payloads)
        {
            if (candidate.IsSameEntryAs(payload))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Watches the payloads of the holder of one paragraph while its children are read, and binds the inline items of the selected branch of each <c>mc:AlternateContent</c> block to
    /// the block (see the remarks of <see cref="TextPreservation"/>).
    /// </summary>
    internal sealed class ParagraphAlternates
    {
        private readonly ModelNode _holder;
        private readonly List<AlternateBinding> _bindings = [];
        private int _known;
        private AlternateBinding? _open;
        private int _remaining;

        /// <summary>Initializes the watch over the node that holds the payloads of the paragraph while it is read.</summary>
        /// <param name="holder">The holder, whose unknown attributes are recorded already.</param>
        public ParagraphAlternates(ModelNode holder)
        {
            _holder = holder;
            _known = holder.PreservedOrNull?.Count ?? 0;
        }

        /// <summary>Takes in the blocks that the reader recorded on its way to the child element it is on; call it on each child element of <c>a:p</c>, before it is read.</summary>
        public void BeforeElement()
        {
            PreservedContent? content = _holder.PreservedOrNull;
            int count = content?.Count ?? 0;
            for (int i = _known; i < count; i++)
            {
                PreservedPayload payload = content![i];
                if (_open is not null)
                {
                    // Content that the branch holds besides its elements (ignored content, a nested block): it is in the text of the block.
                    _open.Inner.Add(payload);
                }

                if (payload.Kind != PreservedKind.AlternateContent || payload.Mce?.SelectedChoice is not { } selected || payload.Text is not { } text)
                {
                    continue;
                }

                if (_open is not null)
                {
                    // A block in the branch of another: the elements that the outer branch shows are no longer its own, so it is not tracked.
                    _open.IsTracked = false;
                    _open = null;
                    _remaining = 0;
                }

                int elements = CountBranchElements(text, selected);
                if (elements > 0)
                {
                    var binding = new AlternateBinding(payload, elements);
                    _bindings.Add(binding);
                    _open = binding;
                    _remaining = elements;
                }
            }

            _known = count;
        }

        /// <summary>Binds the items that the child element just read produced; call it after each child element of <c>a:p</c>.</summary>
        /// <param name="items">The items of the paragraph so far.</param>
        /// <param name="before">The number of items before the element was read.</param>
        public void AfterElement(List<InlineItem> items, int before)
        {
            _known = _holder.PreservedOrNull?.Count ?? 0;
            if (_open is null)
            {
                return;
            }

            if (items.Count == before)
            {
                // A branch element that is not an item (a:pPr, a:endParaRPr, a duplicate that was dropped) is mapped elsewhere.
                _open.IsTracked = false;
            }

            for (int i = before; i < items.Count; i++)
            {
                _open.Items.Add(items[i]);
            }

            if (--_remaining == 0)
            {
                _open = null;
            }
        }

        /// <summary>Keeps the bindings beside their blocks, with the canonical hash of the bound items; call it once the items are in the paragraph.</summary>
        public void Complete()
        {
            foreach (AlternateBinding binding in _bindings)
            {
                if (binding.IsTracked && binding.Items.Count > 0)
                {
                    binding.Hash = TextBodyWriter.CanonicalHash(binding.Items);
                }
                else
                {
                    binding.IsTracked = false;
                }

                s_bindings.AddOrUpdate(binding.Payload.Mce!, binding);
            }
        }
    }

    /// <summary>What the writer of one paragraph does with its bound <c>mc:AlternateContent</c> blocks (see the remarks of <see cref="TextPreservation"/>).</summary>
    internal sealed class ParagraphAlternateWrite
    {
        private readonly Dictionary<InlineItem, bool> _skipped = new(ReferenceEqualityComparer.Instance);
        private readonly List<Decision> _decisions = [];
        private readonly List<PreservedPayload> _inner = [];
        private readonly PreservedXmlEmitter _emitter;
        private readonly OperationScope _scope;
        private readonly string _partName;

        private ParagraphAlternateWrite(PreservedXmlEmitter emitter, OperationScope scope, string partName)
        {
            _emitter = emitter;
            _scope = scope;
            _partName = partName;
        }

        /// <summary>Decides what happens to each bound block of a paragraph.</summary>
        /// <param name="paragraph">The paragraph.</param>
        /// <param name="emitter">The emitter of the part, or <see langword="null"/> when preserved content is dropped.</param>
        /// <param name="scope">The operation of the save, which receives PS2112.</param>
        /// <param name="partName">The part name that diagnostics name.</param>
        /// <returns>The decisions, or <see langword="null"/> when the paragraph has no bound block.</returns>
        public static ParagraphAlternateWrite? Prepare(Paragraph paragraph, PreservedXmlEmitter? emitter, OperationScope scope, string partName)
        {
            if (emitter is null || paragraph.PreservedOrNull is not { Count: > 0 } content)
            {
                return null;
            }

            ParagraphAlternateWrite? result = null;
            foreach (PreservedPayload payload in content)
            {
                if (payload.Kind != PreservedKind.AlternateContent || payload.Mce is not { } mce || !s_bindings.TryGetValue(mce, out AlternateBinding? binding))
                {
                    continue;
                }

                result ??= new ParagraphAlternateWrite(emitter, scope, partName);
                result.Decide(paragraph, payload, binding);
            }

            return result;
        }

        /// <summary>Tells whether an item is written by its block, so that the paragraph writer leaves it out where it stands; it still counts as a child for the anchors.</summary>
        /// <param name="item">The item.</param>
        /// <returns><see langword="true"/> when a block writes the item.</returns>
        public bool IsSkipped(InlineItem item)
        {
            return _skipped.ContainsKey(item);
        }

        /// <summary>Writes a payload of the paragraph as decided: a bound block, or nothing for content that a block written as recorded holds in its text.</summary>
        /// <param name="writer">The part writer, in the content of <c>a:p</c>.</param>
        /// <param name="payload">The payload, from the gap that is written.</param>
        /// <param name="writeItem">Writes an item as the paragraph writer does.</param>
        /// <returns><see langword="true"/> when the payload was handled here; <see langword="false"/> when the emitter writes it.</returns>
        public bool WritePayload(PptxXmlWriter writer, PreservedPayload payload, Action<InlineItem> writeItem)
        {
            if (Contains(_inner, payload))
            {
                return true;
            }

            foreach (Decision decision in _decisions)
            {
                if (!decision.Payload.IsSameEntryAs(payload))
                {
                    continue;
                }

                switch (decision.Action)
                {
                    case AlternateContentAction.WriteRecorded:
                        return false;
                    case AlternateContentAction.Regenerate:
                        Regenerate(writer, payload, decision, writeItem);
                        return true;
                    default:
                        return true;
                }
            }

            return false;
        }

        private void Decide(Paragraph paragraph, PreservedPayload payload, AlternateBinding binding)
        {
            if (!binding.IsTracked)
            {
                _decisions.Add(new Decision(payload, AlternateContentAction.Drop, []));
                ReportDropped(payload);
                return;
            }

            // Step 4: the items in front of which the block stands hash as the bound ones did.
            int gap = GapOf(payload.Anchor);
            if (gap >= 0 && gap + binding.Items.Count <= paragraph.Items.Count && binding.Items.Count > 0)
            {
                var atPlace = new List<InlineItem>(binding.Items.Count);
                for (int i = gap; i < gap + binding.Items.Count && i < paragraph.Items.Count; i++)
                {
                    atPlace.Add(paragraph.Items[i]);
                }

                if (atPlace.Count == binding.Items.Count && TextBodyWriter.CanonicalHash(atPlace).AsSpan().SequenceEqual(binding.Hash.AsSpan()))
                {
                    _decisions.Add(new Decision(payload, AlternateContentAction.WriteRecorded, atPlace));
                    foreach (InlineItem item in atPlace)
                    {
                        _skipped[item] = true;
                    }

                    _inner.AddRange(binding.Inner);
                    return;
                }
            }

            // Steps 6 and 7: the bound items that the paragraph still holds, in their order.
            var present = new List<InlineItem>();
            foreach (InlineItem item in paragraph.Items)
            {
                if (binding.Items.Contains(item))
                {
                    present.Add(item);
                }
            }

            if (present.Count == 0)
            {
                _decisions.Add(new Decision(payload, AlternateContentAction.Drop, []));
                return;
            }

            _decisions.Add(new Decision(payload, AlternateContentAction.Regenerate, present));
            foreach (InlineItem item in present)
            {
                _skipped[item] = true;
            }
        }

        private void Regenerate(PptxXmlWriter writer, PreservedPayload payload, Decision decision, Action<InlineItem> writeItem)
        {
            var record = new AlternateContentRecord(payload.Text!, payload.Mce!.SelectedChoice!.Value, []);
            _emitter.Mce.WriteEditedAlternateContent(
                writer.Writer,
                record,
                AlternateContentWritePolicy.Drop,
                _ =>
                {
                    foreach (InlineItem item in decision.Items)
                    {
                        writeItem(item);
                    }
                });
            ReportDropped(payload);
        }

        // PS2112 once for the block, when dropping or regenerating it loses branches.
        private void ReportDropped(PreservedPayload payload)
        {
            if (StaleBranchCount(payload.Text!, payload.Mce!.SelectedChoice!.Value) == 0)
            {
                return;
            }

            _scope.Diagnostics.Report(
                DiagnosticDescriptors.AlternateContentFallbackDropped,
                new DiagnosticLocation(PartName: _partName),
                deduplicationKey: "PS2112:a:p");
        }

        private readonly record struct Decision(PreservedPayload Payload, AlternateContentAction Action, List<InlineItem> Items);
    }

    // A block of a paragraph with the items that its selected branch produced.
    private sealed class AlternateBinding
    {
        public AlternateBinding(PreservedPayload payload, int elements)
        {
            Payload = payload;
            Elements = elements;
        }

        public PreservedPayload Payload { get; }

        // The number of elements of the selected branch.
        public int Elements { get; }

        public List<InlineItem> Items { get; } = [];

        // The payloads that the reader recorded on the paragraph while it was in the branch; the text of the block holds them.
        public List<PreservedPayload> Inner { get; } = [];

        public bool IsTracked { get; set; } = true;

        public ImmutableArray<byte> Hash { get; set; } = [];
    }
}

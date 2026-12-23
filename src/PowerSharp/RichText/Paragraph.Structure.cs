// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Primitives;

namespace PowerSharp.RichText;

/// <summary>Splitting and merging paragraphs and changing their level (spec 11 FR-TXT-238, FR-TXT-239 and FR-TXT-241).</summary>
public sealed partial class Paragraph
{
    // How far PowerPoint moves a declared left margin for one level, whatever the list styles say: 0.5 inch.
    private const long LevelMarginEmu = 457_200;

    // The limits of ST_TextMargin.
    private const long MaxMarginEmu = 51_206_400;

    /// <summary>
    /// Splits the paragraph at an agent-text offset, as pressing Enter does (FR-TXT-238): a paragraph with copies of the paragraph
    /// properties and end-of-paragraph run properties is inserted after this one and takes the items behind the offset. The call records one change.
    /// </summary>
    /// <param name="offset">The offset in UTF-16 code units, from 0 (this paragraph becomes empty) to the length of <see cref="Text"/> (the new one is empty).</param>
    /// <returns>The new paragraph.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="offset"/> is negative or greater than the length of the text.</exception>
    /// <exception cref="ArgumentException"><paramref name="offset"/> falls inside a field, another item or a surrogate pair; nothing changes (FR-TXT-237).</exception>
    /// <exception cref="InvalidOperationException">The paragraph is not in a text body.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The body has <c>Text.MaxParagraphsPerBody</c> paragraphs; PS1111 is reported and nothing changes.</exception>
    public Paragraph SplitAt(int offset)
    {
        TextBody body = RequireBody("split");
        TextRange.CheckBoundary(this, offset, nameof(offset));
        TextLimits.RequireParagraphRoom(body);
        ItemPlace place = RunSplitter.FindStart(this, offset);
        var state = TextEditReadState.Of(body);
        using var batch = ChangeBatch.Begin(body);
        int index = place.Index;
        if (place.Inside > 0)
        {
            _ = SplitRun(index, place.Inside, state);
            index++;
        }

        return SplitBefore(body, index, state);
    }

    /// <summary>
    /// Appends the items of the next paragraph to this one and removes the next paragraph, as deleting the paragraph mark does (FR-TXT-239).
    /// This paragraph keeps its paragraph properties and takes the end-of-paragraph run properties of the next one. The call records one change.
    /// </summary>
    /// <exception cref="InvalidOperationException">The paragraph is not in a text body, or it is the last one.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The two paragraphs have more than <c>Text.MaxItemsPerParagraph</c> items; PS1111 is reported and nothing changes.</exception>
    public void MergeWithNext()
    {
        TextBody body = RequireBody("merge");
        int index = body.IndexOf(this);
        if (index + 1 == body.Paragraphs.Count)
        {
            throw new InvalidOperationException("Cannot merge the last paragraph of a text body: there is no next paragraph.");
        }

        TextLimits.RequireItemRoom(this, body.Paragraphs[index + 1].Items.Count);
        using var batch = ChangeBatch.Begin(body);
        TakeNext(body, index);
    }

    /// <summary>
    /// Moves the paragraph one outline level down, to at most 8 (FR-TXT-241). The list styles give the indentation of the new level; a left
    /// margin that the paragraph declares itself grows by 0.5 inch, as with PowerPoint's command. At level 8 nothing changes.
    /// </summary>
    public void IncreaseLevel()
    {
        ChangeLevel(1);
    }

    /// <summary>
    /// Moves the paragraph one outline level up, to at least 0 (FR-TXT-241). The list styles give the indentation of the new level; a left
    /// margin that the paragraph declares itself shrinks by 0.5 inch, to at least 0. At level 0 nothing changes.
    /// </summary>
    public void DecreaseLevel()
    {
        ChangeLevel(-1);
    }

    /// <summary>Splits the run at <paramref name="index"/>; the second half is a new run behind it with copies of all it declares and preserves except the bookmark (FR-TXT-214).</summary>
    /// <param name="index">The index of a run.</param>
    /// <param name="cut">The offset strictly inside its text and not inside a surrogate pair.</param>
    /// <param name="state">What the reader kept for the body.</param>
    /// <returns>The second half.</returns>
    internal Run SplitRun(int index, int cut, TextEditReadState state)
    {
        var left = (Run)_items[index];
        string text = left.Text;
        var right = new Run(text[cut..], left.Properties);
        right.Properties.Bookmark = null;
        TextCloning.CopyPreserved(left, right, null);
        state.Copy(left.Properties, right.Properties);
        left.SetTextKeepingMarks(text[..cut]);
        Attach(index + 1, right);
        return right;
    }

    /// <summary>
    /// Inserts a paragraph with the formatting of this one after it and moves the items from <paramref name="index"/> on into it, together
    /// with the preserved content that stands among them, so that an alternate-content block stays with the items it shows.
    /// </summary>
    /// <param name="body">The body of the paragraph.</param>
    /// <param name="index">The index of the first item that moves, or the number of items to move none.</param>
    /// <param name="state">What the reader kept for the body.</param>
    /// <returns>The new paragraph.</returns>
    internal Paragraph SplitBefore(TextBody body, int index, TextEditReadState state)
    {
        Paragraph tail = CreateEmptyWithSameFormatting();
        state.CopyFormatting(this, tail);
        int place = body.IndexOf(this);
        body.AttachRange(place + 1, [tail], AgentText.GetParagraphStart(body, place) + (index == _items.Count ? AgentText.GetLength(this) : AgentText.GetItemStart(this, index)));
        if (index == _items.Count)
        {
            return tail;
        }

        var payloads = new List<PreservedPayload>();
        if (PreservedOrNull is { Count: > 0 } preserved)
        {
            for (int i = preserved.Count - 1; i >= 0; i--)
            {
                PreservedPayload payload = preserved[i];
                if (payload.Anchor.IsChildRelative && payload.Anchor.ChildIndex >= index)
                {
                    payloads.Add(payload.WithAnchor(Shift(payload.Anchor, -index)));
                    preserved.RemoveAt(i);
                }
            }
        }

        var moved = new InlineItem[_items.Count - index];
        for (int i = moved.Length - 1; i >= 0; i--)
        {
            moved[i] = _items.DetachAt(index + i);
        }

        tail.AttachRange(0, moved);
        for (int i = payloads.Count - 1; i >= 0; i--)
        {
            tail.Preserved.Add(payloads[i]);
        }

        return tail;
    }

    /// <summary>Merges the next paragraph into this one, without checks. The caller holds a change batch.</summary>
    /// <param name="body">The body of the paragraph.</param>
    /// <param name="index">The index of this paragraph; there is one behind it.</param>
    internal void TakeNext(TextBody body, int index)
    {
        Paragraph next = body.Paragraphs[index + 1];
        PreservedPayload[] payloads = next.PreservedOrNull?.SnapshotPayloads() ?? [];
        InlineItem[] moved = [.. next._items];
        int count = _items.Count;
        int textAt = AgentText.GetParagraphStart(body, index) + AgentText.GetLength(this);
        TextBody.MarkLayoutDirty(this);
        next._items.DetachAll();
        AttachRange(count, moved);
        foreach (PreservedPayload payload in payloads)
        {
            // An attribute of the a:p that goes has no place; what stands among its items goes with them.
            if (payload.Anchor.IsChildRelative)
            {
                Preserved.Add(payload.WithAnchor(Shift(payload.Anchor, count)));
            }
        }

        // The node itself changes its owner, so that what the reader kept for it stays valid.
        RunProperties end = next.EndProperties;
        _ = next.SetChild(ref next._endProperties, new RunProperties());
        _ = SetChild(ref _endProperties, end);
        body.DetachRange(index + 1, 1, textAt);
    }

    /// <summary>Attaches detached items as one step. The caller has checked the limits.</summary>
    /// <param name="index">The position of the first one.</param>
    /// <param name="items">The items.</param>
    internal void AttachRange(int index, IReadOnlyList<InlineItem> items)
    {
        if (items.Count > 0)
        {
            bool isFilled = _items.Count == 0;
            TextBody.MarkLayoutDirty(this);
            _items.AttachRangeAt(index, items);
            if (isFilled)
            {
                Body?.OnParagraphFilled(this);
            }
        }
    }

    /// <summary>Detaches a range of items.</summary>
    /// <param name="index">The index of the first one.</param>
    /// <param name="count">Their number.</param>
    internal void DetachRange(int index, int count)
    {
        if (count <= 0)
        {
            return;
        }

        TextBody.MarkLayoutDirty(this);
        for (int i = index + count - 1; i >= index; i--)
        {
            _ = _items.DetachAt(i);
        }
    }

    /// <summary>Gets the index of an item of this paragraph.</summary>
    /// <param name="item">The item.</param>
    /// <returns>The index, or -1.</returns>
    internal int IndexOf(InlineItem item)
    {
        return _items.IndexOf(item);
    }

    private static PreservedAnchor Shift(PreservedAnchor anchor, int by)
    {
        return anchor.Kind == PreservedAnchorKind.BeforeChild
            ? PreservedAnchor.BeforeChild(anchor.ChildIndex + by)
            : PreservedAnchor.AfterChild(anchor.ChildIndex + by);
    }

    private TextBody RequireBody(string what)
    {
        return Body ?? throw new InvalidOperationException("Cannot " + what + " a paragraph that is not in a text body. Add it to a body first.");
    }

    private void ChangeLevel(int by)
    {
        int level = Level + by;
        if (level is < 0 or > 8)
        {
            return;
        }

        using var batch = ChangeBatch.Begin(this);
        Properties.Level = level == 0 ? null : level;
        if (Properties.MarginLeft is { } margin)
        {
            Properties.MarginLeft = new Length(Math.Clamp(margin.Emu + (by * LevelMarginEmu), 0, MaxMarginEmu));
        }
    }
}

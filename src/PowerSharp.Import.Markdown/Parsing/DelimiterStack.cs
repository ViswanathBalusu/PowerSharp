// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Import.Markdown.Parsing;

/// <summary>
/// An entry of the delimiter stack: a run of <c>*</c>, <c>_</c> or (GFM strikethrough) <c>~</c> characters that can
/// open or close emphasis (CommonMark 0.31.2, appendix "A parsing strategy", section "Phase 2: inline structure").
/// </summary>
internal sealed class Delimiter
{
    public Delimiter(char character, int count, bool canOpen, bool canClose, InlineItem node)
    {
        Character = character;
        Count = count;
        OriginalCount = count;
        CanOpen = canOpen;
        CanClose = canClose;
        Node = node;
    }

    /// <summary>Gets the delimiter character.</summary>
    public char Character { get; }

    /// <summary>Gets or sets the number of delimiters of the run that are not used yet.</summary>
    public int Count { get; set; }

    /// <summary>Gets the length of the run as written, which the rule of 3 looks at.</summary>
    public int OriginalCount { get; }

    /// <summary>Gets a value that tells whether the run is a potential opener.</summary>
    public bool CanOpen { get; }

    /// <summary>Gets a value that tells whether the run is a potential closer.</summary>
    public bool CanClose { get; }

    /// <summary>Gets the text item that holds the delimiters that are not used yet.</summary>
    public InlineItem Node { get; }

    /// <summary>Gets or sets the entry below this one.</summary>
    public Delimiter? Previous { get; set; }

    /// <summary>Gets or sets the entry above this one.</summary>
    public Delimiter? Next { get; set; }
}

/// <summary>An entry of the bracket stack: a <c>[</c> or <c>![</c> that may start a link or an image.</summary>
internal sealed class Bracket
{
    public Bracket(InlineItem node, int labelStart, bool isImage, Delimiter? previousDelimiter, int depth)
    {
        Node = node;
        LabelStart = labelStart;
        IsImage = isImage;
        PreviousDelimiter = previousDelimiter;
        Depth = depth;
    }

    /// <summary>Gets the text item of the <c>[</c> or <c>![</c>.</summary>
    public InlineItem Node { get; }

    /// <summary>Gets the offset of the first character after the <c>[</c>.</summary>
    public int LabelStart { get; }

    /// <summary>Gets a value that tells whether this is the opener of an image.</summary>
    public bool IsImage { get; }

    /// <summary>Gets the top of the delimiter stack when the bracket was pushed: the emphasis in the link text lies above it.</summary>
    public Delimiter? PreviousDelimiter { get; }

    /// <summary>Gets the position of the entry in the bracket stack, 0 at the bottom.</summary>
    public int Depth { get; }

    /// <summary>Gets or sets a value that tells whether another bracket was pushed after this one (then the link text holds a bracket and cannot be a reference label).</summary>
    public bool BracketAfter { get; set; }
}

/// <summary>
/// The delimiter stack and the bracket stack of the inline phase, and the procedure "process emphasis" of the
/// CommonMark 0.31.2 appendix, extended with GFM strikethrough.
/// </summary>
/// <remarks>
/// <para>
/// "Process emphasis" walks the closers from the bottom up and searches each one's opener downward. A search that
/// fails records its lower bound per kind of closer (character, whether the closer can also open, and its length
/// modulo 3 for the rule of 3; the length itself for tildes), so no later search covers the same entries again and
/// the procedure is linear in the number of delimiter runs.
/// </para>
/// <para>
/// Deactivating the link openers below a link (links cannot contain links) is a single bound: every link opener
/// whose <see cref="Bracket.Depth"/> lies below <c>_inactiveBelow</c> is inactive. This keeps the step constant time
/// where walking the stack would make many links after many open brackets quadratic.
/// </para>
/// </remarks>
internal sealed class DelimiterStack
{
    // Kinds of closer: '_' 0..5 and '*' 6..11 (3 when the closer can also open, plus the run length mod 3),
    // '~' 12 and 13 (run length 1 or 2).
    private const int KindCount = 14;

    private readonly List<Bracket> _brackets = [];
    private readonly Delimiter?[] _openersBottom = new Delimiter?[KindCount];
    private int _inactiveBelow;

    /// <summary>Gets the top of the delimiter stack, or <see langword="null"/> when it is empty.</summary>
    public Delimiter? Top { get; private set; }

    /// <summary>Gets the top of the bracket stack, or <see langword="null"/> when it is empty.</summary>
    public Bracket? TopBracket => _brackets.Count == 0 ? null : _brackets[^1];

    /// <summary>Pushes a delimiter run.</summary>
    /// <param name="delimiter">The new entry.</param>
    public void Push(Delimiter delimiter)
    {
        delimiter.Previous = Top;
        if (Top is not null)
        {
            Top.Next = delimiter;
        }

        Top = delimiter;
    }

    /// <summary>Pushes a bracket; the bracket below it learns that a bracket follows.</summary>
    /// <param name="node">The text item of the <c>[</c> or <c>![</c>.</param>
    /// <param name="labelStart">The offset after the <c>[</c>.</param>
    /// <param name="isImage">Whether the bracket opens an image.</param>
    public void PushBracket(InlineItem node, int labelStart, bool isImage)
    {
        if (_brackets.Count > 0)
        {
            _brackets[^1].BracketAfter = true;
        }

        _brackets.Add(new Bracket(node, labelStart, isImage, Top, _brackets.Count));
    }

    /// <summary>Removes the top of the bracket stack.</summary>
    public void PopBracket()
    {
        _brackets.RemoveAt(_brackets.Count - 1);
        if (_inactiveBelow > _brackets.Count)
        {
            _inactiveBelow = _brackets.Count;
        }
    }

    /// <summary>Tells whether a bracket can still start a link or image: image openers always can, link openers until a link closes after them.</summary>
    /// <param name="bracket">The bracket.</param>
    /// <returns><see langword="true"/> when the bracket is active.</returns>
    public bool IsActive(Bracket bracket)
    {
        return bracket.IsImage || bracket.Depth >= _inactiveBelow;
    }

    /// <summary>Marks every link opener that is on the bracket stack now as inactive.</summary>
    public void DeactivateLinkOpeners()
    {
        _inactiveBelow = _brackets.Count;
    }

    /// <summary>
    /// Matches the openers and closers above <paramref name="stackBottom"/>, turns each match into emphasis, strong
    /// emphasis or strikethrough around the items between them, and removes every entry above the bottom.
    /// </summary>
    /// <param name="stackBottom">The entry to stop at, or <see langword="null"/> to process the whole stack.</param>
    public void ProcessEmphasis(Delimiter? stackBottom)
    {
        for (int i = 0; i < KindCount; i++)
        {
            _openersBottom[i] = stackBottom;
        }

        // Find the first closer above the bottom.
        Delimiter? closer = Top;
        while (closer is not null && !ReferenceEquals(closer.Previous, stackBottom))
        {
            closer = closer.Previous;
        }

        while (closer is not null)
        {
            if (!closer.CanClose)
            {
                closer = closer.Next;
                continue;
            }

            int kind = KindOf(closer);
            Delimiter? opener = closer.Previous;
            bool found = false;
            while (opener is not null && !ReferenceEquals(opener, stackBottom) && !ReferenceEquals(opener, _openersBottom[kind]))
            {
                if (opener.Character == closer.Character && opener.CanOpen && Matches(opener, closer))
                {
                    found = true;
                    break;
                }

                opener = opener.Previous;
            }

            Delimiter oldCloser = closer;
            if (found)
            {
                closer = Combine(opener!, closer);
            }
            else
            {
                closer = closer.Next;

                // No opener of this kind lies above the bound any more; later closers of the kind stop here.
                _openersBottom[kind] = oldCloser.Previous;
                if (!oldCloser.CanOpen)
                {
                    // A closer that cannot open is no use to anything after it.
                    Remove(oldCloser);
                }
            }
        }

        while (Top is not null && !ReferenceEquals(Top, stackBottom))
        {
            Remove(Top);
        }
    }

    private static int KindOf(Delimiter closer)
    {
        return closer.Character switch
        {
            '_' => (closer.CanOpen ? 3 : 0) + (closer.OriginalCount % 3),
            '*' => 6 + (closer.CanOpen ? 3 : 0) + (closer.OriginalCount % 3),
            _ => 12 + (closer.OriginalCount - 1),
        };
    }

    private static bool Matches(Delimiter opener, Delimiter closer)
    {
        if (closer.Character == '~')
        {
            // GFM strikethrough: the runs must have the same length.
            return opener.Count == closer.Count;
        }

        // The rule of 3: when one of the runs can both open and close, the sum of the lengths must not be a
        // multiple of 3 unless both lengths are.
        bool oddMatch = (closer.CanOpen || opener.CanClose)
            && closer.OriginalCount % 3 != 0
            && (opener.OriginalCount + closer.OriginalCount) % 3 == 0;
        return !oddMatch;
    }

    /// <summary>Builds the container for a matched pair and returns the closer to continue with.</summary>
    private Delimiter? Combine(Delimiter opener, Delimiter closer)
    {
        InlineItemKind kind;
        int used;
        if (closer.Character == '~')
        {
            kind = InlineItemKind.Strikethrough;
            used = closer.Count;
        }
        else
        {
            used = closer.Count >= 2 && opener.Count >= 2 ? 2 : 1;
            kind = used == 2 ? InlineItemKind.Strong : InlineItemKind.Emphasis;
        }

        InlineItem openerNode = opener.Node;
        InlineItem closerNode = closer.Node;
        opener.Count -= used;
        closer.Count -= used;

        // The used delimiters are the inner ones: the end of the opener run and the start of the closer run.
        openerNode.End -= used;
        closerNode.Start += used;
        InlineItem container = new(kind, openerNode.End, closerNode.Start);
        InlineItem.MoveBetween(openerNode, closerNode, container);
        openerNode.InsertAfter(container);

        // Delimiters between the opener and the closer can no longer match anything.
        if (!ReferenceEquals(opener.Next, closer))
        {
            opener.Next = closer;
            closer.Previous = opener;
        }

        if (opener.Count == 0)
        {
            openerNode.Unlink();
            Remove(opener);
        }

        if (closer.Count == 0)
        {
            closerNode.Unlink();
            Delimiter? next = closer.Next;
            Remove(closer);
            return next;
        }

        return closer;
    }

    private void Remove(Delimiter delimiter)
    {
        if (delimiter.Previous is not null)
        {
            delimiter.Previous.Next = delimiter.Next;
        }

        if (delimiter.Next is not null)
        {
            delimiter.Next.Previous = delimiter.Previous;
        }
        else
        {
            Top = delimiter.Previous;
        }
    }
}

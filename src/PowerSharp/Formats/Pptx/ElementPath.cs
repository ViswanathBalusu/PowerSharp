// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Text;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// The path of the open elements of a part that the streaming reader is in, as the reader's diagnostics name it (spec 21 section 4.2,
/// FR-PPTX-031): <c>p:sld/p:cSld/p:spTree/p:sp[3]</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Form.</b> The steps are the names of the open elements from the root, separated by <c>/</c>, without a leading slash. A step is
/// <c>prefix:local</c>, or the local name when the prefix is empty. The prefix is the conventional one of the namespace
/// (<see cref="PptxNameTable.GetCanonicalPrefix"/>: <c>p</c>, <c>a</c>, <c>r</c>, <c>p14</c>, and so on), so that the path of a part does not depend
/// on the prefixes its producer chose; a namespace the table does not know keeps the prefix of the document.
/// </para>
/// <para>
/// <b>Index.</b> A step ends with <c>[n]</c> when the element is the n-th element with that expanded name among its siblings and n is 2 or more
/// (XPath positions, counting from 1, whatever lies between the siblings). The first element of a name carries no index, because a stream
/// cannot know when it starts that others follow: <c>p:sp</c> is the first shape and <c>p:sp[3]</c> the third. Positions are those of the view
/// that the markup-compatibility reader presents, so the children of the selected <c>mc:Choice</c> count as children of the element that holds the
/// <c>mc:AlternateContent</c>.
/// </para>
/// <para>
/// <b>Cost.</b> <see cref="Push"/> and <see cref="Pop"/> allocate nothing once the path has been as deep as the part; the string is built only
/// by <see cref="ToString"/>. A parent counts at most <see cref="MaxTrackedNames"/> distinct child names; a child with another name than those is
/// shown without an index, which bounds the memory a part of many distinct names can take.
/// </para>
/// <para>This type is for one reader on one thread.</para>
/// </remarks>
internal sealed class ElementPath
{
    /// <summary>The number of distinct child names a parent counts siblings of; beyond it a new name is shown without an index.</summary>
    public const int MaxTrackedNames = 4096;

    // A parent with at most this many distinct child names counts them in a short array; more use a dictionary.
    private const int LinearNames = 8;

    [ThreadStatic]
    private static ElementPath? s_spare;

    private Frame[] _frames = new Frame[16];
    private int _depth;

    /// <summary>Gets the number of open elements, which is 0 outside the root element.</summary>
    public int Depth => _depth;

    /// <summary>Gets the local name of the innermost open element, or <see langword="null"/> when none is open.</summary>
    public string? LocalName => _depth == 0 ? null : _frames[_depth - 1].LocalName;

    /// <summary>Gets the namespace URI of the innermost open element, or <see langword="null"/> when none is open.</summary>
    public string? NamespaceUri => _depth == 0 ? null : _frames[_depth - 1].NamespaceUri;

    /// <summary>Gets the position of the innermost open element among the siblings of its name, counted from 1; 0 when none is open.</summary>
    public int Index => _depth == 0 ? 0 : _frames[_depth - 1].Index;

    /// <summary>Opens an element.</summary>
    /// <param name="namespaceUri">The namespace URI of the element, empty for none.</param>
    /// <param name="localName">The local name of the element.</param>
    /// <param name="prefix">The prefix the document gave the element, empty for none.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public void Push(string namespaceUri, string localName, string prefix)
    {
        ArgumentNullException.ThrowIfNull(namespaceUri);
        ArgumentNullException.ThrowIfNull(localName);
        ArgumentNullException.ThrowIfNull(prefix);

        int index = 1;
        if (_depth != 0)
        {
            Frame parent = _frames[_depth - 1];
            index = parent.Children.Count(namespaceUri, localName);
            parent.ChildCount++;
            if (parent.Tally is { } tally)
            {
                tally.Count = parent.ChildCount;
            }
        }

        if (_depth == _frames.Length)
        {
            Array.Resize(ref _frames, _frames.Length * 2);
        }

        Frame frame = _frames[_depth] ??= new Frame();
        frame.NamespaceUri = namespaceUri;
        frame.LocalName = localName;
        frame.Prefix = prefix;
        frame.Index = index;
        frame.ChildCount = 0;
        frame.Tally = null;
        frame.Children.Clear();
        _depth++;
    }

    /// <summary>Gets the number of child elements that the open element at a level has had so far, the open one included.</summary>
    /// <param name="level">The level of the element, 1 for the root.</param>
    /// <returns>The number.</returns>
    /// <exception cref="ArgumentOutOfRangeException">No element is open at the level.</exception>
    public int GetChildCount(int level)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(level, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(level, _depth);
        return _frames[level - 1].ChildCount;
    }

    /// <summary>Gets the count of the child elements of the innermost open element, which goes on as more of them are read and holds their number once the element has ended.</summary>
    /// <returns>The count.</returns>
    /// <exception cref="InvalidOperationException">No element is open.</exception>
    public ElementTally TallyChildren()
    {
        if (_depth == 0)
        {
            throw new InvalidOperationException("No element is open.");
        }

        Frame frame = _frames[_depth - 1];
        return frame.Tally ??= new ElementTally { Count = frame.ChildCount };
    }

    /// <summary>Gets the open elements from a level to the innermost one.</summary>
    /// <param name="level">The level of the first element, 1 for the root.</param>
    /// <returns>The elements, the outermost first.</returns>
    /// <exception cref="ArgumentOutOfRangeException">No element is open at the level.</exception>
    public ImmutableArray<ElementStep> GetSteps(int level)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(level, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(level, _depth);
        ImmutableArray<ElementStep>.Builder steps = ImmutableArray.CreateBuilder<ElementStep>(_depth - level + 1);
        for (int i = level - 1; i < _depth; i++)
        {
            Frame frame = _frames[i];
            steps.Add(new ElementStep(frame.NamespaceUri, frame.LocalName, frame.Index));
        }

        return steps.MoveToImmutable();
    }

    /// <summary>Closes the innermost open element. Nothing happens when none is open.</summary>
    public void Pop()
    {
        if (_depth > 0)
        {
            _depth--;
        }
    }

    /// <summary>Closes every element.</summary>
    public void Clear()
    {
        _depth = 0;
    }

    /// <summary>Gets the path in the form of FR-PPTX-031, for example <c>p:sld/p:cSld/p:spTree/p:sp[3]</c>; empty when no element is open.</summary>
    /// <returns>The path.</returns>
    public override string ToString()
    {
        if (_depth == 0)
        {
            return string.Empty;
        }

        var builder = new StringBuilder();
        for (int i = 0; i < _depth; i++)
        {
            if (i > 0)
            {
                builder.Append('/');
            }

            AppendStep(builder, _frames[i]);
        }

        return builder.ToString();
    }

    private static void AppendStep(StringBuilder builder, Frame frame)
    {
        string? prefix = PptxNameTable.GetCanonicalPrefix(frame.NamespaceUri);
        if (prefix is null)
        {
            // A namespace that the table does not know keeps the document's prefix; a name in no namespace has none.
            prefix = frame.NamespaceUri.Length == 0 ? string.Empty : frame.Prefix;
        }

        if (prefix.Length > 0)
        {
            builder.Append(prefix).Append(':');
        }

        builder.Append(frame.LocalName);
        if (frame.Index > 1)
        {
            builder.Append('[').Append(frame.Index.ToString(CultureInfo.InvariantCulture)).Append(']');
        }
    }

    /// <summary>Gets an empty path: the one that was returned last on this thread, or a new one.</summary>
    /// <returns>The path.</returns>
    internal static ElementPath Rent()
    {
        ElementPath path = s_spare ?? new ElementPath();
        s_spare = null;
        return path;
    }

    /// <summary>Keeps a path that nothing uses any more for <see cref="Rent"/>, with its arrays and without the names in them.</summary>
    /// <param name="path">The path.</param>
    internal static void Return(ElementPath path)
    {
        ArgumentNullException.ThrowIfNull(path);
        path._depth = 0;
        foreach (Frame? frame in path._frames)
        {
            // The frames are made from the front.
            if (frame is null)
            {
                break;
            }

            frame.Forget();
        }

        s_spare = path;
    }

    // An open element: its name, and the count of its children by name, for the index of the next child.
    private sealed class Frame
    {
        public string NamespaceUri = string.Empty;
        public string LocalName = string.Empty;
        public string Prefix = string.Empty;
        public int Index;
        public int ChildCount;
        public ElementTally? Tally;
        public readonly SiblingCounter Children = new();

        public void Forget()
        {
            NamespaceUri = string.Empty;
            LocalName = string.Empty;
            Prefix = string.Empty;
            Tally = null;
            Children.Forget();
        }
    }

    // Counts the children of one element by expanded name. A few names are kept in arrays and searched in order; more move to a dictionary.
    private sealed class SiblingCounter
    {
        // Most elements have no child, so the arrays are made for the first one.
        private string[] _namespaces = [];
        private string[] _names = [];
        private int[] _counts = [];
        private int _size;
        private Dictionary<(string Namespace, string Name), int>? _many;

        // Counts one more child with the name and returns its position among them, 1 for the first. A name beyond the tracked ones gets 1.
        public int Count(string namespaceUri, string localName)
        {
            if (_many is not null)
            {
                return CountMany(namespaceUri, localName);
            }

            for (int i = 0; i < _size; i++)
            {
                if (string.Equals(_names[i], localName, StringComparison.Ordinal) && string.Equals(_namespaces[i], namespaceUri, StringComparison.Ordinal))
                {
                    return ++_counts[i];
                }
            }

            if (_size == LinearNames)
            {
                _many = new Dictionary<(string Namespace, string Name), int>(LinearNames * 2);
                for (int i = 0; i < _size; i++)
                {
                    _many[(_namespaces[i], _names[i])] = _counts[i];
                }

                return CountMany(namespaceUri, localName);
            }

            if (_size == _names.Length)
            {
                int size = Math.Max(_size * 2, 4);
                Array.Resize(ref _namespaces, size);
                Array.Resize(ref _names, size);
                Array.Resize(ref _counts, size);
            }

            _namespaces[_size] = namespaceUri;
            _names[_size] = localName;
            _counts[_size] = 1;
            _size++;
            return 1;
        }

        // Clears the arrays too.
        public void Forget()
        {
            Clear();
            Array.Clear(_namespaces);
            Array.Clear(_names);
        }

        public void Clear()
        {
            // The names stay in the arrays and are overwritten by the next children; they point at atomized strings of the load.
            _size = 0;
            _many?.Clear();
            _many = null;
        }

        private int CountMany(string namespaceUri, string localName)
        {
            (string, string) key = (namespaceUri, localName);
            if (_many!.TryGetValue(key, out int count))
            {
                _many[key] = ++count;
                return count;
            }

            if (_many.Count >= MaxTrackedNames)
            {
                return 1;
            }

            _many[key] = 1;
            return 1;
        }
    }
}

/// <summary>One step of an <see cref="ElementPath"/>: an element by its expanded name and its position among the siblings of that name.</summary>
/// <param name="NamespaceUri">The namespace URI, empty for none.</param>
/// <param name="LocalName">The local name.</param>
/// <param name="Index">The position among the siblings of the name, counted from 1.</param>
internal readonly record struct ElementStep(string NamespaceUri, string LocalName, int Index)
{
    /// <summary>Tells whether the step names an element with the expanded name.</summary>
    /// <param name="namespaceUri">The namespace URI.</param>
    /// <param name="localName">The local name.</param>
    /// <returns><see langword="true"/> when both are equal.</returns>
    public bool Is(string namespaceUri, string localName)
    {
        return string.Equals(LocalName, localName, StringComparison.Ordinal) && string.Equals(NamespaceUri, namespaceUri, StringComparison.Ordinal);
    }
}

/// <summary>The number of child elements of one element of a part, which grows while the element is read (<see cref="ElementPath.TallyChildren"/>).</summary>
internal sealed class ElementTally
{
    /// <summary>Gets or sets the number of child elements.</summary>
    public int Count { get; set; }
}

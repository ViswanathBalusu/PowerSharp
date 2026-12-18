// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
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

        int index = _depth == 0 ? 1 : _frames[_depth - 1].Children.Count(namespaceUri, localName);
        if (_depth == _frames.Length)
        {
            Array.Resize(ref _frames, _frames.Length * 2);
        }

        Frame frame = _frames[_depth] ??= new Frame();
        frame.NamespaceUri = namespaceUri;
        frame.LocalName = localName;
        frame.Prefix = prefix;
        frame.Index = index;
        frame.Children.Clear();
        _depth++;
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

    // An open element: its name, and the count of its children by name, for the index of the next child.
    private sealed class Frame
    {
        public string NamespaceUri = string.Empty;
        public string LocalName = string.Empty;
        public string Prefix = string.Empty;
        public int Index;
        public readonly SiblingCounter Children = new();
    }

    // Counts the children of one element by expanded name. A few names are kept in arrays and searched in order; more move to a dictionary.
    private sealed class SiblingCounter
    {
        private string[] _namespaces = new string[4];
        private string[] _names = new string[4];
        private int[] _counts = new int[4];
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
                Array.Resize(ref _namespaces, _size * 2);
                Array.Resize(ref _names, _size * 2);
                Array.Resize(ref _counts, _size * 2);
            }

            _namespaces[_size] = namespaceUri;
            _names[_size] = localName;
            _counts[_size] = 1;
            _size++;
            return 1;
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

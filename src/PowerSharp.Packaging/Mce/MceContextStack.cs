// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Xml;

namespace PowerSharp.Packaging.Mce;

/// <summary>The markup-compatibility attributes whose values the MCE reader resolves (spec 06 section 6.7 step 1).</summary>
internal enum MceAttributeKind
{
    /// <summary><c>mc:Ignorable</c>: prefixes.</summary>
    Ignorable,

    /// <summary><c>mc:ProcessContent</c>: qualified element names or <c>prefix:*</c>.</summary>
    ProcessContent,

    /// <summary><c>mc:MustUnderstand</c>: prefixes.</summary>
    MustUnderstand,

    /// <summary><c>mc:PreserveElements</c>: qualified element names or <c>prefix:*</c>.</summary>
    PreserveElements,

    /// <summary><c>mc:PreserveAttributes</c>: qualified attribute names or <c>prefix:*</c>.</summary>
    PreserveAttributes,
}

/// <summary>A resolved token of a markup-compatibility attribute value.</summary>
/// <param name="Token">The token as written: a prefix, a qualified name or <c>prefix:*</c>.</param>
/// <param name="NamespaceUri">The namespace that the token's prefix was bound to at the element that carried it.</param>
/// <param name="LocalName">The local part of a qualified name, <see cref="MceNamespace.Wildcard"/> for <c>prefix:*</c>, or the empty string for a prefix.</param>
internal readonly record struct MceName(string Token, string NamespaceUri, string LocalName)
{
    /// <summary>Gets a value indicating whether the name stands for every name of its namespace.</summary>
    public bool IsWildcard => string.Equals(LocalName, MceNamespace.Wildcard, StringComparison.Ordinal);
}

/// <summary>
/// The stack of markup-compatibility contexts of the <see cref="MceXmlReader"/>, one per open element of the input (spec 06 section 6.7):
/// the ignorable namespaces, the <c>ProcessContent</c>, <c>PreserveElements</c> and <c>PreserveAttributes</c> names in scope, the
/// <c>MustUnderstand</c> namespaces of the current element, and <c>xml:lang</c> and <c>xml:space</c> (FR-PKG-230, FR-PKG-231, FR-PKG-242).
/// </summary>
/// <remarks>
/// <para>
/// A descendant inherits the sets of its ancestors and extends them with its own attributes; leaving the element takes its own additions
/// away again. Names are kept by namespace, as they resolved at the element that declared them, so redefining a prefix in a descendant
/// changes neither what an ancestor declared nor what the descendant inherits. <c>mc:MustUnderstand</c> applies to the element that carries
/// it only.
/// </para>
/// <para>
/// Each set is a list used as a stack, with a count per name for the lookups: entering an element costs its own tokens, leaving costs the
/// same, and a lookup is one dictionary probe, whatever the depth. The depth itself is bounded by the reader, which counts it against
/// <c>MaxXmlDepth</c> before it pushes (FR-PKG-244).
/// </para>
/// </remarks>
internal sealed class MceContextStack
{
    private readonly ScopedNames _ignorable = new();
    private readonly ScopedNames _processContent = new();
    private readonly ScopedNames _mustUnderstand = new();
    private readonly ScopedNames _preserveElements = new();
    private readonly ScopedNames _preserveAttributes = new();

    // The open elements that say something themselves. The others, which are nearly all, only count.
    private Frame[] _frames = new Frame[8];
    private int _frameCount;
    private int _count;

    // The last answer of IsIgnorable.
    private string? _askedNamespace;
    private long _askedVersion;
    private bool _isAskedIgnorable;

    /// <summary>Gets the number of open elements; 0 outside the root element.</summary>
    public int Depth => _count;

    /// <summary>Gets a number that changes whenever a token comes into scope or leaves it.</summary>
    public long Version { get; private set; }

    /// <summary>Gets the <c>xml:lang</c> in scope; the empty string when none is.</summary>
    public string XmlLang => _frameCount == 0 ? string.Empty : _frames[_frameCount - 1].XmlLang;

    /// <summary>Gets the <c>xml:space</c> in scope; <see cref="XmlSpace.None"/> when none is.</summary>
    public XmlSpace XmlSpace => _frameCount == 0 ? XmlSpace.None : _frames[_frameCount - 1].XmlSpace;

    /// <summary>Gets the <c>mc:MustUnderstand</c> namespaces of the innermost open element, in document order.</summary>
    public ReadOnlySpan<MceName> CurrentMustUnderstand =>
        HasOwnFrame ? _mustUnderstand.Entries[_frames[_frameCount - 1].MustUnderstandMark..] : default;

    // Whether the innermost open element has a frame.
    private bool HasOwnFrame => _frameCount > 0 && _frames[_frameCount - 1].Depth == _count;

    /// <summary>Opens the context of an element; its own tokens are added with <see cref="Add"/> before the next push.</summary>
    /// <param name="xmlLang">The element's own <c>xml:lang</c>, or <see langword="null"/> to inherit.</param>
    /// <param name="xmlSpace">The element's own <c>xml:space</c>, or <see langword="null"/> to inherit.</param>
    public void Push(string? xmlLang, XmlSpace? xmlSpace)
    {
        _count++;
        if (xmlLang is not null || xmlSpace is not null)
        {
            AddFrame(xmlLang, xmlSpace);
        }
    }

    /// <summary>Adds a resolved token to the innermost open element.</summary>
    /// <param name="kind">The attribute it came from.</param>
    /// <param name="name">The token.</param>
    /// <exception cref="InvalidOperationException">No element is open.</exception>
    public void Add(MceAttributeKind kind, MceName name)
    {
        if (_count == 0)
        {
            throw new InvalidOperationException("No element is open.");
        }

        if (!HasOwnFrame)
        {
            AddFrame(null, null);
        }

        Set(kind).Add(name);
        Version++;
    }

    /// <summary>Closes the innermost element's context and takes its tokens out of scope.</summary>
    /// <exception cref="InvalidOperationException">No element is open.</exception>
    public void Pop()
    {
        if (_count == 0)
        {
            throw new InvalidOperationException("No element is open.");
        }

        bool hasFrame = HasOwnFrame;
        _count--;
        if (!hasFrame)
        {
            return;
        }

        ref Frame frame = ref _frames[--_frameCount];
        if (_ignorable.Truncate(frame.IgnorableMark)
            | _processContent.Truncate(frame.ProcessContentMark)
            | _mustUnderstand.Truncate(frame.MustUnderstandMark)
            | _preserveElements.Truncate(frame.PreserveElementsMark)
            | _preserveAttributes.Truncate(frame.PreserveAttributesMark))
        {
            Version++;
        }

        frame = default;
    }

    /// <summary>Closes every open context.</summary>
    public void Clear()
    {
        while (_count > 0)
        {
            Pop();
        }
    }

    /// <summary>Tells whether a namespace is declared ignorable in scope.</summary>
    /// <param name="namespaceUri">The namespace name.</param>
    /// <returns><see langword="true"/> when an open element's <c>mc:Ignorable</c> named it.</returns>
    public bool IsIgnorable(string namespaceUri)
    {
        // The same few names are asked for again and again, and a reader gives each as one string.
        if (!ReferenceEquals(namespaceUri, _askedNamespace) || Version != _askedVersion)
        {
            _isAskedIgnorable = _ignorable.Contains(namespaceUri, string.Empty);
            _askedNamespace = namespaceUri;
            _askedVersion = Version;
        }

        return _isAskedIgnorable;
    }

    /// <summary>Tells whether an element name is listed in <c>mc:ProcessContent</c> in scope, by name or by <c>prefix:*</c>.</summary>
    /// <param name="namespaceUri">The element's namespace.</param>
    /// <param name="localName">The element's local name.</param>
    /// <returns><see langword="true"/> when the element's content is processed.</returns>
    public bool IsProcessContent(string namespaceUri, string localName)
    {
        return _processContent.ContainsNameOrWildcard(namespaceUri, localName);
    }

    /// <summary>Tells whether an element name is listed in <c>mc:PreserveElements</c> in scope, by name or by <c>prefix:*</c>.</summary>
    /// <param name="namespaceUri">The element's namespace.</param>
    /// <param name="localName">The element's local name.</param>
    /// <returns><see langword="true"/> when the element is listed.</returns>
    public bool IsPreservedElement(string namespaceUri, string localName)
    {
        return _preserveElements.ContainsNameOrWildcard(namespaceUri, localName);
    }

    /// <summary>Tells whether an attribute name is listed in <c>mc:PreserveAttributes</c> in scope, by name or by <c>prefix:*</c>.</summary>
    /// <param name="namespaceUri">The attribute's namespace.</param>
    /// <param name="localName">The attribute's local name.</param>
    /// <returns><see langword="true"/> when the attribute is listed.</returns>
    public bool IsPreservedAttribute(string namespaceUri, string localName)
    {
        return _preserveAttributes.ContainsNameOrWildcard(namespaceUri, localName);
    }

    /// <summary>Gets the tokens of an attribute kind in scope, outermost element first and in document order within an element.</summary>
    /// <param name="kind">The attribute kind.</param>
    /// <returns>The tokens; a name declared on two open elements appears twice.</returns>
    public ReadOnlySpan<MceName> InScope(MceAttributeKind kind)
    {
        return Set(kind).Entries;
    }

    /// <summary>
    /// Gets the tokens of an attribute kind in scope at the parent of the innermost open element, that is without the element's own;
    /// outermost element first. Outside the root element there are none.
    /// </summary>
    /// <param name="kind">The attribute kind.</param>
    /// <returns>The tokens; a name declared on two open elements appears twice.</returns>
    public ReadOnlySpan<MceName> InScopeOfParent(MceAttributeKind kind)
    {
        ReadOnlySpan<MceName> entries = Set(kind).Entries;
        if (!HasOwnFrame)
        {
            return entries;
        }

        Frame frame = _frames[_frameCount - 1];
        int mark = kind switch
        {
            MceAttributeKind.Ignorable => frame.IgnorableMark,
            MceAttributeKind.ProcessContent => frame.ProcessContentMark,
            MceAttributeKind.MustUnderstand => frame.MustUnderstandMark,
            MceAttributeKind.PreserveElements => frame.PreserveElementsMark,
            MceAttributeKind.PreserveAttributes => frame.PreserveAttributesMark,
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        return entries[..mark];
    }

    private void AddFrame(string? xmlLang, XmlSpace? xmlSpace)
    {
        if (_frameCount == _frames.Length)
        {
            Array.Resize(ref _frames, _frames.Length * 2);
        }

        _frames[_frameCount] = new Frame(
            _count,
            xmlLang ?? XmlLang,
            xmlSpace ?? XmlSpace,
            _ignorable.Count,
            _processContent.Count,
            _mustUnderstand.Count,
            _preserveElements.Count,
            _preserveAttributes.Count);
        _frameCount++;
    }

    private ScopedNames Set(MceAttributeKind kind)
    {
        return kind switch
        {
            MceAttributeKind.Ignorable => _ignorable,
            MceAttributeKind.ProcessContent => _processContent,
            MceAttributeKind.MustUnderstand => _mustUnderstand,
            MceAttributeKind.PreserveElements => _preserveElements,
            MceAttributeKind.PreserveAttributes => _preserveAttributes,
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
    }

    // The context of one open element: its depth, what it inherits for xml:lang and xml:space, and where its own tokens start in each set.
    private readonly record struct Frame(
        int Depth,
        string XmlLang,
        XmlSpace XmlSpace,
        int IgnorableMark,
        int ProcessContentMark,
        int MustUnderstandMark,
        int PreserveElementsMark,
        int PreserveAttributesMark);

    // A set of names in scope: the tokens in the order they were added, and a count per (namespace, local name) for lookups.
    private sealed class ScopedNames
    {
        private readonly List<MceName> _entries = [];
        private readonly Dictionary<(string NamespaceUri, string LocalName), int> _counts = [];

        public int Count => _entries.Count;

        public ReadOnlySpan<MceName> Entries => CollectionsMarshal.AsSpan(_entries);

        public void Add(MceName name)
        {
            _entries.Add(name);
            ref int count = ref CollectionsMarshal.GetValueRefOrAddDefault(_counts, (name.NamespaceUri, name.LocalName), out _);
            count++;
        }

        // Returns whether a token was taken away.
        public bool Truncate(int mark)
        {
            if (_entries.Count == mark)
            {
                return false;
            }

            for (int i = _entries.Count - 1; i >= mark; i--)
            {
                MceName name = _entries[i];
                (string NamespaceUri, string LocalName) key = (name.NamespaceUri, name.LocalName);
                ref int count = ref CollectionsMarshal.GetValueRefOrNullRef(_counts, key);
                if (--count == 0)
                {
                    _ = _counts.Remove(key);
                }
            }

            _entries.RemoveRange(mark, _entries.Count - mark);
            return true;
        }

        public bool Contains(string namespaceUri, string localName)
        {
            return _counts.Count != 0 && _counts.ContainsKey((namespaceUri, localName));
        }

        public bool ContainsNameOrWildcard(string namespaceUri, string localName)
        {
            return _counts.Count != 0
                && (_counts.ContainsKey((namespaceUri, localName)) || _counts.ContainsKey((namespaceUri, MceNamespace.Wildcard)));
        }
    }
}

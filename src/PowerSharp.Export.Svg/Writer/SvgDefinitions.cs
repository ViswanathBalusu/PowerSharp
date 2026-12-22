// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;

namespace PowerSharp.Export.Svg.Writer;

/// <summary>The kinds of definition of an SVG document, each with the two-letter code of its generated IDs (spec 29 FR-SVG-014).</summary>
internal enum SvgDefinitionKind
{
    /// <summary>A linear gradient, <c>lg</c>.</summary>
    LinearGradient,

    /// <summary>A radial gradient, <c>rg</c>.</summary>
    RadialGradient,

    /// <summary>A pattern, <c>pt</c>.</summary>
    Pattern,

    /// <summary>A clip path, <c>cp</c>.</summary>
    ClipPath,

    /// <summary>A mask, <c>mk</c>.</summary>
    Mask,

    /// <summary>A filter, <c>fl</c>.</summary>
    Filter,

    /// <summary>An image, <c>im</c>.</summary>
    Image,

    /// <summary>A shared sub-list, <c>sy</c>.</summary>
    SharedSubList,

    /// <summary>A glyph, <c>gl</c>.</summary>
    Glyph,
}

/// <summary>
/// The definitions of one SVG document (spec 29 FR-SVG-013, FR-SVG-014, FR-SVG-032): every gradient, pattern, clip path, mask, filter, image,
/// shared sub-list and glyph that the content uses, written once in a single <c>&lt;defs&gt;</c> element.
/// </summary>
/// <remarks>
/// <para>
/// <b>Interning.</b> A definition is the recorded markup of one element (<see cref="SvgPageBuffer"/>), without an <c>id</c>.
/// <see cref="GetOrAdd"/> returns the ID of a definition of the same kind whose markup is equal operation for operation, and adds the definition
/// when there is none. A definition that refers to another one holds that one's ID in its markup, so the inner definition is registered first and
/// equal outer definitions are found equal. Equal markup of different kinds stays separate.
/// </para>
/// <para>
/// <b>IDs.</b> <c>{prefix}{kind}{n}</c> where the kind is the two-letter code of <see cref="SvgDefinitionKind"/> and <c>n</c> counts from 1 per kind,
/// in the order in which the kind's definitions were first added (<c>lg1</c>, <c>lg2</c>, <c>rg1</c>). The prefix is the <c>IdPrefix</c> of the
/// options: empty, or a letter followed by up to 31 letters, digits, <c>_</c> or <c>-</c> (IR-SVG-002).
/// </para>
/// <para>
/// <b>Order.</b> <see cref="WriteTo"/> writes the definitions in the order in which they were added, the kinds mixed, which is the order of first
/// use. The <c>&lt;defs&gt;</c> element is written when there is at least one definition and not otherwise: an empty element carries no information
/// and costs bytes in every file. The caller writes it after <c>&lt;title&gt;</c> and <c>&lt;desc&gt;</c> and before the buffered body (FR-SVG-013).
/// </para>
/// <para>The registry is not thread-safe; one page is built by one thread.</para>
/// </remarks>
internal sealed class SvgDefinitions
{
    /// <summary>The longest <c>IdPrefix</c>, 32 characters (IR-SVG-002).</summary>
    public const int MaxPrefixLength = 32;

    private const int KindCount = 9;

    private static readonly string[] s_codes = ["lg", "rg", "pt", "cp", "mk", "fl", "im", "sy", "gl"];

    private readonly string _prefix;

    // One table per kind: the sealed buffers found so far, by structure, with the ID that each was given.
    private readonly Dictionary<SvgPageBuffer, string>[] _byKind = new Dictionary<SvgPageBuffer, string>[KindCount];

    private readonly int[] _counts = new int[KindCount];

    // The definitions in the order of first use.
    private readonly List<(SvgPageBuffer Content, string Id)> _ordered = [];

    /// <summary>Initializes an empty registry.</summary>
    /// <param name="idPrefix">The ID prefix: empty, or matching <c>^[A-Za-z][A-Za-z0-9_-]{0,31}$</c>.</param>
    /// <exception cref="ArgumentException"><paramref name="idPrefix"/> does not match.</exception>
    public SvgDefinitions(string idPrefix = "")
    {
        ArgumentNullException.ThrowIfNull(idPrefix);
        if (!IsValidPrefix(idPrefix))
        {
            throw new ArgumentException("The IdPrefix is empty or a letter followed by up to 31 letters, digits, '_' or '-'.", nameof(idPrefix));
        }

        _prefix = idPrefix;
        for (int i = 0; i < KindCount; i++)
        {
            _byKind[i] = new Dictionary<SvgPageBuffer, string>(StructureComparer.Instance);
        }
    }

    /// <summary>Gets the prefix of generated IDs.</summary>
    public string IdPrefix => _prefix;

    /// <summary>Gets the number of definitions of all kinds.</summary>
    public int Count => _ordered.Count;

    /// <summary>Gets the two-letter code of a kind (FR-SVG-014).</summary>
    /// <param name="kind">The kind.</param>
    /// <returns><c>lg</c>, <c>rg</c>, <c>pt</c>, <c>cp</c>, <c>mk</c>, <c>fl</c>, <c>im</c>, <c>sy</c> or <c>gl</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not defined.</exception>
    public static string GetCode(SvgDefinitionKind kind)
    {
        int index = (int)kind;
        if ((uint)index >= KindCount)
        {
            throw new ArgumentOutOfRangeException(nameof(kind), "The kind is not defined.");
        }

        return s_codes[index];
    }

    /// <summary>Gets a value that says whether a text is a valid <c>IdPrefix</c>: empty, or <c>^[A-Za-z][A-Za-z0-9_-]{0,31}$</c>.</summary>
    /// <param name="prefix">The text.</param>
    /// <returns><see langword="true"/> when it is valid.</returns>
    public static bool IsValidPrefix(string prefix)
    {
        ArgumentNullException.ThrowIfNull(prefix);
        if (prefix.Length == 0)
        {
            return true;
        }

        if (prefix.Length > MaxPrefixLength || !IsAsciiLetter(prefix[0]))
        {
            return false;
        }

        for (int i = 1; i < prefix.Length; i++)
        {
            char c = prefix[i];
            if (!IsAsciiLetter(c) && !(c >= '0' && c <= '9') && c != '_' && c != '-')
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Finds a definition of the same kind and structure or adds this one, and returns its ID.</summary>
    /// <param name="kind">The kind of the definition.</param>
    /// <param name="content">
    /// The markup of the element, a <see cref="SvgPageBuffer.IsSingleElement">single element</see> without an <c>id</c> attribute. The registry
    /// seals it; it must not be written to again, and it is kept (an equal definition added earlier is kept instead and this one is dropped).
    /// </param>
    /// <returns>The ID, <c>{prefix}{kind}{n}</c>, to refer to as <c>url(#id)</c> or <c>#id</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not defined.</exception>
    /// <exception cref="ArgumentException"><paramref name="content"/> is not a single closed element, or has an <c>id</c> of its own.</exception>
    /// <exception cref="InvalidOperationException">An element of <paramref name="content"/> is still open.</exception>
    public string GetOrAdd(SvgDefinitionKind kind, SvgPageBuffer content)
    {
        ArgumentNullException.ThrowIfNull(content);
        _ = GetCode(kind);
        _ = content.Seal();
        if (!content.IsSingleElement)
        {
            throw new ArgumentException("A definition is one element.", nameof(content));
        }

        if (content.RootHasAttribute("id"))
        {
            throw new ArgumentException("The ID of a definition is generated; the content has no id attribute.", nameof(content));
        }

        Dictionary<SvgPageBuffer, string> table = _byKind[(int)kind];
        if (table.TryGetValue(content, out string? existing))
        {
            return existing;
        }

        int number = ++_counts[(int)kind];
        string id = string.Concat(_prefix, s_codes[(int)kind], number.ToString(CultureInfo.InvariantCulture));
        table.Add(content, id);
        _ordered.Add((content, id));
        return id;
    }

    /// <summary>Writes the <c>&lt;defs&gt;</c> element with every definition in the order of first use, or nothing when there is none.</summary>
    /// <param name="writer">The writer, positioned inside the root element after <c>&lt;title&gt;</c> and <c>&lt;desc&gt;</c>.</param>
    /// <param name="writeStyle">Writes the <c>&lt;style&gt;</c> of the document before the definitions, or <see langword="null"/> when it has none (FR-SVG-064).</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    public void WriteTo(SvgXmlWriter writer, Action<SvgXmlWriter>? writeStyle = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (_ordered.Count == 0 && writeStyle is null)
        {
            return;
        }

        _ = writer.StartElement("defs");
        writeStyle?.Invoke(writer);
        foreach ((SvgPageBuffer content, string id) in _ordered)
        {
            content.ReplayTo(writer, id);
        }

        _ = writer.EndElement();
    }

    private static bool IsAsciiLetter(char c)
    {
        return (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');
    }

    private sealed class StructureComparer : IEqualityComparer<SvgPageBuffer>
    {
        public static readonly StructureComparer Instance = new();

        public bool Equals(SvgPageBuffer? x, SvgPageBuffer? y)
        {
            return x is not null && y is not null && SvgPageBuffer.StructurallyEquals(x, y);
        }

        public int GetHashCode(SvgPageBuffer obj)
        {
            return obj.GetStructuralHashCode();
        }
    }
}

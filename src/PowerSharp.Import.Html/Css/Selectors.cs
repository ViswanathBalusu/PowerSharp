// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Import.Html;

/// <summary>The outcome of reading a selector list.</summary>
internal enum SelectorReadStatus
{
    /// <summary>The list is valid and every selector is supported.</summary>
    Valid = 0,

    /// <summary>The list is not valid selector syntax: the rule is dropped without a diagnostic, as CSS drops it.</summary>
    Invalid = 1,

    /// <summary>The list is valid but uses a construct that the importer does not support (FR-IMP-352): the rule is dropped and <c>PS3131</c> reported once for the construct.</summary>
    Unsupported = 2,
}

/// <summary>
/// A compound selector (Selectors Level 4, section 3.1): the simple selectors that apply to one element, here an optional type selector or <c>*</c>, any
/// number of ID selectors and any number of class selectors.
/// </summary>
internal sealed class CompoundSelector
{
    internal CompoundSelector(string? typeName, string[] ids, string[] classes)
    {
        TypeName = typeName;
        Ids = ids;
        Classes = classes;
    }

    /// <summary>Gets the element name in lowercase, or <see langword="null"/> when the compound has no type selector or has <c>*</c>.</summary>
    public string? TypeName { get; }

    /// <summary>Gets the identifiers that the element must have as <c>id</c> (more than one can never match).</summary>
    public IReadOnlyList<string> Ids { get; }

    /// <summary>Gets the classes that the element must have.</summary>
    public IReadOnlyList<string> Classes { get; }

    /// <summary>Tells whether the compound matches an element: the type compared without regard to case (HTML names are lowercase already), <c>id</c> and classes compared exactly, as documents are never in quirks mode.</summary>
    /// <param name="element">An element node.</param>
    /// <returns><see langword="true"/> when every simple selector matches.</returns>
    public bool Matches(HtmlNode element)
    {
        if (TypeName is not null && !string.Equals(element.Name, TypeName, StringComparison.Ordinal))
        {
            return false;
        }

        if (Ids.Count > 0)
        {
            string? id = element.GetAttribute("id");
            if (id is null)
            {
                return false;
            }

            foreach (string wanted in Ids)
            {
                if (!string.Equals(id, wanted, StringComparison.Ordinal))
                {
                    return false;
                }
            }
        }

        if (Classes.Count > 0)
        {
            string? classes = element.GetAttribute("class");
            if (string.IsNullOrEmpty(classes))
            {
                return false;
            }

            foreach (string wanted in Classes)
            {
                if (!ContainsToken(classes, wanted))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Tells whether a white-space separated list holds a token.</summary>
    /// <param name="list">The list, for example the value of <c>class</c>.</param>
    /// <param name="token">The token.</param>
    /// <returns><see langword="true"/> when one of the tokens of <paramref name="list"/> equals <paramref name="token"/> exactly.</returns>
    public static bool ContainsToken(ReadOnlySpan<char> list, ReadOnlySpan<char> token)
    {
        int i = 0;
        while (i < list.Length)
        {
            while (i < list.Length && IsSpace(list[i]))
            {
                i++;
            }

            int start = i;
            while (i < list.Length && !IsSpace(list[i]))
            {
                i++;
            }

            if (i > start && list[start..i].SequenceEqual(token))
            {
                return true;
            }
        }

        return false;
    }

    internal static bool IsSpace(char c)
    {
        return c is ' ' or '\t' or '\n' or '\f' or '\r';
    }
}

/// <summary>
/// A complex selector (Selectors Level 4, section 3.1): compounds joined by descendant and child combinators, which matches the element that its last compound
/// (the subject) describes.
/// </summary>
internal sealed class CssSelector
{
    internal CssSelector(CompoundSelector[] compounds, bool[] childBefore)
    {
        Compounds = compounds;
        ChildBefore = childBefore;
        int ids = 0;
        int classes = 0;
        int types = 0;
        foreach (CompoundSelector compound in compounds)
        {
            ids += compound.Ids.Count;
            classes += compound.Classes.Count;
            types += compound.TypeName is null ? 0 : 1;
        }

        // Selectors Level 4, section 17: the three counts, each capped so that the packed value stays below the specificity of a style attribute.
        Specificity = (Math.Min(ids, MaxPart) << 20) | (Math.Min(classes, MaxPart) << 10) | Math.Min(types, MaxPart);
    }

    /// <summary>The largest count of one part of the specificity.</summary>
    public const int MaxPart = 1023;

    /// <summary>The specificity of a <c>style</c> attribute, above every selector (Cascading and Inheritance Level 4, section 6.4.3).</summary>
    public const int InlineSpecificity = 1 << 30;

    /// <summary>Gets the compounds from the leftmost to the subject.</summary>
    public IReadOnlyList<CompoundSelector> Compounds { get; }

    /// <summary>Gets, for each compound after the first, whether the combinator before it is <c>&gt;</c> (else it is the descendant combinator); the first entry is not used.</summary>
    public IReadOnlyList<bool> ChildBefore { get; }

    /// <summary>Gets the specificity: the number of ID selectors, class selectors and type selectors packed in 10 bits each, in that order of weight.</summary>
    public int Specificity { get; }

    /// <summary>Gets the compound that the element itself must match.</summary>
    public CompoundSelector Subject => Compounds[^1];
}

/// <summary>
/// Reads selector lists (FR-IMP-352) from the tokens of the prelude of a rule: type selectors, <c>*</c>, class selectors and ID selectors, compounds of them,
/// descendant and child combinators, and lists separated by commas.
/// </summary>
/// <remarks>
/// Attribute selectors, pseudo-classes, pseudo-elements, the sibling combinators, namespaces and nesting are valid CSS that the specification does not ask for; they
/// make the list <see cref="SelectorReadStatus.Unsupported"/> and name the construct (<c>[</c>, <c>:hover</c>, <c>::before</c>, <c>+</c>, <c>~</c>, <c>|</c>, <c>&amp;</c>) for
/// the diagnostic. As CSS says, one selector that cannot be used makes the whole list, and so the whole rule, unusable. A type selector is compared without regard to
/// case, a class and an ID exactly.
/// </remarks>
internal static class SelectorReader
{
    /// <summary>The most selectors that one list keeps.</summary>
    public const int MaxSelectorsPerList = 4_096;

    /// <summary>Reads a selector list.</summary>
    /// <param name="prelude">The tokens before the <c>{</c> of a rule, white space included.</param>
    /// <param name="selectors">The selectors, empty unless the result is <see cref="SelectorReadStatus.Valid"/>.</param>
    /// <param name="unsupported">The name of the first unsupported construct, empty unless the result is <see cref="SelectorReadStatus.Unsupported"/>.</param>
    /// <returns>The status of the list.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="prelude"/> is <see langword="null"/>.</exception>
    public static SelectorReadStatus TryRead(IReadOnlyList<CssToken> prelude, out CssSelector[] selectors, out string unsupported)
    {
        ArgumentNullException.ThrowIfNull(prelude);
        selectors = [];
        unsupported = string.Empty;
        List<CssSelector> result = [];
        List<CompoundSelector> compounds = [];
        List<bool> child = [];
        int i = 0;
        int n = prelude.Count;
        bool sawSpace = false;
        bool pendingChild = false;
        bool afterCombinator = false;
        string? firstUnsupported = null;
        while (true)
        {
            // End of one selector: at a comma or the end of the prelude.
            bool atEnd = i >= n;
            CssToken token = atEnd ? default : prelude[i];
            if (atEnd || token.Kind == CssTokenKind.Comma)
            {
                if (compounds.Count == 0 || afterCombinator || pendingChild)
                {
                    return Fail(firstUnsupported, out unsupported);
                }

                if (result.Count >= MaxSelectorsPerList)
                {
                    return SelectorReadStatus.Invalid;
                }

                result.Add(new CssSelector([.. compounds], [.. child]));
                compounds.Clear();
                child.Clear();
                sawSpace = false;
                pendingChild = false;
                afterCombinator = false;
                if (atEnd)
                {
                    break;
                }

                i++;
                continue;
            }

            if (token.Kind == CssTokenKind.Whitespace)
            {
                sawSpace = true;
                i++;
                continue;
            }

            if (token.IsDelimiter('>'))
            {
                if (compounds.Count == 0 || afterCombinator)
                {
                    return Fail(firstUnsupported, out unsupported);
                }

                pendingChild = true;
                afterCombinator = true;
                sawSpace = false;
                i++;
                continue;
            }

            // The start of a compound.
            if (compounds.Count > 0 && !afterCombinator && !sawSpace)
            {
                // Two compounds without anything between them cannot happen: a compound reads everything that can follow its first part.
                return Fail(firstUnsupported, out unsupported);
            }

            SelectorReadStatus status = ReadCompound(prelude, ref i, out CompoundSelector? compound, out string name);
            if (status == SelectorReadStatus.Unsupported)
            {
                firstUnsupported ??= name;
                return Fail(firstUnsupported, out unsupported);
            }

            if (status == SelectorReadStatus.Invalid)
            {
                return Fail(firstUnsupported, out unsupported);
            }

            child.Add(compounds.Count > 0 && pendingChild);
            compounds.Add(compound!);
            sawSpace = false;
            pendingChild = false;
            afterCombinator = false;
        }

        selectors = [.. result];
        return SelectorReadStatus.Valid;
    }

    private static SelectorReadStatus Fail(string? firstUnsupported, out string unsupported)
    {
        // A list with an unsupported construct somewhere is unsupported even when another part is a syntax error.
        unsupported = firstUnsupported ?? string.Empty;
        return firstUnsupported is null ? SelectorReadStatus.Invalid : SelectorReadStatus.Unsupported;
    }

    private static SelectorReadStatus ReadCompound(IReadOnlyList<CssToken> prelude, ref int i, out CompoundSelector? compound, out string unsupported)
    {
        compound = null;
        unsupported = string.Empty;
        string? typeName = null;
        List<string> ids = [];
        List<string> classes = [];
        bool any = false;
        int n = prelude.Count;
        while (i < n)
        {
            CssToken token = prelude[i];
            if (token.Kind is CssTokenKind.Whitespace or CssTokenKind.Comma || token.IsDelimiter('>'))
            {
                break;
            }

            switch (token.Kind)
            {
                case CssTokenKind.Ident when !any:
                    typeName = ToLowerAscii(token.Value);
                    i++;
                    break;
                case CssTokenKind.Delim when token.Delimiter == '*' && !any:
                    i++;
                    break;
                case CssTokenKind.Hash when token.IsIdHash:
                    ids.Add(token.Value);
                    i++;
                    break;
                case CssTokenKind.Delim when token.Delimiter == '.':
                    if (i + 1 < n && prelude[i + 1].Kind == CssTokenKind.Ident)
                    {
                        classes.Add(prelude[i + 1].Value);
                        i += 2;
                        break;
                    }

                    return SelectorReadStatus.Invalid;
                case CssTokenKind.LeftBracket:
                    unsupported = "[" + (i + 1 < n && prelude[i + 1].Kind == CssTokenKind.Ident ? prelude[i + 1].Value : string.Empty) + "]";
                    return SelectorReadStatus.Unsupported;
                case CssTokenKind.Colon:
                    unsupported = PseudoName(prelude, i);
                    return SelectorReadStatus.Unsupported;
                case CssTokenKind.Delim when token.Delimiter is '+' or '~' or '|' or '&':
                    unsupported = token.Delimiter.ToString();
                    return SelectorReadStatus.Unsupported;
                default:
                    return SelectorReadStatus.Invalid;
            }

            any = true;
        }

        if (!any)
        {
            return SelectorReadStatus.Invalid;
        }

        compound = new CompoundSelector(typeName, [.. ids], [.. classes]);
        return SelectorReadStatus.Valid;
    }

    private static string PseudoName(IReadOnlyList<CssToken> prelude, int colon)
    {
        int n = prelude.Count;
        int next = colon + 1;
        string prefix = ":";
        if (next < n && prelude[next].Kind == CssTokenKind.Colon)
        {
            prefix = "::";
            next++;
        }

        if (next < n && prelude[next].Kind is CssTokenKind.Ident or CssTokenKind.Function)
        {
            return prefix + ToLowerAscii(prelude[next].Value) + (prelude[next].Kind == CssTokenKind.Function ? "()" : string.Empty);
        }

        return prefix;
    }

    private static string ToLowerAscii(string value)
    {
        foreach (char c in value)
        {
            if (c is >= 'A' and <= 'Z')
            {
                return string.Create(value.Length, value, static (span, source) =>
                {
                    for (int i = 0; i < span.Length; i++)
                    {
                        char ch = source[i];
                        span[i] = ch is >= 'A' and <= 'Z' ? (char)(ch | 0x20) : ch;
                    }
                });
            }
        }

        return value;
    }
}

/// <summary>
/// Matches complex selectors against elements (Selectors Level 4, section 18) without recursion: the descendant and child combinators are resolved right to left
/// over the chain of ancestors with one pass per compound (the set of positions in the chain where the compounds to the right can be satisfied), so a selector
/// costs at most compounds times depth tests, however the combinators are mixed.
/// </summary>
/// <remarks>One matcher serves one thread. Call <see cref="Reset"/> for each element before the first <see cref="Matches"/>.</remarks>
internal sealed class SelectorMatcher
{
    private readonly List<HtmlNode> _chain = [];
    private bool[] _current = new bool[32];
    private bool[] _next = new bool[32];
    private HtmlNode? _element;
    private bool _chainBuilt;

    /// <summary>Starts matching against an element.</summary>
    /// <param name="element">An element node.</param>
    /// <exception cref="ArgumentNullException"><paramref name="element"/> is <see langword="null"/>.</exception>
    public void Reset(HtmlNode element)
    {
        ArgumentNullException.ThrowIfNull(element);
        _element = element;
        _chainBuilt = false;
    }

    /// <summary>Tells whether a selector matches the element of <see cref="Reset"/>.</summary>
    /// <param name="selector">The selector.</param>
    /// <param name="cost">The number of compound tests that this call stands for, for the work limit of the caller.</param>
    /// <returns><see langword="true"/> when the element matches.</returns>
    /// <exception cref="InvalidOperationException"><see cref="Reset"/> was not called.</exception>
    public bool Matches(CssSelector selector, out long cost)
    {
        HtmlNode element = _element ?? throw new InvalidOperationException("Reset was not called.");
        IReadOnlyList<CompoundSelector> compounds = selector.Compounds;
        int last = compounds.Count - 1;
        cost = 1;
        if (!compounds[last].Matches(element))
        {
            return false;
        }

        if (last == 0)
        {
            return true;
        }

        if (!_chainBuilt)
        {
            BuildChain(element);
        }

        int length = _chain.Count;
        cost = (long)compounds.Count * length;
        if (_current.Length < length)
        {
            int size = Math.Max(length, _current.Length * 2);
            _current = new bool[size];
            _next = new bool[size];
        }

        // current[j]: the compounds to the right of the one being tested are satisfied with the compound just matched at chain position j.
        Array.Clear(_current, 0, length);
        _current[length - 1] = true;
        int highest = length - 1;
        for (int c = last - 1; c >= 0; c--)
        {
            bool childCombinator = selector.ChildBefore[c + 1];
            Array.Clear(_next, 0, length);
            int newHighest = -1;
            if (childCombinator)
            {
                for (int j = 1; j <= highest; j++)
                {
                    if (_current[j] && compounds[c].Matches(_chain[j - 1]))
                    {
                        _next[j - 1] = true;
                        newHighest = Math.Max(newHighest, j - 1);
                    }
                }
            }
            else
            {
                // Any ancestor above the highest position that is still possible; the one just above it is the highest of the new set.
                for (int j = 0; j < highest; j++)
                {
                    if (compounds[c].Matches(_chain[j]))
                    {
                        _next[j] = true;
                        newHighest = j;
                    }
                }
            }

            if (newHighest < 0)
            {
                return false;
            }

            (_current, _next) = (_next, _current);
            highest = newHighest;
        }

        return true;
    }

    private void BuildChain(HtmlNode element)
    {
        _chain.Clear();
        for (HtmlNode? node = element; node is { Kind: HtmlNodeKind.Element }; node = node.Parent)
        {
            _chain.Add(node);
        }

        _chain.Reverse();
        _chainBuilt = true;
    }
}

/// <summary>A selector of a rule, as the index holds it.</summary>
/// <param name="Selector">The selector.</param>
/// <param name="Rule">The rule whose declarations apply when the selector matches.</param>
internal readonly record struct SelectorEntry(CssSelector Selector, StyleRule Rule);

/// <summary>
/// Finds the selectors that can match an element without testing all of them: each selector is filed under the first ID, else the first class, else the type of its
/// subject, else with the universal ones, and an element looks only in the buckets of its own ID, classes and name.
/// </summary>
internal sealed class RuleIndex
{
    private readonly Dictionary<string, List<SelectorEntry>> _byId = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<SelectorEntry>> _byClass = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<SelectorEntry>> _byType = new(StringComparer.Ordinal);
    private readonly List<SelectorEntry> _universal = [];

    /// <summary>Gets the number of selectors in the index.</summary>
    public int SelectorCount { get; private set; }

    /// <summary>Gets a value indicating whether a selector names an ID.</summary>
    public bool UsesIds { get; private set; }

    /// <summary>Gets a value indicating whether a selector names a class.</summary>
    public bool UsesClasses { get; private set; }

    /// <summary>Adds the selectors of a rule.</summary>
    /// <param name="rule">The rule.</param>
    public void Add(StyleRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        foreach (CssSelector selector in rule.Selectors)
        {
            foreach (CompoundSelector compound in selector.Compounds)
            {
                UsesIds |= compound.Ids.Count > 0;
                UsesClasses |= compound.Classes.Count > 0;
            }

            var entry = new SelectorEntry(selector, rule);
            CompoundSelector subject = selector.Subject;
            if (subject.Ids.Count > 0)
            {
                Bucket(_byId, subject.Ids[0]).Add(entry);
            }
            else if (subject.Classes.Count > 0)
            {
                Bucket(_byClass, subject.Classes[0]).Add(entry);
            }
            else if (subject.TypeName is not null)
            {
                Bucket(_byType, subject.TypeName).Add(entry);
            }
            else
            {
                _universal.Add(entry);
            }

            SelectorCount++;
        }
    }

    /// <summary>Adds the selectors that could match an element to a list, in no particular order.</summary>
    /// <param name="element">An element node.</param>
    /// <param name="candidates">The list that receives them.</param>
    public void GetCandidates(HtmlNode element, List<SelectorEntry> candidates)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(candidates);
        if (_byId.Count > 0 && element.GetAttribute("id") is { Length: > 0 } id && _byId.TryGetValue(id, out List<SelectorEntry>? withId))
        {
            candidates.AddRange(withId);
        }

        if (_byClass.Count > 0 && element.GetAttribute("class") is { Length: > 0 } classes)
        {
            Dictionary<string, List<SelectorEntry>>.AlternateLookup<ReadOnlySpan<char>> lookup = _byClass.GetAlternateLookup<ReadOnlySpan<char>>();
            ReadOnlySpan<char> text = classes;
            int i = 0;
            while (i < text.Length)
            {
                while (i < text.Length && CompoundSelector.IsSpace(text[i]))
                {
                    i++;
                }

                int start = i;
                while (i < text.Length && !CompoundSelector.IsSpace(text[i]))
                {
                    i++;
                }

                if (i > start && lookup.TryGetValue(text[start..i], out List<SelectorEntry>? withClass))
                {
                    candidates.AddRange(withClass);
                }
            }
        }

        if (_byType.Count > 0 && element.Name is not null && _byType.TryGetValue(element.Name, out List<SelectorEntry>? withType))
        {
            candidates.AddRange(withType);
        }

        candidates.AddRange(_universal);
    }

    private static List<SelectorEntry> Bucket(Dictionary<string, List<SelectorEntry>> buckets, string key)
    {
        if (!buckets.TryGetValue(key, out List<SelectorEntry>? list))
        {
            list = [];
            buckets.Add(key, list);
        }

        return list;
    }
}

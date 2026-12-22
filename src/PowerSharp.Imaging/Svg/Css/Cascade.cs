// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Imaging.Svg.Css;

/// <summary>
/// The CSS cascade of an SVG document (spec 14 section 6.9.2, FR-IMG-503): it reads the document's <c>style</c> elements once, and gives
/// each element its <see cref="SvgStyle"/>, the winning declared value of every property it declares plus the link to its inheritance
/// parent.
/// </summary>
/// <remarks>
/// <para>
/// Cascade order, from lowest to highest precedence: the user-agent style sheet (<c>overflow: hidden</c> on <c>svg</c>, <c>symbol</c>,
/// <c>image</c>, <c>marker</c> and <c>pattern</c>, SVG 1.1 section 14.3.3); presentation attributes, with specificity zero and before all
/// author rules; author rules by specificity (CSS 2.1 section 6.4.3) and then source order; the <c>style</c> attribute; author
/// <c>!important</c> rules by specificity and order; <c>!important</c> declarations of the <c>style</c> attribute.
/// </para>
/// <para>
/// <c>style</c> elements apply in document order wherever they are in the tree (inside <c>defs</c> too), unless their <c>type</c> is
/// set and is not <c>text/css</c>, or their <c>media</c> attribute does not apply (<see cref="CssReader.MediaListApplies(string)"/>).
/// Selectors match elements in the document tree; an element that <c>use</c> instantiates keeps the declarations matched there and
/// takes the <c>use</c> element as its inheritance parent through <see cref="ComputeStyle"/> (T14.06.08).
/// </para>
/// <para>
/// Rules are indexed by the ID, first class or type of their subject compound, so an element is tested only against the rules that can
/// match it, and every test ticks the checkpoint, so matching honours cancellation and the time budget (FR-IMG-704). No recursion depends
/// on the depth of the tree. An instance belongs to one interpretation and is not safe for concurrent use.
/// </para>
/// </remarks>
internal sealed class Cascade
{
    private static readonly DiagnosticLocation s_location = new(PartName: nameof(ImageFormat.Svg));

    private readonly DiagnosticsReporter? _reporter;
    private readonly CssReader _reader;
    private readonly SelectorMatcher _matcher = new();
    private readonly List<Entry> _universal = [];
    private readonly Dictionary<string, List<Entry>> _byId = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<Entry>> _byClass = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<Entry>> _byType = new(StringComparer.Ordinal);
    private readonly Dictionary<SvgElement, SvgStyle> _styles = new(ReferenceEqualityComparer.Instance);
    private readonly List<Entry> _matched = [];
    private readonly List<CssDeclaration> _styleAttribute = [];
    private readonly HashSet<string> _seenClasses = new(StringComparer.Ordinal);
    private readonly string?[] _values = new string?[CssProperties.Count];
    private readonly List<SvgElement> _pending = [];
    private CancellationCheckpoint _checkpoint;
    private int _entryCount;

    private Cascade(DiagnosticsReporter? reporter, CancellationCheckpoint checkpoint, SvgGlyphOptions? glyph)
    {
        _reporter = reporter;
        _checkpoint = checkpoint;
        _reader = new CssReader(Ignore, glyph is null ? null : glyph.Substitute);
    }

    /// <summary>Gets the style that the root element inherits from: the color of the text for the document of a font, otherwise <see langword="null"/>.</summary>
    internal SvgStyle? Outer { get; private init; }

    /// <summary>Gets the number of style rules that were read from the document's style sheets.</summary>
    internal int RuleCount { get; private set; }

    /// <summary>Builds the cascade of a document: reads its <c>style</c> elements.</summary>
    /// <param name="document">The document.</param>
    /// <param name="reporter">The reporter that receives PS1410 for ignored CSS features, or <see langword="null"/>.</param>
    /// <param name="checkpoint">The checkpoint of the interpretation, ticked once per token and per selector test.</param>
    /// <param name="glyph">How a glyph of a font is interpreted, or <see langword="null"/> for a picture.</param>
    /// <returns>The cascade.</returns>
    internal static Cascade Create(SvgDocument document, DiagnosticsReporter? reporter, CancellationCheckpoint checkpoint, SvgGlyphOptions? glyph = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        var cascade = new Cascade(reporter, checkpoint, glyph)
        {
            Outer = glyph is null ? null : new SvgStyle(document.Root, null, [new SvgStyle.Declared(CssProperty.Color, SvgGlyphOptions.ToCss(glyph.TextColor))]),
        };
        cascade.ReadStyleElements(document.Root);
        return cascade;
    }

    /// <summary>Gets the style of an element in the document tree, whose inheritance parent is its parent element; styles are computed once and cached.</summary>
    /// <param name="element">The element.</param>
    /// <returns>The style.</returns>
    internal SvgStyle GetStyle(SvgElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (_styles.TryGetValue(element, out SvgStyle? style))
        {
            return style;
        }

        // The ancestors without a style yet are computed from the top down, without recursion.
        _pending.Clear();
        for (SvgElement? current = element; current is not null && !_styles.ContainsKey(current); current = current.Parent)
        {
            _pending.Add(current);
        }

        for (int i = _pending.Count - 1; i >= 0; i--)
        {
            SvgElement current = _pending[i];
            SvgStyle? parent = current.Parent is { } p ? _styles[p] : Outer;
            _styles.Add(current, ComputeStyle(current, parent));
        }

        return _styles[element];
    }

    /// <summary>
    /// Computes the style of an element with a given inheritance parent, without caching it: the declarations come from the element's
    /// place in the document tree, inherited values from <paramref name="inheritanceParent"/> (for example the <c>use</c> element that
    /// instantiates it).
    /// </summary>
    /// <param name="element">The element.</param>
    /// <param name="inheritanceParent">The style it inherits from, or <see langword="null"/> for none.</param>
    /// <returns>The style.</returns>
    internal SvgStyle ComputeStyle(SvgElement element, SvgStyle? inheritanceParent)
    {
        ArgumentNullException.ThrowIfNull(element);
        Array.Clear(_values);
        ApplyUserAgentDefaults(element);
        ApplyPresentationAttributes(element);
        CollectMatchingEntries(element);
        _styleAttribute.Clear();
        if (element.GetAttribute("style") is { Length: > 0 } styleText)
        {
            _reader.ReadDeclarationList(styleText, _styleAttribute);
        }

        ApplyRules(important: false);
        Apply(_styleAttribute, important: false);
        ApplyRules(important: true);
        Apply(_styleAttribute, important: true);

        int count = 0;
        foreach (string? value in _values)
        {
            count += value is null ? 0 : 1;
        }

        var declared = new SvgStyle.Declared[count];
        int next = 0;
        for (int i = 0; i < _values.Length; i++)
        {
            if (_values[i] is { } value)
            {
                declared[next++] = new SvgStyle.Declared((CssProperty)i, value);
            }
        }

        return new SvgStyle(element, inheritanceParent, declared);
    }

    private static bool IsCssStyleElement(SvgElement element)
    {
        if (element.GetAttribute("type") is { } type && type.Trim().Length > 0
            && !string.Equals(type.Trim(), "text/css", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return element.GetAttribute("media") is not { } media || CssReader.MediaListApplies(media);
    }

    private void Ignore(string key)
    {
        if (_reporter is { } reporter && reporter.IsEnabled(DiagnosticDescriptors.SvgFeatureIgnored))
        {
            reporter.Report(DiagnosticDescriptors.SvgFeatureIgnored, s_location, deduplicationKey: "css " + key);
        }
    }

    private void ReadStyleElements(SvgElement root)
    {
        List<CssRule> rules = [];
        var stack = new Stack<SvgElement>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            _checkpoint.Tick();
            SvgElement element = stack.Pop();
            if (string.Equals(element.Name, "style", StringComparison.Ordinal))
            {
                if (IsCssStyleElement(element))
                {
                    _reader.ReadStyleSheet(element.TextContent, rules, ref _checkpoint);
                }

                continue;
            }

            // Children are pushed in reverse, so that they are visited in document order.
            IReadOnlyList<SvgNode> nodes = element.Nodes;
            for (int i = nodes.Count - 1; i >= 0; i--)
            {
                if (nodes[i] is SvgElement child)
                {
                    stack.Push(child);
                }
            }
        }

        RuleCount = rules.Count;
        foreach (CssRule rule in rules)
        {
            foreach (CssSelector selector in rule.Selectors)
            {
                AddEntry(new Entry(selector, rule, _entryCount++));
            }
        }
    }

    private void AddEntry(Entry entry)
    {
        CssCompoundSelector subject = entry.Selector.Subject;
        if (subject.Ids.Length > 0)
        {
            Bucket(_byId, subject.Ids[0]).Add(entry);
        }
        else if (subject.Classes.Length > 0)
        {
            Bucket(_byClass, subject.Classes[0]).Add(entry);
        }
        else if (subject.Type is { } type)
        {
            Bucket(_byType, type).Add(entry);
        }
        else
        {
            _universal.Add(entry);
        }

        static List<Entry> Bucket(Dictionary<string, List<Entry>> index, string key)
        {
            if (!index.TryGetValue(key, out List<Entry>? bucket))
            {
                bucket = [];
                index.Add(key, bucket);
            }

            return bucket;
        }
    }

    private void ApplyUserAgentDefaults(SvgElement element)
    {
        if (element.Name is "svg" or "symbol" or "image" or "marker" or "pattern")
        {
            _values[(int)CssProperty.Overflow] = "hidden";
        }
    }

    private void ApplyPresentationAttributes(SvgElement element)
    {
        foreach (SvgAttribute attribute in element.Attributes)
        {
            if (CssProperties.TryGetPresentationAttribute(attribute.Name, out CssProperty property)
                && _reader.TryReadPresentationAttribute(property, attribute.Value, out string value))
            {
                _values[(int)property] = value;
            }
        }
    }

    private void CollectMatchingEntries(SvgElement element)
    {
        _matched.Clear();
        if (element.Id is { Length: > 0 } id && _byId.TryGetValue(id, out List<Entry>? byId))
        {
            Test(byId, element);
        }

        if (_byClass.Count > 0 && element.GetAttribute("class") is { } classes)
        {
            _seenClasses.Clear();
            foreach (string name in classes.Split([' ', '\t', '\n', '\r', '\f'], StringSplitOptions.RemoveEmptyEntries))
            {
                if (_seenClasses.Add(name) && _byClass.TryGetValue(name, out List<Entry>? byClass))
                {
                    Test(byClass, element);
                }
            }
        }

        if (_byType.TryGetValue(element.Name, out List<Entry>? byType))
        {
            Test(byType, element);
        }

        Test(_universal, element);
        _matched.Sort(static (a, b) =>
        {
            int order = a.Selector.Specificity.CompareTo(b.Selector.Specificity);
            return order != 0 ? order : a.Sequence.CompareTo(b.Sequence);
        });
    }

    private void Test(List<Entry> entries, SvgElement element)
    {
        foreach (Entry entry in entries)
        {
            _checkpoint.Tick();
            if (_matcher.Matches(entry.Selector, element))
            {
                _matched.Add(entry);
            }
        }
    }

    private void ApplyRules(bool important)
    {
        foreach (Entry entry in _matched)
        {
            Apply(entry.Rule.Declarations, important);
        }
    }

    private void Apply(IReadOnlyList<CssDeclaration> declarations, bool important)
    {
        for (int i = 0; i < declarations.Count; i++)
        {
            CssDeclaration declaration = declarations[i];
            if (declaration.Important == important)
            {
                _values[(int)declaration.Property] = declaration.Value;
            }
        }
    }

    /// <summary>A selector of a rule, with the position of the selector among all selectors of the document (source order).</summary>
    private sealed record Entry(CssSelector Selector, CssRule Rule, int Sequence);
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Import.Html;

/// <summary>What the cascade needs to know about the target of the import.</summary>
internal sealed class CascadeOptions
{
    /// <summary>Gets the base font size in points: <c>medium</c>, the size that the keywords scale and <c>1rem</c> (FR-IMP-355, FR-IMP-357, FR-IMP-370). The default is 18, the last resort of FR-IMP-370.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not a positive finite number.</exception>
    public double BaseFontSizePoints
    {
        get;
        init
        {
            if (!double.IsFinite(value) || value <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The base font size must be a positive finite number.");
            }

            field = value;
        }
    } = 18.0;

    /// <summary>Gets the width of the target text body in points, or <see langword="null"/> when it is not known (viewport units are then not supported).</summary>
    public double? ViewportWidthPoints { get; init; }

    /// <summary>Gets the height of the target text body in points, or <see langword="null"/> when it is not known.</summary>
    public double? ViewportHeightPoints { get; init; }

    /// <summary>Gets a value indicating whether <c>&lt;style&gt;</c> elements are read (<c>ApplyStyleElements</c>, FR-IMP-352); the UA style sheet, presentational attributes and <c>style</c> attributes always apply.</summary>
    public bool ApplyStyleElements { get; init; } = true;
}

/// <summary>The computed styles of the elements of a tree.</summary>
internal sealed class ComputedStyleMap
{
    private readonly Dictionary<HtmlNode, ComputedStyle> _styles;

    internal ComputedStyleMap(Dictionary<HtmlNode, ComputedStyle> styles, ComputedStyle initial)
    {
        _styles = styles;
        Initial = initial;
    }

    /// <summary>Gets the style that the root element inherits from: initial values and the base font size.</summary>
    public ComputedStyle Initial { get; }

    /// <summary>Gets the number of elements that have a style.</summary>
    public int Count => _styles.Count;

    /// <summary>Gets the style of a node: that of the element, or of the closest ancestor element for a text node or a comment.</summary>
    /// <param name="node">A node of the tree that was computed.</param>
    /// <returns>The style, or <see cref="Initial"/> for the document.</returns>
    public ComputedStyle GetStyle(HtmlNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        for (HtmlNode? current = node; current is not null; current = current.Parent)
        {
            if (_styles.TryGetValue(current, out ComputedStyle? style))
            {
                return style;
            }
        }

        return Initial;
    }
}

/// <summary>
/// The cascade of FR-IMP-352, FR-IMP-354 and FR-IMP-358 (CSS Cascading and Inheritance Level 4): it reads the <c>&lt;style&gt;</c> elements of a tree and computes the
/// <see cref="ComputedStyle"/> of each element from the UA style sheet (<see cref="UserAgentStyles"/>), the presentational attributes (<see cref="PresentationalHints"/>),
/// the rules of the style sheets and the <c>style</c> attribute.
/// </summary>
/// <remarks>
/// <para>
/// Order of precedence for each longhand property: importance and origin first (UA normal, author normal, author important, UA important; the presentational attributes
/// and the <c>style</c> attribute are author), then specificity (a presentational attribute counts as 0 and sorts before every rule, a <c>style</c> attribute is above
/// every selector), then source order, the later declaration winning. A shorthand sets its longhands as one declaration of that position. A declaration that is not valid or
/// not supported never takes part: it is dropped when the sheet is read and reported once per property name (PS3131, PS3132).
/// </para>
/// <para>
/// Inheritance follows FR-IMP-354: <c>color</c>, the <c>font-*</c> properties, <c>line-height</c>, <c>text-align</c>, <c>text-indent</c>, <c>letter-spacing</c>, <c>white-space</c>,
/// <c>direction</c>, <c>text-transform</c>, <c>list-style-type</c> and <c>visibility</c> inherit, the others do not; <c>inherit</c>, <c>initial</c> and <c>unset</c> are honoured.
/// <c>font-size</c> is resolved first so that <c>em</c> in the other properties refers to the font size of the element, and <c>font-size</c> itself refers to the parent's.
/// <c>text-decoration</c> does not inherit but propagates (<see cref="ComputedStyle.EffectiveTextDecoration"/>).
/// </para>
/// <para>
/// Bounds. Selectors are looked up through an index (<see cref="RuleIndex"/>) and matched without recursion, the work of matching is counted (a compound test per
/// candidate selector, and compounds times depth for a complex one) and once it passes <see cref="MaxSelectorWork"/> the rules of the sheets are not applied to the
/// elements that follow and <c>PS3131</c> is reported once; the number of rules, the selectors and the size of the sheets are bounded by <see cref="StyleSheetReader"/>
/// and <c>MaxStyleBytes</c> (counted in characters), and the styles of elements that set nothing are shared. A cascade serves one thread.
/// </para>
/// </remarks>
internal sealed class Cascade
{
    /// <summary>The most work that rule matching may do in one import, in compound tests; spec 31 section 8.2 has no such limit.</summary>
    internal const long MaxSelectorWork = 1L << 27;

    private const int MaxInlineCacheEntries = 4_096;
    private const int MaxKnownStyles = 16_384;

    private static readonly DiagnosticCode s_ps3131 = DiagnosticCode.Parse("PS3131", CultureInfo.InvariantCulture);
    private static readonly ImportLimit s_workLimit = new(new LimitId("HtmlImportLimits.CssSelectorWork"), MaxSelectorWork, LimitAction.Clamp, s_ps3131);

    private readonly LimitGuard _guard;
    private readonly DeclarationParser _declarations;
    private readonly DeclarationExpander _expander;
    private readonly RuleIndex _userAgent;
    private readonly RuleIndex? _author;
    private readonly ElementPaths _paths;
    private readonly SelectorMatcher _matcher = new();
    private readonly CascadeOptions _options;
    private readonly BoxStyle _scratchBox = BoxStyle.Initial.Clone();
    private readonly Dictionary<string, StyleDeclaration[]> _inline = new(StringComparer.Ordinal);
    private readonly Dictionary<StyleKey, KnownStyle> _known = [];
    private readonly List<SelectorEntry> _candidates = [];
    private readonly List<StyleDeclaration> _hints = [];
    private readonly List<int> _touched = [];
    private readonly StyleDeclaration?[] _best = new StyleDeclaration?[CssProperties.Count];
    private readonly long[] _bestKey = new long[CssProperties.Count];
    private readonly StyleOrigin[] _bestOrigin = new StyleOrigin[CssProperties.Count];
    private long _work;
    private bool _workLimited;

    private Cascade(LimitGuard guard, DeclarationParser declarations, DeclarationExpander expander, RuleIndex userAgent, RuleIndex? author, ElementPaths paths, CascadeOptions options)
    {
        _guard = guard;
        _declarations = declarations;
        _expander = expander;
        _userAgent = userAgent;
        _author = author;
        _paths = paths;
        _options = options;
        InitialStyle = new ComputedStyle(new InheritedStyle { FontSizePoints = options.BaseFontSizePoints }, BoxStyle.Initial);
    }

    /// <summary>Gets the style that the root element inherits from: the initial values, with the base font size as <c>font-size</c>.</summary>
    public ComputedStyle InitialStyle { get; }

    /// <summary>Gets the number of rules of the <c>&lt;style&gt;</c> elements that the cascade applies.</summary>
    public int AuthorRuleCount { get; private init; }

    /// <summary>Reads the style sheets of a tree and prepares the cascade.</summary>
    /// <param name="root">The document, or the root of a fragment, whose <c>&lt;style&gt;</c> elements are read (when <see cref="CascadeOptions.ApplyStyleElements"/> is set).</param>
    /// <param name="limits">The limits of the import: <c>MaxInputChars</c>, <c>MaxNestingDepth</c> and <c>MaxStyleBytes</c> apply here.</param>
    /// <param name="guard">The guard that checks the limits and looks at the cancellation signals.</param>
    /// <param name="diagnostics">The aggregator of the import that receives <c>PS3131</c>, <c>PS3132</c> and <c>PS3137</c>, or <see langword="null"/> to report nothing.</param>
    /// <param name="options">What the cascade needs to know about the target, or <see langword="null"/> for the defaults.</param>
    /// <returns>The cascade.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="root"/>, <paramref name="limits"/> or <paramref name="guard"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A style sheet has more characters than <c>MaxInputChars</c>.</exception>
    /// <exception cref="OperationCanceledException">The caller's token is cancelled.</exception>
    public static Cascade Create(HtmlNode root, HtmlImportLimits limits, LimitGuard guard, ImportDiagnosticAggregator? diagnostics = null, CascadeOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(guard);
        options ??= new CascadeOptions();
        var valueDiagnostics = new CssValueDiagnostics(diagnostics);
        var expander = new DeclarationExpander(valueDiagnostics, options.BaseFontSizePoints, options.ViewportWidthPoints, options.ViewportHeightPoints);

        // The UA style sheet has its own parser, so that nothing in it can be reported or can use up the once-per-name budget of the document's. The limits of the caller are for the document.
        var uaParser = new DeclarationParser(HtmlImportLimits.Default, guard, null, DeclarationExpander.SupportedProperties);
        var uaReader = new StyleSheetReader(HtmlImportLimits.Default, guard, uaParser, expander, new CssValueDiagnostics(null));
        List<StyleRule> uaRules = [];
        uaReader.Read(UserAgentStyles.StructuralSheet, StyleOrigin.UserAgent, truncated: false, uaRules);
        uaReader.Read(UserAgentStyles.SemanticSheet, StyleOrigin.UserAgentSemantic, truncated: false, uaRules);
        var uaIndex = new RuleIndex();
        foreach (StyleRule rule in uaRules)
        {
            uaIndex.Add(rule);
        }

        var parser = new DeclarationParser(limits, guard, diagnostics, DeclarationExpander.SupportedProperties);
        RuleIndex? authorIndex = null;
        int authorRules = 0;
        if (options.ApplyStyleElements)
        {
            List<StyleRule> rules = ReadStyleElements(root, limits, guard, parser, expander, valueDiagnostics);
            if (rules.Count > 0)
            {
                authorIndex = new RuleIndex();
                foreach (StyleRule rule in rules)
                {
                    authorIndex.Add(rule);
                }

                authorRules = rules.Count;
            }
        }

        var paths = new ElementPaths(authorIndex?.UsesIds == true, authorIndex?.UsesClasses == true);
        return new Cascade(guard, parser, expander, uaIndex, authorIndex, paths, options) { AuthorRuleCount = authorRules };
    }

    /// <summary>Gets a cascade with the same style sheets and diagnostics for text with another base font size. Nothing is read again.</summary>
    /// <param name="baseFontSizePoints">The font size of the initial style.</param>
    /// <returns>The cascade.</returns>
    public Cascade WithBaseSize(double baseFontSizePoints)
    {
        var options = new CascadeOptions
        {
            BaseFontSizePoints = baseFontSizePoints,
            ViewportWidthPoints = _options.ViewportWidthPoints,
            ViewportHeightPoints = _options.ViewportHeightPoints,
            ApplyStyleElements = _options.ApplyStyleElements,
        };
        return new Cascade(_guard, _declarations, _expander, _userAgent, _author, _paths, options) { AuthorRuleCount = AuthorRuleCount };
    }

    /// <summary>Computes the style of one element.</summary>
    /// <param name="element">An element node.</param>
    /// <param name="parentStyle">The computed style of its parent element, or <see cref="InitialStyle"/> for the root element.</param>
    /// <returns>The style, which may be shared with other elements.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="element"/> is not an element.</exception>
    /// <exception cref="OperationCanceledException">The caller's token is cancelled.</exception>
    public ComputedStyle Compute(HtmlNode element, ComputedStyle parentStyle)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(parentStyle);
        if (element.Kind != HtmlNodeKind.Element)
        {
            throw new ArgumentException("The node is not an element.", nameof(element));
        }

        _guard.Tick();
        string? inline = element.GetAttribute("style");
        if (string.IsNullOrWhiteSpace(inline))
        {
            inline = null;
        }

        // Documents repeat the same structure. An element with the same path, style attribute and parent style as an earlier one has the same style.
        int path = PresentationalHints.HasAny(element) ? ElementPaths.Unknown : _paths.Of(element);
        var key = new StyleKey(path, parentStyle, inline);
        if (path != ElementPaths.Unknown && _known.TryGetValue(key, out KnownStyle known))
        {
            AddWork(known.Work);
            return known.Style;
        }

        long before = _work;
        ComputedStyle style = Compute(element, parentStyle, inline);
        if (path != ElementPaths.Unknown && _known.Count < MaxKnownStyles && !(_workLimited && _work != before))
        {
            _known.Add(key, new KnownStyle(style, _work - before));
        }

        return style;
    }

    private ComputedStyle Compute(HtmlNode element, ComputedStyle parentStyle, string? inline)
    {
        ResetCandidates();
        _matcher.Reset(element);
        Collect(_userAgent, element, counted: false);

        _hints.Clear();
        PresentationalHints.Collect(element, _hints);
        foreach (StyleDeclaration hint in _hints)
        {
            Offer(hint, StyleOrigin.Author, 0, 0);
        }

        if (_author is not null && !_workLimited)
        {
            Collect(_author, element, counted: true);
        }

        if (inline is not null)
        {
            foreach (StyleDeclaration declaration in GetInline(inline))
            {
                Offer(declaration, StyleOrigin.Author, CssSelector.InlineSpecificity, 0);
            }
        }

        return Resolve(parentStyle);
    }

    /// <summary>Computes the styles of all elements below a node, parents before children and without recursion.</summary>
    /// <param name="root">The document, or an element, which inherits from <see cref="InitialStyle"/>.</param>
    /// <returns>The styles.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="root"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The caller's token is cancelled.</exception>
    public ComputedStyleMap ComputeAll(HtmlNode root)
    {
        ArgumentNullException.ThrowIfNull(root);
        var styles = new Dictionary<HtmlNode, ComputedStyle>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<(HtmlNode Node, ComputedStyle Parent)>();
        stack.Push((root, InitialStyle));
        while (stack.Count > 0)
        {
            (HtmlNode node, ComputedStyle parent) = stack.Pop();
            ComputedStyle style = parent;
            if (node.Kind == HtmlNodeKind.Element)
            {
                style = Compute(node, parent);
                styles[node] = style;
            }

            IReadOnlyList<HtmlNode> children = node.Children;
            for (int i = children.Count - 1; i >= 0; i--)
            {
                if (children[i].Kind == HtmlNodeKind.Element)
                {
                    stack.Push((children[i], style));
                }
            }
        }

        return new ComputedStyleMap(styles, InitialStyle);
    }

    private static List<StyleRule> ReadStyleElements(
        HtmlNode root,
        HtmlImportLimits limits,
        LimitGuard guard,
        DeclarationParser parser,
        DeclarationExpander expander,
        CssValueDiagnostics valueDiagnostics)
    {
        List<StyleRule> rules = [];
        var reader = new StyleSheetReader(limits, guard, parser, expander, valueDiagnostics);
        ImportLimit styleLimit = limits[HtmlLimitKind.MaxStyleBytes];
        bool exhausted = false;
        foreach (HtmlNode node in root.Descendants())
        {
            if (!node.IsElement("style"))
            {
                continue;
            }

            string? type = node.GetAttribute("type");
            if (!string.IsNullOrEmpty(type) && !type.Equals("text/css", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string? media = node.GetAttribute("media");
            if (!string.IsNullOrEmpty(media) && !MediaQueries.Matches(Tokenize(media, limits, guard), valueDiagnostics))
            {
                continue;
            }

            string text = node.TextContent;
            if (text.Length == 0 || exhausted)
            {
                continue;
            }

            // The limit counts characters, as the tokenizer and the other limits of this importer do.
            long fits = guard.Charge(styleLimit, text.Length);
            bool truncated = fits < text.Length;
            if (truncated)
            {
                exhausted = true;
                text = text[..(int)fits];
            }

            reader.Read(text, StyleOrigin.Author, truncated, rules);
        }

        return rules;
    }

    private static List<CssToken> Tokenize(string text, HtmlImportLimits limits, LimitGuard guard)
    {
        var tokenizer = new CssTokenizer(text, limits, guard);
        List<CssToken> tokens = [];
        while (true)
        {
            CssToken token = tokenizer.Next();
            if (token.Kind == CssTokenKind.EndOfFile)
            {
                return tokens;
            }

            tokens.Add(token);
        }
    }

    private void ResetCandidates()
    {
        foreach (int index in _touched)
        {
            _best[index] = null;
        }

        _touched.Clear();
    }

    private void Collect(RuleIndex index, HtmlNode element, bool counted)
    {
        _candidates.Clear();
        index.GetCandidates(element, _candidates);
        long work = 0;
        foreach (SelectorEntry entry in _candidates)
        {
            bool matches = _matcher.Matches(entry.Selector, out long cost);
            work += cost;
            if (!matches)
            {
                continue;
            }

            StyleRule rule = entry.Rule;
            foreach (StyleDeclaration declaration in rule.Declarations)
            {
                Offer(declaration, rule.Origin, entry.Selector.Specificity, rule.Order);
            }
        }

        if (counted)
        {
            AddWork(work);
        }
    }

    // Elements whose style is known count too, so that a limit is reached at the same element as without them.
    private void AddWork(long work)
    {
        _work += work;
        if (_work > MaxSelectorWork && !_workLimited)
        {
            _workLimited = true;

            // The styles so far have the rules that no longer apply.
            _known.Clear();
            _ = _guard.Check(s_workLimit, _work);
        }
    }

    // Keeps the declaration for its property when it beats the one that is kept: the level (importance and origin), then the specificity, then the source order.
    private void Offer(StyleDeclaration declaration, StyleOrigin origin, int specificity, int order)
    {
        bool author = origin == StyleOrigin.Author;
        int level = declaration.IsImportant ? (author ? 2 : 3) : (author ? 1 : 0);
        long key = ((long)level << 55) | ((long)specificity << 24) | (uint)order;
        int property = (int)declaration.Property;
        if (_best[property] is null)
        {
            _touched.Add(property);
        }
        else if (key < _bestKey[property])
        {
            return;
        }

        _best[property] = declaration;
        _bestKey[property] = key;
        _bestOrigin[property] = origin;
    }

    private StyleDeclaration[] GetInline(string text)
    {
        if (_inline.TryGetValue(text, out StyleDeclaration[]? cached))
        {
            return cached;
        }

        CssDeclarationList list = _declarations.Parse(text);
        List<StyleDeclaration> assignments = [];
        _expander.ExpandAll(list, assignments);
        StyleDeclaration[] result = [.. assignments];
        if (_inline.Count < MaxInlineCacheEntries)
        {
            _inline.Add(text, result);
        }

        return result;
    }

    private ComputedStyle Resolve(ComputedStyle parent)
    {
        InheritedStyle parentInherited = parent.Inherited;
        BoxStyle parentBox = parent.Box;
        bool anyInherited = false;
        bool anyBox = false;
        foreach (int index in _touched)
        {
            if (index < CssProperties.InheritedCount)
            {
                anyInherited = true;
            }
            else
            {
                anyBox = true;
            }
        }

        if (!anyInherited && !anyBox)
        {
            return parent.DefaultChild();
        }

        InheritedStyle inherited = parentInherited;
        var context = new StyleValueContext(
            parentInherited.FontSizePoints,
            parentInherited.FontWeight,
            parentInherited.FontSizePoints,
            _options.BaseFontSizePoints,
            _options.ViewportWidthPoints,
            _options.ViewportHeightPoints);
        if (anyInherited)
        {
            inherited = parentInherited.Clone();

            // The font size comes first: the em of every other property is the font size of the element.
            if (_best[(int)CssProperty.FontSize] is not null)
            {
                ApplyInherited(CssProperty.FontSize, parentInherited, inherited, in context);
                context = context.WithFontSize(inherited.FontSizePoints);
            }

            for (int property = 0; property < CssProperties.InheritedCount; property++)
            {
                if (property != (int)CssProperty.FontSize && _best[property] is not null)
                {
                    ApplyInherited((CssProperty)property, parentInherited, inherited, in context);
                }
            }
        }

        BoxStyle box = parentBox.ForChild();
        if (anyBox)
        {
            box = box.Clone();
            for (int property = CssProperties.InheritedCount; property < CssProperties.Count; property++)
            {
                if (_best[property] is not null)
                {
                    ApplyBox((CssProperty)property, parentBox, box, inherited, in context);
                }
            }

            box.PropagatedTextDecoration = parentBox.PropagatedTextDecoration | box.TextDecorationLine;
        }

        return new ComputedStyle(inherited, box);
    }

    private void ApplyInherited(CssProperty property, InheritedStyle parent, InheritedStyle target, in StyleValueContext context)
    {
        StyleDeclaration declaration = _best[(int)property]!;
        StyleOrigin origin = _bestOrigin[(int)property];
        switch (declaration.Keyword)
        {
            case CssWideKeyword.None:
                if (StyleValues.Set(property, declaration.Value, in context, target, _scratchBox) == CssValueStatus.Valid)
                {
                    target.SetOrigin(property, origin);
                }

                break;
            case CssWideKeyword.Initial:
                StyleValues.CopyInherited(property, InitialStyle.Inherited, target);
                target.SetOrigin(property, origin);
                break;
            default:
                // inherit, and unset for a property that inherits: the value of the parent, which the target already has.
                StyleValues.CopyInherited(property, parent, target);
                target.SetOrigin(property, (StyleOrigin)Math.Max((int)parent.GetOrigin(property), (int)origin));
                break;
        }
    }

    private void ApplyBox(CssProperty property, BoxStyle parent, BoxStyle target, InheritedStyle inherited, in StyleValueContext context)
    {
        StyleDeclaration declaration = _best[(int)property]!;
        StyleOrigin origin = _bestOrigin[(int)property];
        switch (declaration.Keyword)
        {
            case CssWideKeyword.None:
                if (StyleValues.Set(property, declaration.Value, in context, inherited, target) == CssValueStatus.Valid)
                {
                    target.SetOrigin(property, origin);
                }

                break;
            case CssWideKeyword.Inherit:
                StyleValues.CopyBox(property, parent, target);
                target.SetOrigin(property, (StyleOrigin)Math.Max((int)parent.GetOrigin(property), (int)origin));
                break;
            default:
                // initial, and unset for a property that does not inherit.
                StyleValues.CopyBox(property, BoxStyle.Initial, target);
                target.SetOrigin(property, origin);
                break;
        }
    }

    private readonly record struct KnownStyle(ComputedStyle Style, long Work);

    // The parent style is compared by reference: styles are shared, not equal.
    private readonly struct StyleKey(int path, ComputedStyle parent, string? inline) : IEquatable<StyleKey>
    {
        private readonly int _path = path;
        private readonly ComputedStyle _parent = parent;
        private readonly string? _inline = inline;

        public bool Equals(StyleKey other)
        {
            return _path == other._path && ReferenceEquals(_parent, other._parent) && string.Equals(_inline, other._inline, StringComparison.Ordinal);
        }

        public override bool Equals(object? obj)
        {
            return obj is StyleKey other && Equals(other);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(_path, RuntimeHelpers.GetHashCode(_parent), _inline?.GetHashCode(StringComparison.Ordinal) ?? 0);
        }
    }
}

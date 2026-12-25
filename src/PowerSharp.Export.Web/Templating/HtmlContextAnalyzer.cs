// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using PowerSharp.Export.Web.Html;

namespace PowerSharp.Export.Web.Templating;

/// <summary>Where a value of a template lands in the HTML (FR-WEB-202, spec 30 section 6.9); it decides how the renderer escapes the value.</summary>
internal enum HtmlValueContextKind
{
    /// <summary>HTML text (the data state): escaped as text (<c>&amp;</c>, <c>&lt;</c>, <c>&gt;</c>). The only context that accepts <c>{{{path}}}</c>.</summary>
    Text = 0,

    /// <summary>The text of an escapable raw text element, <c>&lt;title&gt;</c> or <c>&lt;textarea&gt;</c>: escaped as text; markup there is text.</summary>
    EscapableRawText = 1,

    /// <summary>A quoted attribute value that is neither a URL nor a style: escaped for the attribute.</summary>
    AttributeValue = 2,

    /// <summary>A quoted URL attribute value (<c>href</c>, <c>src</c>, <c>srcset</c> and the others): see <see cref="UrlValuePosition"/>.</summary>
    UrlAttributeValue = 3,

    /// <summary>A quoted <c>style</c> attribute value: only <c>{{css path}}</c> is accepted.</summary>
    StyleAttributeValue = 4,

    /// <summary>The body of a JSON data block, <c>&lt;script type="application/json"&gt;</c>: only <c>{{json path}}</c> is accepted.</summary>
    ScriptJson = 5,

    /// <summary>The body of a <c>&lt;style&gt;</c> element: only <c>{{css path}}</c> is accepted.</summary>
    StyleBody = 6,
}

/// <summary>Where a value stands in a URL attribute.</summary>
internal enum UrlValuePosition
{
    /// <summary>Not a URL attribute.</summary>
    None = 0,

    /// <summary>
    /// The value starts the URL (or, in <c>srcset</c>, a candidate URL), so it decides the scheme: the renderer checks it with the URL policy
    /// (FR-WEB-005) before it percent-encodes and escapes it. In <c>srcset</c> and <c>imagesrcset</c> the value must also stay one URL (white space
    /// and commas encoded).
    /// </summary>
    Start = 1,

    /// <summary>
    /// The value follows static text that already fixed the scheme to an allowed one or made the URL relative (a <c>/</c>, <c>?</c>, <c>#</c> or
    /// another character that cannot be part of a scheme), so it cannot change the scheme: the renderer percent-encodes and escapes it.
    /// </summary>
    Part = 2,
}

/// <summary>The HTML context of one value tag of a template.</summary>
/// <param name="Kind">The context.</param>
/// <param name="ElementName">The lowercase name of the element whose attribute or raw text holds the value; <see langword="null"/> for <see cref="HtmlValueContextKind.Text"/>.</param>
/// <param name="AttributeName">The lowercase attribute name for the attribute contexts; otherwise <see langword="null"/>.</param>
/// <param name="Quote">The quote of the attribute value (<c>"</c> or <c>'</c>) for the attribute contexts; otherwise U+0000.</param>
/// <param name="UrlPosition">Where the value stands in a URL attribute; <see cref="UrlValuePosition.None"/> for the other contexts.</param>
internal readonly record struct HtmlValueContext(HtmlValueContextKind Kind, string? ElementName, string? AttributeName, char Quote, UrlValuePosition UrlPosition)
{
    /// <summary>Writes the context in a canonical form, for example <c>UrlAttributeValue(a.href,",Start)</c>.</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        return Kind switch
        {
            HtmlValueContextKind.Text => "Text",
            HtmlValueContextKind.EscapableRawText or HtmlValueContextKind.ScriptJson or HtmlValueContextKind.StyleBody => Kind + "(" + ElementName + ")",
            HtmlValueContextKind.UrlAttributeValue => Kind + "(" + ElementName + "." + AttributeName + "," + Quote + "," + UrlPosition + ")",
            _ => Kind + "(" + ElementName + "." + AttributeName + "," + Quote + ")",
        };
    }
}

/// <summary>A value tag of a template and its HTML context.</summary>
/// <param name="Node">The value tag.</param>
/// <param name="Context">Its context.</param>
internal readonly record struct HtmlValueContextEntry(ValueNode Node, HtmlValueContext Context);

/// <summary>The result of <see cref="HtmlContextAnalyzer.TryAnalyze"/>: the HTML context of every value tag of one template. Immutable.</summary>
internal sealed class HtmlContextAnalysis
{
    private readonly Dictionary<ValueNode, HtmlValueContext> _byNode;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="key">The template key.</param>
    /// <param name="values">The value tags with their contexts, in the order of the template.</param>
    internal HtmlContextAnalysis(string key, ImmutableArray<HtmlValueContextEntry> values)
    {
        Key = key;
        Values = values;

        // Nodes do not override equality, so the dictionary compares them by reference: each tag of the tree is one entry.
        _byNode = new Dictionary<ValueNode, HtmlValueContext>(values.Length);
        foreach (HtmlValueContextEntry entry in values)
        {
            _byNode.Add(entry.Node, entry.Context);
        }
    }

    /// <summary>Gets the template key.</summary>
    public string Key { get; }

    /// <summary>Gets every value tag of the template, each once, in the order of the template text.</summary>
    public ImmutableArray<HtmlValueContextEntry> Values { get; }

    /// <summary>Gets the context of a value tag of the analyzed tree.</summary>
    /// <param name="node">A value tag of the template that was analyzed.</param>
    /// <param name="context">The context, when the result is <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the tag belongs to the analyzed tree.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    public bool TryGetContext(ValueNode node, out HtmlValueContext context)
    {
        ArgumentNullException.ThrowIfNull(node);
        return _byNode.TryGetValue(node, out context);
    }
}

/// <summary>
/// Decides at compile time, by tokenizing the HTML of a parsed template, the context of every value tag (FR-WEB-202, spec 30 sections 6.4 and
/// 6.9), and rejects a template whose values would stand where no escaping makes them safe. A rejected template is a <see cref="TemplateSyntaxError"/>
/// with the key, line, column and message (<c>PS3015</c>; <c>PS3016</c> only when the analysis exceeds its work budget), never an exception.
/// </summary>
/// <remarks>
/// <para>
/// <b>The tokenizer.</b> The static text of the template runs through the states of the WHATWG HTML tokenizer that decide where markup starts and
/// ends: data, tags and their attributes (with the browser's lowercasing of names), comments with all their ways of ending (<c>--&gt;</c>,
/// <c>--!&gt;</c>, <c>&lt;!--&gt;</c>, <c>&lt;!---&gt;</c>), DOCTYPE and bogus comments, and the RCDATA (<c>title</c>, <c>textarea</c>), RAWTEXT
/// (<c>style</c>, <c>xmp</c>, <c>iframe</c>, <c>noembed</c>, <c>noframes</c>, <c>noscript</c>, read as with scripting on) and script data states with
/// their end tags. Character references are not decoded: they never start or end markup. Comment tags (<c>{{! }}</c>) are transparent: the text on
/// both sides is one run of HTML. A value cannot change the state, because every context escapes <c>&lt;</c> and its own delimiters.
/// </para>
/// <para>
/// <b>Contexts.</b> HTML text (<see cref="HtmlValueContextKind.Text"/>, the only place for <c>{{{path}}}</c>); the text of <c>title</c> and
/// <c>textarea</c>; double- or single-quoted attribute values, split into URL attributes (<c>href</c>, <c>xlink:href</c>, <c>src</c>, <c>srcset</c>,
/// <c>imagesrcset</c>, <c>poster</c>, <c>action</c>, <c>formaction</c>, <c>cite</c>, <c>data</c> and the legacy URL attributes), <c>style</c>
/// attributes (only <c>css</c>) and the rest; the body of a <c>&lt;script&gt;</c> whose static <c>type</c> is <c>application/json</c> or
/// <c>application/ld+json</c> (only <c>json</c>; an executable script, including an import map, takes no values, because JSON inside script code can
/// break out of a string); and the body of <c>&lt;style&gt;</c> (only <c>css</c>).
/// </para>
/// <para>
/// <b>Compile errors.</b> A value in a comment, DOCTYPE or other declaration; in a tag name or right after <c>&lt;</c> or <c>&lt;/</c>; where an
/// attribute name goes; in an unquoted attribute value; in an end tag; in an event handler attribute (<c>on*</c>); in <c>srcdoc</c>,
/// <c>http-equiv</c>, <c>charset</c>, <c>nonce</c>, <c>integrity</c>, <c>sandbox</c>, <c>allow</c>, <c>xml:base</c>, <c>xmlns</c> and
/// <c>attributeName</c>; in the <c>content</c> of a <c>&lt;meta http-equiv&gt;</c>; in any attribute of <c>base</c>, <c>param</c> and the SVG
/// animation elements; in an attribute of <c>script</c> or <c>link</c> other than <c>src</c> or <c>href</c>, and there and in the URL attributes of
/// <c>iframe</c>, <c>frame</c>, <c>embed</c>, <c>object</c>, <c>applet</c>, <c>portal</c> and <c>fencedframe</c> any value that does not use the
/// <c>resource</c> helper (they load code or documents); in the raw text of <c>xmp</c>, <c>iframe</c>, <c>noembed</c>, <c>noframes</c> and
/// <c>noscript</c>. Static markup that browsers parse in more than one way is an error too: <c>&lt;![CDATA[</c>, <c>&lt;plaintext&gt;</c>,
/// <c>&lt;frameset&gt;</c>, <c>&lt;!--</c> inside a script, a raw text element inside <c>&lt;select&gt;</c> other than <c>script</c>, and markup
/// inside a raw text element within <c>&lt;svg&gt;</c> or <c>&lt;math&gt;</c> (where the element may be foreign or HTML).
/// </para>
/// <para>
/// <b>URL values.</b> A value that starts a URL attribute (after white space) is <see cref="UrlValuePosition.Start"/> and is checked by the renderer.
/// A value after static text is accepted only when that text already decided the scheme: an allowed scheme (<c>http</c>, <c>https</c>,
/// <c>mailto</c>, <c>tel</c>, <c>ftp</c>, or a <c>data:</c> header that the URL policy accepts for the attribute) or no scheme at all (the first
/// character that cannot be part of a scheme, such as <c>/</c>, <c>?</c>, <c>#</c>, <c>_</c>, came first). <c>java{{x}}</c>,
/// <c>javascript:{{x}}</c>, <c>{{a}}{{b}}</c>, a starting value followed by a letter, digit, <c>+</c>, <c>-</c>, <c>.</c>, <c>:</c> or <c>&amp;</c>,
/// and a value after a character reference or a control character before the scheme is known are errors.
/// </para>
/// <para>
/// <b>Sections and partials.</b> The analysis follows every way the sections can render: an <c>#if</c>, <c>^</c> or <c>#with</c> body renders or
/// not, an <c>{{else}}</c> body replaces it, an <c>#each</c> body repeats any number of times (iterated until its end states repeat, at most
/// <see cref="MaxRepeatPasses"/> passes). A value must have the same context on every path, and no point may have more than
/// <see cref="MaxStates"/> possible states. A partial is analyzed on its own, from the start of a document, so <c>{{&gt; name}}</c> is allowed only
/// in HTML text outside any element whose content is parsed differently (raw text, <c>select</c>, <c>svg</c>, <c>math</c>), and every template must
/// end there too: outside tags, comments and raw text elements, with <c>svg</c>, <c>math</c> and <c>select</c> closed.
/// </para>
/// <para>
/// What the analysis does not do: it does not sanitize static markup of the template (a template author can still write a script); it does not
/// look inside CSS, so the renderer's <c>css</c> output must be safe in any CSS position; and it assumes that <c>{{{path}}}</c> values are balanced
/// HTML that leaves the tokenizer in the data state.
/// </para>
/// <para>The work is linear in the template for ordinary templates: results of sections are memoized per entry state, and a budget of steps caps pathological ones.</para>
/// </remarks>
internal static class HtmlContextAnalyzer
{
    /// <summary>The most possible HTML states at any point of a template.</summary>
    public const int MaxStates = 16;

    /// <summary>The most passes over an <c>#each</c> body before its end states must repeat.</summary>
    public const int MaxRepeatPasses = 8;

    // Names longer than this are cut: no name that the analysis compares with is this long, and a cut name keeps its prefix (on*, xmlns:*).
    private const int MaxNameLength = 64;

    private const int MaxSchemeLength = 16;

    private const int MaxTypeLength = 64;

    private const int MaxDataHeaderLength = 256;

    // A value that can never equal a short value: it marks a script type or a URL scheme that was too long to keep.
    private static readonly string s_overflow = new('\uFFFF', MaxTypeLength + 1);

    // ASCII white space as the HTML standard defines it.
    private static readonly char[] s_whiteSpace = ['\t', '\n', '\f', '\r', ' '];

    private enum Tok : byte
    {
        Data,
        TagOpen,
        EndTagOpen,
        TagName,
        BeforeAttributeName,
        AttributeName,
        AfterAttributeName,
        BeforeAttributeValue,
        AttributeValueDoubleQuoted,
        AttributeValueSingleQuoted,
        AttributeValueUnquoted,
        AfterAttributeValueQuoted,
        SelfClosingStartTag,
        MarkupDeclarationOpen,
        BogusComment,
        Doctype,
        CommentStart,
        CommentStartDash,
        Comment,
        CommentEndDash,
        CommentEnd,
        CommentEndBang,
        Raw,
        RawLessThan,
        RawEndTagOpen,
        RawEndTagName,
        ScriptEscapeStart,
        ScriptEscapeStartDash,
    }

    private enum RawKind : byte
    {
        None,
        Rcdata,
        RawText,
        Script,
    }

    private enum AttrKind : byte
    {
        Plain,
        Url,
        Srcset,
        ResourceUrl,
        Style,
        MetaContent,
        EventHandler,
        Denied,
        InEndTag,
    }

    private enum UrlScan : byte
    {
        // Only white space and controls so far.
        Start,

        // Static letters that could still become a scheme (in UrlBuffer).
        Scheme,

        // A value started the URL and no static character that matters has come since.
        AfterValue,

        // No scheme: a character that cannot be part of one came first.
        Relative,

        // A static allowed scheme.
        SafeScheme,

        // A static "data:" whose header (in UrlBuffer) is not complete.
        DataHeader,

        // A static scheme that the URL policy does not allow.
        Forbidden,

        // A character reference, a space or a control before the scheme was known.
        Ambiguous,
    }

    /// <summary>Decides the HTML context of every value tag of a parsed template.</summary>
    /// <param name="template">The parsed template.</param>
    /// <param name="analysis">The contexts, when the result is <see langword="true"/>.</param>
    /// <param name="error">Why the template is rejected, when the result is <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when every value has a context that the renderer can escape safely.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="template"/> is <see langword="null"/>.</exception>
    public static bool TryAnalyze(ParsedTemplate template, [NotNullWhen(true)] out HtmlContextAnalysis? analysis, [NotNullWhen(false)] out TemplateSyntaxError? error)
    {
        ArgumentNullException.ThrowIfNull(template);
        var walker = new Walker(template.Key, CountText(template.Nodes));
        return walker.Run(template.Nodes, out analysis, out error);
    }

    private static long CountText(ImmutableArray<TemplateNode> nodes)
    {
        long count = 0;
        var pending = new Stack<ImmutableArray<TemplateNode>>();
        pending.Push(nodes);
        while (pending.Count > 0)
        {
            foreach (TemplateNode node in pending.Pop())
            {
                if (node is TextNode text)
                {
                    count += text.Text.Length;
                }
                else if (node is SectionNode section)
                {
                    pending.Push(section.Body);
                    if (section.HasElse)
                    {
                        pending.Push(section.ElseBody);
                    }
                }
            }
        }

        return count;
    }

    private static bool IsWhiteSpace(char c)
    {
        return c is '\t' or '\n' or '\f' or '\r' or ' ';
    }

    private static char LowerAscii(char c)
    {
        return char.IsAsciiLetterUpper(c) ? (char)(c | 0x20) : c;
    }

    private static string AppendName(string name, char c)
    {
        return name.Length >= MaxNameLength ? name : name + LowerAscii(c);
    }

    private static string AppendCapped(string value, char c, int max)
    {
        if (value.Length < max)
        {
            return value + c;
        }

        return s_overflow;
    }

    private static bool EqualsAsciiIgnoreCase(string text, string lowercase)
    {
        if (text.Length != lowercase.Length)
        {
            return false;
        }

        for (int i = 0; i < text.Length; i++)
        {
            if (LowerAscii(text[i]) != lowercase[i])
            {
                return false;
            }
        }

        return true;
    }

    private static bool StartsWithAsciiIgnoreCase(string lowercase, string text)
    {
        return text.Length <= lowercase.Length && EqualsAsciiIgnoreCase(text, lowercase[..text.Length]);
    }

    // The static type of a script that is a JSON data block: a browser does not run it and the json helper is safe inside it.
    private static bool IsJsonType(string type)
    {
        string trimmed = type.Trim(s_whiteSpace);
        return EqualsAsciiIgnoreCase(trimmed, "application/json") || EqualsAsciiIgnoreCase(trimmed, "application/ld+json");
    }

    private static RawKind RawKindOf(string name)
    {
        return name switch
        {
            "script" => RawKind.Script,
            "title" or "textarea" => RawKind.Rcdata,
            "style" or "xmp" or "iframe" or "noembed" or "noframes" or "noscript" => RawKind.RawText,
            _ => RawKind.None,
        };
    }

    private static bool IsUrlAttribute(string name)
    {
        return name is "href" or "xlink:href" or "src" or "srcset" or "imagesrcset" or "poster" or "action" or "formaction" or "cite" or "data"
            or "longdesc" or "background" or "codebase" or "archive" or "classid" or "code" or "manifest" or "ping" or "profile" or "usemap"
            or "lowsrc" or "dynsrc" or "icon" or "itemtype" or "itemid";
    }

    private static bool IsDeniedAttribute(string name)
    {
        return name is "srcdoc" or "http-equiv" or "charset" or "nonce" or "integrity" or "sandbox" or "allow" or "xml:base" or "xmlns" or "attributename"
            || name.StartsWith("xmlns:", StringComparison.Ordinal);
    }

    private static AttrKind ClassifyAttribute(string tag, string name)
    {
        if (name.StartsWith("on", StringComparison.Ordinal))
        {
            return AttrKind.EventHandler;
        }

        if (IsDeniedAttribute(name))
        {
            return AttrKind.Denied;
        }

        switch (tag)
        {
            case "script":
                return name == "src" ? AttrKind.ResourceUrl : AttrKind.Denied;
            case "link":
                return name == "href" ? AttrKind.ResourceUrl : AttrKind.Denied;
            case "base" or "param" or "animate" or "set" or "animatemotion" or "animatetransform" or "animatecolor" or "discard":
                return AttrKind.Denied;
            case "iframe" or "frame" or "embed" or "object" or "applet" or "portal" or "fencedframe":
                if (IsUrlAttribute(name))
                {
                    return AttrKind.ResourceUrl;
                }

                if (name is "type" or "codetype")
                {
                    return AttrKind.Denied;
                }

                break;
            case "meta":
                if (name == "content")
                {
                    return AttrKind.MetaContent;
                }

                break;
            default:
                break;
        }

        if (name == "style")
        {
            return AttrKind.Style;
        }

        if (name is "srcset" or "imagesrcset")
        {
            return AttrKind.Srcset;
        }

        return IsUrlAttribute(name) ? AttrKind.Url : AttrKind.Plain;
    }

    private static string DeniedMessage(string tag, string name)
    {
        return tag switch
        {
            "script" => "A value is not allowed in the attribute '" + name + "' of <script>; only src takes one, through the resource helper.",
            "link" => "A value is not allowed in the attribute '" + name + "' of <link>; only href takes one, through the resource helper.",
            "base" or "param" => "A value is not allowed in the attributes of <" + tag + ">, which change how the page loads other content.",
            "animate" or "set" or "animatemotion" or "animatetransform" or "animatecolor" or "discard"
                => "A value is not allowed in the attributes of the SVG animation element <" + tag + ">, which can rewrite other attributes such as href.",
            _ when name == "srcdoc" => "A value is not allowed in 'srcdoc', whose content is an HTML document.",
            _ => "A value is not allowed in the attribute '" + name + "', which controls how the page is parsed, loaded or secured.",
        };
    }

    private static string RawName(string name)
    {
        return "<" + name + ">";
    }

    // One state of the analysis: the tokenizer state with what the analysis needs of the tag and element being read. Strings are never null,
    // so equal states compare equal, which merges paths and ends loops.
    private readonly record struct State(
        Tok Tok,
        string Tag,
        bool EndTag,
        string Attr,
        AttrKind AttrKind,
        char Quote,
        UrlScan Url,
        string UrlBuffer,
        string Buffer,
        RawKind Raw,
        string RawName,
        bool StrictRaw,
        bool ScriptJson,
        bool TypeSeen,
        bool CaptureType,
        string TypeValue,
        bool HasHttpEquiv,
        bool MetaContentValue,
        int ForeignDepth,
        bool InSelect,
        TemplatePosition ConstructStart,
        TemplatePosition ForeignStart,
        TemplatePosition SelectStart)
    {
        public static State Initial => new(
            Tok.Data, string.Empty, false, string.Empty, AttrKind.Plain, '\0', UrlScan.Start, string.Empty, string.Empty, RawKind.None, string.Empty,
            false, false, false, false, string.Empty, false, false, 0, false, default, default, default);
    }

    private sealed class Walker
    {
        private readonly string _key;

        private readonly Dictionary<ValueNode, HtmlValueContext> _contexts = [];

        private readonly List<HtmlValueContextEntry> _order = [];

        private readonly Dictionary<(SectionNode Section, State Input), List<State>> _memo = [];

        private long _budget;

        private TemplateSyntaxError? _error;

        public Walker(string key, long textLength)
        {
            _key = key;
            _budget = (textLength * 32) + (1L << 20);
        }

        public bool Run(ImmutableArray<TemplateNode> nodes, [NotNullWhen(true)] out HtmlContextAnalysis? analysis, [NotNullWhen(false)] out TemplateSyntaxError? error)
        {
            analysis = null;
            if (!RunNodes(nodes, [State.Initial], out List<State>? end) || !CheckEnd(end))
            {
                error = _error!; // every failing path sets the error
                return false;
            }

            error = null;
            analysis = new HtmlContextAnalysis(_key, [.. _order]);
            return true;
        }

        private static void AddUnique(List<State> states, State state)
        {
            if (!states.Contains(state))
            {
                states.Add(state);
            }
        }

        private static void Dedupe(List<State> states)
        {
            for (int i = states.Count - 1; i > 0; i--)
            {
                if (states.IndexOf(states[i]) < i)
                {
                    states.RemoveAt(i);
                }
            }
        }

        // The state after a tag or a comment: every field of the tag is cleared and only what belongs to the document is kept.
        private static State ToData(State s)
        {
            return State.Initial with { ForeignDepth = s.ForeignDepth, ForeignStart = s.ForeignStart, InSelect = s.InSelect, SelectStart = s.SelectStart };
        }

        private static State BeginAttribute(State s)
        {
            return s with { Tok = Tok.AttributeName, Attr = string.Empty, AttrKind = AttrKind.Plain, Quote = '\0', Url = UrlScan.Start, UrlBuffer = string.Empty, CaptureType = false };
        }

        private static State CommitAttribute(State s)
        {
            if (s.EndTag)
            {
                return s with { AttrKind = AttrKind.InEndTag };
            }

            State next = s with { AttrKind = ClassifyAttribute(s.Tag, s.Attr) };
            if (s.Tag == "script" && s.Attr == "type" && !s.TypeSeen)
            {
                // A browser keeps the first of two attributes with one name, so only the first type counts.
                next = next with { TypeSeen = true, CaptureType = true, TypeValue = string.Empty };
            }

            if (s.Tag == "meta" && s.Attr == "http-equiv")
            {
                next = next with { HasHttpEquiv = true };
            }

            return next;
        }

        private bool Fail(TemplatePosition at, string message, bool isLimitExceeded = false)
        {
            _error ??= new TemplateSyntaxError(_key, at, message, isLimitExceeded);
            return false;
        }

        private bool RunNodes(ImmutableArray<TemplateNode> nodes, List<State> input, [NotNullWhen(true)] out List<State>? output)
        {
            output = null;
            List<State> states = [.. input];
            foreach (TemplateNode node in nodes)
            {
                switch (node)
                {
                    case TextNode text:
                        if (!RunText(text, states))
                        {
                            return false;
                        }

                        break;
                    case ValueNode value:
                        if (!RunValue(value, states))
                        {
                            return false;
                        }

                        break;
                    case PartialNode partial:
                        foreach (State state in states)
                        {
                            if (state != State.Initial)
                            {
                                return Fail(
                                    partial.Position,
                                    "A partial is allowed only in HTML text outside any tag, comment, raw text element (<script>, <style>, <title>, <textarea> and the like), <select>, <svg> and <math>, because it is analyzed on its own from the start of a document.");
                            }
                        }

                        break;
                    case SectionNode section:
                        var next = new List<State>();
                        foreach (State state in states)
                        {
                            if (!RunSection(section, state, out List<State>? after))
                            {
                                return false;
                            }

                            foreach (State end in after)
                            {
                                AddUnique(next, end);
                            }
                        }

                        if (next.Count > MaxStates)
                        {
                            return Fail(
                                section.Position,
                                string.Create(CultureInfo.InvariantCulture, $"The sections up to this one leave more than {MaxStates} possible HTML states; keep the tags and attributes around the sections the same on every path."));
                        }

                        states = next;
                        break;
                    default:
                        // A comment renders nothing: the text on both sides is one run of HTML.
                        break;
                }
            }

            output = states;
            return true;
        }

        private bool RunSection(SectionNode section, State input, [NotNullWhen(true)] out List<State>? output)
        {
            if (_memo.TryGetValue((section, input), out output))
            {
                return true;
            }

            List<State> result;
            if (section.SectionKind == TemplateSectionKind.Each)
            {
                // The body repeats any number of times: run it from the states it has not been run from until no new end state comes out.
                result = [input];
                List<State> frontier = [input];
                for (int pass = 1; ; pass++)
                {
                    if (!RunNodes(section.Body, frontier, out List<State>? after))
                    {
                        return false;
                    }

                    var fresh = new List<State>();
                    foreach (State end in after)
                    {
                        if (!result.Contains(end))
                        {
                            AddUnique(fresh, end);
                        }
                    }

                    if (fresh.Count == 0)
                    {
                        break;
                    }

                    result.AddRange(fresh);
                    if (pass >= MaxRepeatPasses || result.Count > MaxStates)
                    {
                        return Fail(
                            section.Position,
                            "The '{{#each}}' section ends in a different HTML state each time it repeats (inside a tag, an attribute or a comment that it opens); its body must leave the HTML where it began.");
                    }

                    frontier = fresh;
                }
            }
            else
            {
                if (!RunNodes(section.Body, [input], out List<State>? body))
                {
                    return false;
                }

                if (section.HasElse)
                {
                    if (!RunNodes(section.ElseBody, [input], out List<State>? otherwise))
                    {
                        return false;
                    }

                    result = [.. body];
                    foreach (State end in otherwise)
                    {
                        AddUnique(result, end);
                    }
                }
                else
                {
                    // The body renders or not.
                    result = [input];
                    foreach (State end in body)
                    {
                        AddUnique(result, end);
                    }
                }
            }

            _memo[(section, input)] = result;
            output = result;
            return true;
        }

        private bool RunText(TextNode node, List<State> states)
        {
            string text = node.Text;
            int offset = node.Position.Offset;
            int line = node.Position.Line;
            int column = node.Position.Column;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                var at = new TemplatePosition(offset, line, column);
                for (int j = 0; j < states.Count; j++)
                {
                    State state = states[j];
                    if (!Step(ref state, c, at))
                    {
                        return false;
                    }

                    states[j] = state;
                }

                if (states.Count > 1)
                {
                    Dedupe(states);
                }

                _budget -= states.Count;
                if (_budget < 0)
                {
                    return Fail(at, "The sections of the template make the HTML context analysis too long; simplify the HTML around them.", isLimitExceeded: true);
                }

                // The same line counting as the lexer: CR LF is one line break, as is a lone CR or a LF.
                offset++;
                if (c == '\n' || (c == '\r' && !(i + 1 < text.Length && text[i + 1] == '\n')))
                {
                    line++;
                    column = 1;
                }
                else
                {
                    column++;
                }
            }

            return true;
        }

        private bool RunValue(ValueNode value, List<State> states)
        {
            HtmlValueContext? found = null;
            for (int j = 0; j < states.Count; j++)
            {
                State state = states[j];
                if (!Classify(value, ref state, out HtmlValueContext context))
                {
                    return false;
                }

                states[j] = state;
                if (found is null)
                {
                    found = context;
                }
                else if (found.Value != context)
                {
                    return Fail(value.Position, Diverging(found.Value, context));
                }
            }

            if (states.Count > 1)
            {
                Dedupe(states);
            }

            HtmlValueContext result = found.GetValueOrDefault(); // there is always at least one state
            if (_contexts.TryGetValue(value, out HtmlValueContext known))
            {
                if (known != result)
                {
                    return Fail(value.Position, Diverging(known, result));
                }
            }
            else
            {
                _contexts.Add(value, result);
                _order.Add(new HtmlValueContextEntry(value, result));
            }

            return true;
        }

        private static string Diverging(HtmlValueContext first, HtmlValueContext second)
        {
            return "The value is in a different HTML context depending on which sections render or how often they repeat (" + first + " and " + second
                + "); keep the HTML before it the same on every path.";
        }

        private bool CheckEnd(List<State> states)
        {
            foreach (State s in states)
            {
                if (s == State.Initial)
                {
                    continue;
                }

                if (s.Tok == Tok.Data)
                {
                    return s.ForeignDepth > 0
                        ? Fail(s.ForeignStart, "The template ends inside <svg> or <math>; every template must close them, so that its end is HTML text.")
                        : Fail(s.SelectStart, "The template ends inside <select>; every template must close it, so that its end is HTML text.");
                }

                string what = s.Tok switch
                {
                    Tok.Raw or Tok.RawLessThan or Tok.RawEndTagOpen or Tok.RawEndTagName or Tok.ScriptEscapeStart or Tok.ScriptEscapeStartDash
                        => "the element " + RawName(s.RawName) + ", whose content is raw text",
                    Tok.MarkupDeclarationOpen or Tok.BogusComment or Tok.Doctype or Tok.CommentStart or Tok.CommentStartDash or Tok.Comment
                        or Tok.CommentEndDash or Tok.CommentEnd or Tok.CommentEndBang => "a comment or a declaration",
                    _ => "a tag",
                };
                return Fail(s.ConstructStart, "The template ends inside " + what + " that starts here; every template must end in HTML text.");
            }

            return true;
        }

        // ------------------------------------------------------------------ classification of a value

        private bool Classify(ValueNode value, ref State s, out HtmlValueContext context)
        {
            context = default;
            switch (s.Tok)
            {
                case Tok.Data:
                    context = new HtmlValueContext(HtmlValueContextKind.Text, null, null, '\0', UrlValuePosition.None);
                    return true;
                case Tok.Raw:
                    return ClassifyRaw(value, s, out context);
                case Tok.AttributeValueDoubleQuoted or Tok.AttributeValueSingleQuoted:
                    return ClassifyAttributeValue(value, ref s, out context);
                case Tok.TagOpen or Tok.EndTagOpen:
                    return Fail(value.Position, "A value cannot follow '<' or '</' directly: it could become the name of a tag.");
                case Tok.TagName:
                    return Fail(value.Position, "A value cannot be part of a tag name.");
                case Tok.BeforeAttributeValue or Tok.AttributeValueUnquoted:
                    return Fail(value.Position, "A value in an attribute must be inside a quoted value, for example title=\"{{path}}\"; unquoted attribute values are not allowed.");
                case Tok.BeforeAttributeName or Tok.AttributeName or Tok.AfterAttributeName or Tok.AfterAttributeValueQuoted or Tok.SelfClosingStartTag:
                    return Fail(value.Position, "A value cannot be an attribute name or stand between the attributes of a tag; put it in a quoted attribute value.");
                case Tok.RawLessThan or Tok.RawEndTagOpen or Tok.RawEndTagName or Tok.ScriptEscapeStart or Tok.ScriptEscapeStartDash:
                    return Fail(value.Position, "A value cannot follow '<' inside " + RawName(s.RawName) + ": it could end the element.");
                default:
                    return Fail(value.Position, "A value cannot stand inside an HTML comment, a DOCTYPE or another '<!' or '<?' declaration.");
            }
        }

        private bool ClassifyRaw(ValueNode value, State s, out HtmlValueContext context)
        {
            context = default;
            string element = RawName(s.RawName);
            switch (s.Raw)
            {
                case RawKind.Rcdata:
                    if (value.IsRaw)
                    {
                        return Fail(value.Position, "'{{{path}}}' writes trusted HTML and is allowed only in HTML text, not inside " + element + ", whose content is text.");
                    }

                    context = new HtmlValueContext(HtmlValueContextKind.EscapableRawText, s.RawName, null, '\0', UrlValuePosition.None);
                    return true;
                case RawKind.Script:
                    if (!s.ScriptJson)
                    {
                        return Fail(
                            value.Position,
                            "A value in a <script> is allowed only in a JSON data block, <script type=\"application/json\"> or \"application/ld+json\", through the json helper; a script that runs takes no values.");
                    }

                    if (value.IsRaw || value.Helper != TemplateHelper.Json)
                    {
                        return Fail(value.Position, "A value in a <script type=\"application/json\"> must use the json helper: {{json path}}.");
                    }

                    context = new HtmlValueContext(HtmlValueContextKind.ScriptJson, s.RawName, null, '\0', UrlValuePosition.None);
                    return true;
                default:
                    if (s.RawName != "style")
                    {
                        return Fail(value.Position, "A value is not allowed inside " + element + ", whose content is raw text that browsers read in more than one way.");
                    }

                    if (value.IsRaw || value.Helper != TemplateHelper.Css)
                    {
                        return Fail(value.Position, "A value in a <style> must use the css helper: {{css path}}.");
                    }

                    context = new HtmlValueContext(HtmlValueContextKind.StyleBody, s.RawName, null, '\0', UrlValuePosition.None);
                    return true;
            }
        }

        private bool ClassifyAttributeValue(ValueNode value, ref State s, out HtmlValueContext context)
        {
            context = default;
            if (value.IsRaw)
            {
                return Fail(value.Position, "'{{{path}}}' writes trusted HTML and is allowed only in HTML text, not in an attribute value.");
            }

            string attribute = "'" + s.Attr + "'";
            switch (s.AttrKind)
            {
                case AttrKind.InEndTag:
                    return Fail(value.Position, "A value cannot stand inside an end tag.");
                case AttrKind.EventHandler:
                    return Fail(value.Position, "A value cannot stand in the event handler attribute " + attribute + ", whose content is script.");
                case AttrKind.Denied:
                    return Fail(value.Position, DeniedMessage(s.Tag, s.Attr));
                case AttrKind.Style:
                    if (value.Helper != TemplateHelper.Css)
                    {
                        return Fail(value.Position, "A value in a style attribute must use the css helper: {{css path}}.");
                    }

                    context = new HtmlValueContext(HtmlValueContextKind.StyleAttributeValue, s.Tag, s.Attr, s.Quote, UrlValuePosition.None);
                    return true;
                case AttrKind.MetaContent:
                    // Checked again when the tag ends: the content of a <meta http-equiv> cannot take a value, whatever the order of the attributes.
                    s = s with { MetaContentValue = true };
                    context = new HtmlValueContext(HtmlValueContextKind.AttributeValue, s.Tag, s.Attr, s.Quote, UrlValuePosition.None);
                    return true;
                case AttrKind.Plain:
                    context = new HtmlValueContext(HtmlValueContextKind.AttributeValue, s.Tag, s.Attr, s.Quote, UrlValuePosition.None);
                    return true;
                default:
                    return ClassifyUrlValue(value, ref s, attribute, out context);
            }
        }

        private bool ClassifyUrlValue(ValueNode value, ref State s, string attribute, out HtmlValueContext context)
        {
            context = default;
            if (s.AttrKind == AttrKind.ResourceUrl && value.Helper != TemplateHelper.Resource)
            {
                return Fail(
                    value.Position,
                    "The attribute " + attribute + " of <" + s.Tag + "> loads code or a document into the page; a value there must use the resource helper: {{resource path}}.");
            }

            if (value.Helper is TemplateHelper.Json or TemplateHelper.Css)
            {
                return Fail(value.Position, "A value in the URL attribute " + attribute + " must be a plain value or use the url or resource helper; json and css do not write URLs.");
            }

            UrlValuePosition position;
            switch (s.Url)
            {
                case UrlScan.Start:
                    position = UrlValuePosition.Start;
                    s = s with { Url = UrlScan.AfterValue };
                    break;
                case UrlScan.Relative or UrlScan.SafeScheme:
                    position = UrlValuePosition.Part;
                    break;
                case UrlScan.AfterValue:
                    return Fail(
                        value.Position,
                        "Two values cannot follow each other in the URL attribute " + attribute + " without a '/', '?' or '#' between them: the second could complete the scheme of the first.");
                case UrlScan.Scheme:
                    return Fail(
                        value.Position,
                        "A value in the URL attribute " + attribute + " cannot follow letters that could become a scheme such as 'javascript:'; start the URL with the value, or put './', '/', '?' or '#' before it.");
                case UrlScan.DataHeader:
                    return Fail(value.Position, "A value in a 'data:' URL must come after the comma that ends its media type.");
                case UrlScan.Forbidden:
                    return Fail(value.Position, "A value in the URL attribute " + attribute + " follows a scheme or a 'data:' media type that the URL policy does not allow.");
                default:
                    return Fail(
                        value.Position,
                        "A value in the URL attribute " + attribute + " follows a character reference, a space or a control character that comes before the scheme of the URL is known.");
            }

            context = new HtmlValueContext(HtmlValueContextKind.UrlAttributeValue, s.Tag, s.Attr, s.Quote, position);
            return true;
        }

        // ------------------------------------------------------------------ the tokenizer

        private bool Step(ref State s, char c, TemplatePosition at)
        {
            while (true)
            {
                switch (s.Tok)
                {
                    case Tok.Data:
                        if (c == '<')
                        {
                            s = s with { Tok = Tok.TagOpen, ConstructStart = at };
                        }

                        return true;

                    case Tok.TagOpen:
                        if (c == '!')
                        {
                            s = s with { Tok = Tok.MarkupDeclarationOpen, Buffer = string.Empty };
                            return true;
                        }

                        if (c == '/')
                        {
                            s = s with { Tok = Tok.EndTagOpen };
                            return true;
                        }

                        if (char.IsAsciiLetter(c))
                        {
                            s = s with { Tok = Tok.TagName, Tag = new string(LowerAscii(c), 1), EndTag = false };
                            return true;
                        }

                        if (c == '?')
                        {
                            s = s with { Tok = Tok.BogusComment };
                            return true;
                        }

                        s = ToData(s);
                        continue;

                    case Tok.EndTagOpen:
                        if (char.IsAsciiLetter(c))
                        {
                            s = s with { Tok = Tok.TagName, Tag = new string(LowerAscii(c), 1), EndTag = true };
                            return true;
                        }

                        if (c == '>')
                        {
                            s = ToData(s);
                            return true;
                        }

                        s = s with { Tok = Tok.BogusComment };
                        continue;

                    case Tok.TagName:
                        if (IsWhiteSpace(c))
                        {
                            s = s with { Tok = Tok.BeforeAttributeName };
                            return true;
                        }

                        if (c == '/')
                        {
                            s = s with { Tok = Tok.SelfClosingStartTag };
                            return true;
                        }

                        if (c == '>')
                        {
                            return EmitTag(ref s, at, selfClosing: false);
                        }

                        s = s with { Tag = AppendName(s.Tag, c) };
                        return true;

                    case Tok.BeforeAttributeName:
                        if (IsWhiteSpace(c))
                        {
                            return true;
                        }

                        if (c is '/' or '>')
                        {
                            s = s with { Tok = Tok.AfterAttributeName };
                            continue;
                        }

                        s = BeginAttribute(s);
                        if (c == '=')
                        {
                            // An attribute name may start with '='.
                            s = s with { Attr = "=" };
                            return true;
                        }

                        continue;

                    case Tok.AttributeName:
                        if (IsWhiteSpace(c) || c is '/' or '>')
                        {
                            s = CommitAttribute(s) with { Tok = Tok.AfterAttributeName };
                            continue;
                        }

                        if (c == '=')
                        {
                            s = CommitAttribute(s) with { Tok = Tok.BeforeAttributeValue };
                            return true;
                        }

                        s = s with { Attr = AppendName(s.Attr, c) };
                        return true;

                    case Tok.AfterAttributeName:
                        if (IsWhiteSpace(c))
                        {
                            return true;
                        }

                        if (c == '/')
                        {
                            s = s with { Tok = Tok.SelfClosingStartTag };
                            return true;
                        }

                        if (c == '=')
                        {
                            s = s with { Tok = Tok.BeforeAttributeValue };
                            return true;
                        }

                        if (c == '>')
                        {
                            return EmitTag(ref s, at, selfClosing: false);
                        }

                        s = BeginAttribute(s);
                        continue;

                    case Tok.BeforeAttributeValue:
                        if (IsWhiteSpace(c))
                        {
                            return true;
                        }

                        if (c is '"' or '\'')
                        {
                            s = s with
                            {
                                Tok = c == '"' ? Tok.AttributeValueDoubleQuoted : Tok.AttributeValueSingleQuoted,
                                Quote = c,
                                Url = UrlScan.Start,
                                UrlBuffer = string.Empty,
                            };
                            return true;
                        }

                        if (c == '>')
                        {
                            return EmitTag(ref s, at, selfClosing: false);
                        }

                        s = s with { Tok = Tok.AttributeValueUnquoted };
                        continue;

                    case Tok.AttributeValueDoubleQuoted or Tok.AttributeValueSingleQuoted:
                        if (c == s.Quote)
                        {
                            s = s with { Tok = Tok.AfterAttributeValueQuoted };
                            return true;
                        }

                        return AddValueCharacter(ref s, c, at);

                    case Tok.AttributeValueUnquoted:
                        if (IsWhiteSpace(c))
                        {
                            s = s with { Tok = Tok.BeforeAttributeName };
                            return true;
                        }

                        if (c == '>')
                        {
                            return EmitTag(ref s, at, selfClosing: false);
                        }

                        if (s.CaptureType)
                        {
                            s = s with { TypeValue = AppendCapped(s.TypeValue, c, MaxTypeLength) };
                        }

                        return true;

                    case Tok.AfterAttributeValueQuoted:
                        if (IsWhiteSpace(c))
                        {
                            s = s with { Tok = Tok.BeforeAttributeName };
                            return true;
                        }

                        if (c == '/')
                        {
                            s = s with { Tok = Tok.SelfClosingStartTag };
                            return true;
                        }

                        if (c == '>')
                        {
                            return EmitTag(ref s, at, selfClosing: false);
                        }

                        s = s with { Tok = Tok.BeforeAttributeName };
                        continue;

                    case Tok.SelfClosingStartTag:
                        if (c == '>')
                        {
                            return EmitTag(ref s, at, selfClosing: true);
                        }

                        s = s with { Tok = Tok.BeforeAttributeName };
                        continue;

                    case Tok.MarkupDeclarationOpen:
                        {
                            string buffer = s.Buffer + c;
                            if (buffer == "--")
                            {
                                s = s with { Tok = Tok.CommentStart, Buffer = string.Empty };
                                return true;
                            }

                            if (buffer == "[CDATA[")
                            {
                                return Fail(
                                    s.ConstructStart,
                                    "CDATA sections ('<![CDATA[') are read as text inside <svg> and <math> and as a comment elsewhere; they are not allowed in templates.");
                            }

                            if (EqualsAsciiIgnoreCase(buffer, "doctype"))
                            {
                                s = s with { Tok = Tok.Doctype, Buffer = string.Empty };
                                return true;
                            }

                            if ("--".StartsWith(buffer, StringComparison.Ordinal) || "[CDATA[".StartsWith(buffer, StringComparison.Ordinal) || StartsWithAsciiIgnoreCase("doctype", buffer))
                            {
                                s = s with { Buffer = buffer };
                                return true;
                            }

                            // None of the declarations: a bogus comment, which ends at the first '>' (the characters before this one were none).
                            s = s with { Tok = Tok.BogusComment, Buffer = string.Empty };
                            continue;
                        }

                    case Tok.BogusComment or Tok.Doctype:
                        if (c == '>')
                        {
                            s = ToData(s);
                        }

                        return true;

                    case Tok.CommentStart:
                        if (c == '-')
                        {
                            s = s with { Tok = Tok.CommentStartDash };
                            return true;
                        }

                        if (c == '>')
                        {
                            s = ToData(s);
                            return true;
                        }

                        s = s with { Tok = Tok.Comment };
                        continue;

                    case Tok.CommentStartDash:
                        if (c == '-')
                        {
                            s = s with { Tok = Tok.CommentEnd };
                            return true;
                        }

                        if (c == '>')
                        {
                            s = ToData(s);
                            return true;
                        }

                        s = s with { Tok = Tok.Comment };
                        continue;

                    case Tok.Comment:
                        // The comment less-than sign states only report nested comments; they end a comment exactly where "-->" does.
                        if (c == '-')
                        {
                            s = s with { Tok = Tok.CommentEndDash };
                        }

                        return true;

                    case Tok.CommentEndDash:
                        if (c == '-')
                        {
                            s = s with { Tok = Tok.CommentEnd };
                            return true;
                        }

                        s = s with { Tok = Tok.Comment };
                        continue;

                    case Tok.CommentEnd:
                        if (c == '>')
                        {
                            s = ToData(s);
                            return true;
                        }

                        if (c == '!')
                        {
                            s = s with { Tok = Tok.CommentEndBang };
                            return true;
                        }

                        if (c == '-')
                        {
                            return true;
                        }

                        s = s with { Tok = Tok.Comment };
                        continue;

                    case Tok.CommentEndBang:
                        if (c == '-')
                        {
                            s = s with { Tok = Tok.CommentEndDash };
                            return true;
                        }

                        if (c == '>')
                        {
                            s = ToData(s);
                            return true;
                        }

                        s = s with { Tok = Tok.Comment };
                        continue;

                    case Tok.Raw:
                        if (c == '<')
                        {
                            s = s with { Tok = Tok.RawLessThan };
                        }

                        return true;

                    case Tok.RawLessThan:
                        if (c == '/')
                        {
                            s = s with { Tok = Tok.RawEndTagOpen, Buffer = string.Empty };
                            return true;
                        }

                        if (s.StrictRaw)
                        {
                            return Fail(at, StrictMessage(s));
                        }

                        if (s.Raw == RawKind.Script && c == '!')
                        {
                            s = s with { Tok = Tok.ScriptEscapeStart };
                            return true;
                        }

                        s = s with { Tok = Tok.Raw };
                        continue;

                    case Tok.ScriptEscapeStart:
                        if (c == '-')
                        {
                            s = s with { Tok = Tok.ScriptEscapeStartDash };
                            return true;
                        }

                        s = s with { Tok = Tok.Raw };
                        continue;

                    case Tok.ScriptEscapeStartDash:
                        if (c == '-')
                        {
                            return Fail(at, "'<!--' inside a <script> changes where browsers end the script; it is not allowed in templates.");
                        }

                        s = s with { Tok = Tok.Raw };
                        continue;

                    case Tok.RawEndTagOpen:
                        if (char.IsAsciiLetter(c))
                        {
                            s = s with { Tok = Tok.RawEndTagName, Buffer = new string(LowerAscii(c), 1) };
                            return true;
                        }

                        if (s.StrictRaw)
                        {
                            return Fail(at, StrictMessage(s));
                        }

                        s = s with { Tok = Tok.Raw };
                        continue;

                    case Tok.RawEndTagName:
                        if (IsWhiteSpace(c) || c is '/' or '>')
                        {
                            if (s.Buffer == s.RawName)
                            {
                                // The end tag of the element: the rest of it is read as any end tag, whose attributes take no values.
                                s = ToData(s) with { Tok = Tok.TagName, Tag = s.RawName, EndTag = true, ConstructStart = at };
                                continue;
                            }

                            if (s.StrictRaw)
                            {
                                return Fail(at, StrictMessage(s));
                            }

                            s = s with { Tok = Tok.Raw };
                            continue;
                        }

                        if (char.IsAsciiLetter(c))
                        {
                            // A name longer than the element's can no longer match, so it stops growing.
                            if (s.Buffer.Length <= s.RawName.Length)
                            {
                                s = s with { Buffer = s.Buffer + LowerAscii(c) };
                            }

                            return true;
                        }

                        if (s.StrictRaw)
                        {
                            return Fail(at, StrictMessage(s));
                        }

                        s = s with { Tok = Tok.Raw };
                        continue;

                    default:
                        return true;
                }
            }
        }

        private static string StrictMessage(State s)
        {
            return "Markup inside " + RawName(s.RawName)
                + " within <svg> or <math> is read differently depending on whether the element is foreign or HTML; there it may hold only text up to its end tag.";
        }

        private bool AddValueCharacter(ref State s, char c, TemplatePosition at)
        {
            if (s.CaptureType)
            {
                s = s with { TypeValue = AppendCapped(s.TypeValue, c, MaxTypeLength) };
            }

            return s.AttrKind is AttrKind.Url or AttrKind.Srcset or AttrKind.ResourceUrl ? ScanUrl(ref s, c, at) : true;
        }

        // Follows the static characters of a URL attribute value far enough to know whether a value can still change the scheme
        // (the scheme start and scheme states of the WHATWG URL parser, which skip leading white space and controls and drop tab and newlines).
        private bool ScanUrl(ref State s, char c, TemplatePosition at)
        {
            bool srcset = s.AttrKind == AttrKind.Srcset;
            if (srcset && c == ',' && s.Url is UrlScan.Relative or UrlScan.SafeScheme or UrlScan.AfterValue)
            {
                // A comma can start the next candidate of a srcset; a value after it is read as the start of a URL again, which is the stricter reading.
                s = s with { Url = UrlScan.Start, UrlBuffer = string.Empty };
                return true;
            }

            switch (s.Url)
            {
                case UrlScan.Start:
                    if (c <= ' ')
                    {
                        return true;
                    }

                    s = char.IsAsciiLetter(c) ? s with { Url = UrlScan.Scheme, UrlBuffer = new string(LowerAscii(c), 1) }
                        : c == '&' ? s with { Url = UrlScan.Ambiguous }
                        : s with { Url = UrlScan.Relative };
                    return true;

                case UrlScan.Scheme:
                    if (c is '\t' or '\n' or '\r')
                    {
                        return true;
                    }

                    if (char.IsAsciiLetterOrDigit(c) || c is '+' or '-' or '.')
                    {
                        s = s with { UrlBuffer = AppendCapped(s.UrlBuffer, LowerAscii(c), MaxSchemeLength) };
                        return true;
                    }

                    if (c == ':')
                    {
                        s = s.UrlBuffer switch
                        {
                            "http" or "https" or "mailto" or "tel" or "ftp" => s with { Url = UrlScan.SafeScheme, UrlBuffer = string.Empty },
                            "data" => s with { Url = UrlScan.DataHeader, UrlBuffer = string.Empty },
                            _ => s with { Url = UrlScan.Forbidden, UrlBuffer = string.Empty },
                        };
                        return true;
                    }

                    s = c == '&' || c <= ' ' ? s with { Url = UrlScan.Ambiguous, UrlBuffer = string.Empty } : s with { Url = UrlScan.Relative, UrlBuffer = string.Empty };
                    return true;

                case UrlScan.AfterValue:
                    if (c is '\t' or '\n' or '\r')
                    {
                        return true;
                    }

                    if (c <= ' ')
                    {
                        // A srcset URL ends at white space. Elsewhere white space after the value is passed over: older browsers ignored it inside a scheme.
                        if (srcset && IsWhiteSpace(c))
                        {
                            s = s with { Url = UrlScan.Relative };
                        }

                        return true;
                    }

                    if (char.IsAsciiLetterOrDigit(c) || c is '+' or '-' or '.' or ':' or '&')
                    {
                        return Fail(
                            at,
                            "A value at the start of the URL attribute '" + s.Attr
                            + "' cannot be followed by a letter, digit, '+', '-', '.', ':' or '&': together they could form a scheme such as 'javascript:'.");
                    }

                    s = s with { Url = UrlScan.Relative };
                    return true;

                case UrlScan.DataHeader:
                    if (c == ',')
                    {
                        UrlCheck check = UrlPolicy.Check("data:" + s.UrlBuffer + ",", UrlPolicy.UseOfAttribute(s.Attr));
                        s = s with { Url = check.IsAllowed ? UrlScan.SafeScheme : UrlScan.Forbidden, UrlBuffer = string.Empty };
                        return true;
                    }

                    s = c == '&' || s.UrlBuffer.Length >= MaxDataHeaderLength
                        ? s with { Url = UrlScan.Ambiguous, UrlBuffer = string.Empty }
                        : s with { UrlBuffer = s.UrlBuffer + c };
                    return true;

                default:
                    return true;
            }
        }

        private bool EmitTag(ref State s, TemplatePosition at, bool selfClosing)
        {
            string name = s.Tag;
            int depth = s.ForeignDepth;
            TemplatePosition foreignStart = s.ForeignStart;
            bool inSelect = s.InSelect;
            TemplatePosition selectStart = s.SelectStart;
            if (s.EndTag)
            {
                if (name is "svg" or "math" && depth > 0)
                {
                    depth--;
                    if (depth == 0)
                    {
                        foreignStart = default;
                    }
                }

                if (name == "select")
                {
                    inSelect = false;
                    selectStart = default;
                }

                s = ToData(s) with { ForeignDepth = depth, ForeignStart = foreignStart, InSelect = inSelect, SelectStart = selectStart };
                return true;
            }

            if (name == "meta" && s.HasHttpEquiv && s.MetaContentValue)
            {
                return Fail(at, "A value cannot stand in the content of a <meta http-equiv>, which can redirect the page or change how it is secured.");
            }

            if (name is "plaintext" or "frameset")
            {
                return Fail(s.ConstructStart, "<" + name + "> changes how browsers parse the rest of the page; it is not allowed in templates.");
            }

            RawKind raw = RawKindOf(name);
            if (raw != RawKind.None)
            {
                if (inSelect && name != "script")
                {
                    return Fail(s.ConstructStart, "<" + name + "> inside <select> is parsed differently by different browsers; move it out of the <select>.");
                }

                bool json = name == "script" && s.TypeSeen && IsJsonType(s.TypeValue);
                s = ToData(s) with { Tok = Tok.Raw, Raw = raw, RawName = name, StrictRaw = depth > 0, ScriptJson = json, ConstructStart = s.ConstructStart };
                return true;
            }

            if (name is "svg" or "math" && !selfClosing)
            {
                if (depth == 0)
                {
                    foreignStart = s.ConstructStart;
                }

                depth++;
            }

            if (name == "select" && !inSelect)
            {
                inSelect = true;
                selectStart = s.ConstructStart;
            }

            s = ToData(s) with { ForeignDepth = depth, ForeignStart = foreignStart, InSelect = inSelect, SelectStart = selectStart };
            return true;
        }
    }
}

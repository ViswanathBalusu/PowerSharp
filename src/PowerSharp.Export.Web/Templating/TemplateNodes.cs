// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Text;

namespace PowerSharp.Export.Web.Templating;

/// <summary>A place in a template: the zero-based UTF-16 offset and the one-based line and column of that character.</summary>
/// <param name="Offset">The zero-based offset in the template text, in UTF-16 code units.</param>
/// <param name="Line">The one-based line. A line ends with LF, CR LF or a lone CR.</param>
/// <param name="Column">The one-based column, counted in UTF-16 code units from the start of the line.</param>
internal readonly record struct TemplatePosition(int Offset, int Line, int Column);

/// <summary>What a path of the template language starts from (spec 30 section 6.9).</summary>
internal enum TemplatePathRoot
{
    /// <summary>The current value: <c>this</c>, or a name path such as <c>deck.title</c>.</summary>
    Current = 0,

    /// <summary>The value outside the innermost section: <c>../name</c> (the grammar allows one step).</summary>
    Parent = 1,

    /// <summary><c>@index</c>, the zero-based position in the enclosing <c>#each</c>.</summary>
    Index = 2,

    /// <summary><c>@first</c>, whether the item is the first of the enclosing <c>#each</c>.</summary>
    First = 3,

    /// <summary><c>@last</c>, whether the item is the last of the enclosing <c>#each</c>.</summary>
    Last = 4,

    /// <summary><c>@global.name</c>, a value of the global storage (FR-WEB-209).</summary>
    Global = 5,

    /// <summary><c>@local.name</c>, a value of the local storage (FR-WEB-209).</summary>
    Local = 6,
}

/// <summary>The helpers that a value tag can apply (<c>{{json path}}</c> and the others).</summary>
internal enum TemplateHelper
{
    /// <summary>No helper: the value is escaped by its context.</summary>
    None = 0,

    /// <summary><c>json</c>: the value as JSON (the only helper allowed in a <c>&lt;script&gt;</c> body).</summary>
    Json = 1,

    /// <summary><c>url</c>: the value as a URL.</summary>
    Url = 2,

    /// <summary><c>css</c>: the value as CSS (the only helper allowed in a <c>&lt;style&gt;</c> body and in <c>style</c> attributes).</summary>
    Css = 3,

    /// <summary><c>resource</c>: the relative URL of the file bound to a model object.</summary>
    Resource = 4,
}

/// <summary>The sections of the language.</summary>
internal enum TemplateSectionKind
{
    /// <summary><c>{{#each path}}</c>: iterates an array.</summary>
    Each = 0,

    /// <summary><c>{{#if path}}</c>: renders when the value is truthy; may have an <c>{{else}}</c> part.</summary>
    If = 1,

    /// <summary><c>{{#with path}}</c>: makes the value the current value.</summary>
    With = 2,

    /// <summary><c>{{^path}}</c>: renders when the value is falsy or empty; closed by <c>{{/if}}</c>.</summary>
    Inverted = 3,
}

/// <summary>The kinds of node of a parsed template.</summary>
internal enum TemplateNodeKind
{
    /// <summary>Literal text.</summary>
    Text = 0,

    /// <summary>A comment, <c>{{! ... }}</c>.</summary>
    Comment = 1,

    /// <summary>A value tag: <c>{{path}}</c>, <c>{{{path}}}</c> or a helper call.</summary>
    Value = 2,

    /// <summary>A section with a body.</summary>
    Section = 3,

    /// <summary>A partial, <c>{{&gt; name}}</c>.</summary>
    Partial = 4,
}

/// <summary>
/// A path of the template language (spec 30 section 6.9): a root and the names below it. A path is immutable. The text <c>this</c> is the current
/// value, so <c>this</c> and <c>this.title</c> have the root <see cref="TemplatePathRoot.Current"/> with no and one segment, as does <c>title</c>
/// for the second.
/// </summary>
internal sealed class TemplatePath
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="root">What the path starts from.</param>
    /// <param name="segments">The names below the root; one for <see cref="TemplatePathRoot.Global"/> and <see cref="TemplatePathRoot.Local"/>, none for the other special roots.</param>
    /// <param name="position">Where the path starts.</param>
    public TemplatePath(TemplatePathRoot root, ImmutableArray<string> segments, TemplatePosition position)
    {
        Root = root;
        Segments = segments.IsDefault ? [] : segments;
        Position = position;
    }

    /// <summary>Gets what the path starts from.</summary>
    public TemplatePathRoot Root { get; }

    /// <summary>Gets the names below the root.</summary>
    public ImmutableArray<string> Segments { get; }

    /// <summary>Gets where the path starts in the template.</summary>
    public TemplatePosition Position { get; }

    /// <summary>Writes the path in its canonical form, which parses back to an equal path.</summary>
    /// <returns>The path text, for example <c>../items.count</c> or <c>@global.options</c>.</returns>
    public override string ToString()
    {
        string joined = string.Join('.', Segments);

        // A leading "this" is dropped when parsing, and a lone "else" would read as the else tag, so both get an explicit "this." in front.
        bool needsThis = Segments.Length > 0 && (string.Equals(Segments[0], "this", StringComparison.Ordinal) || (Segments.Length == 1 && string.Equals(Segments[0], "else", StringComparison.Ordinal)));
        string current = joined.Length == 0 ? "this" : needsThis ? "this." + joined : joined;
        return Root switch
        {
            TemplatePathRoot.Current => current,
            TemplatePathRoot.Parent => "../" + current,
            TemplatePathRoot.Index => "@index",
            TemplatePathRoot.First => "@first",
            TemplatePathRoot.Last => "@last",
            TemplatePathRoot.Global => "@global." + joined,
            _ => "@local." + joined,
        };
    }
}

/// <summary>A node of a parsed template. Nodes are immutable and form a tree.</summary>
internal abstract class TemplateNode
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="kind">The kind of node.</param>
    /// <param name="position">Where the node starts: the first character of the text, or of the opening <c>{{</c> of a tag.</param>
    protected TemplateNode(TemplateNodeKind kind, TemplatePosition position)
    {
        Kind = kind;
        Position = position;
    }

    /// <summary>Gets the kind of node.</summary>
    public TemplateNodeKind Kind { get; }

    /// <summary>Gets where the node starts in the template.</summary>
    public TemplatePosition Position { get; }
}

/// <summary>Literal text between tags.</summary>
internal sealed class TextNode : TemplateNode
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="text">The text; never empty.</param>
    /// <param name="position">Where the text starts.</param>
    public TextNode(string text, TemplatePosition position)
        : base(TemplateNodeKind.Text, position)
    {
        Text = text;
    }

    /// <summary>Gets the text, exactly as written (white space included).</summary>
    public string Text { get; }
}

/// <summary>A comment, <c>{{! text }}</c>. It renders nothing; it is kept so that the text around it is not taken to be one run.</summary>
internal sealed class CommentNode : TemplateNode
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="text">The comment text after the <c>!</c>, up to the first <c>}}</c>.</param>
    /// <param name="position">Where the tag starts.</param>
    public CommentNode(string text, TemplatePosition position)
        : base(TemplateNodeKind.Comment, position)
    {
        Text = text;
    }

    /// <summary>Gets the comment text.</summary>
    public string Text { get; }
}

/// <summary>A value tag: <c>{{path}}</c> (escaped by context), <c>{{{path}}}</c> (trusted HTML only) or <c>{{helper path}}</c>.</summary>
internal sealed class ValueNode : TemplateNode
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="path">The path of the value.</param>
    /// <param name="helper">The helper, or <see cref="TemplateHelper.None"/>.</param>
    /// <param name="isRaw"><see langword="true"/> for <c>{{{path}}}</c>.</param>
    /// <param name="position">Where the tag starts.</param>
    public ValueNode(TemplatePath path, TemplateHelper helper, bool isRaw, TemplatePosition position)
        : base(TemplateNodeKind.Value, position)
    {
        Path = path;
        Helper = helper;
        IsRaw = isRaw;
    }

    /// <summary>Gets the path of the value.</summary>
    public TemplatePath Path { get; }

    /// <summary>Gets the helper that is applied to the value.</summary>
    public TemplateHelper Helper { get; }

    /// <summary>Gets a value indicating whether the tag is <c>{{{path}}}</c>, which accepts only trusted HTML (<c>PS3014</c> otherwise).</summary>
    public bool IsRaw { get; }
}

/// <summary>A section: <c>{{#each}}</c>, <c>{{#if}}</c>, <c>{{#with}}</c> or <c>{{^path}}</c>, its body and, for <c>#if</c>, the <c>{{else}}</c> part.</summary>
internal sealed class SectionNode : TemplateNode
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="sectionKind">The kind of section.</param>
    /// <param name="path">The path that the section tests, iterates or enters.</param>
    /// <param name="body">The nodes up to the <c>{{else}}</c> or the close tag.</param>
    /// <param name="elseBody">The nodes after <c>{{else}}</c>; <see langword="default"/> when there is no <c>{{else}}</c>.</param>
    /// <param name="position">Where the open tag starts.</param>
    /// <param name="closePosition">Where the close tag starts.</param>
    public SectionNode(
        TemplateSectionKind sectionKind,
        TemplatePath path,
        ImmutableArray<TemplateNode> body,
        ImmutableArray<TemplateNode> elseBody,
        TemplatePosition position,
        TemplatePosition closePosition)
        : base(TemplateNodeKind.Section, position)
    {
        SectionKind = sectionKind;
        Path = path;
        Body = body.IsDefault ? [] : body;
        ElseBody = elseBody;
        ClosePosition = closePosition;
    }

    /// <summary>Gets the kind of section.</summary>
    public TemplateSectionKind SectionKind { get; }

    /// <summary>Gets the path that the section tests, iterates or enters.</summary>
    public TemplatePath Path { get; }

    /// <summary>Gets the nodes of the section up to <c>{{else}}</c> or the close tag.</summary>
    public ImmutableArray<TemplateNode> Body { get; }

    /// <summary>Gets a value indicating whether the section has an <c>{{else}}</c> part (<c>#if</c> only).</summary>
    public bool HasElse => !ElseBody.IsDefault;

    /// <summary>Gets the nodes after <c>{{else}}</c>; <see langword="default"/> when <see cref="HasElse"/> is <see langword="false"/>.</summary>
    public ImmutableArray<TemplateNode> ElseBody { get; }

    /// <summary>Gets where the close tag starts.</summary>
    public TemplatePosition ClosePosition { get; }
}

/// <summary>A partial, <c>{{&gt; name}}</c>: the named template, rendered with the current value.</summary>
internal sealed class PartialNode : TemplateNode
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="name">The name of the partial.</param>
    /// <param name="position">Where the tag starts.</param>
    public PartialNode(string name, TemplatePosition position)
        : base(TemplateNodeKind.Partial, position)
    {
        Name = name;
    }

    /// <summary>Gets the name of the partial.</summary>
    public string Name { get; }
}

/// <summary>A parsed template: the key it was compiled under and its nodes. Immutable.</summary>
internal sealed class ParsedTemplate
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="key">The template key.</param>
    /// <param name="nodes">The nodes.</param>
    public ParsedTemplate(string key, ImmutableArray<TemplateNode> nodes)
    {
        Key = key;
        Nodes = nodes.IsDefault ? [] : nodes;
    }

    /// <summary>Gets the template key, as passed to the parser.</summary>
    public string Key { get; }

    /// <summary>Gets the top-level nodes.</summary>
    public ImmutableArray<TemplateNode> Nodes { get; }

    /// <summary>
    /// Writes the tree in a canonical template text: single spaces in the tags, and every construct in its shortest form. Parsing the result
    /// gives the same tree (apart from positions), which makes it a complete description of the tree for tests and for the determinism check of the fuzzer.
    /// </summary>
    /// <returns>The canonical text.</returns>
    public string ToCanonicalString()
    {
        var sb = new StringBuilder();
        WriteNodes(sb, Nodes);
        return sb.ToString();
    }

    // Sections nest at most TemplateParseLimits.AbsoluteMaxNestingDepth (256) deep, because the parser is the only code that builds a tree.
    private static void WriteNodes(StringBuilder sb, ImmutableArray<TemplateNode> nodes)
    {
        foreach (TemplateNode node in nodes)
        {
            switch (node)
            {
                case TextNode text:
                    sb.Append(text.Text);
                    break;
                case CommentNode comment:
                    sb.Append("{{!").Append(comment.Text).Append("}}");
                    break;
                case ValueNode value when value.IsRaw:
                    sb.Append("{{{").Append(value.Path.ToString()).Append("}}}");
                    break;
                case ValueNode value:
                    sb.Append("{{");
                    if (value.Helper != TemplateHelper.None)
                    {
                        sb.Append(HelperName(value.Helper)).Append(' ');
                    }

                    sb.Append(value.Path.ToString()).Append("}}");
                    break;
                case PartialNode partial:
                    sb.Append("{{> ").Append(partial.Name).Append("}}");
                    break;
                case SectionNode section:
                    WriteSection(sb, section);
                    break;
                default:
                    break;
            }
        }
    }

    private static void WriteSection(StringBuilder sb, SectionNode section)
    {
        switch (section.SectionKind)
        {
            case TemplateSectionKind.Each:
                sb.Append("{{#each ").Append(section.Path.ToString()).Append("}}");
                break;
            case TemplateSectionKind.If:
                sb.Append("{{#if ").Append(section.Path.ToString()).Append("}}");
                break;
            case TemplateSectionKind.With:
                sb.Append("{{#with ").Append(section.Path.ToString()).Append("}}");
                break;
            default:
                sb.Append("{{^").Append(section.Path.ToString()).Append("}}");
                break;
        }

        WriteNodes(sb, section.Body);
        if (section.HasElse)
        {
            sb.Append("{{else}}");
            WriteNodes(sb, section.ElseBody);
        }

        sb.Append(section.SectionKind switch
        {
            TemplateSectionKind.Each => "{{/each}}",
            TemplateSectionKind.With => "{{/with}}",
            _ => "{{/if}}",
        });
    }

    private static string HelperName(TemplateHelper helper)
    {
        return helper switch
        {
            TemplateHelper.Json => "json",
            TemplateHelper.Url => "url",
            TemplateHelper.Css => "css",
            _ => "resource",
        };
    }
}

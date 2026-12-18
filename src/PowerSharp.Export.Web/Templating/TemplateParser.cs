// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

namespace PowerSharp.Export.Web.Templating;

/// <summary>
/// The parser of the template language (FR-WEB-201, FR-WEB-203, spec 30 section 6.9): it turns a template text into an immutable tree of
/// <see cref="TemplateNode"/>s, or reports the first problem with the template key, line, column and message (<c>PS3015</c>, or <c>PS3016</c>
/// for a template over the size or nesting limit). It never throws for any text: a malformed template is a result, not an exception.
/// </summary>
/// <remarks>
/// <para>
/// The parse is a loop over the tokens of <see cref="TemplateLexer"/> with an explicit stack of open sections, so no template, however
/// deeply nested or long, can overflow the call stack; the nesting is capped by <see cref="TemplateParseLimits.MaxNestingDepth"/> (64 by default) so
/// that code which walks the tree can recurse safely. The time and the memory are linear in the length of the text, which is capped by
/// <see cref="TemplateParseLimits.MaxTemplateBytes"/> (1 MiB, FR-WEB-206).
/// </para>
/// <para>
/// Structure rules beyond the token grammar: every <c>#each</c>, <c>#if</c>, <c>#with</c> and <c>^</c> section has a close tag of its own kind
/// (a <c>^</c> section is closed by <c>{{/if}}</c>); <c>{{else}}</c> is allowed once, directly inside <c>#if</c>; a close tag or <c>{{else}}</c>
/// with no open section is an error.
/// </para>
/// </remarks>
internal static class TemplateParser
{
    /// <summary>Parses a template with the default limits.</summary>
    /// <param name="key">The template key, which the error carries.</param>
    /// <param name="text">The template text.</param>
    /// <param name="template">The tree, when the result is <see langword="true"/>.</param>
    /// <param name="error">The error, when the result is <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the template is well formed and within the limits.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> or <paramref name="text"/> is <see langword="null"/>.</exception>
    public static bool TryParse(string key, string text, [NotNullWhen(true)] out ParsedTemplate? template, [NotNullWhen(false)] out TemplateSyntaxError? error)
    {
        return TryParse(key, text, TemplateParseLimits.Default, out template, out error);
    }

    /// <summary>Parses a template.</summary>
    /// <param name="key">The template key, which the error carries.</param>
    /// <param name="text">The template text.</param>
    /// <param name="limits">The limits of the parse.</param>
    /// <param name="template">The tree, when the result is <see langword="true"/>.</param>
    /// <param name="error">The error, when the result is <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the template is well formed and within the limits.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> or <paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A limit is out of range (<see cref="TemplateParseLimits.Validate"/>).</exception>
    public static bool TryParse(string key, string text, TemplateParseLimits limits, [NotNullWhen(true)] out ParsedTemplate? template, [NotNullWhen(false)] out TemplateSyntaxError? error)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(text);
        limits.Validate();
        template = null;

        if (ExceedsByteLimit(text, limits.MaxTemplateBytes, out long size))
        {
            string measured = size < 0 ? "more than " + limits.MaxTemplateBytes.ToString(CultureInfo.InvariantCulture) : size.ToString(CultureInfo.InvariantCulture);
            error = new TemplateSyntaxError(
                key,
                new TemplatePosition(0, 1, 1),
                string.Create(CultureInfo.InvariantCulture, $"The template is {measured} bytes of UTF-8; the limit is {limits.MaxTemplateBytes} bytes."),
                isLimitExceeded: true);
            return false;
        }

        var lexer = new TemplateLexer(key, text);
        var open = new List<OpenSection>();
        var current = new List<TemplateNode>();

        while (true)
        {
            TemplateLexStatus status = lexer.Next(out TemplateToken token, out TemplateSyntaxError? lexError);
            if (status == TemplateLexStatus.Error)
            {
                error = lexError!; // the lexer always gives an error with the status Error
                return false;
            }

            if (status == TemplateLexStatus.End)
            {
                break;
            }

            switch (token.Kind)
            {
                case TemplateTokenKind.Text:
                    current.Add(new TextNode(token.Text, token.Position));
                    break;
                case TemplateTokenKind.Comment:
                    current.Add(new CommentNode(token.Text, token.Position));
                    break;
                case TemplateTokenKind.Value:
                    current.Add(new ValueNode(token.Path!, token.Helper, isRaw: false, token.Position));
                    break;
                case TemplateTokenKind.RawValue:
                    current.Add(new ValueNode(token.Path!, TemplateHelper.None, isRaw: true, token.Position));
                    break;
                case TemplateTokenKind.Partial:
                    current.Add(new PartialNode(token.Text, token.Position));
                    break;
                case TemplateTokenKind.SectionOpen:
                    if (open.Count >= limits.MaxNestingDepth)
                    {
                        error = new TemplateSyntaxError(
                            key,
                            token.Position,
                            string.Create(CultureInfo.InvariantCulture, $"Sections are nested deeper than the limit of {limits.MaxNestingDepth} levels."),
                            isLimitExceeded: true);
                        return false;
                    }

                    open.Add(new OpenSection(token.SectionKind, token.Path!, token.Position, current));
                    current = [];
                    break;
                case TemplateTokenKind.Else:
                    if (!TryStartElse(key, token.Position, open, ref current, out error))
                    {
                        return false;
                    }

                    break;
                default:
                    if (!TryCloseSection(key, token, open, ref current, out error))
                    {
                        return false;
                    }

                    break;
            }
        }

        if (open.Count > 0)
        {
            OpenSection unclosed = open[^1];
            error = new TemplateSyntaxError(
                key,
                unclosed.Position,
                "The section is never closed: expected " + CloseTagText(unclosed.Kind) + " before the end of the template.");
            return false;
        }

        template = new ParsedTemplate(key, current.ToImmutableArray());
        error = null;
        return true;
    }

    private static bool TryStartElse(string key, TemplatePosition position, List<OpenSection> open, ref List<TemplateNode> current, [NotNullWhen(false)] out TemplateSyntaxError? error)
    {
        if (open.Count == 0)
        {
            error = new TemplateSyntaxError(key, position, "'{{else}}' is outside any section; it belongs inside '{{#if}}'.");
            return false;
        }

        OpenSection section = open[^1];
        if (section.Kind != TemplateSectionKind.If)
        {
            error = new TemplateSyntaxError(key, position, "'{{else}}' is allowed only directly inside '{{#if}}', not inside " + OpenTagText(section.Kind) + ".");
            return false;
        }

        if (section.Body is not null)
        {
            error = new TemplateSyntaxError(key, position, "A '{{#if}}' section has at most one '{{else}}'.");
            return false;
        }

        // The nodes so far are the body of the section; the nodes after the else are collected in a new list.
        open[^1] = section with { Body = current };
        current = [];
        error = null;
        return true;
    }

    private static bool TryCloseSection(string key, TemplateToken token, List<OpenSection> open, ref List<TemplateNode> current, [NotNullWhen(false)] out TemplateSyntaxError? error)
    {
        TemplateSectionKind closes = token.SectionKind;
        if (open.Count == 0)
        {
            error = new TemplateSyntaxError(key, token.Position, CloseTagText(closes) + " has no open section to close.");
            return false;
        }

        OpenSection section = open[^1];
        TemplateSectionKind expected = section.Kind == TemplateSectionKind.Inverted ? TemplateSectionKind.If : section.Kind;
        if (closes != expected)
        {
            error = new TemplateSyntaxError(
                key,
                token.Position,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Expected {CloseTagText(section.Kind)} to close the section opened at line {section.Position.Line}, column {section.Position.Column}, but found {CloseTagText(closes)}."));
            return false;
        }

        open.RemoveAt(open.Count - 1);
        ImmutableArray<TemplateNode> body;
        ImmutableArray<TemplateNode> elseBody = default;
        if (section.Body is null)
        {
            body = current.ToImmutableArray();
        }
        else
        {
            body = section.Body.ToImmutableArray();
            elseBody = current.ToImmutableArray();
        }

        current = section.Parent;
        current.Add(new SectionNode(section.Kind, section.Path, body, elseBody, section.Position, token.Position));
        error = null;
        return true;
    }

    // The close tag that ends a section of the kind (an inverted section is closed by {{/if}}).
    private static string CloseTagText(TemplateSectionKind kind)
    {
        return kind switch
        {
            TemplateSectionKind.Each => "'{{/each}}'",
            TemplateSectionKind.With => "'{{/with}}'",
            _ => "'{{/if}}'",
        };
    }

    private static string OpenTagText(TemplateSectionKind kind)
    {
        return kind switch
        {
            TemplateSectionKind.Each => "'{{#each}}'",
            TemplateSectionKind.With => "'{{#with}}'",
            TemplateSectionKind.If => "'{{#if}}'",
            _ => "'{{^path}}'",
        };
    }

    // True when the UTF-8 form of the text is longer than the limit. size is the exact size when it was measured, and -1 when the text is
    // so long (more UTF-16 units than bytes allowed) that it is over the limit without measuring.
    private static bool ExceedsByteLimit(string text, int maxBytes, out long size)
    {
        size = -1;
        if (text.Length > maxBytes)
        {
            return true;
        }

        // A UTF-16 unit takes at most 3 bytes of UTF-8, so a text of at most a third of the limit cannot exceed it.
        if ((long)text.Length * 3 <= maxBytes)
        {
            return false;
        }

        size = Encoding.UTF8.GetByteCount(text);
        return size > maxBytes;
    }

    // A section that has been opened. Body is null until the else tag of an #if; then it holds the nodes before the else.
    // Parent is the list that the finished section is added to.
    private readonly record struct OpenSection(
        TemplateSectionKind Kind,
        TemplatePath Path,
        TemplatePosition Position,
        List<TemplateNode> Parent,
        List<TemplateNode>? Body = null);
}

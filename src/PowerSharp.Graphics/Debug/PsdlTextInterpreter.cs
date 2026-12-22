// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Graphics.Debug;

/// <summary>
/// Reads one text of the PSDL text format (docs/formats/psdl-text.md) and builds the display list through the display-list builder
/// (FR-DLS-092). The interpreter reads line by line from a <see cref="PsdlLexer"/>, keeps the names of the resources defined so far, and
/// stops at the first error with the line and column of the token that cannot be accepted. One interpreter reads one text; it is not
/// thread-safe. This file holds the document level (header, statements, blocks, scopes and errors); the values, the resource
/// definitions and the commands are in the other files of the type.
/// </summary>
internal sealed partial class PsdlTextInterpreter
{
    private readonly string _text;
    private readonly PsdlLexer _lex;
    private readonly IFontFaceResolver? _faces;
    private readonly Func<string, BlobId?>? _blobs;
    private readonly Func<BlobId, ReadOnlyMemory<byte>?>? _contents;
    private readonly DiagnosticsReporter? _diagnostics;
    private readonly ResourceLimits? _limits;
    private readonly int _maxBlockDepth;

    private readonly Dictionary<string, PathId> _paths = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PaintId> _paints = new(StringComparer.Ordinal);
    private readonly Dictionary<string, StrokeId> _strokes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ImageId> _images = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IFontFaceRef> _fontFaces = new(StringComparer.Ordinal);
    private readonly Dictionary<string, GlyphRunId> _runs = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SubListId> _subLists = new(StringComparer.Ordinal);
    private readonly Dictionary<string, LinkId> _links = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TagId> _tags = new(StringComparer.Ordinal);
    private readonly List<Frame> _frames = [];
    private readonly PathBuilder _pathBuilder = new();

    private DisplayListBuilder? _page;
    private RunState? _run;

    // The token that a failure of the builder or of a resource type is reported at: the keyword of the construct being read.
    private PsdlToken _anchor;

    internal PsdlTextInterpreter(
        string text,
        IFontFaceResolver? faces,
        Func<string, BlobId?>? blobs,
        DiagnosticsReporter? diagnostics,
        ResourceLimits? limits,
        Func<BlobId, ReadOnlyMemory<byte>?>? contents = null)
    {
        _text = text;
        _lex = new PsdlLexer(text);
        _faces = faces;
        _blobs = blobs;
        _contents = contents;
        _diagnostics = diagnostics;
        _limits = limits;
        _maxBlockDepth = (limits ?? ResourceLimits.Server).MaxSubListDepth;
    }

    // One recording scope of the text: the page, or the body of a sub-list block. The openers are the tokens of the commands that
    // opened the scopes that are still open, for an error about a scope that is never closed.
    private sealed class Frame
    {
        internal Frame(DisplayListBuilder builder, PsdlToken nameToken, string name)
        {
            Builder = builder;
            NameToken = nameToken;
            Name = name;
        }

        internal DisplayListBuilder Builder { get; }

        internal PsdlToken NameToken { get; }

        internal string Name { get; }

        internal List<PsdlToken> Openers { get; } = [];
    }

    private DisplayListBuilder Builder => _frames[^1].Builder;

    internal DisplayList Read()
    {
        if (_text.Length > (_limits ?? ResourceLimits.Server).MaxInputBytes)
        {
            throw new DisplayListTextException(
                string.Create(CultureInfo.InvariantCulture, $"the text has {_text.Length} characters, more than the input limit of {(_limits ?? ResourceLimits.Server).MaxInputBytes}"),
                1,
                1);
        }

        ReadHeader();
        while (true)
        {
            PsdlToken first = _lex.Next();
            if (first.Kind == PsdlTokenKind.EndOfText)
            {
                break;
            }

            if (first.Kind == PsdlTokenKind.EndOfLine)
            {
                continue;
            }

            try
            {
                _anchor = first;
                ReadStatement(first);
            }
            catch (Exception exception) when (IsRejection(exception))
            {
                throw Rejected(exception);
            }
        }

        return Finish();
    }

    // The failures of the builder and of the resource types: bad arguments, a scope that does not match, a resource limit. A report
    // that the caller's reporter aborted on is not one of them: it passes through.
    private static bool IsRejection(Exception exception)
    {
        return exception is ArgumentException or InvalidOperationException or ResourceLimitExceededException;
    }

    private DisplayListTextException Rejected(Exception exception)
    {
        string message = exception.Message.Replace("\r\n", " ", StringComparison.Ordinal).Replace('\n', ' ');
        return new DisplayListTextException(message, _anchor.Line, _anchor.Column, exception);
    }

    private DisplayList Finish()
    {
        if (_run is { } run)
        {
            throw Fail(run.Anchor, "the GlyphRun block that starts here is not closed with '}'");
        }

        if (_frames.Count > 1)
        {
            Frame open = _frames[^1];
            throw Fail(open.NameToken, "the sub-list block '" + open.Name + "' that starts here is not closed with '}'");
        }

        Frame pageFrame = _frames[0];
        if (pageFrame.Openers.Count > 0)
        {
            PsdlToken opener = pageFrame.Openers[^1];
            throw Fail(opener, "the scope opened by '" + Text(opener) + "' is not closed before the end of the text");
        }

        try
        {
            return pageFrame.Builder.Build();
        }
        catch (Exception exception) when (IsRejection(exception))
        {
            throw new DisplayListTextException(exception.Message.Replace('\n', ' '), _lex.Peek().Line, _lex.Peek().Column, exception);
        }
    }

    // ------------------------------------------------------------------ header

    private void ReadHeader()
    {
        PsdlToken version = NextSignificant();
        if (version.Kind == PsdlTokenKind.EndOfText)
        {
            throw Fail(version, "the text is empty; it must start with the line 'psdl-text 1'");
        }

        if (!IsWord(version, "psdl-text"))
        {
            throw Fail(version, "expected the version line 'psdl-text 1' at the start of the text, found " + Describe(version));
        }

        PsdlToken number = Next();
        long versionNumber = IntegerOf(number);
        if (versionNumber != 1)
        {
            throw Fail(number, string.Create(CultureInfo.InvariantCulture, $"the text has version {versionNumber}; this reader reads version 1 only"));
        }

        ExpectEndOfLine();

        PsdlToken page = NextSignificant();
        RequireKeyword(page, "page", "the 'page' line");
        PageKind kind = ReadEnum(s_pageKinds, PsdlNames.Of, "page kind");
        PsdlToken indexToken = Peek();
        int index = ReadInt32(0, int.MaxValue, "page index");
        PsdlToken labelToken = Peek();
        string label = ReadString();
        string? language = null;
        string? elementRef = null;
        PsdlToken languageToken = default;
        PsdlToken refToken = default;
        bool hasLanguage = false;
        bool hasRef = false;
        while (!Peek().EndsStatement)
        {
            PsdlToken clause = Next();
            if (IsWord(clause, "lang"))
            {
                RequireOnce(!hasLanguage, clause);
                hasLanguage = true;
                languageToken = Peek();
                language = ReadString();
            }
            else if (IsWord(clause, "ref"))
            {
                RequireOnce(!hasRef, clause);
                hasRef = true;
                refToken = Peek();
                elementRef = ReadString();
            }
            else
            {
                throw Fail(clause, "unknown clause " + Describe(clause) + " on the 'page' line; expected 'lang' or 'ref'");
            }
        }

        ExpectEndOfLine();
        PageInfo info;
        try
        {
            info = new PageInfo(kind, index, label, language, elementRef);
        }
        catch (ArgumentException exception)
        {
            PsdlToken at = exception.ParamName switch
            {
                "language" => languageToken,
                "sourceElementRef" => refToken,
                "index" => indexToken,
                "label" => labelToken,
                _ => page,
            };
            throw new DisplayListTextException(Condense(exception.Message), at.Line, at.Column, exception);
        }

        PsdlToken size = NextSignificant();
        RequireKeyword(size, "size", "the 'size' line");
        float width = ReadNumber();
        float height = ReadNumber();
        ExpectEndOfLine();

        PsdlToken backgroundLine = NextSignificant();
        RequireKeyword(backgroundLine, "background", "the 'background' line");
        ColorF? background = null;
        if (IsWord(Peek(), "none"))
        {
            Next();
        }
        else
        {
            background = ReadColor();
        }

        ExpectEndOfLine();

        try
        {
            _page = new DisplayListBuilder(new SizeF(width, height), info, background, _diagnostics, _limits);
        }
        catch (ArgumentException exception)
        {
            PsdlToken at = exception.ParamName == "background" ? backgroundLine : size;
            throw new DisplayListTextException(Condense(exception.Message), at.Line, at.Column, exception);
        }

        _frames.Add(new Frame(_page, default, string.Empty));
    }

    private void RequireKeyword(PsdlToken token, string keyword, string what)
    {
        if (!IsWord(token, keyword))
        {
            throw Fail(token, "expected " + what + " (starting with '" + keyword + "'), found " + Describe(token));
        }
    }

    // A clause that may appear at most once.
    private void RequireOnce(bool firstTime, PsdlToken clause)
    {
        if (!firstTime)
        {
            throw Fail(clause, "'" + Text(clause) + "' is given twice");
        }
    }

    // ------------------------------------------------------------------ statements

    private void ReadStatement(PsdlToken first)
    {
        if (_run is not null)
        {
            ReadRunLine(first);
            return;
        }

        if (first.Kind == PsdlTokenKind.Punct)
        {
            if (_lex.Span(first)[0] == '}')
            {
                CloseBlock(first);
                return;
            }

            throw Fail(first, "unexpected " + Describe(first) + "; a line starts with a command, a definition or '}'");
        }

        if (first.Kind != PsdlTokenKind.Word)
        {
            throw Fail(first, "unexpected " + Describe(first) + "; a line starts with a command or a definition");
        }

        if (TryClassifyName(_lex.Span(first), out NameKind kind))
        {
            ReadDefinition(first, kind);
            return;
        }

        ReadCommand(first);
    }

    private enum NameKind
    {
        Path,
        Paint,
        Stroke,
        Image,
        Face,
        Run,
        Sub,
        Link,
        Tag,
    }

    // A name is the prefix of its kind and a suffix of letters, digits and underscores (section 5.1).
    private static bool TryClassifyName(ReadOnlySpan<char> word, out NameKind kind)
    {
        kind = NameKind.Path;
        int prefixLength;
        if (word.StartsWith("path", StringComparison.Ordinal))
        {
            kind = NameKind.Path;
            prefixLength = 4;
        }
        else if (word.StartsWith("paint", StringComparison.Ordinal))
        {
            kind = NameKind.Paint;
            prefixLength = 5;
        }
        else if (word.StartsWith("stroke", StringComparison.Ordinal))
        {
            kind = NameKind.Stroke;
            prefixLength = 6;
        }
        else if (word.StartsWith("img", StringComparison.Ordinal))
        {
            kind = NameKind.Image;
            prefixLength = 3;
        }
        else if (word.StartsWith("face", StringComparison.Ordinal))
        {
            kind = NameKind.Face;
            prefixLength = 4;
        }
        else if (word.StartsWith("run", StringComparison.Ordinal))
        {
            kind = NameKind.Run;
            prefixLength = 3;
        }
        else if (word.StartsWith("sub", StringComparison.Ordinal))
        {
            kind = NameKind.Sub;
            prefixLength = 3;
        }
        else if (word.StartsWith("link", StringComparison.Ordinal))
        {
            kind = NameKind.Link;
            prefixLength = 4;
        }
        else if (word.StartsWith("tag", StringComparison.Ordinal))
        {
            kind = NameKind.Tag;
            prefixLength = 3;
        }
        else
        {
            return false;
        }

        if (word.Length == prefixLength)
        {
            return false;
        }

        for (int i = prefixLength; i < word.Length; i++)
        {
            if (!(char.IsAsciiLetterOrDigit(word[i]) || word[i] == '_'))
            {
                return false;
            }
        }

        return true;
    }

    private bool IsDefined(NameKind kind, string name)
    {
        return kind switch
        {
            NameKind.Path => _paths.ContainsKey(name),
            NameKind.Paint => _paints.ContainsKey(name),
            NameKind.Stroke => _strokes.ContainsKey(name),
            NameKind.Image => _images.ContainsKey(name),
            NameKind.Face => _fontFaces.ContainsKey(name),
            NameKind.Run => _runs.ContainsKey(name),
            NameKind.Sub => _subLists.ContainsKey(name),
            NameKind.Link => _links.ContainsKey(name),
            NameKind.Tag => _tags.ContainsKey(name),
            _ => false,
        };
    }

    private void ReadDefinition(PsdlToken nameToken, NameKind kind)
    {
        string name = Text(nameToken);
        if (IsDefined(kind, name))
        {
            throw Fail(nameToken, "'" + name + "' is already defined; a name is defined once");
        }

        PsdlToken equals = Next();
        if (equals.Kind != PsdlTokenKind.Punct || _lex.Span(equals)[0] != '=')
        {
            throw Fail(equals, "expected '=' after the name '" + name + "', found " + Describe(equals));
        }

        switch (kind)
        {
            case NameKind.Path:
                _paths.Add(name, ReadPathDefinition());
                break;
            case NameKind.Paint:
                _paints.Add(name, ReadPaintDefinition());
                break;
            case NameKind.Stroke:
                _strokes.Add(name, ReadStrokeDefinition());
                break;
            case NameKind.Image:
                _images.Add(name, ReadImageDefinition());
                break;
            case NameKind.Face:
                _fontFaces.Add(name, ReadFaceDefinition());
                break;
            case NameKind.Run:
                OpenRunBlock(nameToken, name);
                break;
            case NameKind.Sub:
                OpenSubListBlock(nameToken, name);
                break;
            case NameKind.Link:
                _links.Add(name, ReadLinkDefinition());
                break;
            default:
                _tags.Add(name, ReadTagDefinition());
                break;
        }
    }

    // ------------------------------------------------------------------ sub-list blocks

    private void OpenSubListBlock(PsdlToken nameToken, string name)
    {
        PsdlToken brace = Next();
        if (brace.Kind != PsdlTokenKind.Punct || _lex.Span(brace)[0] != '{')
        {
            throw Fail(brace, "expected '{' to open the sub-list block, found " + Describe(brace));
        }

        ExpectEndOfLine();
        if (_frames.Count > _maxBlockDepth)
        {
            throw Fail(brace, string.Create(CultureInfo.InvariantCulture, $"the sub-list blocks nest deeper than the limit of {_maxBlockDepth}"));
        }

        _anchor = nameToken;
        _frames.Add(new Frame(Builder.BeginSubList(), nameToken, name));
    }

    private void CloseBlock(PsdlToken brace)
    {
        if (_frames.Count == 1)
        {
            throw Fail(brace, "unexpected '}'; no sub-list block is open");
        }

        Frame frame = _frames[^1];
        if (frame.Openers.Count > 0)
        {
            PsdlToken opener = frame.Openers[^1];
            throw Fail(opener, "the scope opened by '" + Text(opener) + "' is not closed before the '}' of the sub-list block '" + frame.Name + "'");
        }

        ExpectEndOfLine();
        _anchor = frame.NameToken;
        SubListId id = frame.Builder.EndSubList();
        _frames.RemoveAt(_frames.Count - 1);
        _subLists.Add(frame.Name, id);
    }

    // ------------------------------------------------------------------ tokens

    private PsdlToken Next()
    {
        return _lex.Next();
    }

    private PsdlToken Peek()
    {
        return _lex.Peek();
    }

    // The next token that is not a line break: the header lines may be separated by blank lines and comments.
    private PsdlToken NextSignificant()
    {
        PsdlToken token = _lex.Next();
        while (token.Kind == PsdlTokenKind.EndOfLine)
        {
            token = _lex.Next();
        }

        return token;
    }

    private string Text(PsdlToken token)
    {
        return new string(_lex.Span(token));
    }

    private bool IsWord(PsdlToken token, string keyword)
    {
        return token.Kind == PsdlTokenKind.Word && _lex.Span(token).SequenceEqual(keyword);
    }

    private void ExpectEndOfLine()
    {
        PsdlToken token = Next();
        if (!token.EndsStatement)
        {
            throw Fail(token, "unexpected " + Describe(token) + "; expected the end of the line");
        }
    }

    private static DisplayListTextException Fail(PsdlToken at, string message)
    {
        return new DisplayListTextException(message, at.Line, at.Column);
    }

    // The text that an error message shows for a token.
    private string Describe(PsdlToken token)
    {
        switch (token.Kind)
        {
            case PsdlTokenKind.EndOfLine:
                return "the end of the line";
            case PsdlTokenKind.EndOfText:
                return "the end of the text";
            case PsdlTokenKind.String:
                return "a string";
            default:
                {
                    const int MaxShown = 40;
                    ReadOnlySpan<char> span = _lex.Span(token);
                    return span.Length <= MaxShown ? "'" + new string(span) + "'" : "'" + new string(span[..MaxShown]) + "...'";
                }
        }
    }

    private static string Condense(string message)
    {
        return message.Replace("\r\n", " ", StringComparison.Ordinal).Replace('\n', ' ');
    }
}

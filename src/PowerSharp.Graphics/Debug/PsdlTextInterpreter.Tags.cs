// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Debug;

// The structure tags (docs/formats/psdl-text.md section 5.7): the role, the attributes and the associated content items.
internal sealed partial class PsdlTextInterpreter
{
    private static readonly StructureRole[] s_structureRoles = Enum.GetValues<StructureRole>();

    private static readonly NamedAction[] s_namedActions = Enum.GetValues<NamedAction>();
    private static readonly TableHeaderScope[] s_headerScopes = Enum.GetValues<TableHeaderScope>();
    private static readonly ListNumbering[] s_listNumberings = Enum.GetValues<ListNumbering>();

    private LinkId ReadLinkDefinition()
    {
        PsdlToken kind = Next();
        _anchor = kind;
        string word = kind.Kind == PsdlTokenKind.Word ? Text(kind) : string.Empty;
        PsdlToken value = Peek();
        string text = string.Empty;
        string? subject = null;
        int page = 0;
        NamedAction action = default;
        switch (word)
        {
            case "Uri":
                text = ReadString();
                if (text.Length == 0)
                {
                    throw Fail(value, "the URI of a link target must not be empty");
                }

                break;
            case "Page":
                page = ReadInt32(0, int.MaxValue, "page index");
                break;
            case "NamedAction":
                action = ReadEnum(s_namedActions, PsdlNames.Of, "named action");
                break;
            case "Email":
                text = ReadString();
                if (IsWord(Peek(), "subject"))
                {
                    Next();
                    subject = ReadString();
                }

                break;
            default:
                throw Fail(kind, "expected 'Uri', 'Page', 'NamedAction' or 'Email' after the link name, found " + Describe(kind));
        }

        string? tip = null;
        if (IsWord(Peek(), "tip"))
        {
            Next();
            tip = ReadString();
        }

        ExpectEndOfLine();
        _anchor = kind;
        return Builder.AddLink(word switch
        {
            "Uri" => LinkTarget.ToUri(text, tip),
            "Page" => LinkTarget.ToPage(page, tip),
            "NamedAction" => LinkTarget.ToAction(action, tip),
            _ => LinkTarget.ToEmail(text, subject, tip),
        });
    }

    private TagId ReadTagName()
    {
        return ReadNamed(_tags, NameKind.Tag, "a tag name", "tag1");
    }

    private TagId ReadTagDefinition()
    {
        PsdlToken kind = Next();
        _anchor = kind;
        if (!IsWord(kind, "Tag"))
        {
            throw Fail(kind, "expected 'Tag' after the tag name, found " + Describe(kind));
        }

        StructureRole role = ReadEnum(s_structureRoles, PsdlNames.Of, "structure role");
        string? alternateText = null;
        string? actualText = null;
        string? language = null;
        string? title = null;
        RectangleF? boundingBox = null;
        int? readingOrder = null;
        TableHeaderScope? headerScope = null;
        int? rowSpan = null;
        int? columnSpan = null;
        ListNumbering? listNumbering = null;
        PsdlToken languageToken = default;
        PsdlToken boxToken = default;
        PsdlToken orderToken = default;
        var items = new List<AssociatedContent>();
        int seen = 0;
        while (NextClause(out PsdlToken clause))
        {
            switch (_lex.Span(clause))
            {
                case "alt":
                    RequireOnce((seen & 1) == 0, clause);
                    seen |= 1;
                    alternateText = ReadString();
                    break;
                case "actual":
                    RequireOnce((seen & 2) == 0, clause);
                    seen |= 2;
                    actualText = ReadString();
                    break;
                case "lang":
                    RequireOnce((seen & 4) == 0, clause);
                    seen |= 4;
                    languageToken = Peek();
                    language = ReadString();
                    break;
                case "title":
                    RequireOnce((seen & 8) == 0, clause);
                    seen |= 8;
                    title = ReadString();
                    break;
                case "bbox":
                    RequireOnce((seen & 16) == 0, clause);
                    seen |= 16;
                    boxToken = Peek();
                    boundingBox = ReadRect();
                    break;
                case "order":
                    RequireOnce((seen & 32) == 0, clause);
                    seen |= 32;
                    orderToken = Peek();
                    readingOrder = ReadInt32(0, int.MaxValue, "reading-order index");
                    break;
                case "scope":
                    RequireOnce((seen & 64) == 0, clause);
                    seen |= 64;
                    headerScope = ReadEnum(s_headerScopes, PsdlNames.Of, "header scope");
                    break;
                case "rowspan":
                    RequireOnce((seen & 128) == 0, clause);
                    seen |= 128;
                    rowSpan = ReadInt32(1, int.MaxValue, "row span");
                    break;
                case "colspan":
                    RequireOnce((seen & 256) == 0, clause);
                    seen |= 256;
                    columnSpan = ReadInt32(1, int.MaxValue, "column span");
                    break;
                case "numbering":
                    RequireOnce((seen & 512) == 0, clause);
                    seen |= 512;
                    listNumbering = ReadEnum(s_listNumberings, PsdlNames.Of, "list numbering");
                    break;
                case "content":
                    items.Add(ReadAssociatedContent());
                    break;
                default:
                    throw UnknownClause(clause, kind);
            }
        }

        ExpectEndOfLine();
        StructureTag tag;
        try
        {
            tag = new StructureTag(role, alternateText, actualText, language, title, boundingBox, items, readingOrder, headerScope, rowSpan, columnSpan, listNumbering);
        }
        catch (ArgumentException exception)
        {
            PsdlToken at = exception.ParamName switch
            {
                "language" => languageToken,
                "boundingBox" => boxToken,
                "readingOrder" => orderToken,
                _ => kind,
            };
            throw new DisplayListTextException(Condense(exception.Message), at.Line, at.Column, exception);
        }

        _anchor = kind;
        return Builder.AddTag(tag);
    }

    // One associated content item after the keyword "content": the media type, an optional name and the payload. The canonical form is
    // "length N sha256:..." and needs the caller's content lookup, because the text does not carry the bytes; "text" and "hex:" put the
    // bytes in the text, which hand-written scenes use.
    private AssociatedContent ReadAssociatedContent()
    {
        PsdlToken mediaTypeToken = Peek();
        string mediaType = ReadString();
        string? name = null;
        PsdlToken nameToken = default;
        if (IsWord(Peek(), "name"))
        {
            Next();
            nameToken = Peek();
            name = ReadString();
        }

        PsdlToken form = Peek();
        try
        {
            if (IsWord(form, "text"))
            {
                Next();
                return AssociatedContent.CreateText(mediaType, ReadString(), name);
            }

            if (form.Kind == PsdlTokenKind.Word && _lex.Span(form).StartsWith("hex:", StringComparison.Ordinal))
            {
                return AssociatedContent.Create(mediaType, ReadBytes(), name);
            }

            if (IsWord(form, "length"))
            {
                Next();
                return ReadReferencedContent(mediaType, name);
            }
        }
        catch (ArgumentException exception)
        {
            PsdlToken at = exception.ParamName == "name" ? nameToken : mediaTypeToken;
            throw new DisplayListTextException(Condense(exception.Message), at.Line, at.Column, exception);
        }

        throw Fail(form, "expected 'length', 'text' or a byte string ('hex:') for the associated content, found " + Describe(form));
    }

    // "length N sha256:<64 hex>": the bytes come from the lookup and must have the length and the SHA-256 that the text states.
    private AssociatedContent ReadReferencedContent(string mediaType, string? name)
    {
        PsdlToken lengthToken = Peek();
        int length = ReadInt32(0, int.MaxValue, "content length");
        PsdlToken digestToken = Next();
        if (digestToken.Kind != PsdlTokenKind.Word || !_lex.Span(digestToken).StartsWith("sha256:", StringComparison.Ordinal))
        {
            throw Fail(digestToken, "expected a digest ('sha256:' and 64 hexadecimal digits) after the content length, found " + Describe(digestToken));
        }

        BlobId digest = DigestOf(digestToken);
        string shown = Text(digestToken);
        if (_contents is null)
        {
            throw Fail(digestToken, "the associated content '" + shown + "' has no bytes in the text and needs a content lookup, and the caller gave none");
        }

        if (_contents(digest) is not { } bytes)
        {
            throw Fail(digestToken, "the content lookup does not know the bytes of '" + shown + "'");
        }

        if (bytes.Length != length)
        {
            throw Fail(
                lengthToken,
                string.Create(CultureInfo.InvariantCulture, $"the content lookup returned {bytes.Length} bytes for '{shown}', but the text says length {length}"));
        }

        if (BlobId.Compute(bytes.Span) != digest)
        {
            throw Fail(digestToken, "the bytes that the content lookup returned do not have the SHA-256 '" + shown + "'");
        }

        return AssociatedContent.Create(mediaType, bytes.Span, name);
    }
}

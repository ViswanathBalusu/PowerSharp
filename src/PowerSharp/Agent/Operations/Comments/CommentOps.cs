// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.AgentInterface.Operations.Comments;

/// <summary>How a comment is stored (<c>storage</c> and <c>to</c>).</summary>
[JsonConverter(typeof(CommentFormatConverter))]
public enum CommentFormat
{
    /// <summary>The threaded comments with a status and anchors.</summary>
    Modern,

    /// <summary>The comments of older versions.</summary>
    Legacy,
}

/// <summary>The status of a modern comment thread.</summary>
[JsonConverter(typeof(CommentStateConverter))]
public enum CommentState
{
    /// <summary>The thread is resolved.</summary>
    Resolved,

    /// <summary>The thread is open.</summary>
    Active,

    /// <summary>The thread is closed.</summary>
    Closed,
}

internal sealed class CommentFormatConverter() : JsonStringEnumConverter<CommentFormat>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class CommentStateConverter() : JsonStringEnumConverter<CommentState>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>Who writes a comment: a name with initials, or the ref of a comment whose author writes again. Give one of the two.</summary>
public sealed record CommentAuthorJson
{
    /// <summary>Gets the name of the author; an author of the same name and initials is used again.</summary>
    public string? Name { get; init; }

    /// <summary>Gets the initials; without them the first letter of each word of the name.</summary>
    public string? Initials { get; init; }

    /// <summary>Gets the ref of a comment of the author.</summary>
    public string? Ref { get; init; }
}

/// <summary>Adds a comment to a slide (<c>addComment</c>, FR-DOM-402).</summary>
public sealed record AddCommentOperation() : DeckOperation("addComment")
{
    /// <summary>Gets the ref of the slide.</summary>
    public required string Slide { get; init; }

    /// <summary>Gets the text.</summary>
    public required string Text { get; init; }

    /// <summary>Gets the author.</summary>
    public required CommentAuthorJson Author { get; init; }

    /// <summary>Gets the ref of a shape or of a range of text of the slide that the comment is about; only modern comments have one.</summary>
    public string? Anchor { get; init; }

    /// <summary>Gets the position of the marker on the slide.</summary>
    public PointJson? Position { get; init; }

    /// <summary>Gets how the comment is stored; by default that of the presentation.</summary>
    public CommentFormat? Storage { get; init; }
}

/// <summary>Replies to a comment thread (<c>replyToComment</c>, FR-DOM-402).</summary>
public sealed record ReplyToCommentOperation() : DeckOperation("replyToComment")
{
    /// <summary>Gets the ref of the comment, such as <c>slide:256/comment:1</c>.</summary>
    public required string Comment { get; init; }

    /// <summary>Gets the text.</summary>
    public required string Text { get; init; }

    /// <summary>Gets the author.</summary>
    public required CommentAuthorJson Author { get; init; }
}

/// <summary>Changes the text of a comment (<c>editComment</c>, FR-DOM-402).</summary>
public sealed record EditCommentOperation() : DeckOperation("editComment")
{
    /// <summary>Gets the ref of the comment.</summary>
    public required string Comment { get; init; }

    /// <summary>Gets the new text.</summary>
    public required string Text { get; init; }
}

/// <summary>Removes a comment with its replies (<c>deleteComment</c>, FR-DOM-402).</summary>
public sealed record DeleteCommentOperation() : DeckOperation("deleteComment")
{
    /// <summary>Gets the ref of the comment.</summary>
    public required string Comment { get; init; }
}

/// <summary>Sets the status of a modern comment (<c>resolveComment</c>, FR-DOM-402).</summary>
public sealed record ResolveCommentOperation() : DeckOperation("resolveComment")
{
    /// <summary>Gets the ref of the comment.</summary>
    public required string Comment { get; init; }

    /// <summary>Gets the status; resolved by default.</summary>
    public CommentState? Status { get; init; }
}

/// <summary>Converts every comment of the presentation (<c>convertComments</c>, FR-DOM-402); what cannot be kept is reported as warnings.</summary>
public sealed record ConvertCommentsOperation() : DeckOperation("convertComments")
{
    /// <summary>Gets the storage to convert to.</summary>
    public required CommentFormat To { get; init; }
}

/// <summary>Validates and applies the operations on comments.</summary>
internal static class CommentOps
{
    private const string AnchorCode = "PSA0720";
    private const string EmptyCode = "PSA0721";
    private const string LegacyCode = "PSA0722";

    public static void ValidateAdd(AddCommentOperation operation, ValidationContext context)
    {
        bool slideFound = context.TryResolveTarget(operation.Slide, "/slide", out Slide? slide);
        CheckText(context, operation.Text);
        CheckAuthor(context, operation.Author);
        if (operation.Position is { } position)
        {
            _ = position.TryResolve(context, "/position", context.Presentation.SlideSize, out _);
        }

        if (slideFound && operation.Anchor is { } anchor && TryAnchor(context, slide!, anchor, out _)
            && Storage(context.Presentation, operation.Storage) == CommentStorage.Legacy)
        {
            context.Report(AnchorCode, "/anchor", "A legacy comment cannot be anchored to a shape.", null, ["a modern comment"], "legacy", "Leave anchor out, or give storage modern.");
        }
    }

    public static void ApplyAdd(AddCommentOperation operation, ApplyContext context)
    {
        Slide slide = context.ResolveTarget<Slide>(operation.Slide);
        CommentAnchor? anchor = operation.Anchor is { } given ? Anchor(context.Presentation, context.Aliases, context.OperationIndex, context.Resolver, slide, given) : null;
        context.ReportChanging(ElementRef.Of(slide));
        Comment comment = slide.Comments.Add(Author(context, operation.Author), operation.Text, new CommentOptions
        {
            Storage = operation.Storage is { } format ? Map(format) : null,
            Position = operation.Position is { } position ? Point(context.Presentation, position) : null,
        });
        if (anchor is not null)
        {
            comment.Anchor = anchor;
        }

        context.ReportCreated(ElementRef.Of(comment));
    }

    public static void ValidateReply(ReplyToCommentOperation operation, ValidationContext context)
    {
        _ = context.TryResolveTarget(operation.Comment, "/comment", out Comment? _);
        CheckText(context, operation.Text);
        CheckAuthor(context, operation.Author);
    }

    public static void ApplyReply(ReplyToCommentOperation operation, ApplyContext context)
    {
        Comment comment = context.ResolveTarget<Comment>(operation.Comment);
        context.ReportChanging(ElementRef.Of(comment));
        Comment reply = (comment.Parent ?? comment).AddReply(Author(context, operation.Author), operation.Text);
        context.ReportCreated(ElementRef.Of(reply));
    }

    public static void ValidateEdit(EditCommentOperation operation, ValidationContext context)
    {
        _ = context.TryResolveTarget(operation.Comment, "/comment", out Comment? _);
        CheckText(context, operation.Text);
    }

    public static void ApplyEdit(EditCommentOperation operation, ApplyContext context)
    {
        Comment comment = context.ResolveTarget<Comment>(operation.Comment);
        context.ReportChanging(ElementRef.Of(comment));
        comment.Text = operation.Text;
        context.ReportChanged(ElementRef.Of(comment));
    }

    public static void ValidateDelete(DeleteCommentOperation operation, ValidationContext context)
    {
        _ = context.TryResolveTarget(operation.Comment, "/comment", out Comment? _);
    }

    public static void ApplyDelete(DeleteCommentOperation operation, ApplyContext context)
    {
        Comment comment = context.ResolveTarget<Comment>(operation.Comment);
        var reference = ElementRef.Of(comment);
        context.ReportChanging(reference);
        comment.Remove();
        context.ReportDeleted(reference);
    }

    public static void ValidateResolve(ResolveCommentOperation operation, ValidationContext context)
    {
        if (context.TryResolveTarget(operation.Comment, "/comment", out Comment? comment) && comment.Storage == CommentStorage.Legacy)
        {
            context.Report(LegacyCode, "/comment", "A legacy comment has no status.", ElementRef.Of(comment).ToString(), ["a modern comment"], "legacy", "Run convertComments with to modern first.");
        }
    }

    public static void ApplyResolve(ResolveCommentOperation operation, ApplyContext context)
    {
        Comment comment = context.ResolveTarget<Comment>(operation.Comment);
        context.ReportChanging(ElementRef.Of(comment));
        comment.Status = (operation.Status ?? CommentState.Resolved) switch
        {
            CommentState.Active => CommentStatus.Active,
            CommentState.Closed => CommentStatus.Closed,
            _ => CommentStatus.Resolved,
        };
        context.ReportChanged(ElementRef.Of(comment));
    }

    public static void ValidateConvert(ConvertCommentsOperation operation, ValidationContext context)
    {
    }

    public static void ApplyConvert(ConvertCommentsOperation operation, ApplyContext context)
    {
        context.ReportChanging(ElementRef.Deck);
        context.Presentation.CommentStorage = Map(operation.To);
        _ = CommentStorageConverter.Convert(context.Presentation, Map(operation.To));
        context.ReportChanged(ElementRef.Deck);
    }

    private static CommentStorage Map(CommentFormat format)
    {
        return format == CommentFormat.Legacy ? CommentStorage.Legacy : CommentStorage.Modern;
    }

    private static CommentStorage Storage(Presentation presentation, CommentFormat? format)
    {
        return presentation.ResolveCommentStorage(format is { } given ? Map(given) : CommentStorage.AsLoaded);
    }

    private static Point2D Point(Presentation presentation, PointJson position)
    {
        SlideSize size = presentation.SlideSize;
        return new Point2D(position.X.Resolve(size.Width), position.Y.Resolve(size.Height));
    }

    private static void CheckText(ValidationContext context, string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            context.Report(EmptyCode, "/text", "A comment needs text.", null, ["non-empty text"], "empty", "Give the text of the comment.");
        }
        else
        {
            _ = TextOperationErrors.CheckCharacters(context, text, "/text", oneParagraph: false);
        }
    }

    private static void CheckAuthor(ValidationContext context, CommentAuthorJson author)
    {
        if (author.Ref is { } reference)
        {
            if (author.Name is not null || author.Initials is not null)
            {
                context.Report(PsaCodes.SchemaViolation, "/author", "author has either name and initials, or ref.", null, ["name", "ref"], "both", "Leave one of them out.");
            }
            else
            {
                _ = context.TryResolveTarget(reference, "/author/ref", out Comment? _);
            }
        }
        else if (string.IsNullOrWhiteSpace(author.Name))
        {
            context.Report(PsaCodes.SchemaViolation, "/author/name", "author needs a name or a ref.", null, ["name", "ref"], "neither", "Give { \"name\": \"Ada Lovelace\", \"initials\": \"AL\" }.");
        }
        else
        {
            _ = TextOperationErrors.CheckCharacters(context, author.Name, "/author/name", oneParagraph: true);
            _ = TextOperationErrors.CheckCharacters(context, author.Initials ?? string.Empty, "/author/initials", oneParagraph: true);
        }
    }

    private static CommentAuthor Author(ApplyContext context, CommentAuthorJson author)
    {
        if (author.Ref is { } reference)
        {
            return context.ResolveTarget<Comment>(reference).Author;
        }

        CommentAuthorCollection authors = context.Presentation.CommentAuthors;
        string name = author.Name!;
        string initials = author.Initials ?? string.Concat(name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(static word => word[..(char.IsSurrogatePair(word, 0) ? 2 : 1)]));
        return (author.Initials is null ? authors.FindByName(name) : authors.FindByNameAndInitials(name, initials)) ?? authors.Add(name, initials);
    }

    private static bool TryAnchor(ValidationContext context, Slide slide, string target, out CommentAnchor? anchor)
    {
        anchor = null;
        bool isRange = TextTargets.Parse(context.Presentation, context.Aliases, context.OperationIndex, target) is { Range: not null };
        if (isRange ? !TextTargets.TryText(context, target, "/anchor", out _) : !context.TryResolveTarget(target, "/anchor", out Shape? _))
        {
            return false;
        }

        anchor = Anchor(context.Presentation, context.Aliases, context.OperationIndex, context.Resolver, slide, target);
        if (anchor is null)
        {
            context.Report(AnchorCode, "/anchor", "The anchor is not a shape or a range of text of the slide of the comment.", null, ["a shape or text range ref of the slide"], Primitives.Diagnostics.MessageText.Sanitize(target), "Describe the slide and give one of its shape refs.");
        }

        return anchor is not null;
    }

    // The anchor of a ref, or null when it is not on the slide.
    private static CommentAnchor? Anchor(Presentation presentation, BatchAliases aliases, int index, RefResolver resolver, Slide slide, string target)
    {
        if (TextTargets.Parse(presentation, aliases, index, target) is not { } reference)
        {
            return null;
        }

        if (reference.Range is null)
        {
            return resolver.Resolve(presentation, reference).Node is Shape shape && ReferenceEquals(shape.Slide(), slide)
                ? new ShapeAnchor(shape.Id, shape.CreationId)
                : null;
        }

        if (!TextRefResolver.TryResolve(resolver, presentation, reference, out TextRefTarget? text, out _))
        {
            return null;
        }

        Shape? owner = null;
        for (ModelNode? node = text.Body; node is not null && owner is null; node = node.Parent)
        {
            owner = node as Shape;
        }

        if (owner is null || !ReferenceEquals(owner.Slide(), slide))
        {
            return null;
        }

        // The range of a paragraph counts from its start; the anchor counts in the text of the shape.
        int start = text.Range.Start;
        if (text.Range.Paragraph is { } paragraph)
        {
            foreach (Paragraph before in text.Body!.Paragraphs)
            {
                if (ReferenceEquals(before, paragraph))
                {
                    break;
                }

                start += AgentText.GetText(before).Length + 1;
            }
        }

        return new TextRangeAnchor(owner.Id, owner.CreationId, start, text.Range.Length);
    }

    private static Slide? Slide(this Shape shape)
    {
        ModelNode? node = shape;
        while (node is not null and not SlideBase)
        {
            node = node.Parent;
        }

        return node as Slide;
    }
}

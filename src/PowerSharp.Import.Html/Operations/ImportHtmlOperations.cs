// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Importing;
using PowerSharp.AgentInterface.Operations.Slides;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Formats;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Resources;
using PowerSharp.RichText;

namespace PowerSharp.Import.Html.Operations;

/// <summary>Imports HTML into a text (<c>importHtml</c>, spec 31 section 12.3, FR-IMP-472); the same as <see cref="HtmlImporter.ImportParagraphs(TextBody, string, HtmlImportOptions?, System.Threading.CancellationToken)"/>.</summary>
public sealed record ImportHtmlOperation() : DeckOperation("importHtml")
{
    /// <summary>Gets the ref of a shape or cell with text, or of its text.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the document, or <see langword="null"/> when <see cref="Source"/> gives it.</summary>
    public string? Html { get; init; }

    /// <summary>Gets where the document comes from, or <see langword="null"/> when <see cref="Html"/> gives it.</summary>
    public ImportSourceJson? Source { get; init; }

    /// <summary>Gets where the paragraphs go.</summary>
    [JsonConverter(typeof(HtmlInsertModeConverter))]
    public HtmlInsertMode Insert { get; init; }

    /// <summary>Gets the index of the paragraph for <see cref="HtmlInsertMode.InsertAt"/>.</summary>
    public int? Paragraph { get; init; }

    /// <summary>Gets the absolute address that relative links start from.</summary>
    public string? BaseUri { get; init; }

    /// <summary>Gets what becomes of images: <see cref="HtmlImagePolicy.Ignore"/> or <see cref="HtmlImagePolicy.AltText"/>.</summary>
    [JsonConverter(typeof(HtmlImagePolicyConverter))]
    public HtmlImagePolicy Images { get; init; }

    /// <summary>Gets whether only what the document formats itself is written, or <see langword="null"/> for yes.</summary>
    public bool? InheritFormatting { get; init; }

    /// <summary>Gets whether the text of a shape with a lock on it is changed too.</summary>
    public bool OverrideLocks { get; init; }
}

/// <summary>Makes slides of HTML (<c>importHtmlSlides</c>, spec 31 section 12.3, FR-IMP-472); the same as <see cref="HtmlImporter.ImportSlides(Presentation, string, HtmlSlideImportOptions?, System.Threading.CancellationToken)"/>.</summary>
public sealed record ImportHtmlSlidesOperation() : DeckOperation("importHtmlSlides")
{
    /// <summary>Gets the document, or <see langword="null"/> when <see cref="Source"/> gives it.</summary>
    public string? Html { get; init; }

    /// <summary>Gets where the document comes from, or <see langword="null"/> when <see cref="Html"/> gives it.</summary>
    public ImportSourceJson? Source { get; init; }

    /// <summary>Gets the index of the first new slide, or <see langword="null"/> to append.</summary>
    public int? Position { get; init; }

    /// <summary>Gets the ref of a slide that takes the first content, or <see langword="null"/>.</summary>
    public string? StartSlide { get; init; }

    /// <summary>Gets the layout of the new slides, or <see langword="null"/> for the first one with a title and text.</summary>
    public LayoutSelectorJson? Layout { get; init; }

    /// <summary>Gets the lowest level of the headings that start slides, or <see langword="null"/> for 1.</summary>
    public int? SplitAtHeading { get; init; }

    /// <summary>Gets what happens with content that is too much for a slide.</summary>
    [JsonConverter(typeof(HtmlOverflowConverter))]
    public HtmlOverflow Overflow { get; init; }

    /// <summary>Gets whether tables become table shapes, or <see langword="null"/> for yes.</summary>
    public bool? TablesAsShapes { get; init; }

    /// <summary>Gets what becomes of images.</summary>
    [JsonConverter(typeof(HtmlImagePolicyConverter))]
    public HtmlImagePolicy Images { get; init; }

    /// <summary>Gets the absolute address that relative addresses start from.</summary>
    public string? BaseUri { get; init; }
}

/// <summary>Reads and writes an enumeration as the tokens of the operations.</summary>
/// <typeparam name="T">The enumeration.</typeparam>
/// <param name="tokens">The tokens in the order of the values from 0.</param>
internal abstract class TokenConverter<T>(params string[] tokens) : JsonConverter<T>
    where T : struct, Enum
{
    /// <inheritdoc/>
    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        int index = reader.TokenType == JsonTokenType.String ? Array.IndexOf(tokens, reader.GetString()) : -1;
        return index >= 0 ? (T)Enum.ToObject(typeof(T), index) : throw new JsonException("The value is one of " + string.Join(", ", tokens) + ".");
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
    {
        int index = Convert.ToInt32(value, CultureInfo.InvariantCulture);
        writer.WriteStringValue(index >= 0 && index < tokens.Length ? tokens[index] : throw new JsonException("The value has no token."));
    }
}

/// <summary>Reads and writes <see cref="HtmlInsertMode"/> as <c>append</c>, <c>replace</c> and <c>at</c>.</summary>
internal sealed class HtmlInsertModeConverter() : TokenConverter<HtmlInsertMode>("append", "replace", "at");

/// <summary>Reads and writes <see cref="HtmlImagePolicy"/> as <c>ignore</c>, <c>altText</c> and <c>pictures</c>.</summary>
internal sealed class HtmlImagePolicyConverter() : TokenConverter<HtmlImagePolicy>("ignore", "altText", "pictures");

/// <summary>Reads and writes <see cref="HtmlOverflow"/> as <c>split</c>, <c>shrink</c> and <c>none</c>.</summary>
internal sealed class HtmlOverflowConverter() : TokenConverter<HtmlOverflow>("split", "shrink", "none");

/// <summary>Validates and applies the operations that import HTML.</summary>
internal static class ImportHtmlOperations
{
    /// <summary>The largest document of one operation, in bytes (PSA3110).</summary>
    internal const int MaxBytes = 1024 * 1024;

    /// <summary>The most slides that one operation makes (PSA3110).</summary>
    internal const int MaxSlides = 200;

    private const string LayoutUnsuitable = "PSA3111";
    private const string TextExpected = "a shape or cell with text, or its text";

    // The shortest text of a slide of its own, as in "<p>a" with letters as high as the slide.
    private const int FewestCharactersPerSlide = 4;
    private const int MaxListed = 40;

    /// <summary>Checks the operation.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void Validate(ImportHtmlOperation operation, ValidationContext context)
    {
        _ = TryRead(context, operation.Html, operation.Source, out _);
        CheckBaseUri(context, operation.BaseUri);
        if (operation.Images == HtmlImagePolicy.Pictures)
        {
            context.Report(PsaCodes.SchemaViolation, "/images", "A text has no place for pictures.", null, ["ignore", "altText"], "pictures", "Use importHtmlSlides for pictures, or altText for their alternative text.");
        }

        if (!context.TryResolveTarget(operation.Target, "/target", out object? node) || !TextTargets.RefuseRange(context, operation.Target, "/target"))
        {
            return;
        }

        if (node is Paragraph || !TextTargets.TryOwner(node, out TextBody? body, out ModelNode? owner))
        {
            TextTargets.ReportNoText(context, node, "/target", TextExpected);
            return;
        }

        _ = TextTargets.CheckLock(context, owner, operation.OverrideLocks, "/target");
        int count = body?.Paragraphs.Count ?? 1;
        bool isAt = operation.Insert == HtmlInsertMode.InsertAt;
        if (isAt != operation.Paragraph.HasValue)
        {
            context.Report(
                PsaCodes.SchemaViolation, isAt ? "/insert" : "/paragraph", "insert at and paragraph belong together.", null, null, null, isAt ? "Give paragraph, or use append." : "Use insert at, or leave paragraph out.");
        }
        else if (operation.Paragraph is { } index && (index < 0 || index > count))
        {
            ReportRange(context, "/paragraph", index, 0, count, "The text has " + count.ToString(CultureInfo.InvariantCulture) + " paragraphs.");
        }
    }

    /// <summary>Applies the operation.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void Apply(ImportHtmlOperation operation, ApplyContext context)
    {
        ModelNode node = context.ResolveTarget<ModelNode>(operation.Target);
        TextBody body = node as TextBody ?? TextBodyOwner.Ensure((ITextBodyOwner)node);
        TextTargets.Changing(context, body);
        var options = new HtmlImportOptions
        {
            Insert = operation.Insert,
            InsertAtParagraph = operation.Paragraph ?? 0,
            BaseUri = operation.BaseUri is { } address ? new Uri(address, UriKind.Absolute) : null,
            Images = operation.Images,
            InheritTargetFormatting = operation.InheritFormatting ?? true,
        };
        HtmlImportResult result = HtmlImportRun.IntoText(body, options, run => Read(context.Presentation, operation.Html, operation.Source, run), context.Scope);
        foreach (Paragraph paragraph in result.Paragraphs)
        {
            context.ReportCreated(TextTargets.RefOf(paragraph));
        }

        context.ReportData(JsonElement.Parse(result.Report.ToJson()));
    }

    /// <summary>Checks the operation.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void Validate(ImportHtmlSlidesOperation operation, ValidationContext context)
    {
        bool isGood = TryRead(context, operation.Html, operation.Source, out ReadOnlyMemory<byte>? bytes) & CheckBaseUri(context, operation.BaseUri);
        int count = context.Presentation.Slides.Count;
        if (operation.SplitAtHeading is { } level && level is < 0 or > 6)
        {
            ReportRange(context, "/splitAtHeading", level, 0, 6, null);
            isGood = false;
        }

        if (operation.Position is { } position && (position < 0 || position > count))
        {
            ReportRange(context, "/position", position, 0, count, "The presentation has " + count.ToString(CultureInfo.InvariantCulture) + " slides.");
            isGood = false;
        }

        if (operation.StartSlide is { } start)
        {
            isGood &= context.TryResolveTarget(start, "/startSlide", out Slide? _);
            if (operation.Position is not null)
            {
                context.Report(PsaCodes.SchemaViolation, "/position", "New slides stand after startSlide, so position cannot be given too.", null, null, null, "Leave out position or startSlide.");
                isGood = false;
            }
        }

        if (operation.Layout is { } selector)
        {
            if (!LayoutSelection.TryResolve(selector, context, "/layout", null, null, [], out SlideLayout? layout))
            {
                return;
            }

            if (SlidePage.FindBody(layout) is null)
            {
                string[] names = [.. context.Presentation.Layouts.Where(static one => SlidePage.FindBody(one) is not null).Take(MaxListed).Select(static one => MessageText.Sanitize(one.Name ?? string.Empty))];
                ImportOperationErrors.Report(context, LayoutUnsuitable, "/layout", "It has no placeholder for text.", names, layout.Name);
                return;
            }
        }

        if (isGood && !context.HasErrors)
        {
            CheckSlideCount(operation, context, bytes);
        }
    }

    /// <summary>Applies the operation.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void Apply(ImportHtmlSlidesOperation operation, ApplyContext context)
    {
        Slide? start = operation.StartSlide is { } reference ? context.ResolveReference<Slide>(reference) : null;
        SlideLayout? layout = operation.Layout is { } selector ? LayoutSelection.Resolve(selector, context, null, null, []) : null;
        if (start is not null)
        {
            context.ReportChanging(ElementRef.Of(start));
        }

        HtmlSlidesImportResult result = HtmlImportRun.IntoSlides(
            context.Presentation, OptionsOf(operation, start, layout, context.Resources, context.Layout.TextFit), run => Read(context.Presentation, operation.Html, operation.Source, run), context.Scope);
        foreach (Slide slide in result.Slides)
        {
            if (ReferenceEquals(slide, start))
            {
                context.ReportChanged(ElementRef.Of(slide));
            }
            else
            {
                context.ReportCreated(ElementRef.Of(slide));
            }
        }

        context.ReportData(JsonElement.Parse(result.Report.ToJson()));
    }

    private static HtmlSlideImportOptions OptionsOf(ImportHtmlSlidesOperation operation, Slide? start, SlideLayout? layout, IResourceResolver? resources, ITextFitService? textFit)
    {
        return new HtmlSlideImportOptions
        {
            Content = new HtmlImportOptions
            {
                BaseUri = operation.BaseUri is { } address ? new Uri(address, UriKind.Absolute) : null,
                Images = operation.Images,
                Resources = resources,
                Limits = HtmlImportLimits.Default with { MaxSlides = MaxSlides },
            },
            InsertAt = operation.Position,
            StartSlide = start,
            Layout = layout,
            SplitAtHeadingLevel = operation.SplitAtHeading ?? 1,
            Overflow = operation.Overflow,
            TablesAsShapes = operation.TablesAsShapes ?? true,
            TextFit = textFit,
        };
    }

    // How many slides a document makes is known only when it is laid out. A document that could make too many is therefore imported into a copy first, without loading images.
    private static void CheckSlideCount(ImportHtmlSlidesOperation operation, ValidationContext context, ReadOnlyMemory<byte>? bytes)
    {
        long length = operation.Html?.Length ?? bytes!.Value.Length;
        if (length <= MaxSlides * FewestCharactersPerSlide)
        {
            return;
        }

        using Presentation copy = InMemoryCopy.Of(context.Presentation);
        Slide? start = operation.StartSlide is { } reference && context.TryResolveTarget(reference, "/startSlide", out Slide? own) ? copy.Slides[context.Presentation.Slides.IndexOf(own)] : null;
        SlideLayout? layout = operation.Layout is { } selector && LayoutSelection.TryResolve(selector, context, "/layout", null, null, [], out SlideLayout? chosen)
            ? copy.Layouts[context.Presentation.Layouts.IndexOf(chosen)]
            : null;
        HtmlSlideImportOptions options = OptionsOf(operation, start, layout, context.Resources, context.Layout.TextFit);
        try
        {
            _ = HtmlImporter.ImportSlides(copy, operation.Html is { } html ? new MemoryStream(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(html)).ToArray()) : new MemoryStream(bytes!.Value.ToArray()), options, context.Scope.Cancellation);
        }
        catch (ResourceLimitExceededException exception)
        {
            ImportOperationErrors.Report(
                context, ImportOperationErrors.InputTooLarge, operation.Html is null ? "/source" : "/html",
                exception.LimitId.Name.EndsWith(nameof(HtmlImportLimits.MaxSlides), StringComparison.Ordinal) ? "It would make more than 200 slides." : exception.Message,
                ["at most 200 slides"]);
        }
    }

    private static bool TryRead(ValidationContext context, string? html, ImportSourceJson? source, [NotNullWhen(true)] out ReadOnlyMemory<byte>? bytes)
    {
        bytes = null;
        if (html is null == source is null)
        {
            context.Report(PsaCodes.SchemaViolation, "/html", "The operation needs either html or source.", null, ["html", "source"], html is null ? "none" : "both", "Give the text in html, or a file in source.");
            return false;
        }

        if (html is not null)
        {
            if (html.Length > MaxBytes || Encoding.UTF8.GetByteCount(html) > MaxBytes)
            {
                ReportTooLarge(context, "/html", null);
                return false;
            }

            bytes = ReadOnlyMemory<byte>.Empty;
            return true;
        }

        if (!ImportSourceResolver.TryResolve(context, source!, "/source", ResourceKind.Document, out ResolvedImportSource? resolved))
        {
            return false;
        }

        long length = context.Presentation.Blobs.Get(resolved.Blob).Length;
        if (length > MaxBytes)
        {
            ReportTooLarge(context, "/source", length);
            return false;
        }

        byte[] content = ReadBlob(context.Presentation, resolved.Blob);
        if (IsBinary(content))
        {
            ImportOperationErrors.Report(context, ImportOperationErrors.SourceInvalid, "/source", "It is no text.", ["an HTML document"]);
            return false;
        }

        bytes = content;
        return true;
    }

    private static string Read(Presentation presentation, string? html, ImportSourceJson? source, HtmlImportRun run)
    {
        return html ?? EncodingSniffer.Decode(ReadBlob(presentation, ImportSourceResolver.Take(source!).Blob), run.Options.FallbackEncoding, run.Limits, run.Guard, run.Diagnostics).Text;
    }

    private static byte[] ReadBlob(Presentation presentation, BlobId blob)
    {
        using Stream stream = presentation.Blobs.Get(blob).OpenRead();
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }

    // Text has no NUL bytes unless it is UTF-16, which a byte order mark tells.
    private static bool IsBinary(ReadOnlySpan<byte> content)
    {
        return !(content is [0xFF, 0xFE, ..] or [0xFE, 0xFF, ..]) && (content.StartsWith("%PDF-"u8) || content[..Math.Min(content.Length, 1024)].Contains((byte)0));
    }

    private static bool CheckBaseUri(ValidationContext context, string? address)
    {
        if (address is null || Uri.TryCreate(address, UriKind.Absolute, out _))
        {
            return true;
        }

        context.Report(PsaCodes.SchemaViolation, "/baseUri", "baseUri is not an absolute address.", null, ["https://example.org/page"], MessageText.Sanitize(address), "Give the address of the document, with its scheme.");
        return false;
    }

    private static void ReportTooLarge(ValidationContext context, string pointer, long? length)
    {
        ImportOperationErrors.Report(context, ImportOperationErrors.InputTooLarge, pointer, "The document has more than 1 MiB.", ["at most 1048576 bytes"], length?.ToString(CultureInfo.InvariantCulture));
    }

    private static void ReportRange(ValidationContext context, string pointer, int value, int least, int most, string? detail)
    {
        string range = string.Create(CultureInfo.InvariantCulture, $"{least} to {most}");
        context.Report(PsaCodes.ValueOutOfRange, pointer, PsaCodes.Format(PsaCodes.ValueOutOfRange, detail), null, [range], value.ToString(CultureInfo.InvariantCulture), "Give an integer from " + range + ".");
    }
}

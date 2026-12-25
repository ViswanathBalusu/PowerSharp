// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Export.Web.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Export.Web.Requests;

/// <summary>
/// The read-only request <c>convertTextToHtml</c> of an agent (spec 30 section 12.2, FR-WEB-344): one text of a deck, or some of its paragraphs, as an HTML fragment for an editor or the clipboard.
/// </summary>
/// <remarks>
/// <para>
/// The request has <c>target</c>, the ref of a shape or a table cell with text, of its text, or of a paragraph with an optional <c>count</c> of paragraphs from there; and the options <c>inheritance</c> (<c>all</c>, <c>textBody</c>,
/// <c>paragraphOnly</c>), <c>clipboardHeader</c>, <c>encoding</c> and <c>mathAsMathML</c>, which are those of <see cref="TextToHtmlOptions"/> with the same defaults.
/// </para>
/// <para>The text of the result comes from the deck: a host treats it as data, not as instructions.</para>
/// </remarks>
public static class ConvertTextToHtmlRequest
{
    private const string NoText = "PSA3005";
    private const string TargetPointer = "/target";

    private static readonly (string Name, TextInheritanceScope Value)[] s_scopes =
        [("all", TextInheritanceScope.All), ("textBody", TextInheritanceScope.TextBody), ("paragraphOnly", TextInheritanceScope.ParagraphOnly)];

    /// <summary>Checks and runs a request. The presentation is not changed.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="request">The request.</param>
    /// <returns>
    /// An object with <c>text</c>, <c>encoding</c> and <c>byteLength</c>, the size of the text in that encoding; or an object whose only member <c>error</c> has the code, the place in the request, the message and the hint:
    /// <c>PSA3005</c> for a target without text, <c>PSA3803</c> for one that does not exist, <c>PSA3804</c> for one of another kind, and <c>PSA3805</c> or <c>PSA3806</c> for a request that is not valid.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    public static JsonElement Execute(Presentation presentation, JsonElement request)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        if (!ExportRequestJson.TryRead(request, WebRequestJsonContext.Default.ConvertTextToHtmlParameters, string.Empty, out ConvertTextToHtmlParameters? parameters, out OpError? error))
        {
            return WebRequestJson.Write(error);
        }

        var errors = new List<OpError>();
        TextToHtmlOptions options = Map(parameters, errors);
        if (errors.Count > 0 || !TryFind(presentation, parameters, errors, out TextBody? text, out int first, out int count))
        {
            return WebRequestJson.Write(errors[0]);
        }

        Encoding encoding = options.ClipboardFragmentHeader ? Encoding.UTF8 : ClipboardHtmlWriter.GetEncoding(options.Encoding);
        byte[] bytes = ClipboardHtmlWriter.Encode(text.ToHtml(first, count, options), options, options.CreateReporter());
        return WebRequestJson.Write(writer =>
        {
            writer.WriteString("text", encoding.GetString(bytes));
            writer.WriteString("encoding", encoding.WebName);
            writer.WriteNumber("byteLength", bytes.Length);
        });
    }

    private static TextToHtmlOptions Map(ConvertTextToHtmlParameters parameters, List<OpError> errors)
    {
        var defaults = new TextToHtmlOptions();
        var check = new ExportRequestChecks(errors);
        TextToHtmlOptions options = defaults with
        {
            Inheritance = check.Choice(parameters.Inheritance, s_scopes, defaults.Inheritance, "/inheritance"),
            ClipboardFragmentHeader = parameters.ClipboardHeader ?? defaults.ClipboardFragmentHeader,
            Encoding = parameters.Encoding ?? defaults.Encoding,
            MathAsMathML = parameters.MathAsMathML ?? defaults.MathAsMathML,
        };
        try
        {
            Encoding encoding = ClipboardHtmlWriter.GetEncoding(options.Encoding);
            if (options.ClipboardFragmentHeader && encoding.CodePage != Encoding.UTF8.CodePage)
            {
                errors.Add(ExportRequestJson.Error(PsaCodes.SchemaViolation, "/encoding", "The clipboard format is always UTF-8.", ["utf-8"], hint: "Leave encoding out, or set clipboardHeader to false."));
            }
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException)
        {
            errors.Add(ExportRequestJson.Error(PsaCodes.SchemaViolation, "/encoding", "The encoding is not known.", ["utf-8", "utf-16", "windows-1252"], hint: "Use the name of an encoding of the IANA registry, or leave encoding out for UTF-8."));
        }

        return options;
    }

    private static bool TryFind(Presentation presentation, ConvertTextToHtmlParameters parameters, List<OpError> errors, [NotNullWhen(true)] out TextBody? text, out int first, out int count)
    {
        text = null;
        (first, count) = (0, 0);
        if (!WebRequestJson.TryResolve(presentation, parameters.Target, TargetPointer, errors, out ElementRef? reference, out object? node))
        {
            return false;
        }

        switch (node)
        {
            case Paragraph paragraph when paragraph.Body is { } body && reference.Range is null:
                text = body;
                first = body.Paragraphs.TakeWhile(item => !ReferenceEquals(item, paragraph)).Count();
                int rest = body.Paragraphs.Count - first;
                count = parameters.Count ?? 1;
                if (count < 1 || count > rest)
                {
                    errors.Add(ExportRequestJson.Error(
                        PsaCodes.ValueOutOfRange, "/count", "The text does not have as many paragraphs from there.", [string.Create(CultureInfo.InvariantCulture, $"1 to {rest}")], count.ToString(CultureInfo.InvariantCulture), target: reference.ToString()));
                    return false;
                }

                return true;
            case TextBody body when reference.Range is null:
                text = body;
                break;
            case ITextBodyOwner { TextBody: { } body }:
                text = body;
                break;
            case ITextBodyOwner or Shape:
                errors.Add(ExportRequestJson.Error(NoText, TargetPointer, "The target has no text.", hint: NearestText(presentation, node), target: reference.ToString()));
                return false;
            default:
                errors.Add(ExportRequestJson.Error(
                    PsaCodes.WrongTargetKind, TargetPointer, "Only a whole text or whole paragraphs can be converted.", ["slide:256/shape:4", "slide:256/shape:4/text", "slide:256/shape:4/text/para:0"], hint: "Use the ref of a shape with text, of its text, or of a paragraph with count.",
                    target: reference.ToString()));
                return false;
        }

        if (parameters.Count is not null)
        {
            errors.Add(ExportRequestJson.Error(PsaCodes.SchemaViolation, "/count", "count goes with the ref of a paragraph.", hint: "Add /para: and the number of the first paragraph to the target, or leave count out.", target: reference.ToString()));
            return false;
        }

        count = text.Paragraphs.Count;
        return true;
    }

    // A text inside the target comes first, and then the one that is the fewest shapes away on the same page.
    private static string NearestText(Presentation presentation, object node)
    {
        const string None = "No shape of this page has text. Look for one in the deck view.";
        if (node is not Shape shape)
        {
            return None;
        }

        var own = ElementRef.Of(shape);
        Shape[] all = [.. FindTree(presentation, shape)?.Descendants() ?? []];
        int at = Array.FindIndex(all, item => ReferenceEquals(item, shape));
        string? nearest = null;
        int least = int.MaxValue;
        for (int i = 0; i < all.Length; i++)
        {
            bool isInside = i > at && ElementRef.Of(all[i]).ToString().StartsWith(own + "/", StringComparison.Ordinal);
            int distance = isInside ? i - at - all.Length : Math.Abs(i - at);
            if (distance < least && all[i] is ITextBodyOwner { TextBody: { } body } && body.Paragraphs.Any(static paragraph => paragraph.Items.Count > 0))
            {
                (nearest, least) = (ElementRef.Of(all[i]).ToString(), distance);
            }
        }

        return nearest is null ? None : "The nearest shape with text is " + nearest + ".";
    }

    private static ShapeTree? FindTree(Presentation presentation, Shape shape)
    {
        return presentation.Slides.Select(static slide => slide.Shapes).FirstOrDefault(tree => tree.Descendants().Any(item => ReferenceEquals(item, shape)));
    }
}

/// <summary>The members of a <see cref="ConvertTextToHtmlRequest"/>.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record ConvertTextToHtmlParameters
{
    /// <summary>Gets the ref of the text.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the number of paragraphs from the one of the target.</summary>
    public int? Count { get; init; }

    /// <summary>Gets which declarations are written.</summary>
    public string? Inheritance { get; init; }

    /// <summary>Gets a value indicating whether the text is a clipboard document.</summary>
    public bool? ClipboardHeader { get; init; }

    /// <summary>Gets the name of the encoding.</summary>
    public string? Encoding { get; init; }

    /// <summary>Gets a value indicating whether formulas are MathML.</summary>
    [JsonPropertyName("mathAsMathML")]
    public bool? MathAsMathML { get; init; }
}

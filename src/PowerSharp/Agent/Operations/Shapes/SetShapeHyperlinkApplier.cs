// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Hyperlinks;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Shapes;

/// <summary>The moment at which a hyperlink acts.</summary>
[JsonConverter(typeof(HyperlinkEventConverter))]
public enum HyperlinkEvent
{
    /// <summary>A click.</summary>
    Click,

    /// <summary>The pointer resting on the object.</summary>
    Hover,
}

/// <summary>
/// Sets or removes the click or hover action of a shape, or of a text, paragraph, run or range of text (spec 09 section 12.3, spec 11 FR-TXT-436). The other action of
/// the target stays as it is.
/// </summary>
public sealed record SetHyperlinkOperation() : DeckOperation("setHyperlink")
{
    /// <summary>Gets the ref of the shape or of the text.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the moment at which the link acts.</summary>
    public required HyperlinkEvent Event { get; init; }

    /// <summary>Gets the link, or <see langword="null"/> to remove the action.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public required HyperlinkSpec? Link { get; init; }

    /// <summary>Gets the tooltip of the link.</summary>
    public string? Tooltip { get; init; }

    /// <summary>Gets whether the object is highlighted when the link is followed.</summary>
    public bool? HighlightClick { get; init; }
}

/// <summary>Validates and applies <c>setHyperlink</c>; the rules of the link are those of chapter 07.</summary>
internal static class SetShapeHyperlinkApplier
{
    private const string UnsafeSchemeCode = "PSA0723";
    private const string TargetMissingCode = "PSA0724";
    private const string ParametersCode = "PSA0725";

    public static void Validate(SetHyperlinkOperation operation, ValidationContext context)
    {
        if (IsText(context, operation.Target))
        {
            if (TextTargets.TryText(context, operation.Target, "/target", out _))
            {
                CheckLink(operation, context);
            }

            return;
        }

        if (context.TryResolveTarget(operation.Target, "/target", out Shape? _))
        {
            CheckLink(operation, context);
        }
    }

    public static void Apply(SetHyperlinkOperation operation, ApplyContext context)
    {
        Hyperlink? link = Build(operation, context);
        bool click = operation.Event == HyperlinkEvent.Click;
        if (TextTargets.Parse(context.Presentation, context.Aliases, context.OperationIndex, operation.Target) is { } reference
            && (reference.Range is not null || context.Resolver.Resolve(context.Presentation, reference).Node is not Shape))
        {
            TextRefTarget text = TextTargets.Text(context, operation.Target);
            TextTargets.RangeOf(text).SetHyperlinkOf(click ? HyperlinkTrigger.Click : HyperlinkTrigger.Hover, link);
            context.ReportChanged(TextTargets.RefOf((ModelNode?)text.Paragraph ?? text.Body!));
            return;
        }

        Shape shape = context.ResolveTarget<Shape>(operation.Target);
        if (Equals(click ? shape.ClickAction : shape.HoverAction, link))
        {
            return;
        }

        if (click)
        {
            shape.ClickAction = link;
        }
        else
        {
            shape.HoverAction = link;
        }

        context.ReportChanged(ElementRef.Of(shape));
    }

    private static bool IsText(ValidationContext context, string target)
    {
        return TextTargets.Parse(context.Presentation, context.Aliases, context.OperationIndex, target) is { } reference
            && (reference.Range is not null
                || context.Resolver.Resolve(context.Presentation, reference).Node is TextBody or Paragraph or InlineItem);
    }

    private static void CheckLink(SetHyperlinkOperation operation, ValidationContext context)
    {
        if (operation.Link is not { } link)
        {
            if (operation.Tooltip is not null || operation.HighlightClick is not null)
            {
                context.Report(ParametersCode, "/link", "tooltip and highlightClick describe a link, and link is null.", null, ["a link"], "null", "Leave tooltip and highlightClick out, or give a link.");
            }

            return;
        }

        if ((operation.Tooltip is not null && link.Tooltip is not null) || (operation.HighlightClick is not null && link.HighlightClick is not null))
        {
            context.Report(ParametersCode, "/link", "tooltip and highlightClick are given twice.", null, ["one place"], "both", "Give them in link or beside it.");
            return;
        }

        if (link.Effective is not { } kind)
        {
            context.Report(ParametersCode, "/link", "A link has an action, or exactly one of url and slide.", null, ["action", "url", "slide"], "none or both", "Give one of them, such as { \"url\": \"https://example.com\" }.");
            return;
        }

        if (link.Mismatch(kind) is { } mismatch)
        {
            context.Report(ParametersCode, "/link", mismatch, null, ["the members of the action"], null, "Keep the members that the action uses.");
        }
        else if (kind == HyperlinkKind.Url && link.AllowUnsafeScheme != true && HyperlinkUrl.HasUnsafeScheme(link.Url!))
        {
            context.Report(UnsafeSchemeCode, "/link/url", "The URL has the scheme javascript, vbscript or data, which hyperlinks refuse.", null, ["a safe URL"], "an unsafe scheme", "Use an http, https or mailto address, or set allowUnsafeScheme.");
        }
        else if (kind == HyperlinkKind.Slide && FindSlide(context.Presentation, TextTargets.Parse(context.Presentation, context.Aliases, context.OperationIndex, link.Slide)) is null)
        {
            context.Report(TargetMissingCode, "/link/slide", "The slide of the jump does not exist.", null, ["the ref of a slide"], Primitives.Diagnostics.MessageText.Sanitize(link.Slide), "Describe the deck to get the refs of its slides.");
        }
        else if (kind == HyperlinkKind.CustomShow && context.Presentation.CustomShows.FindById(link.CustomShow!.Value) is null)
        {
            context.Report(TargetMissingCode, "/link/customShow", "No custom show has this ID.", null, ["the ID of a custom show"], link.CustomShow.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), "Describe the deck to get the custom shows.");
        }

        if (link.Sound is { } sound && FindBlob(context.Presentation, sound) is null)
        {
            context.Report(PsaCodes.UnknownTarget, "/link/sound", "The presentation holds no such blob.", null, ["a blob ref of a WAV sound"], Primitives.Diagnostics.MessageText.Sanitize(sound), "Add the sound as a blob first.");
        }
    }

    private static Slide? FindSlide(Presentation presentation, ElementRef? reference)
    {
        return reference is null ? null : presentation.Slides.FirstOrDefault(slide => ElementRef.Of(slide).Equals(reference));
    }

    // A blob ref has 8 to 64 hexadecimal digits of the ID and names one blob.
    private static BlobId? FindBlob(Presentation presentation, string reference)
    {
        string digits = reference.StartsWith("blob:", StringComparison.Ordinal) ? reference["blob:".Length..] : reference;
        if (digits.Length is < 8 or > 64 || !digits.All(char.IsAsciiHexDigit))
        {
            return null;
        }

        BlobId[] found = [.. presentation.Blobs.GetIds().Where(id => id.ToString().StartsWith(digits, StringComparison.OrdinalIgnoreCase)).Take(2)];
        return found.Length == 1 ? found[0] : null;
    }

    private static Hyperlink? Build(SetHyperlinkOperation operation, ApplyContext context)
    {
        if (operation.Link is not { } link)
        {
            return null;
        }

        Hyperlink made = link.Effective!.Value switch
        {
            HyperlinkKind.Url => Hyperlink.ToUrl(link.Url!, link.AllowUnsafeScheme ?? false),
            HyperlinkKind.Slide => Hyperlink.ToSlide(
                FindSlide(context.Presentation, TextTargets.Parse(context.Presentation, context.Aliases, context.OperationIndex, link.Slide))
                ?? throw new InvalidOperationException("The slide of the link does not exist; its validator should have rejected it.")),
            HyperlinkKind.NextSlide => Hyperlink.NextSlide,
            HyperlinkKind.PreviousSlide => Hyperlink.PreviousSlide,
            HyperlinkKind.FirstSlide => Hyperlink.FirstSlide,
            HyperlinkKind.LastSlide => Hyperlink.LastSlide,
            HyperlinkKind.LastViewedSlide or HyperlinkKind.LastViewed => Hyperlink.LastViewedSlide,
            HyperlinkKind.EndShow => Hyperlink.EndShow,
            HyperlinkKind.CustomShow => Hyperlink.ToCustomShow(context.Presentation.CustomShows.FindById(link.CustomShow!.Value)!, link.ReturnAfter ?? false),
            HyperlinkKind.File => Hyperlink.OpenFile(link.Path!),
            HyperlinkKind.Presentation => Hyperlink.OpenPresentation(link.Path!, link.SlideIndex),
            HyperlinkKind.Macro => Hyperlink.RunMacro(link.Macro!),
            HyperlinkKind.Program => Hyperlink.RunProgram(link.Path!),
            HyperlinkKind.OleVerb => Hyperlink.InvokeOleVerb(link.Verb!.Value),
            HyperlinkKind.Media => Hyperlink.StartStopMedia,
            _ => Hyperlink.None,
        };
        HyperlinkSound? sound = null;
        if (link.Sound is { } reference)
        {
            using var copy = new System.IO.MemoryStream();
            using (System.IO.Stream stream = context.Presentation.Blobs.Get(FindBlob(context.Presentation, reference)!.Value).OpenRead())
            {
                stream.CopyTo(copy);
            }

            sound = HyperlinkSound.FromWav("sound.wav", copy.ToArray());
        }

        return made with
        {
            Tooltip = operation.Tooltip ?? link.Tooltip,
            HighlightClick = operation.HighlightClick ?? link.HighlightClick ?? false,
            TargetFrame = link.TargetFrame,
            History = link.History ?? true,
            EndSounds = link.EndSounds ?? false,
            Sound = sound,
            ColorSource = link.ColorSource == HyperlinkColor.Text ? HyperlinkColorSource.Text : HyperlinkColorSource.Theme,
        };
    }
}
internal sealed class HyperlinkEventConverter() : JsonStringEnumConverter<HyperlinkEvent>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);


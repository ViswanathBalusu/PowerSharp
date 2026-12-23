// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Text;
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

/// <summary>A jump of the slide show that needs no target.</summary>
[JsonConverter(typeof(HyperlinkJumpConverter))]
public enum HyperlinkJump
{
    /// <summary>The next slide.</summary>
    NextSlide,

    /// <summary>The previous slide.</summary>
    PreviousSlide,

    /// <summary>The first slide.</summary>
    FirstSlide,

    /// <summary>The last slide.</summary>
    LastSlide,

    /// <summary>The slide shown last.</summary>
    LastViewed,

    /// <summary>The end of the show.</summary>
    EndShow,
}

/// <summary>Where a link leads: exactly one of the three members.</summary>
public sealed record HyperlinkLinkJson
{
    /// <summary>Gets the URL to open.</summary>
    public string? Url { get; init; }

    /// <summary>Gets the ref of the slide to jump to.</summary>
    public string? Slide { get; init; }

    /// <summary>Gets the jump of the show.</summary>
    public HyperlinkJump? Action { get; init; }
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
    public required HyperlinkLinkJson? Link { get; init; }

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

        int given = (link.Url is null ? 0 : 1) + (link.Slide is null ? 0 : 1) + (link.Action is null ? 0 : 1);
        if (given != 1 || link.Url is { Length: 0 })
        {
            context.Report(ParametersCode, "/link", "A link has exactly one of url, slide and action.", null, ["url", "slide", "action"], given + " members", "Give one of the three, such as { \"url\": \"https://example.com\" }.");
        }
        else if (link.Url is { } url && HyperlinkUrl.HasUnsafeScheme(url))
        {
            context.Report(UnsafeSchemeCode, "/link/url", "The URL has the scheme javascript, vbscript or data, which hyperlinks refuse.", null, ["a safe URL"], "an unsafe scheme", "Use an http, https or mailto address.");
        }
        else if (link.Slide is { } slide && FindSlide(context.Presentation, TextTargets.Parse(context.Presentation, context.Aliases, context.OperationIndex, slide)) is null)
        {
            context.Report(TargetMissingCode, "/link/slide", "The slide of the jump does not exist.", null, ["the ref of a slide"], Primitives.Diagnostics.MessageText.Sanitize(slide), "Describe the deck to get the refs of its slides.");
        }
    }

    private static Slide? FindSlide(Presentation presentation, ElementRef? reference)
    {
        return reference is null ? null : presentation.Slides.FirstOrDefault(slide => ElementRef.Of(slide).Equals(reference));
    }

    private static Hyperlink? Build(SetHyperlinkOperation operation, ApplyContext context)
    {
        if (operation.Link is not { } link)
        {
            return null;
        }

        Hyperlink made = link switch
        {
            { Url: { } url } => Hyperlink.ToUrl(url),
            { Slide: { } slide } => Hyperlink.ToSlide(
                FindSlide(context.Presentation, TextTargets.Parse(context.Presentation, context.Aliases, context.OperationIndex, slide))
                ?? throw new InvalidOperationException("The slide of the link does not exist; its validator should have rejected it.")),
            _ => link.Action!.Value switch
            {
                HyperlinkJump.NextSlide => Hyperlink.NextSlide,
                HyperlinkJump.PreviousSlide => Hyperlink.PreviousSlide,
                HyperlinkJump.FirstSlide => Hyperlink.FirstSlide,
                HyperlinkJump.LastSlide => Hyperlink.LastSlide,
                HyperlinkJump.LastViewed => Hyperlink.LastViewedSlide,
                _ => Hyperlink.EndShow,
            },
        };
        return made with { Tooltip = operation.Tooltip, HighlightClick = operation.HighlightClick ?? false };
    }
}

internal sealed class HyperlinkEventConverter() : JsonStringEnumConverter<HyperlinkEvent>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class HyperlinkJumpConverter() : JsonStringEnumConverter<HyperlinkJump>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

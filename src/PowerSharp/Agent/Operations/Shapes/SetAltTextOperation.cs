// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json.Serialization;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Shapes;

/// <summary>Sets the alternative text of a shape: what a screen reader says for it (spec 09 section 12.3, FR-SHP-430).</summary>
public sealed record SetAltTextOperation() : DeckOperation("setAltText")
{
    /// <summary>Gets the ref of the shape.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the text, at most 4,000 characters; <see langword="null"/> or an empty text removes it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public required string? AltText { get; init; }

    /// <summary>Gets the title of the text, at most 255 characters; an empty one removes it, and <see langword="null"/> leaves it.</summary>
    public string? Title { get; init; }
}

internal static class AltTextOperations
{
    private const int MaxText = 4_000;
    private const int MaxTitle = 255;

    public static void Validate(SetAltTextOperation operation, ValidationContext context)
    {
        CheckLength(context, operation.AltText, MaxText, "/altText");
        CheckLength(context, operation.Title, MaxTitle, "/title");
        if (context.TryResolveTarget(operation.Target, "/target", out Shape? shape) && shape.IsDecorative && !string.IsNullOrEmpty(operation.AltText))
        {
            _ = ShapeOperationErrors.Report(context, "/altText", ShapeOperationErrors.DecorativeWithAltText(), ElementRef.Of(shape).ToString());
        }
    }

    public static void Apply(SetAltTextOperation operation, ApplyContext context)
    {
        Shape shape = context.ResolveTarget<Shape>(operation.Target);
        string? text = NullIfEmpty(operation.AltText);
        string? title = operation.Title is null ? shape.AltTextTitle : NullIfEmpty(operation.Title);
        if (NullIfEmpty(shape.AltText) == text && NullIfEmpty(shape.AltTextTitle) == NullIfEmpty(title))
        {
            return;
        }

        shape.AltText = text;
        shape.AltTextTitle = title;
        context.ReportChanged(ElementRef.Of(shape));
    }

    private static void CheckLength(ValidationContext context, string? value, int most, string pointer)
    {
        if (value?.Length > most)
        {
            context.Report(
                PsaCodes.ValueOutOfRange,
                pointer,
                "The text is too long.",
                null,
                ["at most " + most.ToString(CultureInfo.InvariantCulture) + " characters"],
                value.Length.ToString(CultureInfo.InvariantCulture),
                "Shorten the text; one or two sentences are best.");
        }
    }

    private static string? NullIfEmpty(string? text)
    {
        return string.IsNullOrEmpty(text) ? null : text;
    }
}

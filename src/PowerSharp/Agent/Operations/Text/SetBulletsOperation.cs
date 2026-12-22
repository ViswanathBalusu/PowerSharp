// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.AgentInterface.Operations.Text;

/// <summary>Sets the bullet of paragraphs, or of all paragraphs of a text: its kind, font, color and size (spec 11 section 12.3, FR-TXT-426).</summary>
public sealed record SetBulletsOperation() : DeckOperation("setBullets")
{
    /// <summary>Gets the ref of a paragraph, or of a text, shape or cell for all its paragraphs.</summary>
    public string? Target { get; init; }

    /// <summary>Gets several refs.</summary>
    public IReadOnlyList<string>? Targets { get; init; }

    /// <summary>Gets the bullet.</summary>
    public required BulletJson Bullet { get; init; }

    /// <summary>Gets the text that <see cref="Target"/> is expected to hold, or its beginning.</summary>
    public string? ExpectText { get; init; }

    /// <summary>Gets whether a shape whose text is locked is changed.</summary>
    public bool OverrideLocks { get; init; }
}

internal static class SetBulletsOperations
{
    public static void Validate(SetBulletsOperation operation, ValidationContext context)
    {
        operation.Bullet.Validate(context, "/bullet");
        ParagraphFormatOperations.ValidateTargets(context, operation.Target, operation.Targets, operation.ExpectText, operation.OverrideLocks);
    }

    public static void Apply(SetBulletsOperation operation, ApplyContext context)
    {
        ParagraphFormatOperations.ApplyPatch(context, operation.Target, operation.Targets, operation.Bullet.ToPatch(context));
    }
}

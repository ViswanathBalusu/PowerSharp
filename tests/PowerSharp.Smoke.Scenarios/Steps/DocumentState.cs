// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Smoke.Scenarios.Steps;

/// <summary>The deck that <see cref="DocumentSteps"/> makes, and that the render and PDF steps draw.</summary>
internal sealed class DocumentState
{
    /// <summary>Gets or sets the open deck, from <c>load</c> to <c>save</c>.</summary>
    public Presentation? Presentation { get; set; }

    /// <summary>Gets or sets the number of slides before <c>edit</c>.</summary>
    public int SlideCount { get; set; }

    /// <summary>Gets or sets the SHA-256 of the picture that <c>edit</c> adds.</summary>
    public byte[]? PictureHash { get; set; }

    /// <summary>Gets or sets the file that <c>save</c> writes.</summary>
    public byte[]? Saved { get; set; }
}

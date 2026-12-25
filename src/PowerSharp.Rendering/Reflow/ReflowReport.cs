// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Rendering.Reflow;

/// <summary>What <see cref="ReflowExtensions.ReflowSlides"/> did, and what a person or an agent still has to place (T40.18.03, FR-ENH-121).</summary>
/// <param name="RefittedBodies">The number of text bodies of slides that got other autofit values or another frame.</param>
/// <param name="Unplaced">The shapes that stand badly, in the order of the slides and of the shapes on them.</param>
public sealed record ReflowReport(int RefittedBodies, IReadOnlyList<UnplacedShape> Unplaced)
{
    /// <summary>The code of the warnings.</summary>
    internal const string Code = "PSA4007";

    /// <summary>Gets a warning for each shape.</summary>
    /// <param name="jsonPointer">The pointer of the operation that changed the size.</param>
    /// <returns>The warnings, in the order of <see cref="Unplaced"/>.</returns>
    internal IReadOnlyList<OperationDiagnostic> ToWarnings(string jsonPointer)
    {
        ArgumentNullException.ThrowIfNull(jsonPointer);
        return [.. Unplaced.Select(shape => OperationDiagnostic.Warning(Code, jsonPointer, shape.Describe(), shape.Shape.ToString(), null, null, null))];
    }
}

/// <summary>A shape that lies outside the slide or over a placeholder after the reflow.</summary>
/// <param name="Shape">The shape.</param>
/// <param name="Placeholder">The placeholder that it covers, the one that it covers most when there are several, or <see langword="null"/> when it lies outside the slide.</param>
/// <param name="Share">The part of the shape that lies outside or over the placeholder, from more than 0.1 to 1.</param>
/// <param name="WasSoBefore">Whether it was so before the reflow too, such as a picture that belongs under a title. The author may have wanted it.</param>
public sealed record UnplacedShape(ElementRef Shape, ElementRef? Placeholder, double Share, bool WasSoBefore)
{
    /// <summary>Says it in a sentence.</summary>
    /// <returns>The sentence, independent of the current culture.</returns>
    public string Describe()
    {
        string where = Placeholder is { } placeholder ? "covers the placeholder " + placeholder + " with" : "lies outside the slide with";
        return string.Create(CultureInfo.InvariantCulture, $"The shape {where} {Math.Round(Share * 100)}% of its area{(WasSoBefore ? ", as before the resize." : ".")}");
    }
}

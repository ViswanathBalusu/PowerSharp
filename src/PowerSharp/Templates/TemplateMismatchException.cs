// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Templates;

/// <summary>
/// The exception thrown by code that <c>PowerSharp.Generators</c> made from a template, when the presentation at run time does not have a layout or a placeholder of that template (spec 40 FR-ENH-242).
/// The presentation is not changed then. Build again with the template that the program uses.
/// </summary>
public sealed class TemplateMismatchException : InvalidOperationException
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="message">The message.</param>
    /// <param name="layoutName">The name of the layout in the template.</param>
    /// <param name="placeholderName">The name of the placeholder in the template, or <see langword="null"/> when the layout is missing.</param>
    /// <exception cref="ArgumentNullException"><paramref name="layoutName"/> is <see langword="null"/>.</exception>
    public TemplateMismatchException(string message, string layoutName, string? placeholderName = null)
        : base(message)
    {
        ArgumentNullException.ThrowIfNull(layoutName);
        LayoutName = layoutName;
        PlaceholderName = placeholderName;
    }

    /// <summary>Gets the name of the layout in the template that the code was made from.</summary>
    public string LayoutName { get; }

    /// <summary>Gets the name of the placeholder that is missing or has another type, or <see langword="null"/> when the layout itself is missing.</summary>
    public string? PlaceholderName { get; }
}

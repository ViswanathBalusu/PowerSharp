// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Rendering.Vision;

/// <summary>The pixel budgets that have a name (FR-AIX-176).</summary>
public static class VisionProfiles
{
    /// <summary>The name of the default budget.</summary>
    public const string StandardName = "standard";

    /// <summary>Gets the default budget: 1,568 pixels for the long edge and 1.15 megapixels, which common multimodal models take without scaling.</summary>
    public static VisionBudget Standard { get; } = new(1568, 1_150_000);

    /// <summary>Gets the names of the budgets.</summary>
    public static IReadOnlyList<string> Names { get; } = [StandardName];

    /// <summary>Finds a budget by its name.</summary>
    /// <param name="name">The name; upper and lower case are different.</param>
    /// <returns>The budget.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">No budget has the name.</exception>
    public static VisionBudget Get(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name == StandardName
            ? Standard
            : throw new ArgumentException("There is no vision profile of that name. The names are: " + string.Join(", ", Names) + ".", nameof(name));
    }
}

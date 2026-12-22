// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Shapes;

namespace PowerSharp;

// The default names of new shapes (spec 09 section 6.16, T09.08.04).
public sealed partial class Presentation
{
    private ShapeNamingOptions _shapeNaming = ShapeNamingOptions.Default;

    /// <summary>
    /// Gets or sets the display names that the names of new shapes are made of; by default the English names of PowerPoint. It applies to the shapes added from then on.
    /// </summary>
    /// <remarks>It is a setting of the editing session and not content: it is not saved, and setting it changes neither <see cref="Version"/> nor the undo history.</remarks>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public ShapeNamingOptions ShapeNaming
    {
        get => Volatile.Read(ref _shapeNaming);
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            Volatile.Write(ref _shapeNaming, value);
        }
    }
}

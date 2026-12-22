// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Shapes;

/// <summary>
/// Writes the <c>mc:Fallback</c> of an <c>mc:AlternateContent</c> shape again from the model when the shape of its selected <c>mc:Choice</c> changed (spec 09 section 5.6,
/// SR-SHP-071): the fallback generator that the chapter owning a kind of shape provides, for example a picture of a 3D model (spec 15) or of an ink drawing. A kind without a
/// generator keeps its old fallback, with the edits of SR-SHP-072 patched in, and the save reports <c>PS0905</c> once.
/// </summary>
/// <remarks>
/// <see cref="AlternateContentShapeWriter"/> calls the generator registered for the <see cref="Shape.Kind"/> of the modeled shape (<see cref="FallbackGeneratorTable"/>, reached
/// through <see cref="ShapeTreeWriteSeams.FallbackGenerators"/>) after it has written the start tag of the first <c>mc:Fallback</c> of the block, with that element's attributes
/// as read; the generator writes the content of the element (usually one shape element, whose <c>cNvPr@id</c> is the ID of the modeled shape) through
/// <see cref="ShapeWriteServices.Writer"/>. It is called only when a <c>mc:Choice</c> is the selected branch and the block has a <c>mc:Fallback</c>; when the fallback itself
/// is the selected branch, the shape writer regenerates it from the model.
/// </remarks>
internal interface IFallbackGenerator
{
    /// <summary>Writes the content of the <c>mc:Fallback</c> of a modified shape.</summary>
    /// <param name="services">The services of the shape-tree write; <see cref="ShapeWriteServices.Writer"/> is inside the open <c>mc:Fallback</c> element.</param>
    /// <param name="shape">The modeled shape of the selected <c>mc:Choice</c>; <see cref="Shape.AlternateContent"/> describes its block.</param>
    /// <returns>
    /// <see langword="true"/> when the generator wrote the fallback; <see langword="false"/>, before anything was written, to keep the old fallback (which then counts as stale).
    /// </returns>
    bool WriteFallback(ShapeWriteServices services, Shape shape);

    /// <summary>Returns whether the fallback is written although the shape did not change, for example because a save option asks for another one.</summary>
    /// <param name="services">The services of the write.</param>
    /// <param name="shape">The modeled shape.</param>
    /// <returns><see langword="true"/> to write the block.</returns>
    bool MustWrite(ShapeWriteServices services, Shape shape)
    {
        return false;
    }

    /// <summary>Writes the content of the fallback of a block that has none.</summary>
    /// <param name="services">The services of the write, inside the open <c>mc:Fallback</c> element.</param>
    /// <param name="shape">The modeled shape.</param>
    void WriteMissingFallback(ShapeWriteServices services, Shape shape)
    {
    }

    /// <summary>Returns whether a block without a fallback gets one (<see cref="WriteMissingFallback"/>).</summary>
    /// <param name="shape">The modeled shape.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    bool NeedsFallback(Shape shape)
    {
        return false;
    }
}

/// <summary>The fallback generators of the shape-tree writer, one per shape kind (SR-SHP-071). Nothing is registered at first.</summary>
internal sealed class FallbackGeneratorTable
{
    private readonly Dictionary<ShapeKind, IFallbackGenerator> _generators = [];

    /// <summary>Gets the number of kinds with a generator.</summary>
    public int Count => _generators.Count;

    /// <summary>Registers the generator of a kind of shape.</summary>
    /// <param name="kind">The kind of the modeled shape, the one of the selected <c>mc:Choice</c>.</param>
    /// <param name="generator">The generator.</param>
    /// <returns>This table, for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="generator"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="kind"/> is not a defined kind.</exception>
    /// <exception cref="InvalidOperationException">A generator is registered for the kind already.</exception>
    public FallbackGeneratorTable Register(ShapeKind kind, IFallbackGenerator generator)
    {
        ArgumentNullException.ThrowIfNull(generator);
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentException("The kind is not a defined shape kind.", nameof(kind));
        }

        if (!_generators.TryAdd(kind, generator))
        {
            throw new InvalidOperationException("A fallback generator for shapes of kind " + kind + " is registered already.");
        }

        return this;
    }

    /// <summary>Gets the generator of a kind.</summary>
    /// <param name="kind">The kind of the modeled shape.</param>
    /// <param name="generator">The generator, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when a generator is registered for the kind.</returns>
    public bool TryGet(ShapeKind kind, [NotNullWhen(true)] out IFallbackGenerator? generator)
    {
        return _generators.TryGetValue(kind, out generator);
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Equations;

/// <summary>
/// The content of one argument of a structure as the builders of <see cref="MathBuilder"/> take it: a string (one math run), a single
/// node or a detached zone whose nodes become the content (spec 19 section 3.4, FR-MTH-091).
/// </summary>
/// <remarks>
/// <para>
/// A spec converts implicitly from <see cref="string"/>, <see cref="MathNode"/> and <see cref="MathZone"/>, so a formula reads like
/// itself: <c>MathBuilder.Fraction("a", MathBuilder.Sqrt("b"))</c>. A string becomes a new math run when it is converted, so each
/// conversion makes a fresh node. A node or a zone that a spec holds is moved into the argument by the builder: it must be detached,
/// and a builder that refuses it changes none of its inputs (FR-MTH-095).
/// </para>
/// <para>
/// <c>default(MathSpec)</c> is the empty content: an argument without nodes.
/// </para>
/// </remarks>
public readonly struct MathSpec : IEquatable<MathSpec>
{
    // A MathNode or a MathZone; null for the empty content.
    private readonly object? _content;

    private MathSpec(object content)
    {
        _content = content;
    }

    /// <summary>Gets a value indicating whether the spec holds no content: <c>default(MathSpec)</c>.</summary>
    public bool IsEmpty => _content is null;

    /// <summary>Gets the single node that the spec holds, or <see langword="null"/> for a zone and for the empty content.</summary>
    internal MathNode? Node => _content as MathNode;

    /// <summary>Gets the zone that the spec holds, or <see langword="null"/> for a node and for the empty content.</summary>
    internal MathZone? Zone => _content as MathZone;

    /// <summary>Converts a string to a spec that holds one new math run with that text.</summary>
    /// <param name="text">The run text; it may be empty.</param>
    /// <returns>The spec.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> is not valid math run text (see <see cref="MathRun.Text"/>).</exception>
    public static implicit operator MathSpec(string text)
    {
        return FromText(text);
    }

    /// <summary>Converts a node to a spec that holds it.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The spec.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    public static implicit operator MathSpec(MathNode node)
    {
        return FromNode(node);
    }

    /// <summary>Converts a zone to a spec whose content is the nodes of the zone.</summary>
    /// <param name="zone">The zone.</param>
    /// <returns>The spec.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="zone"/> is <see langword="null"/>.</exception>
    public static implicit operator MathSpec(MathZone zone)
    {
        return FromZone(zone);
    }

    /// <summary>Tests two specs for the same content: the same node or the same zone, or both empty.</summary>
    /// <param name="left">The first spec.</param>
    /// <param name="right">The second spec.</param>
    /// <returns><see langword="true"/> when both hold the same object.</returns>
    public static bool operator ==(MathSpec left, MathSpec right)
    {
        return left.Equals(right);
    }

    /// <summary>Tests two specs for different content.</summary>
    /// <param name="left">The first spec.</param>
    /// <param name="right">The second spec.</param>
    /// <returns><see langword="true"/> when the specs do not hold the same object.</returns>
    public static bool operator !=(MathSpec left, MathSpec right)
    {
        return !left.Equals(right);
    }

    /// <summary>Creates a spec that holds one new math run with <paramref name="text"/>.</summary>
    /// <param name="text">The run text; it may be empty.</param>
    /// <returns>The spec.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> is not valid math run text (see <see cref="MathRun.Text"/>).</exception>
    public static MathSpec FromText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new MathSpec(new MathRun(text));
    }

    /// <summary>Creates a spec that holds <paramref name="node"/>.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The spec.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    public static MathSpec FromNode(MathNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return new MathSpec(node);
    }

    /// <summary>Creates a spec whose content is the nodes of <paramref name="zone"/>.</summary>
    /// <param name="zone">The zone.</param>
    /// <returns>The spec.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="zone"/> is <see langword="null"/>.</exception>
    public static MathSpec FromZone(MathZone zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        return new MathSpec(zone);
    }

    /// <inheritdoc/>
    public bool Equals(MathSpec other)
    {
        return ReferenceEquals(_content, other._content);
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return obj is MathSpec other && Equals(other);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return _content is null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(_content);
    }
}

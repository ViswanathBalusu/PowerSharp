// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.AgentInterface;

/// <summary>
/// The scope that starts an element ref (spec 38 section 4.1): the deck, a slide, layout, master, notes slide or section by id, the notes
/// or handout master, an image by content hash or a theme by name.
/// </summary>
/// <remarks>
/// <para>
/// Ids are unsigned 32-bit file ids written as decimal digits without leading zeros (<c>slide:257</c>). An image hash is 8 to 64
/// lowercase hexadecimal digits, the prefix of the SHA-256 blob id (<c>image:1a2b3c4d</c>). A theme name is a non-empty run of ASCII
/// letters, digits, <c>-</c>, <c>_</c> and <c>.</c>.
/// </para>
/// <para><c>default(RefScope)</c> is <see cref="Deck"/>. <see cref="ToString"/> returns the canonical text of the scope.</para>
/// </remarks>
public readonly struct RefScope : IEquatable<RefScope>
{
    private readonly uint _id;
    private readonly string? _name;

    private RefScope(RefScopeKind kind, uint id, string? name)
    {
        Kind = kind;
        _id = id;
        _name = name;
    }

    /// <summary>Gets the scope of the whole presentation, <c>deck</c>.</summary>
    public static RefScope Deck => default;

    /// <summary>Gets the scope of the notes master, <c>notesMaster</c>.</summary>
    public static RefScope NotesMaster => new(RefScopeKind.NotesMaster, 0, null);

    /// <summary>Gets the scope of the handout master, <c>handoutMaster</c>.</summary>
    public static RefScope HandoutMaster => new(RefScopeKind.HandoutMaster, 0, null);

    /// <summary>Gets the kind of the scope.</summary>
    public RefScopeKind Kind { get; }

    /// <summary>Gets the id of a slide, layout, master, notes or section scope; 0 for other kinds.</summary>
    public uint Id => _id;

    /// <summary>Gets the hash of an image scope or the name of a theme scope; <see langword="null"/> for other kinds.</summary>
    public string? Name => _name;

    /// <summary>Creates the scope of a slide, <c>slide:</c><paramref name="id"/>.</summary>
    /// <param name="id">The slide id, <c>p:sldId@id</c>.</param>
    /// <returns>The scope.</returns>
    public static RefScope Slide(uint id)
    {
        return new RefScope(RefScopeKind.Slide, id, null);
    }

    /// <summary>Creates the scope of a slide layout, <c>layout:</c><paramref name="id"/>.</summary>
    /// <param name="id">The layout id.</param>
    /// <returns>The scope.</returns>
    public static RefScope Layout(uint id)
    {
        return new RefScope(RefScopeKind.Layout, id, null);
    }

    /// <summary>Creates the scope of a slide master, <c>master:</c><paramref name="id"/>.</summary>
    /// <param name="id">The master id.</param>
    /// <returns>The scope.</returns>
    public static RefScope Master(uint id)
    {
        return new RefScope(RefScopeKind.Master, id, null);
    }

    /// <summary>Creates the scope of the notes slide of a slide, <c>notes:</c><paramref name="id"/>.</summary>
    /// <param name="id">The id of the slide that owns the notes.</param>
    /// <returns>The scope.</returns>
    public static RefScope Notes(uint id)
    {
        return new RefScope(RefScopeKind.Notes, id, null);
    }

    /// <summary>Creates the scope of a section, <c>section:</c><paramref name="id"/>.</summary>
    /// <param name="id">The section id.</param>
    /// <returns>The scope.</returns>
    public static RefScope Section(uint id)
    {
        return new RefScope(RefScopeKind.Section, id, null);
    }

    /// <summary>Creates the scope of an image, <c>image:</c><paramref name="hash"/>.</summary>
    /// <param name="hash">8 to 64 lowercase hexadecimal digits: the prefix of the image's blob id.</param>
    /// <returns>The scope.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="hash"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="hash"/> is not 8 to 64 lowercase hexadecimal digits.</exception>
    public static RefScope Image(string hash)
    {
        ArgumentNullException.ThrowIfNull(hash);
        if (!RefGrammar.IsImageHash(hash))
        {
            throw new ArgumentException("An image hash is 8 to 64 lowercase hexadecimal digits, for example 1a2b3c4d.", nameof(hash));
        }

        return new RefScope(RefScopeKind.Image, 0, hash);
    }

    /// <summary>Creates the scope of a theme, <c>theme:</c><paramref name="name"/>.</summary>
    /// <param name="name">The theme name: ASCII letters, digits, <c>-</c>, <c>_</c> and <c>.</c>.</param>
    /// <returns>The scope.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is empty or has a character outside that set.</exception>
    public static RefScope Theme(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!RefGrammar.IsRun(name, RefGrammar.IsThemeNameChar))
        {
            throw new ArgumentException("A theme name in a ref is a non-empty run of ASCII letters, digits, '-', '_' and '.'.", nameof(name));
        }

        return new RefScope(RefScopeKind.Theme, 0, name);
    }

    /// <summary>Tells whether two scopes are equal.</summary>
    /// <param name="left">The left scope.</param>
    /// <param name="right">The right scope.</param>
    /// <returns><see langword="true"/> when they have the same kind, id and name.</returns>
    public static bool operator ==(RefScope left, RefScope right)
    {
        return left.Equals(right);
    }

    /// <summary>Tells whether two scopes differ.</summary>
    /// <param name="left">The left scope.</param>
    /// <param name="right">The right scope.</param>
    /// <returns><see langword="true"/> when they differ in kind, id or name.</returns>
    public static bool operator !=(RefScope left, RefScope right)
    {
        return !left.Equals(right);
    }

    /// <summary>Tells whether this scope equals another: same kind, id and name (ordinal).</summary>
    /// <param name="other">The other scope.</param>
    /// <returns><see langword="true"/> when they are equal.</returns>
    public bool Equals(RefScope other)
    {
        return Kind == other.Kind && _id == other._id && string.Equals(_name, other._name, StringComparison.Ordinal);
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return obj is RefScope other && Equals(other);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(Kind, _id, _name is null ? 0 : string.GetHashCode(_name, StringComparison.Ordinal));
    }

    /// <summary>Returns the canonical text of the scope, for example <c>slide:257</c> or <c>notesMaster</c>.</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        return string.Create(FormattedLength, this, static (span, scope) => scope.WriteTo(span));
    }

    /// <summary>Gets the length of the canonical text.</summary>
    internal int FormattedLength
    {
        get
        {
            int length = RefGrammar.NameOf(Kind).Length;
            if (RefGrammar.HasId(Kind))
            {
                length += 1 + RefGrammar.DigitCount(_id);
            }
            else if (_name is not null)
            {
                length += 1 + _name.Length;
            }

            return length;
        }
    }

    /// <summary>Creates a scope from parts that the parser has validated.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="id">The id, or 0.</param>
    /// <param name="name">The name, or <see langword="null"/>.</param>
    /// <returns>The scope.</returns>
    internal static RefScope CreateUnchecked(RefScopeKind kind, uint id, string? name)
    {
        return new RefScope(kind, id, name);
    }

    /// <summary>Writes the canonical text.</summary>
    /// <param name="destination">The span, at least <see cref="FormattedLength"/> long.</param>
    /// <returns>The number of characters written.</returns>
    internal int WriteTo(Span<char> destination)
    {
        int written = RefGrammar.Write(destination, RefGrammar.NameOf(Kind));
        if (RefGrammar.HasId(Kind))
        {
            destination[written++] = ':';
            written += RefGrammar.WriteDigits(destination[written..], _id);
        }
        else if (_name is not null)
        {
            destination[written++] = ':';
            written += RefGrammar.Write(destination[written..], _name);
        }

        return written;
    }
}

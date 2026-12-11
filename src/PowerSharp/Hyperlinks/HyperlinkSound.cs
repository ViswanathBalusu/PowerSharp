// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp;

/// <summary>
/// The sound a <see cref="Hyperlink"/> plays when it is activated (<c>a:snd</c>, spec 07 FR-DOM-226, SR-DOM-083): the name of
/// the sound, the embedded WAV data and whether it is one of the sounds that ship with the application.
/// </summary>
/// <remarks>
/// <para>
/// The value is immutable and compares by content: two sounds are equal when their names, built-in flags and WAV bytes are
/// equal. The data is copied when the sound is created, so changing the caller's array later does not change the sound.
/// </para>
/// <para>
/// The WAV data is held in memory for now; it moves into the blob store (spec 01 section 6.5) with the PPTX mapping of
/// hyperlinks (T07.07.05), which writes it as an audio part related from the hyperlink.
/// </para>
/// </remarks>
public sealed class HyperlinkSound : IEquatable<HyperlinkSound>
{
    private readonly byte[] _data;

    private HyperlinkSound(string name, byte[] data, bool builtIn)
    {
        Name = name;
        _data = data;
        BuiltIn = builtIn;
    }

    /// <summary>Gets the name of the sound (<c>a:snd@name</c>), normally the file name such as <c>applause.wav</c>. May be empty.</summary>
    public string Name { get; }

    /// <summary>Gets a value indicating whether the sound is one of the application's built-in sounds (<c>a:snd@builtIn</c>); it round-trips unchanged.</summary>
    public bool BuiltIn { get; }

    /// <summary>Gets the embedded WAV data.</summary>
    public ReadOnlyMemory<byte> Data => _data;

    /// <summary>Creates a sound from WAV data.</summary>
    /// <param name="name">The name of the sound.</param>
    /// <param name="wav">The WAV data; it is copied.</param>
    /// <param name="builtIn">Whether the sound is one of the application's built-in sounds.</param>
    /// <returns>The sound.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="wav"/> is empty.</exception>
    public static HyperlinkSound FromWav(string name, ReadOnlyMemory<byte> wav, bool builtIn = false)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (wav.IsEmpty)
        {
            throw new ArgumentException("The WAV data of a hyperlink sound must not be empty.", nameof(wav));
        }

        return new HyperlinkSound(name, wav.ToArray(), builtIn);
    }

    /// <summary>Returns whether <paramref name="other"/> has the same name, built-in flag and WAV bytes.</summary>
    /// <param name="other">The sound to compare with.</param>
    /// <returns><see langword="true"/> when the sounds are equal.</returns>
    public bool Equals(HyperlinkSound? other)
    {
        return other is not null
            && (ReferenceEquals(this, other)
                || (BuiltIn == other.BuiltIn
                    && string.Equals(Name, other.Name, StringComparison.Ordinal)
                    && _data.AsSpan().SequenceEqual(other._data)));
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return Equals(obj as HyperlinkSound);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        hash.Add(Name, StringComparer.Ordinal);
        hash.Add(BuiltIn);
        hash.AddBytes(_data);
        return hash.ToHashCode();
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        return "HyperlinkSound { Name = " + Name + ", BuiltIn = " + BuiltIn + ", Length = " + _data.Length + " }";
    }
}

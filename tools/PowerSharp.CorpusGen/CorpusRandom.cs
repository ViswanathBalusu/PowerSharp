// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.CorpusGen;

/// <summary>SplitMix64: a small pseudo-random generator whose sequence does not depend on the runtime version, so that a seed gives the same deck.</summary>
public sealed class CorpusRandom(ulong seed)
{
    private ulong _state = seed;

    /// <summary>The next 64 bits.</summary>
    public ulong NextUInt64()
    {
        _state += 0x9E3779B97F4A7C15UL;
        ulong value = _state;
        value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9UL;
        value = (value ^ (value >> 27)) * 0x94D049BB133111EBUL;
        return value ^ (value >> 31);
    }

    /// <summary>A number from 0 to <paramref name="exclusiveMaximum"/> minus 1.</summary>
    public int Next(int exclusiveMaximum)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(exclusiveMaximum);
        return (int)(NextUInt64() % (ulong)exclusiveMaximum);
    }

    /// <summary>Words of lower-case Latin letters with exactly <paramref name="glyphs"/> characters that are not spaces.</summary>
    public string Words(int glyphs)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(glyphs);
        char[] text = new char[glyphs + (Math.Max(glyphs - 1, 0) / 5)];
        int written = 0;
        for (int i = 0; i < glyphs; i++)
        {
            if (i > 0 && i % 5 == 0)
            {
                text[written++] = ' ';
            }

            text[written++] = (char)('a' + Next(26));
        }

        return new string(text);
    }
}

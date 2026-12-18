// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Text.Unicode;

/// <summary>Which code points belong to which <see cref="SegmentationScript"/>: the blocks of the four scripts.</summary>
internal static class SegmentationScripts
{
    /// <summary>The number of values of <see cref="SegmentationScript"/>.</summary>
    internal const int Count = 4;

    private const int ZeroWidthNonJoiner = 0x200C;
    private const int ZeroWidthJoiner = 0x200D;

    /// <summary>Finds the script whose block holds a code point.</summary>
    /// <param name="codePoint">The code point.</param>
    /// <param name="script">Receives the script.</param>
    /// <returns><see langword="true"/> when the code point is inside the block of one of the four scripts.</returns>
    internal static bool TryGetScript(int codePoint, out SegmentationScript script)
    {
        switch (codePoint)
        {
            case >= 0x0E00 and <= 0x0E7F:
                script = SegmentationScript.Thai;
                return true;
            case >= 0x0E80 and <= 0x0EFF:
                script = SegmentationScript.Lao;
                return true;
            case >= 0x1780 and <= 0x17FF:
            case >= 0x19E0 and <= 0x19FF:
                script = SegmentationScript.Khmer;
                return true;
            case >= 0x1000 and <= 0x109F:
            case >= 0xA9E0 and <= 0xA9FF:
            case >= 0xAA60 and <= 0xAA7F:
                script = SegmentationScript.Myanmar;
                return true;
            default:
                script = default;
                return false;
        }
    }

    /// <summary>Gets whether a UTF-16 code unit may occur inside a word of a script: it is in the block of the script, or it is a joiner or non-joiner.</summary>
    /// <param name="script">The script.</param>
    /// <param name="character">The code unit.</param>
    /// <returns><see langword="true"/> when a word list of the script may hold the character.</returns>
    internal static bool IsWordCharacter(SegmentationScript script, char character)
    {
        return character is (char)ZeroWidthNonJoiner or (char)ZeroWidthJoiner
            || (TryGetScript(character, out SegmentationScript found) && found == script);
    }

    /// <summary>Gets whether a code point is a zero width joiner or non-joiner, which a run of one of the scripts may contain.</summary>
    /// <param name="codePoint">The code point.</param>
    /// <returns><see langword="true"/> for U+200C and U+200D.</returns>
    internal static bool IsJoinerOrNonJoiner(int codePoint)
    {
        return codePoint is ZeroWidthNonJoiner or ZeroWidthJoiner;
    }
}

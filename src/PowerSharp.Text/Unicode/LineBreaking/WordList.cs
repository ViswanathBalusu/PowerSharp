// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace PowerSharp.Text.Unicode;

/// <summary>
/// An immutable word list of one script that <see cref="DictionarySegmenter"/> searches (chapter 12 section 6.9.1, FR-LYT-116),
/// stored as a compact trie in which equal sub-tries are shared. The word lists of Thai, Lao, Khmer and Myanmar are generated at build
/// time by <c>tools/UnicodeGen/DictionaryGen.cs</c> from the dictionaries of ICU (Unicode License v3) and embedded in the assembly;
/// <see cref="FromWords"/> builds a list from other words, and <see cref="TryLoad"/> reads the serialized form.
/// </summary>
/// <remarks>
/// A word list never changes after it is built, so it is safe to share between threads. Lookups read the node bytes once, never
/// allocate, and cannot read past the data: <see cref="TryLoad"/> checks the whole structure before it accepts a byte array.
/// </remarks>
public sealed class WordList
{
    private const int MaxSerializedLength = int.MaxValue / 2;

    private readonly byte[] _nodes;
    private readonly int _root;
    private readonly int _maxWordLength;
    private readonly char _firstCharacter;
    private readonly byte[] _symbolOf;

    private WordList(SegmentationScript script, int wordCount, int maxWordLength, byte[] nodes, int root, char[] alphabet)
    {
        Script = script;
        WordCount = wordCount;
        _maxWordLength = maxWordLength;
        _nodes = nodes;
        _root = root;
        _firstCharacter = alphabet[0];
        _symbolOf = new byte[alphabet[^1] - alphabet[0] + 1];
        for (int index = 0; index < alphabet.Length; index++)
        {
            _symbolOf[alphabet[index] - _firstCharacter] = (byte)(index + 1);
        }
    }

    /// <summary>Gets the script of the words.</summary>
    public SegmentationScript Script { get; }

    /// <summary>Gets the number of distinct words, as recorded when the list was built.</summary>
    public int WordCount { get; }

    /// <summary>Builds a word list from words.</summary>
    /// <param name="script">The script of the words.</param>
    /// <param name="words">
    /// The words, UTF-16. Empty words are ignored and duplicates are stored once. Every character must be in the block of the script
    /// (or be U+200C or U+200D), a word has at most 255 code units, and the words use at most 255 different characters.
    /// </param>
    /// <returns>The word list.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="words"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="script"/> is not a value of <see cref="SegmentationScript"/>.</exception>
    /// <exception cref="ArgumentException">There is no word, a word is null, too long or has a character outside the script, or the words use too many characters.</exception>
    public static WordList FromWords(SegmentationScript script, IEnumerable<string> words)
    {
        ArgumentNullException.ThrowIfNull(words);
        if ((int)script >= SegmentationScripts.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(script), script, "The script is Thai, Lao, Khmer or Myanmar.");
        }

        List<string> checkedWords = [];
        foreach (string word in words)
        {
            if (word is null)
            {
                throw new ArgumentException("A word is null.", nameof(words));
            }

            foreach (char character in word)
            {
                if (!SegmentationScripts.IsWordCharacter(script, character))
                {
                    throw new ArgumentException("The word \"" + word + "\" has a character outside the " + script + " script.", nameof(words));
                }
            }

            if (word.Length > 0)
            {
                checkedWords.Add(word);
            }
        }

        if (checkedWords.Count == 0)
        {
            throw new ArgumentException("A word list needs at least one word.", nameof(words));
        }

        byte[] data = WordListBuilder.Build((byte)script, checkedWords);
        if (!TryLoad(data, out WordList? list))
        {
            throw new InvalidOperationException("The word list builder produced a word list that does not load.");
        }

        return list;
    }

    /// <summary>Reads a serialized word list: an embedded word list, or the output of the generator.</summary>
    /// <param name="data">The serialized bytes, which are copied.</param>
    /// <param name="list">Receives the word list when the data is valid.</param>
    /// <returns>
    /// <see langword="false"/> when the data is not a word list of this format: a wrong magic number or version, a length that does
    /// not match, an alphabet that is not ascending or not in the block of the script, or a node that points outside the data or
    /// to something that is not a node.
    /// </returns>
    public static bool TryLoad(ReadOnlySpan<byte> data, [NotNullWhen(true)] out WordList? list)
    {
        list = null;
        if (data.Length < WordListBuilder.HeaderSize || data.Length > MaxSerializedLength
            || !data[..4].SequenceEqual(WordListBuilder.Magic) || data[4] != WordListBuilder.FormatVersion
            || data[5] >= SegmentationScripts.Count)
        {
            return false;
        }

        var script = (SegmentationScript)data[5];
        int maxWordLength = data[6];
        int alphabetLength = data[7];
        long wordCount = ReadUInt32(data, 8);
        long nodesLength = ReadUInt32(data, 12);
        long rootOffset = ReadUInt32(data, 16);
        if (alphabetLength == 0 || wordCount > int.MaxValue || nodesLength == 0
            || data.Length != WordListBuilder.HeaderSize + (alphabetLength * 2L) + nodesLength || rootOffset >= nodesLength)
        {
            return false;
        }

        char[] alphabet = new char[alphabetLength];
        for (int index = 0; index < alphabetLength; index++)
        {
            int position = WordListBuilder.HeaderSize + (index * 2);
            alphabet[index] = (char)(data[position] | (data[position + 1] << 8));
            if ((index > 0 && alphabet[index] <= alphabet[index - 1]) || !SegmentationScripts.IsWordCharacter(script, alphabet[index]))
            {
                return false;
            }
        }

        byte[] nodes = data[(WordListBuilder.HeaderSize + (alphabetLength * 2))..].ToArray();
        if (!ValidateNodes(nodes, alphabetLength, (int)rootOffset))
        {
            return false;
        }

        list = new WordList(script, (int)wordCount, maxWordLength, nodes, (int)rootOffset, alphabet);
        return true;
    }

    /// <summary>Finds out whether a word is in the list.</summary>
    /// <param name="word">The word, UTF-16.</param>
    /// <returns><see langword="true"/> when the list has exactly this word.</returns>
    public bool Contains(ReadOnlySpan<char> word)
    {
        if (word.Length == 0 || word.Length > _maxWordLength)
        {
            return false;
        }

        int node = _root;
        foreach (char character in word)
        {
            node = Step(node, character);
            if (node < 0)
            {
                return false;
            }
        }

        return (_nodes[node] & 0x80) != 0;
    }

    /// <summary>Finds the longest word of the list that the text starts with.</summary>
    /// <param name="text">The text, UTF-16.</param>
    /// <returns>The length of the word in code units, or 0 when no word is a prefix of the text.</returns>
    public int LongestPrefixLength(ReadOnlySpan<char> text)
    {
        Span<int> lengths = stackalloc int[WordListBuilder.MaxWordLength];
        int count = CollectPrefixLengths(text, lengths);
        return count == 0 ? 0 : lengths[count - 1];
    }

    /// <summary>Finds the lengths of every word of the list that the text starts with.</summary>
    /// <param name="text">The text, UTF-16.</param>
    /// <param name="lengths">Receives the lengths, ascending; it holds at least 255 entries.</param>
    /// <returns>The number of words found.</returns>
    internal int CollectPrefixLengths(ReadOnlySpan<char> text, Span<int> lengths)
    {
        int count = 0;
        int node = _root;
        int limit = Math.Min(text.Length, _maxWordLength);
        for (int index = 0; index < limit; index++)
        {
            node = Step(node, text[index]);
            if (node < 0)
            {
                break;
            }

            if ((_nodes[node] & 0x80) != 0)
            {
                lengths[count++] = index + 1;
            }
        }

        return count;
    }

    /// <summary>Follows the edge of a character from a node.</summary>
    /// <returns>The offset of the child node, or -1 when the node has no edge for the character.</returns>
    private int Step(int node, char character)
    {
        int relative = character - _firstCharacter;
        if ((uint)relative >= (uint)_symbolOf.Length)
        {
            return -1;
        }

        int symbol = _symbolOf[relative] - 1;
        if (symbol < 0)
        {
            return -1;
        }

        ReadOnlySpan<byte> nodes = _nodes;
        int position = node;
        int count = nodes[position++] & 0x7F;
        if (count == 127)
        {
            count += nodes[position++];
        }

        for (int edge = 0; edge < count; edge++)
        {
            int edgeSymbol = nodes[position++];
            int distance = 0;
            int shift = 0;
            byte next;
            do
            {
                next = nodes[position++];
                distance |= (next & 0x7F) << shift;
                shift += 7;
            }
            while ((next & 0x80) != 0);

            if (edgeSymbol == symbol)
            {
                return node - distance;
            }

            if (edgeSymbol > symbol)
            {
                return -1;
            }
        }

        return -1;
    }

    /// <summary>Checks the node data: every node lies inside the data, its edges ascend and point back to the start of an earlier node, and the root is the last node.</summary>
    private static bool ValidateNodes(byte[] nodes, int alphabetLength, int rootOffset)
    {
        ulong[] starts = new ulong[(nodes.Length + 63) / 64];
        int position = 0;
        int lastStart = -1;
        while (position < nodes.Length)
        {
            int start = position;
            starts[start >> 6] |= 1UL << (start & 63);
            lastStart = start;
            int count = nodes[position++] & 0x7F;
            if (count == 127)
            {
                if (position >= nodes.Length)
                {
                    return false;
                }

                count += nodes[position++];
            }

            int previousSymbol = -1;
            for (int edge = 0; edge < count; edge++)
            {
                if (position >= nodes.Length)
                {
                    return false;
                }

                int symbol = nodes[position++];
                if (symbol >= alphabetLength || symbol <= previousSymbol)
                {
                    return false;
                }

                previousSymbol = symbol;
                long distance = 0;
                int shift = 0;
                byte next;
                do
                {
                    if (position >= nodes.Length || shift > 28)
                    {
                        return false;
                    }

                    next = nodes[position++];
                    distance |= (long)(next & 0x7F) << shift;
                    shift += 7;
                }
                while ((next & 0x80) != 0);

                if (distance < 1 || distance > start)
                {
                    return false;
                }

                int child = start - (int)distance;
                if ((starts[child >> 6] & (1UL << (child & 63))) == 0)
                {
                    return false;
                }
            }
        }

        return lastStart == rootOffset;
    }

    private static uint ReadUInt32(ReadOnlySpan<byte> data, int offset)
    {
        return data[offset] | ((uint)data[offset + 1] << 8) | ((uint)data[offset + 2] << 16) | ((uint)data[offset + 3] << 24);
    }
}

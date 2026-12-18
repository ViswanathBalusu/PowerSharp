// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Text.Unicode;

/// <summary>
/// Packs a word list into the compact trie of <see cref="WordList"/> (chapter 12 section 6.9.1, FR-LYT-116): a trie over the
/// alphabet of the list in which equal sub-tries are stored once (a directed acyclic word graph), built from the sorted words by
/// the incremental algorithm of Daciuk, Mihov, Watson and Watson.
/// </summary>
/// <remarks>
/// <para>
/// The same source file is compiled into the library and into the generator <c>tools/UnicodeGen/DictionaryGen.cs</c>, which writes the
/// word lists of Thai, Lao, Khmer and Myanmar; it depends on the base class library alone. The output is a pure function of the set
/// of words: sorted by ordinal comparison, without duplicates, so the same list gives the same bytes on every machine.
/// </para>
/// <para>
/// Layout (integers little-endian): the magic <c>PSWL</c>; the format version; the script; the length of the longest word; the number
/// of alphabet characters (1 to 255); the number of words (4 bytes); the length of the node data (4 bytes); the offset of the root
/// node in the node data (4 bytes); the alphabet, ascending, 2 bytes per character; the nodes. A node is a header byte (bit 7: a word
/// ends here; bits 0 to 6: the number of edges, where 127 means that 127 plus the next byte is the number), then per edge the alphabet
/// index of the character and the distance back from this node to its child as a base-128 varint. Children precede their parents, so
/// the root is the last node and a distance is always positive.
/// </para>
/// </remarks>
internal static class WordListBuilder
{
    /// <summary>The length of the fixed header.</summary>
    internal const int HeaderSize = 20;

    /// <summary>The longest word, in UTF-16 code units.</summary>
    internal const int MaxWordLength = 255;

    /// <summary>The largest alphabet.</summary>
    internal const int MaxAlphabetLength = 255;

    /// <summary>The format version.</summary>
    internal const byte FormatVersion = 1;

    /// <summary>The first four bytes of every word list.</summary>
    internal static ReadOnlySpan<byte> Magic => "PSWL"u8;

    /// <summary>Builds the bytes of a word list.</summary>
    /// <param name="script">The value of <see cref="SegmentationScript"/> that the word list is for.</param>
    /// <param name="words">The words. Empty words are ignored and duplicates are stored once.</param>
    /// <returns>The serialized word list.</returns>
    /// <exception cref="ArgumentException">A word is longer than 255 code units, or the words use more than 255 different characters.</exception>
    internal static byte[] Build(byte script, IEnumerable<string> words)
    {
        ArgumentNullException.ThrowIfNull(words);
        List<string> sorted = [];
        bool[] used = new bool[char.MaxValue + 1];
        int maxLength = 0;
        foreach (string word in words)
        {
            if (word is null)
            {
                throw new ArgumentException("A word is null.", nameof(words));
            }

            if (word.Length == 0)
            {
                continue;
            }

            if (word.Length > MaxWordLength)
            {
                throw new ArgumentException("A word is longer than " + MaxWordLength + " UTF-16 code units.", nameof(words));
            }

            sorted.Add(word);
            maxLength = Math.Max(maxLength, word.Length);
            foreach (char character in word)
            {
                used[character] = true;
            }
        }

        sorted.Sort(StringComparer.Ordinal);

        List<char> alphabet = [];
        byte[] symbolOf = new byte[char.MaxValue + 1];
        for (int code = 0; code <= char.MaxValue; code++)
        {
            if (used[code])
            {
                if (alphabet.Count == MaxAlphabetLength)
                {
                    throw new ArgumentException("The words use more than " + MaxAlphabetLength + " different characters.", nameof(words));
                }

                symbolOf[code] = (byte)alphabet.Count;
                alphabet.Add((char)code);
            }
        }

        var graph = new Graph();
        int wordCount = 0;
        string? previous = null;
        foreach (string word in sorted)
        {
            if (previous is not null && string.Equals(previous, word, StringComparison.Ordinal))
            {
                continue;
            }

            graph.Add(word, symbolOf);
            previous = word;
            wordCount++;
        }

        graph.Finish();
        return graph.Serialize(script, maxLength, wordCount, alphabet);
    }

    private sealed class Node
    {
        public bool IsWord;
        public int Id = -1;
        public List<byte>? Symbols;
        public List<Node>? Children;

        public int EdgeCount => Symbols?.Count ?? 0;
    }

    /// <summary>The graph under construction: the node of the last word's path is open, every other node is registered once.</summary>
    private sealed class Graph
    {
        private readonly Node _root = new();
        private readonly List<Node> _path = [];
        private readonly List<Node> _registered = [];
        private readonly Dictionary<string, Node> _registry = new(StringComparer.Ordinal);
        private byte[] _previous = [];

        public void Add(string word, byte[] symbolOf)
        {
            byte[] symbols = new byte[word.Length];
            for (int index = 0; index < word.Length; index++)
            {
                symbols[index] = symbolOf[word[index]];
            }

            int common = 0;
            int limit = Math.Min(symbols.Length, _previous.Length);
            while (common < limit && symbols[common] == _previous[common])
            {
                common++;
            }

            Minimize(common);
            Node node = common == 0 ? _root : _path[common - 1];
            for (int index = common; index < symbols.Length; index++)
            {
                var next = new Node();
                node.Symbols ??= [];
                node.Children ??= [];
                node.Symbols.Add(symbols[index]);
                node.Children.Add(next);
                _path.Add(next);
                node = next;
            }

            node.IsWord = true;
            _previous = symbols;
        }

        public void Finish()
        {
            Minimize(0);
            Register(_root);
        }

        public byte[] Serialize(byte script, int maxLength, int wordCount, List<char> alphabet)
        {
            var nodes = new List<byte>();
            int[] offsets = new int[_registered.Count];
            foreach (Node node in _registered)
            {
                int start = nodes.Count;
                offsets[node.Id] = start;
                int count = node.EdgeCount;
                nodes.Add((byte)((node.IsWord ? 0x80 : 0) | Math.Min(count, 127)));
                if (count >= 127)
                {
                    nodes.Add((byte)(count - 127));
                }

                for (int edge = 0; edge < count; edge++)
                {
                    nodes.Add(node.Symbols![edge]);
                    WriteVarint(nodes, start - offsets[node.Children![edge].Id]);
                }
            }

            int rootOffset = offsets[_root.Id];
            byte[] result = new byte[HeaderSize + (alphabet.Count * 2) + nodes.Count];
            Magic.CopyTo(result);
            result[4] = FormatVersion;
            result[5] = script;
            result[6] = (byte)maxLength;
            result[7] = (byte)alphabet.Count;
            WriteUInt32(result, 8, wordCount);
            WriteUInt32(result, 12, nodes.Count);
            WriteUInt32(result, 16, rootOffset);
            int position = HeaderSize;
            foreach (char character in alphabet)
            {
                result[position++] = (byte)(character & 0xFF);
                result[position++] = (byte)(character >> 8);
            }

            nodes.CopyTo(result, position);
            return result;
        }

        /// <summary>Registers the nodes of the last word's path below a depth: the path keeps its first <paramref name="depth"/> nodes.</summary>
        private void Minimize(int depth)
        {
            for (int index = _path.Count - 1; index >= depth; index--)
            {
                Node child = _path[index];
                Node parent = index == 0 ? _root : _path[index - 1];
                parent.Children![^1] = Register(child);
                _path.RemoveAt(index);
            }
        }

        private Node Register(Node node)
        {
            int count = node.EdgeCount;
            char[] key = new char[1 + (count * 3)];
            key[0] = node.IsWord ? '1' : '0';
            for (int edge = 0; edge < count; edge++)
            {
                int child = node.Children![edge].Id;
                key[1 + (edge * 3)] = (char)node.Symbols![edge];
                key[2 + (edge * 3)] = (char)(child & 0xFFFF);
                key[3 + (edge * 3)] = (char)(child >> 16);
            }

            string text = new(key);
            if (_registry.TryGetValue(text, out Node? existing))
            {
                return existing;
            }

            node.Id = _registered.Count;
            _registered.Add(node);
            _registry.Add(text, node);
            return node;
        }
    }

    private static void WriteVarint(List<byte> destination, int value)
    {
        while (value >= 0x80)
        {
            destination.Add((byte)((value & 0x7F) | 0x80));
            value >>= 7;
        }

        destination.Add((byte)value);
    }

    private static void WriteUInt32(byte[] destination, int offset, int value)
    {
        destination[offset] = (byte)value;
        destination[offset + 1] = (byte)(value >> 8);
        destination[offset + 2] = (byte)(value >> 16);
        destination[offset + 3] = (byte)(value >> 24);
    }
}

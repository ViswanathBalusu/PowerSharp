// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace PowerSharp.DeckAsCode;

/// <summary>The files of a deck as code in memory.</summary>
internal sealed partial class DeckCode
{
    /// <summary>The version of the format that this library writes and reads.</summary>
    public const int SchemaVersion = 1;

    /// <summary>The file of the deck itself.</summary>
    public const string DeckFile = "deck.json";

    /// <summary>The folder of the media.</summary>
    public const string MediaFolder = "media";

    /// <summary>The folders of the pages, by <see cref="CodePageKind"/>.</summary>
    public static readonly string[] PageFolders = ["slides", "layouts", "masters", "themes"];

    public required DeckDocumentContract Deck { get; init; }

    /// <summary>Gets the pages by their paths, such as <c>slides/0001-256.json</c>.</summary>
    public required SortedDictionary<string, PageDocumentContract> Pages { get; init; }

    /// <summary>Gets the media by their names, which are the SHA-256 of the content and an extension.</summary>
    public required SortedDictionary<string, ReadOnlyMemory<byte>> Media { get; init; }

    /// <summary>Gets the path of the file of a page.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="index">The zero-based place among the pages of the kind.</param>
    /// <param name="id">The ID.</param>
    public static string PathOf(CodePageKind kind, int index, uint id)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{PageFolders[(int)kind]}/{index + 1:0000}-{id}.json");
    }

    /// <summary>Gets what relationships call a page, such as <c>slide:256</c>.</summary>
    public static string KeyOf(CodePageKind kind, uint id)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{(kind switch { CodePageKind.Slide => "slide", CodePageKind.Layout => "layout", CodePageKind.Master => "master", _ => "theme" })}:{id}");
    }

    /// <summary>Whether a path is one of a page file. No other text is ever put together with a folder.</summary>
    public static bool IsPagePath(string path)
    {
        return PagePath().IsMatch(path);
    }

    /// <summary>Whether a name is one of a media file.</summary>
    public static bool IsMediaName(string name)
    {
        return MediaName().IsMatch(name);
    }

    [GeneratedRegex(@"\A(?:slides|layouts|masters|themes)/[0-9]{4,9}-[0-9]{1,10}\.json\z", RegexOptions.CultureInvariant)]
    private static partial Regex PagePath();

    [GeneratedRegex(@"\A[0-9a-f]{64}\.[a-z0-9]{1,8}\z", RegexOptions.CultureInvariant)]
    private static partial Regex MediaName();
}

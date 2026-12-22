// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Pictures;

namespace PowerSharp.AgentInterface;

/// <summary>The <c>image:</c> scope: a unique hexadecimal prefix of the hash of an image (FR-IMG-650).</summary>
internal static class ImageScopeResolver
{
    private const int Listed = 5;

    public static PresentationImage? Resolve(Presentation presentation, ElementRef reference, out RefError? error)
    {
        error = null;
        string name = reference.Scope.ToString();
        if (presentation.Images.Find(name) is { } image)
        {
            return image;
        }

        string digits = name[(name.IndexOf(':', StringComparison.Ordinal) + 1)..];
        PresentationImage[] all = [.. presentation.Images];
        PresentationImage[] matches = [.. all.Where(candidate => candidate.Id.ToString().StartsWith(digits, StringComparison.OrdinalIgnoreCase))];

        // The closest images share the longest start with the digits.
        IReadOnlyList<string> closest = matches.Length > 1
            ? [.. matches.Take(Listed).Select(static candidate => "image:" + candidate.Id.ToString())]
            : [.. all.OrderByDescending(candidate => Shared(candidate.Id.ToString(), digits)).Take(Listed).Select(static candidate => candidate.Ref)];
        string detail = matches.Length > 1
            ? "More than one image starts with these digits; give more of them."
            : "The deck has no image that starts with these digits.";
        if (closest.Count > 0)
        {
            detail += " Images: " + string.Join(", ", closest) + ".";
        }

        error = new RefError(
            reference,
            -1,
            RefErrorReason.NotFound,
            ElementRef.Deck,
            "The scope '" + name + "' of '" + reference.ToString() + "' does not resolve: " + detail + " The nearest existing ancestor is 'deck'.",
            closest);
        return null;
    }

    private static int Shared(string first, string second)
    {
        int length = 0;
        while (length < first.Length && length < second.Length && char.ToLowerInvariant(first[length]) == char.ToLowerInvariant(second[length]))
        {
            length++;
        }

        return length;
    }
}

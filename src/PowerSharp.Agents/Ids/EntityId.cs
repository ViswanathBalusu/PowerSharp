// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace PowerSharp.Agents;

/// <summary>
/// The form of the IDs that the host makes: a letter for the kind, <c>_</c> and 32 lowercase hexadecimal digits. Names of directories are made of them
/// (FR-AGT-026), so nothing else passes <see cref="Is"/>: no separator, no dot, and no second spelling that a file system that ignores case would take for the same.
/// </summary>
internal static class EntityId
{
    /// <summary>The number of characters of an ID.</summary>
    internal const int Length = 2 + Digits;

    private const int Digits = 32;

    internal static string New(IIdSource source, EntityKind kind)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Letter(kind)}_{source.NextValue(kind):x32}");
    }

    internal static bool Is([NotNullWhen(true)] string? text, EntityKind kind)
    {
        if (text is null || text.Length != Length || text[0] != Letter(kind) || text[1] != '_')
        {
            return false;
        }

        foreach (char c in text.AsSpan(2))
        {
            if (c is not ((>= '0' and <= '9') or (>= 'a' and <= 'f')))
            {
                return false;
            }
        }

        return true;
    }

    private static char Letter(EntityKind kind)
    {
        return kind switch
        {
            EntityKind.Workspace => 'w',
            EntityKind.Thread => 't',
            EntityKind.Message => 'm',
            EntityKind.Run => 'r',
            EntityKind.Interaction => 'i',
            EntityKind.Artifact => 'a',
            EntityKind.Upload => 'u',
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
    }
}

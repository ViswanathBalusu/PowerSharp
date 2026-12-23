// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Agents;

/// <summary>
/// Who a request acts for (spec 41 section 3.1). The hosting application makes it from the authenticated request; a client and a model never choose it.
/// Workspaces, threads, uploads and artifacts belong to one principal and are visible to no other (FR-AGT-020).
/// </summary>
/// <remarks>
/// Only <see cref="Id"/> decides who somebody is. It is compared ordinally: <c>ann</c> and <c>Ann</c> are two principals. <see cref="DisplayName"/> is for
/// people to read. <see cref="ToString"/> shows neither, so that a principal does not get into a log by accident.
/// </remarks>
/// <param name="Id">A stable text that identifies the principal, for example the subject of a token. It is not empty and is well-formed Unicode.</param>
/// <param name="DisplayName">A name for people, or <see langword="null"/>.</param>
/// <exception cref="ArgumentException">A value is empty, too long or not well-formed.</exception>
public sealed record Principal(string Id, string? DisplayName = null)
{
    /// <summary>The most characters of an <see cref="Id"/>.</summary>
    public const int MaxIdLength = 1024;

    /// <summary>The most characters of a <see cref="DisplayName"/>.</summary>
    public const int MaxDisplayNameLength = 256;

    /// <summary>Gets the text that identifies the principal.</summary>
    /// <exception cref="ArgumentException">The value is empty, longer than <see cref="MaxIdLength"/> or not well-formed Unicode.</exception>
    public string Id { get; init => field = RequireId(value); } = RequireId(Id);

    /// <summary>Gets a name for people, or <see langword="null"/>.</summary>
    /// <exception cref="ArgumentException">The value is longer than <see cref="MaxDisplayNameLength"/> or not well-formed Unicode.</exception>
    public string? DisplayName { get; init => field = RequireName(value); } = RequireName(DisplayName);

    /// <summary>Returns the name of the type: the values are personal data and do not belong in a log.</summary>
    /// <returns>The name of the type.</returns>
    public override string ToString()
    {
        return nameof(Principal);
    }

    private static string RequireId(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, nameof(Id));
        return Require(value, MaxIdLength, nameof(Id));
    }

    private static string? RequireName(string? value)
    {
        return value is null ? null : Require(value, MaxDisplayNameLength, nameof(DisplayName));
    }

    // Text with half a surrogate pair has no UTF-8 form of its own: two such IDs would be written, and hashed, as the same bytes.
    private static string Require(string value, int maxLength, string name)
    {
        if (value.Length > maxLength)
        {
            throw new ArgumentException("The value is too long.", name);
        }

        return HostText.IsWellFormed(value) ? value : throw new ArgumentException("The value is not well-formed Unicode text.", name);
    }
}

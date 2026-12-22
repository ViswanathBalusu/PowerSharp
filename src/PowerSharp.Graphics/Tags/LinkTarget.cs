// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.Graphics.Tags;

/// <summary>What kind of thing a <see cref="LinkTarget"/> leads to. The values are those of the binary encoding (docs/formats/psdl.md).</summary>
public enum LinkTargetKind
{
    /// <summary>A URI.</summary>
    Uri = 0,

    /// <summary>A page of the output.</summary>
    Page = 1,

    /// <summary>A jump that depends on the page that is shown.</summary>
    NamedAction = 2,

    /// <summary>A new e-mail message.</summary>
    Email = 3,
}

/// <summary>The jumps of a <see cref="LinkTarget"/> that name no page. The values are those of the binary encoding (docs/formats/psdl.md).</summary>
public enum NamedAction
{
    /// <summary>The next page.</summary>
    NextPage = 0,

    /// <summary>The page before.</summary>
    PreviousPage = 1,

    /// <summary>The first page.</summary>
    FirstPage = 2,

    /// <summary>The last page.</summary>
    LastPage = 3,

    /// <summary>The end of the slide show.</summary>
    EndShow = 4,
}

/// <summary>
/// Where a <c>Link</c> command leads (spec 03 section 4.8). It is the resource that the command refers to by its <c>LinkId</c>.
/// </summary>
/// <remarks>
/// <see cref="Kind"/> tells which of the other properties have a value. A target is immutable and compares by value, text ordinally. A URI is kept as
/// it was given: whoever writes it into a file decides which schemes are safe there.
/// </remarks>
public sealed class LinkTarget : IEquatable<LinkTarget>
{
    private LinkTarget(LinkTargetKind kind, string? screenTip)
    {
        Kind = kind;
        ScreenTip = screenTip;
    }

    /// <summary>Gets what the link leads to.</summary>
    public LinkTargetKind Kind { get; }

    /// <summary>Gets the URI, for <see cref="LinkTargetKind.Uri"/>.</summary>
    public string? Uri { get; private init; }

    /// <summary>Gets the zero-based index of the page in the output, for <see cref="LinkTargetKind.Page"/>.</summary>
    public int? PageIndex { get; private init; }

    /// <summary>Gets the jump, for <see cref="LinkTargetKind.NamedAction"/>.</summary>
    public NamedAction? Action { get; private init; }

    /// <summary>Gets the address, for <see cref="LinkTargetKind.Email"/>; it can be empty when the message has only a subject.</summary>
    public string? EmailAddress { get; private init; }

    /// <summary>Gets the subject of the message, for <see cref="LinkTargetKind.Email"/>, or <see langword="null"/> for none.</summary>
    public string? EmailSubject { get; private init; }

    /// <summary>Gets the text that is shown while the pointer is over the link, or <see langword="null"/> for none.</summary>
    public string? ScreenTip { get; }

    /// <summary>Creates a target that opens a URI.</summary>
    /// <param name="uri">The URI, relative ones included.</param>
    /// <param name="screenTip">The text that is shown while the pointer is over the link, or <see langword="null"/>.</param>
    /// <returns>The target.</returns>
    /// <exception cref="ArgumentException"><paramref name="uri"/> is empty.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="uri"/> is <see langword="null"/>.</exception>
    public static LinkTarget ToUri(string uri, string? screenTip = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(uri);
        return new LinkTarget(LinkTargetKind.Uri, screenTip) { Uri = uri };
    }

    /// <summary>Creates a target that shows a page of the output.</summary>
    /// <param name="pageIndex">The zero-based index of the page.</param>
    /// <param name="screenTip">The text that is shown while the pointer is over the link, or <see langword="null"/>.</param>
    /// <returns>The target.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pageIndex"/> is negative.</exception>
    public static LinkTarget ToPage(int pageIndex, string? screenTip = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        return new LinkTarget(LinkTargetKind.Page, screenTip) { PageIndex = pageIndex };
    }

    /// <summary>Creates a target that jumps relative to the page that is shown.</summary>
    /// <param name="action">The jump.</param>
    /// <param name="screenTip">The text that is shown while the pointer is over the link, or <see langword="null"/>.</param>
    /// <returns>The target.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="action"/> is not defined.</exception>
    public static LinkTarget ToAction(NamedAction action, string? screenTip = null)
    {
        return (uint)action > (uint)NamedAction.EndShow
            ? throw new ArgumentOutOfRangeException(nameof(action), (int)action, "The value is not a defined NamedAction.")
            : new LinkTarget(LinkTargetKind.NamedAction, screenTip) { Action = action };
    }

    /// <summary>Creates a target that starts an e-mail message.</summary>
    /// <param name="address">The address without <c>mailto:</c>, not percent-encoded.</param>
    /// <param name="subject">The subject, not percent-encoded, or <see langword="null"/> for none.</param>
    /// <param name="screenTip">The text that is shown while the pointer is over the link, or <see langword="null"/>.</param>
    /// <returns>The target.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="address"/> is <see langword="null"/>.</exception>
    public static LinkTarget ToEmail(string address, string? subject = null, string? screenTip = null)
    {
        ArgumentNullException.ThrowIfNull(address);
        return new LinkTarget(LinkTargetKind.Email, screenTip) { EmailAddress = address, EmailSubject = subject };
    }

    /// <summary>Tells whether two targets are equal.</summary>
    /// <param name="left">The first target, or <see langword="null"/>.</param>
    /// <param name="right">The second target, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when both are <see langword="null"/> or equal.</returns>
    public static bool operator ==(LinkTarget? left, LinkTarget? right)
    {
        return left is null ? right is null : left.Equals(right);
    }

    /// <summary>Tells whether two targets differ.</summary>
    /// <param name="left">The first target, or <see langword="null"/>.</param>
    /// <param name="right">The second target, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the targets are not equal.</returns>
    public static bool operator !=(LinkTarget? left, LinkTarget? right)
    {
        return !(left == right);
    }

    /// <summary>Tells whether another target leads to the same place and has the same screen tip.</summary>
    /// <param name="other">The other target, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the targets are equal.</returns>
    public bool Equals(LinkTarget? other)
    {
        return other is not null
            && Kind == other.Kind
            && PageIndex == other.PageIndex
            && Action == other.Action
            && string.Equals(Uri, other.Uri, StringComparison.Ordinal)
            && string.Equals(EmailAddress, other.EmailAddress, StringComparison.Ordinal)
            && string.Equals(EmailSubject, other.EmailSubject, StringComparison.Ordinal)
            && string.Equals(ScreenTip, other.ScreenTip, StringComparison.Ordinal);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj)
    {
        return obj is LinkTarget other && Equals(other);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        return HashCode.Combine(Kind, PageIndex, Action, Uri, EmailAddress, EmailSubject, ScreenTip);
    }

    /// <summary>Formats the target with the invariant culture, for debugging.</summary>
    /// <returns>For example <c>LinkTarget Page 3</c>.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"LinkTarget {Kind} {Uri ?? EmailAddress ?? Action?.ToString() ?? PageIndex?.ToString(CultureInfo.InvariantCulture)}");
    }
}

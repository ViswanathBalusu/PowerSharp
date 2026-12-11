// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Packaging.Opc;

public readonly partial record struct PartName
{
    /// <summary>
    /// Resolves a relative reference, such as the <c>Target</c> of an internal relationship, against this part (FR-PKG-108). The reference is
    /// split at its first <c>#</c> and the fragment is ignored (use <see cref="TryResolve(string, out PartName, out string?)"/> to get it);
    /// the rest is resolved with RFC 3986 clause 5.2 against the folder of this part, and the result must be a valid part name.
    /// </summary>
    /// <param name="relativeReference">The reference: a path relative to the folder of this part (<c>slide1.xml</c>, <c>./slide1.xml</c>,
    /// <c>../media/image1.png</c>), an absolute path (<c>/ppt/slides/slide1.xml</c>), or an empty text, which is this part itself.</param>
    /// <param name="target">The part that the reference denotes, or <c>default</c> when it does not resolve.</param>
    /// <returns>
    /// <see langword="true"/> when the reference resolves to a valid part name. It does not when the reference is <see langword="null"/>, has a
    /// scheme (<c>http:</c>, <c>mailto:</c>) or an authority (<c>//host/x</c>), has a query (<c>?</c>), climbs above the root with <c>..</c>,
    /// ends in a folder (a trailing <c>/</c>, <c>.</c> or <c>..</c>), or the resulting name breaks a rule of <see cref="PartName"/>; or when this
    /// value is <c>default</c>.
    /// </returns>
    /// <remarks>
    /// A reference that climbs above the root is rejected; RFC 3986 clause 5.2.4 would drop the surplus <c>..</c> segments instead. A
    /// percent-encoded dot (<c>%2E</c>) is not a dot segment; as a percent-encoded unreserved character it makes the name invalid (FR-PKG-101).
    /// To resolve the target of a package relationship, which has the package root as its source, resolve it against any part in the root folder
    /// (<c>/x</c>), as the folder is all that matters. The text is read from its end, once, and the work buffer has the fixed size of the longest
    /// part name, so a reference of any length costs no allocation beyond the name.
    /// </remarks>
    public bool TryResolve(string relativeReference, out PartName target)
    {
        return TryResolveCore(relativeReference, out target, out _);
    }

    /// <summary>
    /// Resolves a relative reference like <see cref="TryResolve(string, out PartName)"/> and returns the fragment that was separated from it
    /// (FR-PKG-162).
    /// </summary>
    /// <param name="relativeReference">The reference, which may end in <c>#fragment</c>.</param>
    /// <param name="target">The part that the reference denotes, or <c>default</c> when it does not resolve.</param>
    /// <param name="fragment">
    /// The text after the first <c>#</c> exactly as written (not decoded, without the <c>#</c>; empty for a reference that ends in <c>#</c>), or
    /// <see langword="null"/> when the reference has no <c>#</c> or does not resolve.
    /// </param>
    /// <returns><see langword="true"/> when the part of the reference before the fragment resolves to a valid part name.</returns>
    public bool TryResolve(string relativeReference, out PartName target, out string? fragment)
    {
        if (!TryResolveCore(relativeReference, out target, out int fragmentStart))
        {
            fragment = null;
            return false;
        }

        fragment = fragmentStart < 0 ? null : relativeReference.Substring(fragmentStart);
        return true;
    }

    /// <summary>
    /// Returns the shortest relative reference that resolves from this part to another part with <see cref="TryResolve(string, out PartName)"/>
    /// (FR-PKG-109): the part name of the target without the folders that it shares with this part, preceded by one <c>../</c> for each folder of
    /// this part that the target does not share. The result is the same for the same pair on every run.
    /// </summary>
    /// <param name="target">The part to refer to.</param>
    /// <returns>
    /// The reference, for example <c>slides/slide1.xml</c> from <c>/ppt/presentation.xml</c> and <c>../slideLayouts/slideLayout1.xml</c> from
    /// <c>/ppt/slides/slide1.xml</c>. When the target is this part, it is the last segment. A first segment that contains a colon is preceded by
    /// <c>./</c>, as RFC 3986 clause 4.2 requires so that it is not read as a scheme.
    /// </returns>
    /// <exception cref="InvalidOperationException">This value is <c>default</c>.</exception>
    /// <exception cref="ArgumentException"><paramref name="target"/> is <c>default</c>.</exception>
    /// <remarks>
    /// Folders are compared like part names are (FR-PKG-103), ignoring the case of ASCII letters, so the reference may spell a shared folder in
    /// the case of this part; it still resolves to a part that is equivalent to <paramref name="target"/>. The result is never an absolute path,
    /// as PowerPoint writes relationship targets relative to the source (SR-PKG-005).
    /// </remarks>
    public string MakeRelative(PartName target)
    {
        if (_value is null)
        {
            throw new InvalidOperationException("The source part is default, which is not a part name.");
        }

        if (target._value is null)
        {
            throw new ArgumentException("The target part is default, which is not a part name.", nameof(target));
        }

        string source = _value;
        string destination = target._value;

        // Skip the folders that both names start with. Both names start with '/', which is not a segment.
        int sourceStart = 1;
        int destinationStart = 1;
        while (true)
        {
            int sourceEnd = source.IndexOf('/', sourceStart);
            int destinationEnd = destination.IndexOf('/', destinationStart);
            if (sourceEnd < 0 || destinationEnd < 0)
            {
                break;
            }

            if (!source.AsSpan(sourceStart, sourceEnd - sourceStart).Equals(destination.AsSpan(destinationStart, destinationEnd - destinationStart), StringComparison.OrdinalIgnoreCase))
            {
                break;
            }

            sourceStart = sourceEnd + 1;
            destinationStart = destinationEnd + 1;
        }

        // Every folder of the source below the shared ones is one step up; each of them ends in a '/'.
        int up = 0;
        for (int i = sourceStart; i < source.Length; i++)
        {
            if (source[i] == '/')
            {
                up++;
            }
        }

        ReadOnlySpan<char> rest = destination.AsSpan(destinationStart);
        if (up == 0)
        {
            int slash = rest.IndexOf('/');
            ReadOnlySpan<char> firstSegment = slash < 0 ? rest : rest[..slash];
            return firstSegment.Contains(':') ? "./" + rest.ToString() : rest.ToString();
        }

        return string.Create(up * 3 + rest.Length, (Up: up, Text: destination, Start: destinationStart), static (span, state) =>
        {
            for (int i = 0; i < state.Up; i++)
            {
                span[i * 3] = '.';
                span[(i * 3) + 1] = '.';
                span[(i * 3) + 2] = '/';
            }

            state.Text.AsSpan(state.Start).CopyTo(span[(state.Up * 3)..]);
        });
    }

    // The shared work of both TryResolve overloads. `fragmentStart` is the index of the first character after the '#', or -1 when there is none;
    // it is set even when the reference does not resolve.
    private bool TryResolveCore(string? reference, out PartName target, out int fragmentStart)
    {
        target = default;
        fragmentStart = -1;
        if (_value is null || reference is null)
        {
            return false;
        }

        ReadOnlySpan<char> path = reference;
        int hash = path.IndexOf('#');
        if (hash >= 0)
        {
            fragmentStart = hash + 1;
            path = path[..hash];
        }

        // A query makes the result something other than a part name (RFC 3986 clause 5.2.2 keeps it in the target).
        if (path.Contains('?'))
        {
            return false;
        }

        // An empty path is the source itself (RFC 3986 clause 5.2.2); the fragment, if any, then points into it.
        if (path.IsEmpty)
        {
            target = this;
            return true;
        }

        // An authority ("//host/x") is not a path.
        if (path.StartsWith("//", StringComparison.Ordinal))
        {
            return false;
        }

        bool absolute = path[0] == '/';
        ReadOnlySpan<char> remaining = absolute ? path[1..] : path;
        if (!absolute)
        {
            // A first segment with a colon is a scheme ("http:", "mailto:") or not a relative path at all (RFC 3986 clauses 3.3 and 4.2).
            int firstSlash = remaining.IndexOf('/');
            if ((firstSlash < 0 ? remaining : remaining[..firstSlash]).Contains(':'))
            {
                return false;
            }
        }

        // The result is the kept folders of the source followed by the segments of the reference that no later ".." removes. The segments are
        // read from the last to the first, so that a ".." only counts the segments before it that it removes, and the kept ones are written
        // to the end of the buffer as they come. A result longer than the buffer is longer than a part name may be (FR-PKG-110).
        Span<char> buffer = stackalloc char[MaxLength];
        int position = MaxLength;
        int up = 0;
        bool last = true;
        while (true)
        {
            int slash = remaining.LastIndexOf('/');
            ReadOnlySpan<char> segment = slash < 0 ? remaining : remaining[(slash + 1)..];
            bool dot = segment is ".";
            bool dotDot = segment is "..";
            if (last && (segment.IsEmpty || dot || dotDot))
            {
                // The result would end in a folder, which no part name does.
                return false;
            }

            if (dotDot)
            {
                up++;
            }
            else if (dot)
            {
                // "." is dropped.
            }
            else if (up > 0)
            {
                up--;
            }
            else
            {
                if (!last)
                {
                    if (position == 0)
                    {
                        return false;
                    }

                    buffer[--position] = '/';
                }

                if (segment.Length > position)
                {
                    return false;
                }

                position -= segment.Length;
                segment.CopyTo(buffer[position..]);
            }

            last = false;
            if (slash < 0)
            {
                break;
            }

            remaining = remaining[..slash];
        }

        // The folders of the source that remain after "../" took some away, ending in '/'. The source is canonical and starts with '/'.
        int folderEnd = absolute ? 0 : _value.LastIndexOf('/');
        for (int i = 0; i < up; i++)
        {
            if (folderEnd == 0)
            {
                // "../" beyond the root.
                return false;
            }

            folderEnd = _value.LastIndexOf('/', folderEnd - 1);
        }

        int prefixLength = folderEnd + 1;
        if (prefixLength > position)
        {
            return false;
        }

        position -= prefixLength;
        _value.AsSpan(0, prefixLength).CopyTo(buffer[position..]);
        return TryParse(buffer[position..], out target, out _);
    }
}

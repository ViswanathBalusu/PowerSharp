

using System;

namespace PowerSharp.Objects;

/// <summary>Where the data of an OLE object is: embedded in the file or linked (<c>p:embed</c>, <c>p:link</c>).</summary>
[ModelHierarchy]
public abstract record OleObjectSource
{
    private protected OleObjectSource()
    {
    }
}

/// <summary>An embedded object (<c>p:oleObj/p:embed</c>).</summary>
/// <param name="Data">The embedded part.</param>
public sealed record EmbeddedOle(OleEmbeddedData Data) : OleObjectSource;

/// <summary>A linked object (<c>p:oleObj/p:link</c>).</summary>
/// <param name="Target">The external target, stored as written; it is not resolved here.</param>
/// <param name="UpdateAutomatically">The <c>updateAutomatic</c> flag.</param>
public sealed record LinkedOle(Uri Target, bool UpdateAutomatically) : OleObjectSource
{
    /// <summary>Compares the targets as they are written, so that links that differ only in their spelling or in the item behind the file are different.</summary>
    /// <param name="other">The other link.</param>
    /// <returns><see langword="true"/> for the same text and flag.</returns>
    public bool Equals(LinkedOle? other)
    {
        return other is not null && UpdateAutomatically == other.UpdateAutomatically && string.Equals(Target?.OriginalString, other.Target?.OriginalString, StringComparison.Ordinal);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(Target?.OriginalString, UpdateAutomatically);
    }
}

/// <summary>What the bytes of an embedded object are, by their signature.</summary>
public enum OleDataKind
{
    /// <summary>Not recognized.</summary>
    Unknown = 0,

    /// <summary>A compound file.</summary>
    /// <remarks>A compound file is that of [MS-CFB].</remarks>
    CompoundFile = 1,

    /// <summary>An OOXML package.</summary>
    OoxmlPackage = 2,
}

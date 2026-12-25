// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Disclosure;
using PowerSharp.Primitives;

namespace PowerSharp;

// What signs the files that the presentation is saved and exported to (spec 40 FR-ENH-160, T40.23.05).
public sealed partial class Presentation
{
    private IPackageSealer? _packageSealer;

    /// <summary>Gets what signs the files of the presentation, or <see langword="null"/>. It belongs to this object alone: no file and no copy of the deck has it.</summary>
    internal IPackageSealer? PackageSealer => _packageSealer;

    /// <summary>Sets what signs the files of the presentation from now on. A transaction can take it back.</summary>
    /// <param name="sealer">The new one, which replaces the one before, or <see langword="null"/> for none.</param>
    internal void SetPackageSealer(IPackageSealer? sealer)
    {
        if (ReferenceEquals(sealer, _packageSealer))
        {
            return;
        }

        using var mutation = MutationScope.Begin(_versionStamp);
        if (_versionStamp.Journal is { } journal)
        {
            journal.OnFieldChanging(this, ref _packageSealer);
            _versionStamp.MarkJournaled();
        }

        _packageSealer = sealer;
        _versionStamp.Record(ChangeKind.Property, this, null);
    }
}

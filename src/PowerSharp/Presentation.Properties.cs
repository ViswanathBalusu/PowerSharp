// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;

namespace PowerSharp;

// The document properties of the presentation (spec 07 section 3.7, T07.05.01). They exist for the whole life of the
// presentation but are created when they are first read: creating a node that is attached to its owner is not a mutation.
public sealed partial class Presentation
{
    // The properties of a new presentation say it is widescreen (spec 07 section 6.9), which is what the slide size of Create is.
    private const string CreatedPresentationFormat = "Widescreen";

    private DocumentProperties? _properties;

    // -1 until a reader calls MarkLoaded; versions are never negative.
    private long _loadedVersion = -1;

    /// <summary>
    /// Gets the document properties: core, extended and custom (FR-DOM-180, FR-DOM-181, FR-DOM-183). Never <see langword="null"/>;
    /// the presentation owns them for its whole life.
    /// </summary>
    public DocumentProperties Properties => Volatile.Read(ref _properties) ?? CreateOwned(ref _properties, new DocumentProperties());

    /// <summary>
    /// Gets the value of <see cref="Version"/> when the presentation was loaded, or <see langword="null"/> for a presentation that
    /// <c>Create</c> made. <see cref="StatisticsPolicy.UpdateIfModified"/> recomputes the statistics when it differs from the
    /// current version, so a created presentation, which has no loaded state to preserve, always counts as modified (spec 07
    /// section 6.9).
    /// </summary>
    internal long? LoadedVersion => Volatile.Read(ref _loadedVersion) is var loaded and >= 0 ? loaded : null;

    /// <summary>Gets the properties if they were created, without creating them: a save of an untouched presentation then creates none.</summary>
    internal DocumentProperties? ExistingProperties => Volatile.Read(ref _properties);

    /// <summary>
    /// Records the current version as the loaded one. The format readers call it as the last step of a load, after they filled the
    /// model, so that a save of the untouched presentation finds <see cref="Version"/> unchanged.
    /// </summary>
    internal void MarkLoaded()
    {
        Volatile.Write(ref _loadedVersion, _versionStamp.Current);
    }

    /// <summary>
    /// Sets the properties a new presentation starts with: <c>Created</c> from the clock of <paramref name="options"/> (FR-DOM-188)
    /// and the presentation format (spec 07 section 6.9). They are set before the properties are attached, so the new
    /// presentation is still at version 0.
    /// </summary>
    /// <param name="options">The options of <c>Create</c>; validated by the caller.</param>
    internal void InitializeProperties(CreateOptions options)
    {
        var properties = new DocumentProperties();
        properties.Core.Created = options.TimeProvider.GetUtcNow();
        properties.Extended.PresentationFormat = CreatedPresentationFormat;
        _ = CreateOwned(ref _properties, properties);
    }
}

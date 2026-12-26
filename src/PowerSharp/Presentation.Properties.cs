// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using PowerSharp.Formats.Pptx;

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

    /// <summary>Gets a value indicating whether nothing changed since the load but the signatures that the next save adds or leaves out.</summary>
    internal bool IsContentAsLoaded => LoadedVersion is not null && !_versionStamp.HasContentChanged;

    /// <summary>Gets the properties if they were created, without creating them: a save of an untouched presentation then creates none.</summary>
    internal DocumentProperties? ExistingProperties => Volatile.Read(ref _properties);

    /// <summary>
    /// Records the current version as the loaded one. The format readers call it as the last step of a load, after they filled the
    /// model, so that a save of the untouched presentation finds <see cref="Version"/> unchanged.
    /// </summary>
    internal void MarkLoaded()
    {
        Volatile.Write(ref _loadedVersion, _versionStamp.Current);
        _versionStamp.ForgetContentChanges();
    }

    /// <summary>
    /// Makes a presentation that was read from a template a new one: it has no source format, load report or loaded version. <c>Create</c> calls it before anything else can observe
    /// the presentation.
    /// </summary>
    internal void MarkCreated()
    {
        SourceFormat = null;
        SourceConformance = null;
        SetLoadReport(LoadReport.Empty);
        EditDiagnostics = null;
        Volatile.Write(ref _loadedVersion, -1);
    }

    /// <summary>
    /// Sets the properties a new presentation starts with: <c>Created</c> from the clock of <paramref name="options"/> (FR-DOM-188)
    /// and the presentation format (spec 07 section 6.9). The properties of a template are
    /// removed, except its presentation format. A presentation with the default content is at version 0 afterwards.
    /// </summary>
    /// <param name="options">The options of <c>Create</c>; validated by the caller.</param>
    internal void InitializeProperties(CreateOptions options)
    {
        DocumentProperties properties = Properties;
        string? format = options.Template is null ? CreatedPresentationFormat : properties.Extended.PresentationFormat;
        properties.ClearBuiltIn();
        properties.Custom.Clear();
        properties.Core.Created = options.TimeProvider.GetUtcNow();
        properties.Extended.PresentationFormat = format;
        if (options.Template is null)
        {
            _versionStamp.Reset();
        }

        // MarkCreated dropped the reporter of the template load: from here on the warnings of edits go to the sink of the caller.
        EditDiagnostics = options.Diagnostics.CreateReporter();
        ChartOptions = options.Charts;
    }
}

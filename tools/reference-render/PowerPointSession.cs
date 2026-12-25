// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing.Visual;

namespace PowerSharp.ReferenceRenderTool;

/// <summary>What PowerPoint says about itself.</summary>
/// <param name="Version">The version, for example <c>16.0</c>.</param>
/// <param name="Build">The build.</param>
/// <param name="OsVersion">The version of the operating system.</param>
internal sealed record PowerPointInfo(string Version, string Build, string OsVersion);

/// <summary>What PowerPoint says about a file that it opened.</summary>
/// <param name="Slides">The number of slides.</param>
/// <param name="SlideWidth">The width of a slide in points.</param>
/// <param name="IsReadOnly">Whether PowerPoint holds the file read-only.</param>
internal sealed record OpenedFile(int Slides, double SlideWidth, bool IsReadOnly);

/// <summary>Why PowerPoint did not do what it was asked.</summary>
internal enum PowerPointFailure
{
    /// <summary>PowerPoint refused this file. The session goes on.</summary>
    Refused,

    /// <summary>PowerPoint cannot do this on the platform. The session goes on.</summary>
    Unsupported,

    /// <summary>PowerPoint did not answer in time. <see cref="IPowerPointSession.Restart"/> says whether the session goes on.</summary>
    NoAnswer,

    /// <summary>The operating system does not let the tool control PowerPoint. The run ends: only a person may change that.</summary>
    NotPermitted,

    /// <summary>A presentation is open that the tool did not open. The run ends, and the tool does not touch it.</summary>
    ForeignPresentation,

    /// <summary>PowerPoint cannot be started or went away. The run ends.</summary>
    Unavailable,
}

/// <summary>A failure of the PowerPoint session.</summary>
internal sealed class PowerPointException(PowerPointFailure failure, string message) : Exception(message)
{
    /// <summary>Gets the kind of the failure.</summary>
    public PowerPointFailure Failure { get; } = failure;
}

/// <summary>
/// One run of PowerPoint, in which many files are opened one after another (spec 36 section 6.9). There are two: <see cref="WindowsPowerPointSession"/> with COM automation and
/// <see cref="MacPowerPointSession"/> with AppleScript. Neither answers, closes or avoids a dialog of the operating system or of PowerPoint, and neither touches a presentation
/// that it did not open. Every member takes the time it may use and throws a <see cref="PowerPointException"/>.
/// </summary>
internal interface IPowerPointSession : IDisposable
{
    /// <summary>Gets the platform: one of <see cref="ReferenceProvenance.Platforms"/>.</summary>
    string Platform { get; }

    /// <summary>
    /// Gets a value that tells whether PowerPoint shows a dialog for a file that needs a repair instead of refusing it. Then nobody may give it a file that is known to be damaged.
    /// </summary>
    bool AsksBeforeRepair { get; }

    /// <summary>Gets the formats, as the corpus manifest names them, that PowerPoint opens without a question on this platform.</summary>
    IReadOnlyList<string> Formats { get; }

    /// <summary>Starts PowerPoint, or attaches to the running one when no presentation is open in it.</summary>
    /// <param name="timeout">The time it may take.</param>
    /// <returns>The version and build.</returns>
    PowerPointInfo Start(TimeSpan timeout);

    /// <summary>Opens a file read-only.</summary>
    /// <param name="path">The absolute path. The file name is unique: the session knows its presentation by it.</param>
    /// <param name="timeout">The time it may take.</param>
    /// <returns>What PowerPoint opened.</returns>
    OpenedFile Open(string path, TimeSpan timeout);

    /// <summary>Exports the pages of the open file as PNG files.</summary>
    /// <param name="pageKind">The kind of the pages: one of <see cref="BaselineManifest.PageKinds"/>.</param>
    /// <param name="folder">An empty folder for the files.</param>
    /// <param name="width">The width in pixels. A platform that has no such setting ignores it, so the caller measures the files.</param>
    /// <param name="timeout">The time it may take.</param>
    void Export(string pageKind, string folder, int width, TimeSpan timeout);

    /// <summary>Closes the open file without saving.</summary>
    /// <param name="timeout">The time it may take.</param>
    void Close(TimeSpan timeout);

    /// <summary>Tries to go on after <see cref="PowerPointFailure.NoAnswer"/>.</summary>
    /// <param name="timeout">The time it may take.</param>
    /// <returns><see langword="false"/> when a person has to look at PowerPoint first.</returns>
    bool Restart(TimeSpan timeout);
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Vba.Writer;

/// <summary>
/// Decides how a VBA project is written: an unchanged project that was loaded is copied byte for byte, anything else is rebuilt
/// source-only by <see cref="VbaProjectWriter"/> (spec 33 section 6.3, FR-VBA-086, IR-VBA-004).
/// </summary>
/// <remarks>
/// <para>
/// A project is copied verbatim when it was read from stored bytes and no module, reference or property was edited since
/// (<see cref="VbaProject.IsEdited"/>, which every mutation of the model sets): the output is the stored compound file as it was, so the
/// host's compiled <c>PerformanceCache</c>, the <c>_VBA_PROJECT</c> stream, the <c>__SRP_</c> streams and the digital signatures stay
/// valid and PowerPoint does not recompile. The original bytes come from <see cref="VbaProject.OriginalBytes"/> (a project read by
/// <see cref="VbaProject.FromBinary"/>) or from the opened compound file (<see cref="VbaProject.Storage"/>, a project read from a
/// presentation). A project that was opened from a presentation and not touched is copied without ever parsing its <c>dir</c> stream
/// (FR-VBA-004, NFR-VBA-003), so a damaged project survives a load and save unchanged and reports its damage only when it is accessed.
/// </para>
/// <para>
/// Any edit switches the whole project to the source-only write of <see cref="VbaProjectWriter"/> and drops the signatures with PS3308
/// (FR-VBA-125). An edit does not need to be undone to be noticed: the flag stays set once any mutation happened, even when the model is
/// later changed back, because the equality of the model to the stored project is not tracked. A project that was created in memory has
/// no stored bytes and is always written source-only.
/// </para>
/// </remarks>
internal static class VbaWriteDecision
{
    /// <summary>
    /// Gets a value indicating whether <paramref name="project"/> is written as a copy of the bytes it was read from.
    /// </summary>
    /// <param name="project">The project.</param>
    /// <returns><see langword="true"/> when the project has stored bytes and has not been edited since it was loaded.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="project"/> is <see langword="null"/>.</exception>
    internal static bool CopiesVerbatim(VbaProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        return !project.IsEdited && (project.OriginalBytes is not null || project.Storage is not null);
    }

    /// <summary>Writes a project, verbatim when it is unchanged and source-only otherwise, and returns the bytes of its compound file.</summary>
    /// <param name="project">The project.</param>
    /// <param name="scope">The operation scope.</param>
    /// <returns>A new array with the bytes.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.FeatureNotSupportedException">A string stored only in the code page holds a character it cannot encode (PS3305).</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The project exceeds a limit of spec 33 FR-VBA-180 (PS0511).</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.CorruptDocumentException">A lazily opened and edited project could not be read (PS3301, PS3303, PS0671).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static byte[] Write(VbaProject project, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(scope);
        scope.Cancellation.ThrowIfCancellationRequested();
        if (CopiesVerbatim(project))
        {
            return project.OriginalBytes is { } original ? (byte[])original.Clone() : project.Storage!.ReadAllBytes(scope);
        }

        return VbaProjectWriter.Write(project, scope);
    }

    /// <summary>Writes a project to a stream, from its current position; see <see cref="Write(VbaProject, OperationScope)"/>.</summary>
    /// <param name="project">The project.</param>
    /// <param name="output">The writable output; it is not disposed.</param>
    /// <param name="scope">The operation scope.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.FeatureNotSupportedException">A string stored only in the code page holds a character it cannot encode (PS3305).</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The project exceeds a limit of spec 33 FR-VBA-180 (PS0511).</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.CorruptDocumentException">A lazily opened and edited project could not be read (PS3301, PS3303, PS0671).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static void Write(VbaProject project, Stream output, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(scope);
        scope.Cancellation.ThrowIfCancellationRequested();
        if (CopiesVerbatim(project))
        {
            byte[] bytes = project.OriginalBytes ?? project.Storage!.ReadAllBytes(scope);
            output.Write(bytes);
            return;
        }

        VbaProjectWriter.Write(project, output, scope);
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using PowerSharp.Graphics.Backends;

namespace PowerSharp.Graphics.Testing;

/// <summary>The kinds of call that <see cref="RecordingBackend"/> records.</summary>
public enum RecordedCallKind
{
    /// <summary><see cref="IDisplayListBackend.BeginDocument"/>.</summary>
    BeginDocument,

    /// <summary><see cref="IDisplayListBackend.RenderPage"/>.</summary>
    RenderPage,

    /// <summary><see cref="IDisplayListBackend.EndDocument"/>.</summary>
    EndDocument,
}

/// <summary>One call that <see cref="RecordingBackend"/> received, with its arguments.</summary>
/// <param name="Kind">Which method was called.</param>
/// <param name="Text">The call as one line of text, the same line that <see cref="RecordingBackend.Calls"/> holds.</param>
/// <param name="Info">The document description of a <see cref="RecordedCallKind.BeginDocument"/> call, otherwise <see langword="null"/>.</param>
/// <param name="Page">The display list of a <see cref="RecordedCallKind.RenderPage"/> call, as the backend received it (after planning), otherwise <see langword="null"/>.</param>
/// <param name="Token">The cancellation token of a <see cref="RecordedCallKind.RenderPage"/> call, otherwise the default token.</param>
public sealed record RecordedCall(RecordedCallKind Kind, string Text, DocumentInfo? Info = null, DisplayList? Page = null, CancellationToken Token = default);

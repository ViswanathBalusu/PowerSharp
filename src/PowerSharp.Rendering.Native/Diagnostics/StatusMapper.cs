// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Native.Interop;

namespace PowerSharp.Rendering.Native.Diagnostics;

/// <summary>What the binding does after a native call.</summary>
internal enum NativeStatusAction
{
    /// <summary>Use the native result.</summary>
    Succeed,

    /// <summary>Do not use the core again in this process.</summary>
    DisableCore,

    /// <summary>Render with the managed backend on this thread.</summary>
    ManagedOnThread,

    /// <summary>Render this page with the managed backend.</summary>
    RenderManaged,

    /// <summary>Throw <c>ResourceLimitExceededException</c>.</summary>
    ThrowLimit,

    /// <summary>Throw <see cref="OperationCanceledException"/>.</summary>
    ThrowCancelled,

    /// <summary>Rethrow the exception a callback captured.</summary>
    RethrowCallback,
}

/// <summary>A finished native call: its status and what the binding knows about it.</summary>
/// <param name="Status">The returned status.</param>
/// <param name="LastError">The <c>last_error</c> text.</param>
/// <param name="Captured">The exception a callback stored.</param>
/// <param name="LibraryVersion">The <c>version()</c> string, when the library got that far.</param>
/// <param name="IsContextCreation">The call was <c>context_create</c>.</param>
internal readonly record struct NativeCallResult(
    PsStatus Status,
    string? LastError = null,
    Exception? Captured = null,
    string? LibraryVersion = null,
    bool IsContextCreation = false);

/// <summary>The action for a status and the diagnostic to report before it, if any.</summary>
internal readonly record struct StatusDecision(NativeStatusAction Action, Diagnostic? Diagnostic);

/// <summary>Turns native statuses into actions and diagnostics (spec 26 section 6.2, FR-NAT-093, FR-NAT-094).</summary>
internal static class StatusMapper
{
    /// <summary>The action and diagnostic of one call; reports and throws nothing.</summary>
    internal static StatusDecision Decide(in NativeCallResult call)
    {
        if (call.Status == PsStatus.Ok)
        {
            return new StatusDecision(NativeStatusAction.Succeed, null);
        }

        if (call.IsContextCreation && call.Status is not (PsStatus.AbiMismatch or PsStatus.UnsupportedVersion))
        {
            return new StatusDecision(
                NativeStatusAction.ManagedOnThread,
                Create(DiagnosticDescriptors.NativeContextFailed, DiagnosticSeverity.Warning, call, Describe(call)));
        }

        switch (call.Status)
        {
            case PsStatus.AbiMismatch:
            case PsStatus.UnsupportedVersion:
                string versions = string.Create(
                    CultureInfo.InvariantCulture,
                    $"binding ABI {NativeApi.AbiMajorVersion}.{NativeApi.MinAbiMinorVersion}, display list 1; native library {MessageText.Sanitize(call.LibraryVersion ?? "unknown")}");
                return new StatusDecision(
                    NativeStatusAction.DisableCore,
                    Create(DiagnosticDescriptors.NativeVersionMismatch, DiagnosticSeverity.Warning, call, Describe(call) + " (" + versions + ")"));
            case PsStatus.Limit:
                return new StatusDecision(NativeStatusAction.ThrowLimit, null);
            case PsStatus.Cancelled:
                return new StatusDecision(NativeStatusAction.ThrowCancelled, null);
            case PsStatus.Callback when call.Captured is not null:
                return new StatusDecision(NativeStatusAction.RethrowCallback, null);
            default:
                DiagnosticSeverity severity = call.Status == PsStatus.Unsupported ? DiagnosticSeverity.Info : DiagnosticSeverity.Warning;
                return new StatusDecision(
                    NativeStatusAction.RenderManaged,
                    Create(DiagnosticDescriptors.NativeRenderFallback, severity, call, Describe(call)));
        }
    }

    /// <summary>Decides, reports the diagnostic and throws when the decision says so; returns the action otherwise.</summary>
    internal static NativeStatusAction Apply(in NativeCallResult call, DiagnosticsReporter reporter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        StatusDecision decision = Decide(call);
        if (decision.Diagnostic is not null)
        {
            reporter.Report(decision.Diagnostic);
        }

        switch (decision.Action)
        {
            case NativeStatusAction.ThrowLimit:
                NativeLimit limit = LimitTokenMap.Map(call.LastError);
                reporter.ThrowLimitExceeded(limit.Limit, limit.Allowed, limit.Requested);
                break;
            case NativeStatusAction.ThrowCancelled:
                throw new OperationCanceledException(cancellationToken);
            case NativeStatusAction.RethrowCallback:
                ExceptionDispatchInfo.Capture(call.Captured!).Throw();
                break;
            default:
                break;
        }

        return decision.Action;
    }

    /// <summary>The header name of a status; a status this binding does not know is treated as an internal error.</summary>
    internal static string NameOf(PsStatus status)
    {
        return status switch
        {
            PsStatus.Ok => "PS_OK",
            PsStatus.InvalidArgument => "PS_ERR_INVALID_ARGUMENT",
            PsStatus.AbiMismatch => "PS_ERR_ABI_MISMATCH",
            PsStatus.Decode => "PS_ERR_DECODE",
            PsStatus.UnsupportedVersion => "PS_ERR_UNSUPPORTED_VERSION",
            PsStatus.Limit => "PS_ERR_LIMIT",
            PsStatus.OutOfMemory => "PS_ERR_OUT_OF_MEMORY",
            PsStatus.Cancelled => "PS_ERR_CANCELLED",
            PsStatus.Callback => "PS_ERR_CALLBACK",
            PsStatus.Unsupported => "PS_ERR_UNSUPPORTED",
            _ => "PS_ERR_INTERNAL",
        };
    }

    private static string Describe(in NativeCallResult call)
    {
        string name = NameOf(call.Status);
        return string.IsNullOrEmpty(call.LastError) ? name : name + ": " + MessageText.Sanitize(call.LastError);
    }

    private static Diagnostic Create(DiagnosticDescriptor descriptor, DiagnosticSeverity severity, in NativeCallResult call, string detail)
    {
        return new Diagnostic
        {
            Code = descriptor.Code,
            Severity = severity,
            Category = descriptor.Category,
            Message = descriptor.MessageTemplate.Format(ImmutableArray<KeyValuePair<string, string>>.Empty) + " " + detail,
            Arguments = ImmutableArray.Create(new KeyValuePair<string, string>("status", NameOf(call.Status))),
        };
    }
}

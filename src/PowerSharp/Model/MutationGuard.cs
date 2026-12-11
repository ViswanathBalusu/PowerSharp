// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using PowerSharp.Diagnostics;

namespace PowerSharp;

/// <summary>
/// The debug detector of concurrent mutation (FR-ARC-071, spec 01 section 8): it notices when two threads are inside a
/// mutation of the same presentation at the same time and reports <c>PS0101 ConcurrentMutation</c> by throwing
/// <see cref="InvalidOperationException"/>.
/// </summary>
/// <remarks>
/// <para>
/// The detector enforces the single-writer rule, not thread affinity: one thread after another may mutate a
/// presentation (a host that serializes its callers does exactly that), but two mutations must not overlap. Every mutation
/// path runs through the change-recording path of <see cref="PresentationVersion"/> (<see cref="PresentationVersion.Record"/>),
/// which opens a <see cref="MutationScope"/> for its whole duration, observers included. The structural mutators of
/// <see cref="ModelCollection{T}"/> and <see cref="ModelNode"/> open the same scope before they touch their storage, so a
/// second writer is turned away before it changes anything. A setter that calls <see cref="ModelNode.OnChanged"/> after it
/// assigned its field is checked when it records.
/// </para>
/// <para>
/// The detector is on by default in Debug builds of the library. Any build turns it on or off with the
/// <see cref="SwitchName"/> switch of <see cref="AppContext"/> (<c>AppContext.SetSwitch</c> before the first presentation is
/// created, or <c>RuntimeHostConfigurationOption</c> in the project of the host). When it is off, a presentation holds no
/// guard object and each mutation pays one null check. When it is on, a mutation pays one compare-and-swap and one volatile
/// write; neither allocates. Reads are never checked (FR-ARC-070).
/// </para>
/// </remarks>
internal sealed class MutationGuard
{
    /// <summary>The name of the <see cref="AppContext"/> switch that turns the detector on or off, overriding the build default.</summary>
    internal const string SwitchName = "PowerSharpDebug.DetectConcurrentMutation";

    /// <summary>The code of the diagnostic that the detector reports.</summary>
    internal const string DiagnosticCode = "PS0101";

    /// <summary>The key of <see cref="Exception.Data"/> that holds <see cref="DiagnosticCode"/> on the exception.</summary>
    internal const string DataKey = "PowerSharp.DiagnosticCode";

    // Read once. After tiered compilation the JIT folds the value, so a Release build that does not enable the detector
    // sees a constant false.
    private static readonly bool s_enabledByDefault = ReadDefault();

    // The managed thread ID of the thread inside a mutation, or 0. Managed thread IDs start at 1.
    private int _writer;

    // How many scopes the writer has open (a record inside a structural mutation, an observer that mutates). Only the writer
    // reads or writes it.
    private int _depth;

    /// <summary>Gets a value indicating whether a new presentation is guarded: the switch when it is set, otherwise Debug builds.</summary>
    internal static bool EnabledByDefault => s_enabledByDefault;

    /// <summary>Creates the guard of a new presentation.</summary>
    /// <returns>A guard, or <see langword="null"/> when the detector is off by default.</returns>
    internal static MutationGuard? CreateDefault()
    {
        return s_enabledByDefault ? new MutationGuard() : null;
    }

    /// <summary>Enters a mutation.</summary>
    /// <exception cref="InvalidOperationException">Another thread is inside a mutation of the same presentation (PS0101).</exception>
    internal void Enter()
    {
        int self = Environment.CurrentManagedThreadId;
        int previous = Interlocked.CompareExchange(ref _writer, self, 0);
        if (previous == 0)
        {
            _depth = 1;
        }
        else if (previous == self)
        {
            _depth++;
        }
        else
        {
            ThrowConcurrentMutation(previous, self);
        }
    }

    /// <summary>Leaves a mutation that <see cref="Enter"/> accepted, on the same thread.</summary>
    internal void Exit()
    {
        if (--_depth == 0)
        {
            Volatile.Write(ref _writer, 0);
        }
    }

    private static bool ReadDefault()
    {
        if (AppContext.TryGetSwitch(SwitchName, out bool configured))
        {
            return configured;
        }

#if DEBUG
        return true;
#else
        return false;
#endif
    }

    [DoesNotReturn]
    private static void ThrowConcurrentMutation(int writer, int self)
    {
        ReadOnlySpan<KeyValuePair<string, string>> noArguments = [];
        string message = DiagnosticDescriptors.ConcurrentMutation.MessageTemplate.Format(noArguments);
        var exception = new InvalidOperationException(
            DiagnosticCode + " " + DiagnosticDescriptors.ConcurrentMutation.Name + ": " + message + " Thread " + self
            + " started a mutation while thread " + writer + " was still inside one. Serialize all mutations of a"
            + " presentation so that only one thread changes it at a time.");
        exception.Data[DataKey] = DiagnosticCode;
        throw exception;
    }
}

/// <summary>
/// The span of one mutation of a presentation, as seen by the <see cref="MutationGuard"/>: it enters the guard on creation
/// and leaves it on disposal, also when the mutation throws. A scope over a presentation without a guard does nothing.
/// </summary>
internal readonly ref struct MutationScope
{
    private readonly MutationGuard? _guard;

    private MutationScope(MutationGuard guard)
    {
        guard.Enter();
        _guard = guard;
    }

    /// <summary>Opens the scope of a mutation of the presentation behind <paramref name="stamp"/>.</summary>
    /// <param name="stamp">The version stamp of the presentation, or <see langword="null"/> for a node that is not part of one.</param>
    /// <returns>The scope; dispose it when the mutation, including its recording, is complete.</returns>
    /// <exception cref="InvalidOperationException">Another thread is inside a mutation of the same presentation (PS0101).</exception>
    internal static MutationScope Begin(PresentationVersion? stamp)
    {
        MutationGuard? guard = stamp?.Guard;
        return guard is null ? default : new MutationScope(guard);
    }

    /// <summary>Leaves the mutation.</summary>
    public void Dispose()
    {
        _guard?.Exit();
    }
}

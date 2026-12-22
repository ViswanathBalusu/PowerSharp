// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Native.Diagnostics;
using PowerSharp.Rendering.Native.Interop;

namespace PowerSharp.Rendering.Native.Loading;

/// <summary>One tried candidate and whether it loaded.</summary>
internal readonly record struct ProbeAttempt(string Path, bool Loaded);

/// <summary>What a load produced: the handle (0 when nothing loaded), every attempt and, on failure, PS2601.</summary>
internal sealed record NativeLoadResult(nint Handle, IReadOnlyList<ProbeAttempt> Attempts, Diagnostic? Diagnostic)
{
    internal bool Loaded => Handle != 0;
}

/// <summary>
/// Loads the native core along a <see cref="ProbePlan"/> and answers the <c>DllImportResolver</c> of this assembly with the
/// handle (FR-NAT-091). The resolver is registered on first use of the binding, never by a module initializer.
/// </summary>
internal sealed class NativeLibraryLoader
{
    private readonly Lock _gate = new();
    private NativeLoadResult? _loaded;
    private bool _registered;

    /// <summary>The loader of the process; only it registers the resolver.</summary>
    internal static NativeLibraryLoader Shared { get; } = new();

    /// <summary>Tries the candidates in order; the first that loads is kept and returned by every later call.</summary>
    internal NativeLoadResult Load(IReadOnlyList<string> candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        lock (_gate)
        {
            if (_loaded is not null)
            {
                return _loaded;
            }

            var attempts = new List<ProbeAttempt>(candidates.Count);
            foreach (string candidate in candidates)
            {
                bool loaded = TryLoad(candidate, out nint handle);
                attempts.Add(new ProbeAttempt(candidate, loaded));
                if (loaded)
                {
                    return _loaded = new NativeLoadResult(handle, attempts, null);
                }
            }

            return new NativeLoadResult(0, attempts, Unavailable(attempts));
        }
    }

    /// <summary>Registers the resolver once. The runtime allows one per assembly, so only <see cref="Shared"/> calls this.</summary>
    internal void EnsureResolver()
    {
        lock (_gate)
        {
            if (!_registered)
            {
                NativeLibrary.SetDllImportResolver(typeof(NativeLibraryLoader).Assembly, Resolve);
                _registered = true;
            }
        }
    }

    private static bool TryLoad(string candidate, out nint handle)
    {
        if (candidate == ProbePlan.Internal)
        {
            handle = NativeLibrary.GetMainProgramHandle();
            return true;
        }

        // A bare name takes the default probing of the runtime; this overload does not call the resolver again.
        return candidate == NativeMethods.LibraryName
            ? NativeLibrary.TryLoad(candidate, typeof(NativeLibraryLoader).Assembly, null, out handle)
            : NativeLibrary.TryLoad(candidate, out handle);
    }

    private static Diagnostic Unavailable(List<ProbeAttempt> attempts)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.NativeLibraryUnavailable;
        string[] paths = new string[attempts.Count];
        for (int i = 0; i < paths.Length; i++)
        {
            paths[i] = attempts[i].Path;
        }

        return new Diagnostic
        {
            Code = descriptor.Code,
            Severity = descriptor.DefaultSeverity,
            Category = descriptor.Category,
            Message = descriptor.MessageTemplate.Format(ImmutableArray<KeyValuePair<string, string>>.Empty) + " Probed: " + string.Join("; ", paths),
        };
    }

    private nint Resolve(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (libraryName != NativeMethods.LibraryName)
        {
            return 0;
        }

        return Load(ProbePlan.Create(null, AppContext.BaseDirectory, ProbePlatform.Current)).Handle;
    }
}

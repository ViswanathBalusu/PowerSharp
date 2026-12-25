// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics;
using System.Threading.Tasks;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Diagnostics;

/// <summary>
/// The span and the duration of one load, save or decryption (FR-ARC-085, NFR-NFR-271). Without a listener it starts nothing, reads no clock and
/// builds no tag; it never records content, a path or a file name (NFR-NFR-272).
/// </summary>
/// <remarks>
/// The span is the current activity while the operation runs, so that the operation's scope puts its diagnostics and its exception on it.
/// </remarks>
internal readonly struct OperationTelemetry : IDisposable
{
    private readonly string _operation;
    private readonly Activity? _activity;
    private readonly long _timer;

    private OperationTelemetry(string operation, Activity? activity)
    {
        _operation = operation;
        _activity = activity;
        _timer = PowerSharpTelemetry.StartOperationTimer();
    }

    // A listener wants the span or the duration.
    private bool IsObserved => _activity is not null || _timer != 0;

    /// <summary>Loads a presentation inside the span of a load.</summary>
    /// <param name="load">Loads the presentation.</param>
    /// <returns>The result of <paramref name="load"/>.</returns>
    internal static Presentation Load(Func<Presentation> load)
    {
        using var telemetry = new OperationTelemetry(PowerSharpTelemetry.SpanNames.Load, PowerSharpTelemetry.StartLoad());
        try
        {
            Presentation presentation = load();
            telemetry.CompleteLoad(presentation);
            return presentation;
        }
        catch (Exception exception)
        {
            telemetry.Fail(exception);
            throw;
        }
    }

    /// <summary>Loads a presentation asynchronously inside the span of a load.</summary>
    /// <param name="load">Starts the load.</param>
    /// <returns>The result of <paramref name="load"/>.</returns>
    internal static ValueTask<Presentation> LoadAsync(Func<ValueTask<Presentation>> load)
    {
        // The span is current while the reader starts, so that the thread of the reader has it; the caller gets its own activity back.
        Activity? caller = Activity.Current;
        var telemetry = new OperationTelemetry(PowerSharpTelemetry.SpanNames.Load, PowerSharpTelemetry.StartLoad());
        if (!telemetry.IsObserved)
        {
            return load();
        }

        try
        {
            return FinishLoadAsync(load(), telemetry);
        }
        catch (Exception exception)
        {
            telemetry.Fail(exception);
            telemetry.Dispose();
            throw;
        }
        finally
        {
            Activity.Current = caller;
        }
    }

    /// <summary>Saves a presentation inside the span of a save and counts its bytes.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="format">The format that is written.</param>
    /// <param name="save">Saves the presentation and returns the number of bytes it wrote.</param>
    internal static void Save(Presentation presentation, DocumentFormat format, Func<long> save)
    {
        using var telemetry = new OperationTelemetry(PowerSharpTelemetry.SpanNames.Save, PowerSharpTelemetry.StartSave(Token(format)));
        try
        {
            telemetry.CompleteSave(presentation, format, save());
        }
        catch (Exception exception)
        {
            telemetry.Fail(exception);
            throw;
        }
    }

    /// <summary>Saves a presentation asynchronously inside the span of a save and counts its bytes.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="format">The format that is written.</param>
    /// <param name="save">Starts the save.</param>
    /// <param name="written">Counts the bytes that <paramref name="save"/> writes.</param>
    /// <returns>The save.</returns>
    internal static ValueTask SaveAsync(Presentation presentation, DocumentFormat format, Func<ValueTask> save, WrittenBytes written)
    {
        Activity? caller = Activity.Current;
        var telemetry = new OperationTelemetry(PowerSharpTelemetry.SpanNames.Save, PowerSharpTelemetry.StartSave(Token(format)));
        try
        {
            return FinishSaveAsync(save(), presentation, format, written, telemetry);
        }
        catch (Exception exception)
        {
            telemetry.Fail(exception);
            telemetry.Dispose();
            throw;
        }
        finally
        {
            if (telemetry.IsObserved)
            {
                Activity.Current = caller;
            }
        }
    }

    /// <summary>Decrypts a file that turned out to be encrypted, inside a span of its own.</summary>
    /// <typeparam name="TResult">What the decryption gives.</typeparam>
    /// <param name="format">The format of the file.</param>
    /// <param name="decrypt">Checks the password and decrypts.</param>
    /// <returns>The result of <paramref name="decrypt"/>.</returns>
    internal static TResult Decrypt<TResult>(DocumentFormat format, Func<TResult> decrypt)
    {
        using var telemetry = new OperationTelemetry(PowerSharpTelemetry.SpanNames.Decryption, PowerSharpTelemetry.StartDecryption(Token(format)));
        try
        {
            TResult result = decrypt();
            telemetry.Complete(format);
            return result;
        }
        catch (Exception exception)
        {
            telemetry.Fail(exception);
            throw;
        }
    }

    /// <summary>Gets the value of <see cref="PowerSharpTelemetry.TagNames.Format"/> for a format.</summary>
    /// <param name="format">The format.</param>
    /// <returns>The token, or <see langword="null"/> for <see cref="DocumentFormat.Unknown"/>.</returns>
    internal static string? Token(DocumentFormat format)
    {
        return format switch
        {
            DocumentFormat.Pptx => "pptx",
            DocumentFormat.Pptm => "pptm",
            DocumentFormat.Ppsx => "ppsx",
            DocumentFormat.Ppsm => "ppsm",
            DocumentFormat.Potx => "potx",
            DocumentFormat.Potm => "potm",
            DocumentFormat.PptxFlatXml => "pptx_flat_xml",
            DocumentFormat.Ppt => "ppt",
            DocumentFormat.Pps => "pps",
            DocumentFormat.Pot => "pot",
            DocumentFormat.Ppt95 => "ppt95",
            DocumentFormat.Odp => "odp",
            DocumentFormat.Otp => "otp",
            DocumentFormat.Fodp => "fodp",
            _ => null,
        };
    }

    /// <summary>Ends the span.</summary>
    public void Dispose()
    {
        _activity?.Dispose();
    }

    private static async ValueTask<Presentation> FinishLoadAsync(ValueTask<Presentation> load, OperationTelemetry telemetry)
    {
        using (telemetry)
        {
            try
            {
                Presentation presentation = await load.ConfigureAwait(false);
                telemetry.CompleteLoad(presentation);
                return presentation;
            }
            catch (Exception exception)
            {
                telemetry.Fail(exception);
                throw;
            }
        }
    }

    private static async ValueTask FinishSaveAsync(ValueTask save, Presentation presentation, DocumentFormat format, WrittenBytes written, OperationTelemetry telemetry)
    {
        using (telemetry)
        {
            try
            {
                await save.ConfigureAwait(false);
                telemetry.CompleteSave(presentation, format, written.Count);
            }
            catch (Exception exception)
            {
                telemetry.Fail(exception);
                throw;
            }
        }
    }

    private void CompleteLoad(Presentation presentation)
    {
        if (IsObserved)
        {
            // The slides are not known when only the properties were read.
            if (!presentation.IsPartialLoad)
            {
                PowerSharpTelemetry.SetPageCount(_activity, presentation.Slides.Count);
            }

            Complete(presentation.SourceFormat ?? DocumentFormat.Unknown);
        }
    }

    private void CompleteSave(Presentation presentation, DocumentFormat format, long bytes)
    {
        PowerSharpTelemetry.AddBytesWritten(bytes, Token(format));
        if (IsObserved)
        {
            PowerSharpTelemetry.SetPageCount(_activity, presentation.Slides.Count);
            Complete(format);
        }
    }

    private void Complete(DocumentFormat format)
    {
        if (!IsObserved)
        {
            return;
        }

        PowerSharpTelemetry.SetFormat(_activity, Token(format));
        if (_activity is { Status: ActivityStatusCode.Error } repaired)
        {
            // A step failed in a scope of its own and the operation went on without it. The event stays, but the operation did not fail.
            _ = repaired.SetStatus(ActivityStatusCode.Unset).SetTag("error.type", null);
        }

        PowerSharpTelemetry.RecordOperationDuration(_operation, _timer, Token(format));
    }

    // The scope of the operation has recorded the exception already when the exception left it.
    private void Fail(Exception exception)
    {
        if (_activity is { Status: not ActivityStatusCode.Error })
        {
            DiagnosticsTelemetry.RecordException(_activity, exception, (exception as PowerSharpException)?.Code);
        }
    }
}

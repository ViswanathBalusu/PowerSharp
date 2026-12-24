// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Cli;

/// <summary>How a command failed, for the user and for the caller of the program.</summary>
/// <param name="ExitCode">The exit code.</param>
/// <param name="Message">What happened.</param>
/// <param name="Code">The code of the code catalog, or <see langword="null"/>.</param>
internal sealed record Failure(int ExitCode, string Message, string? Code);

/// <summary>Turns exceptions and refusals into exit codes (spec 34 section 6.10, FR-LOW-142).</summary>
internal static class ErrorMapper
{
    /// <summary>Finds what an exception means. An exception that none of the libraries is meant to throw is not known here.</summary>
    /// <returns>The failure, or <see langword="null"/> for an exception that is a defect of the program.</returns>
    public static Failure? Map(Exception exception)
    {
        return exception switch
        {
            CliException own => new Failure(own.ExitCode, own.Message, own.Code),
            InputException { InnerException: { } inner } => Input(inner),
            OperationCanceledException => new Failure(ExitCodes.Cancelled, "Cancelled.", null),
            PowerSharpException known => Known(known),
            AggregateException { InnerExceptions: [{ } first, ..] } => Map(first),

            // Every input is read by its own code, so that these are about an output.
            IOException or UnauthorizedAccessException => new Failure(ExitCodes.Output, exception.Message.Replace("Set Overwrite", "Use --overwrite", StringComparison.Ordinal), null),
            InsufficientMemoryException or OutOfMemoryException => new Failure(ExitCodes.Limit, "The program ran out of memory.", null),

            // What the libraries say about options: a slide that does not exist, a name pattern that gives the same name twice.
            ArgumentException or FormatException => new Failure(ExitCodes.Usage, FirstLine(exception), null),

            // A presentation that could be loaded and yet not be written, such as one without a slide master.
            InvalidOperationException => new Failure(ExitCodes.Input, exception.Message, null),
            NotSupportedException => new Failure(ExitCodes.Unsupported, exception.Message, null),
            _ => null,
        };
    }

    /// <summary>Finds the exit code of a refusal of <c>ExportOperations</c> (spec 27 section 12.4).</summary>
    public static int ExitCodeOfExport(string code)
    {
        return code switch
        {
            "PSA2701" or "PSA2707" or "PSA2710" => ExitCodes.Unsupported,
            "PSA2704" => ExitCodes.Output,
            "PSA2706" or "PSA2708" => ExitCodes.Input,
            "PSA2709" => ExitCodes.Limit,
            _ => ExitCodes.Usage,
        };
    }

    private static Failure Input(Exception exception)
    {
        return exception switch
        {
            PowerSharpException known => Known(known),
            CliException or OperationCanceledException => Map(exception)!,
            FileNotFoundException or DirectoryNotFoundException => new Failure(ExitCodes.Input, "The input does not exist.", null),
            UnauthorizedAccessException => new Failure(ExitCodes.Input, "The input may not be read.", null),
            _ => new Failure(ExitCodes.Input, FirstLine(exception), null),
        };
    }

    private static Failure Known(PowerSharpException exception)
    {
        int exitCode = exception switch
        {
            EncryptedDocumentException or InvalidPasswordException => ExitCodes.Password,
            UnsupportedFormatException or FeatureNotSupportedException => ExitCodes.Unsupported,
            ResourceLimitExceededException => ExitCodes.Limit,
            _ => ExitCodes.Input,
        };
        string hint = exception switch
        {
            EncryptedDocumentException => " Give the password with --password-env or --password-stdin.",
            ResourceLimitExceededException limit when limit.LimitId == LimitIds.MemoryBudgetBytes => " A greater --max-memory allows more.",
            ResourceLimitExceededException limit when limit.LimitId == LimitIds.MaxDuration => " A greater --timeout allows more.",
            _ => string.Empty,
        };
        return new Failure(exitCode, exception.Message + hint, exception.Code.ToString());
    }

    // The runtime adds the name of the parameter of a method, which is nothing that a user knows.
    private static string FirstLine(Exception exception)
    {
        string message = exception.Message;
        int end = message.IndexOf(" (Parameter '", StringComparison.Ordinal);
        if (end < 0)
        {
            end = message.IndexOfAny(['\r', '\n']);
        }

        return end < 0 ? message : message[..end];
    }
}

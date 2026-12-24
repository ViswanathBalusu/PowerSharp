// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Ai.Export;
using PowerSharp.Cli.Parsing;
using PowerSharp.Security;

namespace PowerSharp.Cli.Security;

/// <summary>
/// Gets passwords from an environment variable or the standard input, the only places they come from (FR-LOW-144): other users of a computer can read the command lines of
/// programs. No message has a password, the name of the variable or anything else that could be one by mistake.
/// </summary>
internal static class PasswordSource
{
    private const int MaxBytes = 4096;

    /// <summary>Reads the password of the inputs.</summary>
    /// <param name="line">The command line.</param>
    /// <param name="host">Where the program runs.</param>
    /// <returns>The password, which the caller disposes, or <see langword="null"/> when none is given.</returns>
    /// <exception cref="UsageException">The variable is not set, the standard input has no password, or both are asked for.</exception>
    public static SecretValue? Read(ParsedCommandLine line, CliHost host)
    {
        string? variable = line.Get("password-env");
        if (!line.Has("password-stdin"))
        {
            return variable is null ? null : FromVariable(host, variable) ?? throw new UsageException("The environment variable of --password-env is not set or empty.");
        }

        return variable is null ? FromInput(host.Input) : throw new UsageException("The options --password-env and --password-stdin exclude each other.");
    }

    /// <summary>Finds the passwords that an options file refers to as <c>env:NAME</c>.</summary>
    public static IExportSecretResolver ForExports(CliHost host)
    {
        return new VariableSecrets(host);
    }

    private static SecretValue? FromVariable(CliHost host, string name)
    {
        try
        {
            return host.GetVariable(name) is { Length: > 0 } value ? SecretValue.FromChars(value) : null;
        }
        catch (ArgumentException)
        {
            // Not the name of a variable.
            return null;
        }
    }

    // The bytes before the first line feed; what comes after it is not read, because it can be the input of the command.
    private static SecretValue FromInput(Stream input)
    {
        byte[] bytes = new byte[MaxBytes];
        char[] chars = new char[MaxBytes];
        try
        {
            int length = 0;
            for (int next = input.ReadByte(); next is not (-1 or '\n'); next = input.ReadByte())
            {
                bytes[length++] = length < MaxBytes ? (byte)next : throw new UsageException("The password in the standard input is too long.");
            }

            if (length > 0 && bytes[length - 1] == '\r')
            {
                length--;
            }

            ReadOnlySpan<byte> text = bytes.AsSpan(0, length);
            if (text.StartsWith("\uFEFF"u8))
            {
                text = text[3..];
            }

            int count = Encoding.UTF8.GetChars(text, chars);
            return count > 0 ? SecretValue.FromChars(chars.AsSpan(0, count)) : throw new UsageException("The standard input has no password in its first line.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
            Array.Clear(chars);
        }
    }

    private sealed class VariableSecrets(CliHost host) : IExportSecretResolver
    {
        private const string Prefix = "env:";

        public SecretValue? Resolve(string reference)
        {
            return reference.StartsWith(Prefix, StringComparison.Ordinal) ? FromVariable(host, reference[Prefix.Length..]) : null;
        }
    }
}

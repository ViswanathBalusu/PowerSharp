// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Formatting;

// Argument checks shared by the line records.
internal static class LineValidation
{
    internal static void RequireDefined<T>(T value, string paramName)
        where T : struct, Enum
    {
        if (!Enum.IsDefined(value))
        {
            throw new ArgumentOutOfRangeException(paramName, value, "The value is not a member of " + typeof(T).Name + ".");
        }
    }

    internal static void RequireDefined<T>(T? value, string paramName)
        where T : struct, Enum
    {
        if (value is { } present)
        {
            RequireDefined(present, paramName);
        }
    }
}

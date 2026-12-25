// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

namespace PowerSharp.Privacy;

/// <summary>Reads the texts of JSON for the detectors: with the escapes resolved, so that a <c>+</c> written as <c>\u002B</c> does not hide a phone number.</summary>
internal static class JsonTexts
{
    /// <summary>Reads the names and the string values of one JSON document.</summary>
    /// <param name="json">The JSON. A text that is no JSON is given back as it is, also when it starts like JSON.</param>
    /// <returns>The texts that are not empty.</returns>
    public static IReadOnlyList<string> Read(string json)
    {
        var texts = new List<string>();
        try
        {
            var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(json), new JsonReaderOptions { MaxDepth = 1024, AllowMultipleValues = true });
            while (reader.Read())
            {
                if (reader.TokenType is JsonTokenType.String or JsonTokenType.PropertyName && reader.GetString() is { Length: > 0 } text)
                {
                    texts.Add(text);
                }
            }

            return texts;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            return [json];
        }
    }
}

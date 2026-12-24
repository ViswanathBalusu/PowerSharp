// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Encodings.Web;

namespace PowerSharp.Agents.Tests.State;

/// <content>The result is compared as JSON here, so any encoder will do.</content>
internal static partial class JsonPatch
{
    private static JavaScriptEncoder Encoder => JavaScriptEncoder.UnsafeRelaxedJsonEscaping;
}

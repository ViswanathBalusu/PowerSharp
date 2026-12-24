// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.Extensions.Logging;

namespace PowerSharp.AgentServer.Logging;

/// <summary>
/// Everything that the server writes to its log (FR-AGT-366). A message has codes, types of exceptions, counts and IDs that the host made. The text of an exception can name a
/// file, an address or a key, so it is there only when the operator wants content in the log.
/// </summary>
internal static partial class ServerLog
{
    /// <summary>The category of the messages that belong to no class.</summary>
    internal const string Category = "PowerSharp.AgentServer";

    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "The agent server {Version} has started. Authentication: {Mode}. A model is configured: {HasModel}.")]
    internal static partial void Started(ILogger logger, string version, AuthenticationMode mode, bool hasModel);

    [LoggerMessage(EventId = 2, Level = LogLevel.Information, Message = "The files of the web app are not there. Only the endpoints are served.")]
    internal static partial void NoWebApp(ILogger logger);

    [LoggerMessage(EventId = 3, Level = LogLevel.Information, Message = "The server stops. Runs that go on: {Runs}.")]
    internal static partial void Stopping(ILogger logger, int runs);

    [LoggerMessage(EventId = 4, Level = LogLevel.Information, Message = "The workspaces are saved and the data root is free.")]
    internal static partial void Stopped(ILogger logger);

    [LoggerMessage(EventId = 5, Level = LogLevel.Error, Message = "The workspaces could not all be saved because of {Cause}.")]
    internal static partial void StopFailed(ILogger logger, string cause);

    [LoggerMessage(EventId = 6, Level = LogLevel.Error, Message = "A request to {Endpoint} failed with {Code} because of {Cause}.")]
    internal static partial void RequestFailed(ILogger logger, string endpoint, string code, string cause, Exception? exception);

    [LoggerMessage(EventId = 7, Level = LogLevel.Warning, Message = "A token could not be checked because of {Cause}.")]
    internal static partial void AuthenticationFailed(ILogger logger, string cause);

    [LoggerMessage(EventId = 9, Level = LogLevel.Error, Message = "The run {RunId} of the workspace {WorkspaceId} failed because of {Cause}.")]
    internal static partial void RunFailed(ILogger logger, string runId, string workspaceId, string cause, Exception? exception);

    [LoggerMessage(EventId = 10, Level = LogLevel.Error, Message = "A tool failed for an MCP client because of {Cause}. The client has the correlation ID {CorrelationId}.")]
    internal static partial void ToolFailed(ILogger logger, string correlationId, string cause, Exception? exception);

    [LoggerMessage(EventId = 8, Level = LogLevel.Warning, Message = "The stores are not ready because of {Cause}.")]
    internal static partial void StoresNotReady(ILogger logger, string cause);
}

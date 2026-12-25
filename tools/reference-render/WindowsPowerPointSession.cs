// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Testing.Visual;

namespace PowerSharp.ReferenceRenderTool;

/// <summary>
/// PowerPoint for Windows, controlled with COM automation by <c>WindowsSession.ps1</c>, one Windows PowerShell process for the whole run that answers each line of JSON with
/// another. The script opens files with <c>OpenAndRepair</c> off, so PowerPoint refuses a file that needs a repair instead of asking.
/// </summary>
/// <param name="connect">Starts the script.</param>
/// <param name="stop">Ends the process of PowerPoint with an ID that the script reported, after it hung.</param>
internal sealed class WindowsPowerPointSession(Func<ILineHost> connect, Action<int> stop) : IPowerPointSession
{
    private ILineHost? _host;
    private int _processId;

    /// <inheritdoc/>
    public string Platform => ReferenceProvenance.Windows;

    /// <inheritdoc/>
    public bool AsksBeforeRepair => false;

    /// <inheritdoc/>
    public IReadOnlyList<string> Formats { get; } = ["pptx", "pptm", "potx", "potm", "ppsx", "ppsm", "ppt"];

    /// <summary>Makes the session that starts Windows PowerShell.</summary>
    /// <returns>The session.</returns>
    public static WindowsPowerPointSession Create()
    {
        string script = Path.Combine(AppContext.BaseDirectory, "WindowsSession.ps1");
        return new WindowsPowerPointSession(() => new ProcessLineHost("powershell.exe", ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "RemoteSigned", "-File", script]), StopPowerPoint);
    }

    /// <inheritdoc/>
    public PowerPointInfo Start(TimeSpan timeout)
    {
        _host = connect();
        _processId = 0;
        Answer answer = Send(new Request("start"), timeout);
        _processId = answer.ProcessId;
        return new PowerPointInfo(answer.Version ?? "unknown", answer.Build ?? "unknown", answer.OsVersion ?? "unknown");
    }

    /// <inheritdoc/>
    public OpenedFile Open(string path, TimeSpan timeout)
    {
        Answer answer = Send(new Request("open", path), timeout);
        return new OpenedFile(answer.Slides, answer.SlideWidth, answer.ReadOnly);
    }

    /// <inheritdoc/>
    public void Export(string pageKind, string folder, int width, TimeSpan timeout)
    {
        _ = Send(new Request("export", folder, pageKind, width), timeout);
    }

    /// <inheritdoc/>
    public void Close(TimeSpan timeout)
    {
        _ = Send(new Request("close"), timeout);
    }

    /// <summary>Ends the PowerPoint that this session started, and only that one, and starts another. The runner has an account of its own, so no person loses work.</summary>
    /// <param name="timeout">The time it may take.</param>
    /// <returns><see langword="true"/> when PowerPoint runs again.</returns>
    public bool Restart(TimeSpan timeout)
    {
        _host?.Dispose();
        _host = null;
        if (_processId == 0)
        {
            return false;
        }

        stop(_processId);
        _ = Start(timeout);
        return true;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_host is not null)
        {
            _ = _host.Exchange(JsonSerializer.Serialize(new Request("end"), SessionJson.Default.Request), TimeSpan.FromSeconds(30));
            _host.Dispose();
            _host = null;
        }
    }

    private static void StopPowerPoint(int id)
    {
        try
        {
            using var process = Process.GetProcessById(id);
            if (process.ProcessName.Equals("POWERPNT", StringComparison.OrdinalIgnoreCase))
            {
                process.Kill();
                _ = process.WaitForExit(TimeSpan.FromSeconds(30));
            }
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            // It ended by itself.
        }
    }

    private Answer Send(Request request, TimeSpan timeout)
    {
        ILineHost host = _host ?? throw new PowerPointException(PowerPointFailure.Unavailable, "PowerPoint is not started.");
        if (host.Exchange(JsonSerializer.Serialize(request, SessionJson.Default.Request), timeout) is not { } line)
        {
            throw new PowerPointException(PowerPointFailure.NoAnswer, string.Create(CultureInfo.InvariantCulture, $"PowerPoint did not answer in {(int)timeout.TotalSeconds} seconds."));
        }

        Answer answer;
        try
        {
            answer = JsonSerializer.Deserialize(line, SessionJson.Default.Answer) ?? throw new JsonException("null");
        }
        catch (JsonException)
        {
            throw new PowerPointException(PowerPointFailure.Unavailable, "The script gave an answer of another form: " + line);
        }

        return answer.Error is null
            ? answer
            : throw new PowerPointException(
                answer.Error switch
                {
                    "refused" => PowerPointFailure.Refused,
                    "unsupported" => PowerPointFailure.Unsupported,
                    "foreign" => PowerPointFailure.ForeignPresentation,
                    _ => PowerPointFailure.Unavailable,
                },
                answer.Message ?? answer.Error);
    }

    internal sealed record Request(string Op, string? Path = null, string? PageKind = null, int Width = 0);

    internal sealed record Answer
    {
        public string? Error { get; init; }

        public string? Message { get; init; }

        public int ProcessId { get; init; }

        public string? Version { get; init; }

        public string? Build { get; init; }

        public string? OsVersion { get; init; }

        public int Slides { get; init; }

        public double SlideWidth { get; init; }

        public bool ReadOnly { get; init; }
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(WindowsPowerPointSession.Request))]
[JsonSerializable(typeof(WindowsPowerPointSession.Answer))]
internal sealed partial class SessionJson : JsonSerializerContext;

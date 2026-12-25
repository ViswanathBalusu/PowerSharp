// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.RegularExpressions;
using PowerSharp.Testing.Visual;

namespace PowerSharp.ReferenceRenderTool;

/// <summary>
/// PowerPoint for macOS, controlled with AppleScript. Each step is one <c>osascript</c> process; PowerPoint stays open between the files. What the scripting dictionary of
/// PowerPoint 16.118 does not have decides three things:
/// <list type="bullet">
/// <item>Nothing opens a file read-only, so the caller gives a write-protected copy, and the session reports what PowerPoint says about it.</item>
/// <item>The PNG export has no width, so the caller measures the files and refuses those of another width.</item>
/// <item>Nothing exports notes pages or handouts as pictures.</item>
/// </list>
/// A file that needs a repair, a file with macros and a folder that PowerPoint may not write to each make PowerPoint or macOS ask a person. The session never answers: the step
/// ends after its time, and so does the run, because PowerPoint answers no script until the person did.
/// </summary>
internal sealed partial class MacPowerPointSession(ScriptRunner run) : IPowerPointSession
{
    private const int ForeignPresentation = 9001;
    private const int NothingOpened = 9002;
    private const int AppleEventTimedOut = -1712;
    private const int NotAuthorized = -1743;

    // osascript gets a little longer than PowerPoint, so that the answer "timed out" of the script arrives.
    private static readonly TimeSpan s_grace = TimeSpan.FromSeconds(5);

    private string? _stem;
    private bool _started;
    private bool _blocked;

    /// <inheritdoc/>
    public string Platform => ReferenceProvenance.MacOS;

    /// <inheritdoc/>
    public bool AsksBeforeRepair => true;

    /// <summary>Gets the formats without macros. Templates and shows are left out: PowerPoint opens an unnamed copy of a template, and starts a show.</summary>
    public IReadOnlyList<string> Formats { get; } = ["pptx", "ppt"];

    /// <summary>Gets the scripts, for a check of their syntax.</summary>
    internal static IReadOnlyList<string> Scripts { get; } = [StartScript, OpenScript, ExportScript, CloseScript, EndScript];

    // Whether PowerPoint runs is asked before the tell block, which would start it.
    private const string StartScript = """
        on run argv
            set wasRunning to application id "com.microsoft.Powerpoint" is running
            with timeout of ((item 1 of argv) as integer) seconds
                tell application id "com.microsoft.Powerpoint"
                    if not wasRunning then launch
                    if (count of presentations) is not 0 then error "a presentation is open" number 9001
                    return (wasRunning as text) & tab & (version as text) & tab & (build as text)
                end tell
            end timeout
        end run
        """;

    private const string OpenScript = """
        on run argv
            set theFile to POSIX file (item 2 of argv)
            set stem to item 3 of argv
            with timeout of ((item 1 of argv) as integer) seconds
                tell application id "com.microsoft.Powerpoint"
                    if (count of presentations) is not 0 then error "a presentation is open" number 9001
                    open theFile
                    if (count of presentations) is 0 then error "PowerPoint opened nothing" number 9002
                    if (count of presentations) is not 1 then error "a second presentation is open" number 9001
                    set p to presentation 1
                    if ((name of p) as text) does not start with stem then error "another presentation is open" number 9001
                    set widthInHundredths to ((slide width of page setup of p) * 100) as integer
                    return ((count of slides of p) as text) & tab & (widthInHundredths as text) & tab & ((read only of p) as text)
                end tell
            end timeout
        end run
        """;

    private const string ExportScript = """
        on run argv
            set theFolder to POSIX file (item 2 of argv)
            set stem to item 3 of argv
            with timeout of ((item 1 of argv) as integer) seconds
                tell application id "com.microsoft.Powerpoint"
                    if (count of presentations) is not 1 then error "another presentation is open" number 9001
                    set p to presentation 1
                    if ((name of p) as text) does not start with stem then error "another presentation is open" number 9001
                    save p in theFolder as save as PNG
                end tell
            end timeout
        end run
        """;

    // Only the presentation of the session is closed, also when a person opened another one meanwhile.
    private const string CloseScript = """
        on run argv
            set stem to item 2 of argv
            with timeout of ((item 1 of argv) as integer) seconds
                tell application id "com.microsoft.Powerpoint"
                    repeat with i from (count of presentations) to 1 by -1
                        if ((name of presentation i) as text) starts with stem then close presentation i saving no
                    end repeat
                    if (count of presentations) is not 0 then error "another presentation is open" number 9001
                end tell
            end timeout
        end run
        """;

    private const string EndScript = """
        on run argv
            if application id "com.microsoft.Powerpoint" is not running then return
            with timeout of ((item 1 of argv) as integer) seconds
                tell application id "com.microsoft.Powerpoint"
                    if (count of presentations) is 0 then quit
                end tell
            end timeout
        end run
        """;

    /// <inheritdoc/>
    public PowerPointInfo Start(TimeSpan timeout)
    {
        string[] fields = Run(StartScript, PowerPointFailure.Unavailable, 3, timeout);
        _started = fields[0] == "false";
        return new PowerPointInfo(fields[1], fields[2], Environment.OSVersion.Version.ToString());
    }

    /// <inheritdoc/>
    public OpenedFile Open(string path, TimeSpan timeout)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        _stem = Path.GetFileNameWithoutExtension(path);
        string[] fields = Run(OpenScript, PowerPointFailure.Refused, 3, timeout, path, _stem);
        return new OpenedFile(int.Parse(fields[0], CultureInfo.InvariantCulture), int.Parse(fields[1], CultureInfo.InvariantCulture) / 100.0, fields[2] == "true");
    }

    /// <inheritdoc/>
    public void Export(string pageKind, string folder, int width, TimeSpan timeout)
    {
        if (pageKind != "slide")
        {
            throw new PowerPointException(PowerPointFailure.Unsupported, $"PowerPoint for macOS has no command that exports a {pageKind} page as a picture.");
        }

        _ = Run(ExportScript, PowerPointFailure.Refused, 0, timeout, folder, OpenStem());
    }

    /// <inheritdoc/>
    public void Close(TimeSpan timeout)
    {
        string stem = OpenStem();
        _ = Run(CloseScript, PowerPointFailure.Unavailable, 0, timeout, stem);
        _stem = null;
    }

    /// <summary>Does nothing: PowerPoint waits for a person, or still works, and the tool may end neither.</summary>
    /// <param name="timeout">Not used.</param>
    /// <returns><see langword="false"/>.</returns>
    public bool Restart(TimeSpan timeout)
    {
        return false;
    }

    /// <summary>Quits PowerPoint when the session started it, no presentation is open and PowerPoint still answers. Otherwise it stays as it is.</summary>
    public void Dispose()
    {
        if (_started && !_blocked && _stem is null)
        {
            _ = run(EndScript, ["30"], TimeSpan.FromSeconds(35));
        }

        _started = false;
    }

    private string OpenStem()
    {
        return _stem ?? throw new InvalidOperationException("No file is open.");
    }

    private string[] Run(string script, PowerPointFailure otherwise, int fields, TimeSpan timeout, params string[] arguments)
    {
        // A blocked PowerPoint gets no further events: they would queue up and run after the person answered.
        if (_blocked)
        {
            throw new PowerPointException(PowerPointFailure.NoAnswer, "PowerPoint did not answer the step before.");
        }

        string seconds = Math.Max(1, (int)timeout.TotalSeconds).ToString(CultureInfo.InvariantCulture);
        ScriptResult result = run(script, [seconds, .. arguments], timeout + s_grace);
        int number = result.ExitCode is null ? AppleEventTimedOut : result.ExitCode == 0 ? 0 : ErrorNumber(result.Error);
        switch (number)
        {
            case 0:
                string[] values = result.Output.TrimEnd('\n', '\r').Split('\t');
                return fields == 0 || values.Length == fields ? values : throw new PowerPointException(PowerPointFailure.Unavailable, "PowerPoint gave an answer of another form: " + result.Output.Trim());
            case AppleEventTimedOut:
                _blocked = true;
                throw new PowerPointException(PowerPointFailure.NoAnswer, $"PowerPoint did not answer in {seconds} seconds. It may show a dialog, for example for a repair or for access to a folder, which only a person may answer.");
            case NotAuthorized:
                _blocked = true;
                throw new PowerPointException(PowerPointFailure.NotPermitted, "macOS does not let this program control PowerPoint. The owner of the computer decides that in System Settings, Privacy & Security, Automation.");
            case ForeignPresentation:
                throw new PowerPointException(PowerPointFailure.ForeignPresentation, "A presentation is open in PowerPoint that this tool did not open.");
            case NothingOpened:
                throw new PowerPointException(PowerPointFailure.Refused, "PowerPoint opened nothing and gave no error.");
            default:
                throw new PowerPointException(otherwise, result.Error.Trim());
        }
    }

    private static int ErrorNumber(string error)
    {
        Match match = NumberPattern().Match(error);
        return match.Success ? int.Parse(match.Groups[1].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture) : -1;
    }

    [GeneratedRegex(@"\((-?[0-9]{1,9})\)\s*\z", RegexOptions.CultureInvariant)]
    private static partial Regex NumberPattern();
}

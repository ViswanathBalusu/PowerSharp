// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Export.Svg.Tests.Visual;

/// <summary>The engines of TR-SVG-004.</summary>
public enum BrowserEngine
{
    /// <summary>Chromium, driven over the DevTools protocol.</summary>
    Chromium,

    /// <summary>Firefox, driven over WebDriver BiDi.</summary>
    Firefox,

    /// <summary>Playwright's build of WebKit, driven over its inspector pipe.</summary>
    WebKit,
}

/// <summary>
/// Draws SVG files and pages in a real browser without a window (T29.16.01, T30.27.02). The tests of the web exports have this file too. It uses the browsers that Playwright installed, or installed ones, but not the package Microsoft.Playwright, which is not on the
/// allow-list of spec 02 section 2 (D-073): the three protocols are small enough to speak with the shared framework. The browser has a profile of its own and is ended with the renderer.
/// </summary>
internal sealed class BrowserRenderer : IAsyncDisposable
{
    // The document is ready when its embedded fonts are.
    private const string FontsReady = "document.fonts.ready.then(() => \"ready\")";

    private static readonly TimeSpan s_patience = TimeSpan.FromSeconds(60);

    private readonly BrowserEngine _engine;
    private readonly Process _process;
    private readonly string _folder;
    private readonly List<JsonNode> _received = [];
    private ClientWebSocket? _socket;
    private Stream? _input;
    private Stream? _output;
    private byte[] _pending = [];
    private int _next;

    // What the protocol calls the page: a session of DevTools, a context of BiDi, a page proxy of WebKit, whose target is the process that draws it.
    private string _page = string.Empty;
    private string _target = string.Empty;

    // Runs in every page before its own scripts, whatever the policy of the page is.
    private string? _preload;

    private BrowserRenderer(BrowserEngine engine, Process process, string folder)
    {
        _engine = engine;
        _process = process;
        _folder = folder;
    }

    /// <summary>Finds the program of an engine: the one that <c>POWERSHARP_BROWSER</c> names when it is of this engine, then the newest one of Playwright, then an installed one.</summary>
    /// <param name="engine">The engine.</param>
    /// <returns>The path, or <see langword="null"/> when there is none.</returns>
    public static string? Find(BrowserEngine engine)
    {
        if (Environment.GetEnvironmentVariable("POWERSHARP_BROWSER") is { Length: > 0 } named && EngineOf(named) == engine && File.Exists(named))
        {
            return named;
        }

        return Installed(engine).FirstOrDefault(File.Exists);
    }

    /// <summary>Starts a browser.</summary>
    /// <param name="engine">The engine.</param>
    /// <param name="program">The program, from <see cref="Find"/>.</param>
    /// <param name="ct">Ends the wait.</param>
    /// <returns>The renderer, with one empty page.</returns>
    public static async Task<BrowserRenderer> StartAsync(BrowserEngine engine, string program, CancellationToken ct)
    {
        string folder = Directory.CreateTempSubdirectory("powersharp-browser-").FullName;
        string profile = Directory.CreateDirectory(Path.Combine(folder, "profile")).FullName;
        ProcessStartInfo start = engine switch
        {
            BrowserEngine.Chromium => Chromium(program, profile),
            BrowserEngine.Firefox => Firefox(program, profile, Directory.CreateDirectory(Path.Combine(folder, "home")).FullName),
            _ => WebKit(program, profile),
        };
        start.UseShellExecute = false;
        start.CreateNoWindow = true;
        start.RedirectStandardError = true;
        start.RedirectStandardOutput = true;
        start.RedirectStandardInput = true;
        var renderer = new BrowserRenderer(engine, Process.Start(start)!, folder);
        try
        {
            using var patience = CancellationTokenSource.CreateLinkedTokenSource(ct);
            patience.CancelAfter(s_patience);
            await renderer.ConnectAsync(profile, patience.Token);
            return renderer;
        }
        catch
        {
            await renderer.DisposeAsync();
            throw;
        }
    }

    /// <summary>Draws a file.</summary>
    /// <param name="file">The path of the SVG file, whose root element has the size of the picture in pixels.</param>
    /// <param name="width">The width of the window in pixels.</param>
    /// <param name="height">The height of the window in pixels.</param>
    /// <param name="ct">Ends the wait.</param>
    /// <returns>What the window shows.</returns>
    public async Task<RgbaImage> RenderAsync(string file, int width, int height, CancellationToken ct)
    {
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(ct);
        patience.CancelAfter(s_patience);
        await OpenAsync(new Uri(file).AbsoluteUri, width, height, patience.Token);
        return Decode(await CaptureAsync(width, height, patience.Token));
    }

    /// <summary>Gets what the window shows of the open page.</summary>
    /// <param name="width">The width of the window in pixels.</param>
    /// <param name="height">The height of the window in pixels.</param>
    /// <param name="ct">Ends the wait.</param>
    /// <returns>The picture.</returns>
    public async Task<RgbaImage> ShootAsync(int width, int height, CancellationToken ct)
    {
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(ct);
        patience.CancelAfter(s_patience);
        return Decode(await CaptureAsync(width, height, patience.Token));
    }

    /// <summary>Lets a script run in every page that is opened from now on, before the scripts of the page and whatever its policy is. A browser takes one such script.</summary>
    /// <param name="script">The script.</param>
    /// <param name="ct">Ends the wait.</param>
    public async Task PreloadAsync(string script, CancellationToken ct)
    {
        Assert.IsNull(_preload);

        // WebKit runs the script twice in some pages, so that each listener heard everything twice.
        script = "if (!window.isPreloaded) { window.isPreloaded = true;\n" + script + "\n}";
        _preload = script;
        switch (_engine)
        {
            case BrowserEngine.Chromium:
                _ = await SendAsync("Page.addScriptToEvaluateOnNewDocument", new() { ["source"] = script }, ct);
                break;
            case BrowserEngine.Firefox:
                _ = await SendAsync("script.addPreloadScript", new() { ["functionDeclaration"] = "() => {" + script + "}" }, ct);
                break;
            default:
                _ = await SendToTargetAsync("Page.setBootstrapScript", new() { ["source"] = script }, ct);
                break;
        }
    }

    /// <summary>Opens a page in a window of a size.</summary>
    /// <param name="address">The address.</param>
    /// <param name="width">The width of the window in pixels.</param>
    /// <param name="height">The height of the window in pixels.</param>
    /// <param name="ct">Ends the wait.</param>
    public async Task GoAsync(string address, int width, int height, CancellationToken ct)
    {
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(ct);
        patience.CancelAfter(s_patience);
        await OpenAsync(address, width, height, patience.Token);
    }

    /// <summary>Evaluates a script in the open page.</summary>
    /// <param name="expression">An expression that gives a promise of a text.</param>
    /// <param name="ct">Ends the wait.</param>
    /// <returns>The text.</returns>
    public async Task<string> AskAsync(string expression, CancellationToken ct)
    {
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(ct);
        patience.CancelAfter(s_patience);
        return await EvaluateAsync(expression, patience.Token);
    }

    /// <summary>Opens a page and evaluates a script in it.</summary>
    /// <param name="file">The path of the page.</param>
    /// <param name="expression">An expression that gives a promise of a text.</param>
    /// <param name="ct">Ends the wait.</param>
    /// <returns>The text.</returns>
    /// <exception cref="InvalidOperationException">The script threw an exception.</exception>
    public async Task<string> EvaluateAsync(string file, string expression, CancellationToken ct)
    {
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(ct);
        patience.CancelAfter(s_patience);
        await OpenAsync(new Uri(file).AbsoluteUri, 1280, 800, patience.Token);
        return await EvaluateAsync(expression, patience.Token);
    }

    /// <summary>Gets the roles and names of the open page as the browser gives them to assistive technology. Only Chromium offers its accessibility tree.</summary>
    /// <param name="ct">Ends the wait.</param>
    /// <returns>The nodes in the order of the tree, without those that it ignores.</returns>
    public async Task<IReadOnlyList<(string Role, string Name)>> ReadAccessibilityTreeAsync(CancellationToken ct)
    {
        Assert.AreEqual(BrowserEngine.Chromium, _engine);
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(ct);
        patience.CancelAfter(s_patience);
        JsonNode tree = await SendAsync("Accessibility.getFullAXTree", [], patience.Token);
        return [.. tree["nodes"]!.AsArray().Where(static node => node!["ignored"]?.GetValue<bool>() != true)
            .Select(static node => (node!["role"]?["value"]?.GetValue<string>() ?? string.Empty, node["name"]?["value"]?.GetValue<string>() ?? string.Empty))];
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        _socket?.Dispose();
        try
        {
            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
                using var patience = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                await _process.WaitForExitAsync(patience.Token);
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or OperationCanceledException)
        {
            // It ended by itself, or the system ends it later.
        }

        _process.Dispose();
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A process of the browser still holds its profile; the folder is in the temporary directory.
        }
    }

    /// <summary>Gets the engine of a program from the name of its file.</summary>
    internal static BrowserEngine EngineOf(string program)
    {
        string name = Path.GetFileName(program);
        return name.Contains("firefox", StringComparison.OrdinalIgnoreCase) ? BrowserEngine.Firefox
            : name.Contains("pw_run", StringComparison.OrdinalIgnoreCase) || name.Contains("webkit", StringComparison.OrdinalIgnoreCase) ? BrowserEngine.WebKit
            : BrowserEngine.Chromium;
    }

    private static IEnumerable<string> Installed(BrowserEngine engine)
    {
        (string prefix, string[] programs) = engine switch
        {
            BrowserEngine.Chromium => ("chromium_headless_shell-", (string[])["chrome-headless-shell-mac-arm64/chrome-headless-shell", "chrome-headless-shell-mac-x64/chrome-headless-shell",
                "chrome-headless-shell-linux64/chrome-headless-shell", "chrome-linux/headless_shell", "chrome-headless-shell-win64/chrome-headless-shell.exe"]),
            BrowserEngine.Firefox => ("firefox-", ["firefox/Nightly.app/Contents/MacOS/firefox", "firefox/firefox", "firefox/firefox.exe"]),

            // The pipe needs the redirections of a shell, so there is no WebKit on Windows.
            _ => ("webkit-", ["pw_run.sh"]),
        };
        foreach (string cache in Caches().Where(Directory.Exists))
        {
            foreach (string build in Directory.EnumerateDirectories(cache, prefix + "*").OrderByDescending(path => Number(path, prefix)))
            {
                foreach (string program in programs)
                {
                    yield return Path.Combine(build, program);
                }
            }
        }

        if (engine == BrowserEngine.WebKit)
        {
            yield break;
        }

        foreach (string root in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) })
        {
            if (engine == BrowserEngine.Firefox)
            {
                yield return Path.Combine(root, "Mozilla Firefox", "firefox.exe");
            }
            else
            {
                yield return Path.Combine(root, "Google", "Chrome", "Application", "chrome.exe");
                yield return Path.Combine(root, "Microsoft", "Edge", "Application", "msedge.exe");
            }
        }

        yield return engine == BrowserEngine.Firefox ? "/usr/bin/firefox" : "/usr/bin/google-chrome";
        yield return engine == BrowserEngine.Firefox ? "/Applications/Firefox.app/Contents/MacOS/firefox" : "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome";
    }

    private static RgbaImage Decode(string png)
    {
        using var decoded = RasterImage.Decode(Convert.FromBase64String(png));
        using RasterImage rgba = PixelConverter.Convert(decoded, PixelFormat.Rgba32);
        var image = new RgbaImage(rgba.Width, rgba.Height);
        for (int y = 0; y < rgba.Height; y++)
        {
            rgba.GetRowSpan(y)[..(4 * rgba.Width)].CopyTo(image.Pixels.AsSpan(4 * rgba.Width * y));
        }

        return image;
    }

    // Where Playwright keeps its browsers on each system.
    private static IEnumerable<string> Caches()
    {
        if (Environment.GetEnvironmentVariable("PLAYWRIGHT_BROWSERS_PATH") is { Length: > 0 } named)
        {
            yield return named;
        }

        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        yield return Path.Combine(home, "Library", "Caches", "ms-playwright");
        yield return Path.Combine(home, ".cache", "ms-playwright");
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ms-playwright");
    }

    private static int Number(string path, string prefix)
    {
        return int.TryParse(Path.GetFileName(path).AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : 0;
    }

    private static ProcessStartInfo Chromium(string program, string profile)
    {
        return new ProcessStartInfo(program,
        [
            "--headless", "--disable-gpu", "--no-first-run", "--no-default-browser-check", "--hide-scrollbars", "--disable-background-networking", "--disable-component-update", "--disable-extensions",
            "--force-color-profile=srgb", "--force-device-scale-factor=1", "--host-resolver-rules=MAP * ~NOTFOUND", "--remote-debugging-port=0", "--user-data-dir=" + profile, "about:blank",
        ]);
    }

    // Playwright's Firefox does not start with the home folder of the user on macOS, and it looks for it in two variables. Its proxy is a closed port, so that it reaches no host.
    private static ProcessStartInfo Firefox(string program, string profile, string home)
    {
        File.WriteAllLines(Path.Combine(profile, "user.js"),
        [
            "user_pref('network.proxy.type', 1);",
            "user_pref('network.proxy.http', '127.0.0.1');",
            "user_pref('network.proxy.http_port', 9);",
            "user_pref('network.proxy.ssl', '127.0.0.1');",
            "user_pref('network.proxy.ssl_port', 9);",
            "user_pref('app.update.enabled', false);",
            "user_pref('datareporting.policy.dataSubmissionEnabled', false);",
            "user_pref('browser.shell.checkDefaultBrowser', false);",
            "user_pref('gfx.color_management.mode', 0);",
            "user_pref('ui.prefersReducedMotion', 0);",
        ]);
        var start = new ProcessStartInfo(program, ["--headless", "--no-remote", "--profile", profile, "--remote-debugging-port=0", "about:blank"]);
        start.Environment["HOME"] = home;
        start.Environment["CFFIXED_USER_HOME"] = home;
        return start;
    }

    // The browser reads its commands from descriptor 3 and writes to descriptor 4; they are the standard streams of the shell.
    private static ProcessStartInfo WebKit(string program, string profile)
    {
        return new ProcessStartInfo("/bin/sh",
            ["-c", "exec \"$0\" --inspector-pipe --headless --no-startup-window --user-data-dir=\"$1\" 3<&0 4>&1 1>&2 </dev/null", program, profile]);
    }

    private async Task ConnectAsync(string profile, CancellationToken ct)
    {
        if (_engine == BrowserEngine.WebKit)
        {
            _process.ErrorDataReceived += static (_, _) => { };
            _process.BeginErrorReadLine();
            _input = _process.StandardInput.BaseStream;
            _output = _process.StandardOutput.BaseStream;
            _ = await SendAsync("Playwright.enable", [], ct);
            string context = Text(await SendAsync("Playwright.createContext", [], ct), "browserContextId");
            _page = Text(await SendAsync("Playwright.createPage", new() { ["browserContextId"] = context }, ct), "pageProxyId");
            _ = await WaitAsync(_ => _target.Length > 0, ct, keep: true);
            return;
        }

        string address = _engine == BrowserEngine.Chromium ? await ReadPortAsync(profile, ct) : await ReadAddressAsync(ct) + "/session";
        _process.OutputDataReceived += static (_, _) => { };
        _process.BeginOutputReadLine();
        _socket = new ClientWebSocket();
        await _socket.ConnectAsync(new Uri(address), ct);
        if (_engine == BrowserEngine.Firefox)
        {
            _ = await SendAsync("session.new", new() { ["capabilities"] = new JsonObject() }, ct);
            _page = Text((await SendAsync("browsingContext.getTree", [], ct))["contexts"]![0]!, "context");
            return;
        }

        string target = Text(await SendAsync("Target.createTarget", new() { ["url"] = "about:blank" }, ct), "targetId");
        _page = Text(await SendAsync("Target.attachToTarget", new() { ["targetId"] = target, ["flatten"] = true }, ct), "sessionId");
        _ = await SendAsync("Page.enable", [], ct);
    }

    private async Task<string> ReadPortAsync(string profile, CancellationToken ct)
    {
        _process.ErrorDataReceived += static (_, _) => { };
        _process.BeginErrorReadLine();
        string file = Path.Combine(profile, "DevToolsActivePort");
        while (true)
        {
            try
            {
                if (File.Exists(file) && await File.ReadAllLinesAsync(file, ct) is { Length: >= 2 } lines)
                {
                    return "ws://127.0.0.1:" + lines[0] + lines[1];
                }
            }
            catch (IOException)
            {
                // The browser is writing it.
            }

            Assert.IsFalse(_process.HasExited, "The browser ended before it opened its port.");
            await Task.Delay(50, ct);
        }
    }

    private async Task<string> ReadAddressAsync(CancellationToken ct)
    {
        const string Listening = "WebDriver BiDi listening on ";
        var said = new ConcurrentQueue<string>();
        var address = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        _process.ErrorDataReceived += (_, line) =>
        {
            int at = line.Data?.IndexOf(Listening, StringComparison.Ordinal) ?? -1;
            if (at >= 0)
            {
                _ = address.TrySetResult(line.Data![(at + Listening.Length)..].Trim());
            }
            else if (line.Data is null)
            {
                _ = address.TrySetException(new InvalidOperationException("Firefox ended before it opened its port: " + string.Join('\n', said)));
            }
            else if (!address.Task.IsCompleted)
            {
                said.Enqueue(line.Data);
            }
        };
        _process.BeginErrorReadLine();
        return await address.Task.WaitAsync(ct);
    }

    // Opens a page and waits for its fonts.
    private async Task OpenAsync(string url, int width, int height, CancellationToken ct)
    {
        switch (_engine)
        {
            case BrowserEngine.Chromium:
                _ = await SendAsync("Emulation.setDeviceMetricsOverride", new() { ["width"] = width, ["height"] = height, ["deviceScaleFactor"] = 1, ["mobile"] = false }, ct);

                // Windows on a server has animations off, and a page then plays none.
                _ = await SendAsync("Emulation.setEmulatedMedia", new() { ["features"] = new JsonArray(new JsonObject { ["name"] = "prefers-reduced-motion", ["value"] = "no-preference" }) }, ct);
                _received.Clear();
                _ = await SendAsync("Page.navigate", new() { ["url"] = url }, ct);
                _ = await WaitAsync(static found => Method(found) == "Page.loadEventFired", ct);
                break;
            case BrowserEngine.Firefox:
                _ = await SendAsync("browsingContext.setViewport",
                    new() { ["context"] = _page, ["viewport"] = new JsonObject { ["width"] = width, ["height"] = height }, ["devicePixelRatio"] = 1 }, ct);
                _ = await SendAsync("browsingContext.navigate", new() { ["context"] = _page, ["url"] = url, ["wait"] = "complete" }, ct);
                break;
            default:
                _ = await SendAsync("Emulation.setDeviceMetricsOverride", new() { ["width"] = width, ["height"] = height, ["fixedLayout"] = false, ["deviceScaleFactor"] = 1 }, ct);
                _received.Clear();
                _ = await SendAsync("Playwright.navigate", new() { ["url"] = url, ["pageProxyId"] = _page }, ct);
                _ = await WaitAsync(static found => Inner(found) is { } inner && Method(inner) == "Page.loadEventFired", ct);
                break;
        }

        _ = await EvaluateAsync(FontsReady, ct);
    }

    // The three protocols wrap the value of the promise in the same way.
    private async Task<string> EvaluateAsync(string expression, CancellationToken ct)
    {
        JsonNode reply;
        switch (_engine)
        {
            case BrowserEngine.Chromium:
                reply = await SendAsync("Runtime.evaluate", new() { ["expression"] = expression, ["awaitPromise"] = true, ["returnByValue"] = true }, ct);
                break;
            case BrowserEngine.Firefox:
                reply = await SendAsync("script.evaluate", new() { ["expression"] = expression, ["target"] = new JsonObject { ["context"] = _page }, ["awaitPromise"] = true }, ct);
                break;
            default:
                JsonNode promise = await SendToTargetAsync("Runtime.evaluate", new() { ["expression"] = "Promise.resolve(" + expression + ")" }, ct);
                reply = await SendToTargetAsync("Runtime.awaitPromise", new() { ["promiseObjectId"] = Text(promise["result"]!, "objectId"), ["returnByValue"] = true }, ct);
                Assert.AreNotEqual(true, reply["wasThrown"]?.GetValue<bool>(), reply.ToJsonString());
                break;
        }

        return Text(reply["result"]!, "value");
    }

    private async Task<string> CaptureAsync(int width, int height, CancellationToken ct)
    {
        switch (_engine)
        {
            case BrowserEngine.Chromium:
                return Text(await SendAsync("Page.captureScreenshot", new() { ["format"] = "png" }, ct), "data");
            case BrowserEngine.Firefox:
                return Text(await SendAsync("browsingContext.captureScreenshot", new() { ["context"] = _page }, ct), "data");
            default:
                JsonNode picture = await SendToTargetAsync("Page.snapshotRect", new() { ["x"] = 0, ["y"] = 0, ["width"] = width, ["height"] = height, ["coordinateSystem"] = "Viewport" }, ct);
                string data = Text(picture, "dataURL");
                return data[(data.IndexOf(',', StringComparison.Ordinal) + 1)..];
        }
    }

    private async Task<JsonNode> SendAsync(string method, JsonObject parameters, CancellationToken ct)
    {
        int id = await PostAsync(method, parameters, ct);
        JsonNode reply = await WaitAsync(found => found["id"]?.GetValue<int>() == id, ct);
        return Result(method, reply);
    }

    private async Task<int> PostAsync(string method, JsonObject parameters, CancellationToken ct)
    {
        int id = ++_next;
        var message = new JsonObject { ["id"] = id, ["method"] = method, ["params"] = parameters };
        if (_engine == BrowserEngine.Chromium && _page.Length > 0)
        {
            message["sessionId"] = _page;
        }
        else if (_engine == BrowserEngine.WebKit && !method.StartsWith("Playwright.", StringComparison.Ordinal))
        {
            message["pageProxyId"] = _page;
        }

        byte[] bytes = Encoding.UTF8.GetBytes(message.ToJsonString());
        if (_socket is not null)
        {
            await _socket.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, ct);
        }
        else
        {
            await _input!.WriteAsync((byte[])[.. bytes, 0], ct);
            await _input.FlushAsync(ct);
        }

        return id;
    }

    // A command to the process that draws the page travels as text in a command to the browser.
    private async Task<int> PostToTargetAsync(string target, string method, JsonObject parameters, CancellationToken ct)
    {
        int id = ++_next;
        string message = new JsonObject { ["id"] = id, ["method"] = method, ["params"] = parameters }.ToJsonString();
        _ = await PostAsync("Target.sendMessageToTarget", new() { ["targetId"] = target, ["message"] = message }, ct);
        return id;
    }

    private async Task<JsonNode> SendToTargetAsync(string method, JsonObject parameters, CancellationToken ct)
    {
        int id = await PostToTargetAsync(_target, method, parameters, ct);
        JsonNode reply = await WaitAsync(found => Inner(found)?["id"]?.GetValue<int>() == id, ct);
        return Result(method, Inner(reply)!);
    }

    // Takes the first message that fits, one that came before or the next one.
    private async Task<JsonNode> WaitAsync(Predicate<JsonNode> fits, CancellationToken ct, bool keep = false)
    {
        for (int i = 0; ; i++)
        {
            if (i == _received.Count)
            {
                JsonNode message = JsonNode.Parse(await ReceiveAsync(ct))!;
                _received.Add(message);
                await FollowAsync(message, ct);
            }

            JsonNode found = _received[i];
            if (fits(found))
            {
                if (!keep)
                {
                    _received.RemoveAt(i);
                }

                return found;
            }
        }
    }

    // WebKit holds a new process until it is told to go on, and draws a page in another process after some navigations.
    private async Task FollowAsync(JsonNode message, CancellationToken ct)
    {
        if (_engine != BrowserEngine.WebKit)
        {
            return;
        }

        if (Method(message) == "Target.targetCreated" && message["params"]!["targetInfo"] is { } info && Text(info, "type") == "page")
        {
            if (_page.Length == 0)
            {
                _page = Text(message, "pageProxyId");
            }

            string target = Text(info, "targetId");
            _ = await PostToTargetAsync(target, "Page.enable", [], ct);
            if (_preload is not null)
            {
                _ = await PostToTargetAsync(target, "Page.setBootstrapScript", new() { ["source"] = _preload }, ct);
            }

            _ = await PostAsync("Target.resume", new() { ["targetId"] = target }, ct);
            if (info["isProvisional"]?.GetValue<bool>() != true)
            {
                _target = target;
            }
        }
        else if (Method(message) == "Target.didCommitProvisionalTarget")
        {
            _target = Text(message["params"]!, "newTargetId");
        }
    }

    private async Task<byte[]> ReceiveAsync(CancellationToken ct)
    {
        byte[] buffer = new byte[1 << 16];
        using var message = new MemoryStream();
        if (_socket is not null)
        {
            while (true)
            {
                ValueWebSocketReceiveResult part = await _socket.ReceiveAsync(buffer.AsMemory(), ct);
                if (part.MessageType == WebSocketMessageType.Close)
                {
                    throw new InvalidOperationException("The browser closed the connection.");
                }

                message.Write(buffer, 0, part.Count);
                if (part.EndOfMessage)
                {
                    return message.ToArray();
                }
            }
        }

        while (true)
        {
            int end = Array.IndexOf(_pending, (byte)0);
            if (end >= 0)
            {
                message.Write(_pending, 0, end);
                _pending = _pending[(end + 1)..];
                return message.ToArray();
            }

            message.Write(_pending);
            int read = await _output!.ReadAsync(buffer, ct);
            _pending = read == 0 ? throw new InvalidOperationException("The browser closed the pipe.") : buffer[..read];
        }
    }

    private static JsonNode? Inner(JsonNode message)
    {
        return Method(message) == "Target.dispatchMessageFromTarget" ? JsonNode.Parse(Text(message["params"]!, "message")) : null;
    }

    private static JsonNode Result(string method, JsonNode reply)
    {
        // BiDi says "type": "error" beside it; an exception in the page comes as a result.
        return reply["error"] is null && reply["result"] is { } result && result["exceptionDetails"] is null
            ? result
            : throw new InvalidOperationException(method + ": " + reply.ToJsonString(new JsonSerializerOptions { WriteIndented = false }));
    }

    private static string? Method(JsonNode message)
    {
        return message["method"]?.GetValue<string>();
    }

    private static string Text(JsonNode node, string property)
    {
        return node[property]!.GetValue<string>();
    }
}

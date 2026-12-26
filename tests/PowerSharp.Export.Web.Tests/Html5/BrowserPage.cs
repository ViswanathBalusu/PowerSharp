// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.Imaging;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Export.Web.Tests.Html5;

/// <summary>
/// A page in an installed Chrome or Edge without a window, driven over the DevTools protocol with the shared framework only: Microsoft.Playwright is not on the allow-list of spec 02 section 2. The browser has a profile of its own and can reach no host,
/// and a test fails when the page asks for anything other than the file that was exported, or when its script or policy reports an error.
/// </summary>
internal sealed class BrowserPage : IAsyncDisposable
{
    // Holds every animation still and moves it when the test says so, in the order in which they end. The player has no clock but animations.
    internal const string Clock = """
        (() => {
          const all = new Set();
          const proto = Animation.prototype;
          const native = { play: proto.play, pause: proto.pause, cancel: proto.cancel, finish: proto.finish };
          const add = animation => { if (!animation.fake) { animation.fake = { state: 'running' }; all.add(animation); native.pause.call(animation); } return animation; };
          const animate = Element.prototype.animate;
          Element.prototype.animate = function (...args) { return add(animate.apply(this, args)); };
          proto.play = function () { add(this).fake.state = 'running'; };
          proto.pause = function () { add(this).fake.state = 'paused'; };
          proto.cancel = function () { all.delete(this); if (this.fake) { this.fake.state = 'idle'; } native.cancel.call(this); };
          Object.defineProperty(proto, 'playState', { get() { return this.fake ? this.fake.state : 'idle'; } });
          Object.defineProperty(proto, 'onfinish', { set(action) { this.whenDone = action; } });
          window.tick = async ms => {
            for (let left = ms; ;) {
              await null;
              const running = [...all].filter(animation => animation.fake.state === 'running');
              const rest = animation => animation.effect.getComputedTiming().endTime - (animation.currentTime || 0);
              const step = Math.min(left, ...running.map(rest));
              for (const animation of running) { animation.currentTime = (animation.currentTime || 0) + step; }
              left -= step;
              const over = running.filter(animation => animation.fake.state === 'running' && rest(animation) <= 0.0001);
              for (const animation of over) {
                if (animation.fake.state === 'running') {
                  animation.fake.state = 'finished';
                  native.finish.call(animation);
                  if (animation.whenDone) { animation.whenDone(); }
                }
              }
              await null;
              if (left <= 0 && over.length === 0) { return; }
            }
          };
        })();
        """;

    private static readonly SemaphoreSlim s_start = new(1, 1);
    private static Browser? s_browser;

    private readonly Browser _browser;
    private readonly string _session;
    private readonly string _context;
    private readonly string _folder;
    private readonly string _address;

    private BrowserPage(Browser browser, string session, string context, string folder, string address)
    {
        _browser = browser;
        _session = session;
        _context = context;
        _folder = folder;
        _address = address;
    }

    /// <summary>Opens a page.</summary>
    /// <param name="page">The markup.</param>
    /// <param name="ct">Ends the wait.</param>
    /// <param name="width">The width of the window.</param>
    /// <param name="height">The height of the window.</param>
    /// <param name="hasClock">Whether the test moves the time with <see cref="TickAsync"/>; otherwise animations run by themselves.</param>
    /// <param name="isReduced">Whether the viewer asked for less motion.</param>
    /// <param name="hash">The fragment of the address.</param>
    /// <param name="hasScript">Whether the page may run its script.</param>
    /// <param name="files">Files beside the page.</param>
    public static async Task<BrowserPage> OpenAsync(
        string page, CancellationToken ct, int width = 960, int height = 540, bool hasClock = true, bool isReduced = false, string hash = "", bool hasScript = true, IReadOnlyDictionary<string, string>? files = null)
    {
        Browser browser = await GetBrowserAsync(ct);
        string folder = Directory.CreateTempSubdirectory("powersharp-html5-").FullName;
        string file = Path.Combine(folder, "page.html");
        await File.WriteAllTextAsync(file, page, ct);
        foreach ((string path, string content) in files ?? new Dictionary<string, string>())
        {
            string beside = Path.Combine(folder, path);
            _ = Directory.CreateDirectory(Path.GetDirectoryName(beside)!);
            await File.WriteAllTextAsync(beside, content, ct);
        }

        string context = (await browser.SendAsync(null, "Target.createBrowserContext", [], ct))["browserContextId"]!.GetValue<string>();
        string target = (await browser.SendAsync(null, "Target.createTarget", new() { ["url"] = "about:blank", ["browserContextId"] = context }, ct))["targetId"]!.GetValue<string>();
        string session = (await browser.SendAsync(null, "Target.attachToTarget", new() { ["targetId"] = target, ["flatten"] = true }, ct))["sessionId"]!.GetValue<string>();
        var result = new BrowserPage(browser, session, context, folder, new Uri(file).AbsoluteUri);
        foreach (string domain in (string[])["Page", "Runtime", "Network", "Log"])
        {
            _ = await result.SendAsync(domain + ".enable", [], ct);
        }

        _ = await result.SendAsync("Emulation.setFocusEmulationEnabled", new() { ["enabled"] = true }, ct);
        _ = await result.SendAsync("Emulation.setScriptExecutionDisabled", new() { ["value"] = !hasScript }, ct);
        await result.ResizeAsync(width, height, ct);
        _ = await result.SendAsync("Emulation.setEmulatedMedia", new()
        {
            ["features"] = new JsonArray(new JsonObject { ["name"] = "prefers-reduced-motion", ["value"] = isReduced ? "reduce" : "no-preference" }),
        }, ct);
        if (hasClock)
        {
            _ = await result.SendAsync("Page.addScriptToEvaluateOnNewDocument", new() { ["source"] = Clock }, ct);
        }

        _ = await result.SendAsync("Page.navigate", new() { ["url"] = result._address + hash }, ct);
        await browser.WaitAsync(session, "Page.loadEventFired", ct);
        return result;
    }

    /// <summary>Ends the browser of the test run.</summary>
    public static void Shutdown()
    {
        s_browser?.Dispose();
        s_browser = null;
    }

    public async Task ResizeAsync(int width, int height, CancellationToken ct)
    {
        _ = await SendAsync("Emulation.setDeviceMetricsOverride", new() { ["width"] = width, ["height"] = height, ["deviceScaleFactor"] = 1, ["mobile"] = false }, ct);
        _ = await EvalAsync("1", ct);
    }

    /// <summary>Gets the value of an expression as text.</summary>
    public async Task<string> EvalAsync(string expression, CancellationToken ct)
    {
        JsonNode reply = await SendAsync("Runtime.evaluate", new() { ["expression"] = expression, ["awaitPromise"] = true, ["returnByValue"] = true }, ct);
        Assert.IsNull(reply["exceptionDetails"], reply["exceptionDetails"]?.ToJsonString());
        JsonNode? value = reply["result"]!["value"];
        return value is null ? string.Empty : value.GetValueKind() == JsonValueKind.String ? value.GetValue<string>() : value.ToJsonString();
    }

    /// <summary>Lets the animations go on for a time.</summary>
    public async Task TickAsync(double ms, CancellationToken ct)
    {
        _ = await EvalAsync("tick(" + ms.ToString(CultureInfo.InvariantCulture) + ")", ct);
    }

    /// <summary>Presses a key, as a keyboard does.</summary>
    public async Task KeyAsync(string key, CancellationToken ct)
    {
        int code = key switch
        {
            "ArrowLeft" => 37,
            "ArrowRight" => 39,
            "PageUp" => 33,
            "PageDown" => 34,
            "End" => 35,
            "Home" => 36,
            "Backspace" => 8,
            "Tab" => 9,
            "Enter" => 13,
            "Escape" => 27,
            _ => char.ToUpperInvariant(key[0]),
        };
        string? text = key.Length == 1 ? key : key == "Enter" ? "\r" : null;
        var down = new JsonObject { ["type"] = text is null ? "rawKeyDown" : "keyDown", ["key"] = key, ["windowsVirtualKeyCode"] = code };
        if (text is not null)
        {
            down["text"] = text;
        }

        _ = await SendAsync("Input.dispatchKeyEvent", down, ct);
        _ = await SendAsync("Input.dispatchKeyEvent", new() { ["type"] = "keyUp", ["key"] = key, ["windowsVirtualKeyCode"] = code }, ct);
    }

    /// <summary>Clicks at a place of the window.</summary>
    public async Task ClickAsync(double x, double y, CancellationToken ct)
    {
        foreach (string type in (string[])["mousePressed", "mouseReleased"])
        {
            _ = await SendAsync("Input.dispatchMouseEvent", new() { ["type"] = type, ["x"] = x, ["y"] = y, ["button"] = "left", ["clickCount"] = 1 }, ct);
        }
    }

    /// <summary>Clicks in the middle of an element.</summary>
    public async Task ClickAsync(string selector, CancellationToken ct)
    {
        string place = await EvalAsync("(()=>{const r=document.querySelector(" + JsonSerializer.Serialize(selector) + ").getBoundingClientRect();return (r.x+r.width/2)+' '+(r.y+r.height/2);})()", ct);
        string[] parts = place.Split(' ');
        await ClickAsync(double.Parse(parts[0], CultureInfo.InvariantCulture), double.Parse(parts[1], CultureInfo.InvariantCulture), ct);
    }

    /// <summary>Gets what the window shows.</summary>
    public async Task<RgbaImage> CaptureAsync(CancellationToken ct)
    {
        string file = (await SendAsync("Page.captureScreenshot", new() { ["format"] = "png" }, ct))["data"]!.GetValue<string>();
        using var image = RasterImage.Decode(Convert.FromBase64String(file), ct: ct);
        return Html5Deck.ToRgba(image);
    }

    public Task<JsonNode> SendAsync(string method, JsonObject parameters, CancellationToken ct)
    {
        return _browser.SendAsync(_session, method, parameters, ct);
    }

    /// <summary>Records what the browser does while something happens, as the performance panel of its developer tools does.</summary>
    /// <param name="categories">The kinds of events.</param>
    /// <param name="action">What happens.</param>
    /// <param name="ct">Ends the wait.</param>
    /// <returns>The events of all processes of the browser, in no order. Their times are in microseconds.</returns>
    public async Task<List<JsonNode>> TraceAsync(string[] categories, Func<Task> action, CancellationToken ct)
    {
        _ = await SendAsync("Tracing.start", new()
        {
            ["transferMode"] = "ReportEvents",
            ["traceConfig"] = new JsonObject { ["recordMode"] = "recordAsMuchAsPossible", ["includedCategories"] = new JsonArray([.. categories.Select(static name => JsonValue.Create(name))]) },
        }, ct);
        await action();
        _ = await SendAsync("Tracing.end", [], ct);
        await _browser.WaitAsync(_session, "Tracing.tracingComplete", ct);
        return [.. _browser.TakeEvents(_session, "Tracing.").Where(static found => found["method"]!.GetValue<string>() == "Tracing.dataCollected").SelectMany(static found => found["params"]!["value"]!.AsArray()).OfType<JsonNode>()];
    }

    /// <summary>Closes the page and checks what it asked for and reported.</summary>
    public async ValueTask DisposeAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        _ = await _browser.SendAsync(null, "Target.disposeBrowserContext", new() { ["browserContextId"] = _context }, timeout.Token);
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The folder is in the temporary directory.
        }

        string folder = _address[..(_address.LastIndexOf('/') + 1)];
        foreach (JsonNode found in _browser.TakeEvents(_session))
        {
            string method = found["method"]!.GetValue<string>();
            JsonNode parameters = found["params"]!;
            if (method == "Network.requestWillBeSent")
            {
                string url = parameters["request"]!["url"]!.GetValue<string>();
                Assert.IsTrue(url.StartsWith(folder, StringComparison.Ordinal) || url.StartsWith("data:", StringComparison.Ordinal), "The page asked for " + url);
            }
            else if (method == "Runtime.exceptionThrown" || (method == "Log.entryAdded" && parameters["entry"]!["level"]!.GetValue<string>() == "error"))
            {
                Assert.Fail("The page reported " + parameters.ToJsonString());
            }
        }
    }

    private static async Task<Browser> GetBrowserAsync(CancellationToken ct)
    {
        await s_start.WaitAsync(ct);
        try
        {
            return s_browser ??= await Browser.StartAsync(ct);
        }
        finally
        {
            _ = s_start.Release();
        }
    }

    private sealed class Browser : IDisposable
    {
        private readonly Process _process;
        private readonly string _profile;
        private readonly ClientWebSocket _socket = new();
        private readonly SemaphoreSlim _sending = new(1, 1);
        private readonly ConcurrentDictionary<int, TaskCompletionSource<JsonNode>> _replies = [];
        private readonly List<JsonNode> _events = [];
        private readonly CancellationTokenSource _closed = new();
        private int _next;

        private Browser(Process process, string profile)
        {
            _process = process;
            _profile = profile;
        }

        public static async Task<Browser> StartAsync(CancellationToken ct)
        {
            string? program = HtmlDeck.Browsers().FirstOrDefault(File.Exists);
            if (program is null)
            {
                Assert.Inconclusive("No Chromium browser is installed. Set POWERSHARP_BROWSER to one.");
            }

            string profile = Directory.CreateTempSubdirectory("powersharp-profile-").FullName;
            var start = new ProcessStartInfo(program!) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
            foreach (string argument in (string[])["--headless=new", "--disable-gpu", "--no-first-run", "--no-default-browser-check", "--disable-background-networking", "--disable-component-update", "--disable-extensions",
                "--force-color-profile=srgb", "--host-resolver-rules=MAP * ~NOTFOUND", "--remote-debugging-port=0", "--user-data-dir=" + profile, "about:blank"])
            {
                start.ArgumentList.Add(argument);
            }

            var browser = new Browser(Process.Start(start)!, profile);
            AppDomain.CurrentDomain.ProcessExit += (_, _) => browser.Dispose();
            browser._process.ErrorDataReceived += static (_, _) => { };
            browser._process.OutputDataReceived += static (_, _) => { };
            browser._process.BeginErrorReadLine();
            browser._process.BeginOutputReadLine();
            string portFile = Path.Combine(profile, "DevToolsActivePort");
            string[] lines = [];
            while (lines.Length < 2)
            {
                await Task.Delay(50, ct);
                try
                {
                    lines = File.Exists(portFile) ? await File.ReadAllLinesAsync(portFile, ct) : [];
                }
                catch (IOException)
                {
                    // The browser is writing it.
                }
            }

            await browser._socket.ConnectAsync(new Uri("ws://127.0.0.1:" + lines[0] + lines[1]), ct);
            _ = browser.ReceiveAsync();
            return browser;
        }

        public async Task<JsonNode> SendAsync(string? session, string method, JsonObject parameters, CancellationToken ct)
        {
            int id = Interlocked.Increment(ref _next);
            var reply = new TaskCompletionSource<JsonNode>(TaskCreationOptions.RunContinuationsAsynchronously);
            _replies[id] = reply;
            var message = new JsonObject { ["id"] = id, ["method"] = method, ["params"] = parameters };
            if (session is not null)
            {
                message["sessionId"] = session;
            }

            await _sending.WaitAsync(ct);
            try
            {
                await _socket.SendAsync(Encoding.UTF8.GetBytes(message.ToJsonString()), WebSocketMessageType.Text, endOfMessage: true, ct);
            }
            finally
            {
                _ = _sending.Release();
            }

            JsonNode result = await reply.Task.WaitAsync(ct);
            Assert.IsNull(result["error"], method + ": " + result["error"]?.ToJsonString());
            return result["result"]!;
        }

        public async Task WaitAsync(string session, string method, CancellationToken ct)
        {
            while (true)
            {
                lock (_events)
                {
                    if (_events.Any(found => IsOf(found, session) && found["method"]!.GetValue<string>() == method))
                    {
                        return;
                    }
                }

                await Task.Delay(5, ct);
            }
        }

        public List<JsonNode> TakeEvents(string session, string domain = "")
        {
            lock (_events)
            {
                List<JsonNode> found = [.. _events.Where(Fits)];
                _ = _events.RemoveAll(Fits);
                return found;
            }

            bool Fits(JsonNode item)
            {
                return IsOf(item, session) && item["method"]!.GetValue<string>().StartsWith(domain, StringComparison.Ordinal);
            }
        }

        public void Dispose()
        {
            try
            {
                _closed.Cancel();
                if (!_process.HasExited)
                {
                    _process.Kill(entireProcessTree: true);
                    _ = _process.WaitForExit(5000);
                }

                Directory.Delete(_profile, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                // A process of the browser still holds its profile; the folder is in the temporary directory.
            }
        }

        private static bool IsOf(JsonNode found, string session)
        {
            return found["sessionId"]?.GetValue<string>() == session;
        }

        private async Task ReceiveAsync()
        {
            byte[] buffer = new byte[1 << 16];
            using var message = new MemoryStream();
            try
            {
                while (true)
                {
                    ValueWebSocketReceiveResult part = await _socket.ReceiveAsync(buffer.AsMemory(), _closed.Token);
                    message.Write(buffer, 0, part.Count);
                    if (!part.EndOfMessage)
                    {
                        continue;
                    }

                    JsonNode node = JsonNode.Parse(message.GetBuffer().AsSpan(0, (int)message.Length))!;
                    message.SetLength(0);
                    if (node["id"] is { } id)
                    {
                        if (_replies.TryRemove(id.GetValue<int>(), out TaskCompletionSource<JsonNode>? reply))
                        {
                            reply.SetResult(node);
                        }
                    }
                    else
                    {
                        lock (_events)
                        {
                            _events.Add(node);
                        }
                    }
                }
            }
            catch (Exception exception) when (exception is OperationCanceledException or WebSocketException)
            {
                foreach (TaskCompletionSource<JsonNode> reply in _replies.Values)
                {
                    _ = reply.TrySetException(new IOException("The browser is gone.", exception));
                }
            }
        }
    }
}

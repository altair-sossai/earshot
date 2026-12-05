using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Earshot.Core.Diagnostics;
using Earshot.Core.Platform;

namespace Earshot.Core.Details;

/// <summary>
/// A llama.cpp server (llama-server.exe) running one language model for Earshot only: it listens on 127.0.0.1 at a
/// free port, answers only with a random key made for this run, never goes to the internet ("--offline") and is killed
/// with Earshot (<see cref="ChildProcessJob"/>). Started for a batch of meetings and stopped right after, so the
/// memory and the graphics card are given back.
/// </summary>
public sealed class LlamaServer : IAsyncDisposable
{
    private readonly Process _process;
    private readonly HttpClient _http;
    private readonly StringBuilder _log = new();

    private LlamaServer(Process process, int port, string key, int contextSize)
    {
        _process = process;
        ContextSize = contextSize;
        _http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}/"), Timeout = TimeSpan.FromMinutes(20) };
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", key);
    }

    /// <summary>Tokens the model sees at once (prompt and answer).</summary>
    public int ContextSize { get; }

    /// <summary>Whether the model runs on a graphics card (from the server's log), null when unknown.</summary>
    public string? Device { get; private set; }

    public static async Task<LlamaServer> StartAsync(string serverPath, string modelPath, bool useGpu, int contextSize, CancellationToken cancellationToken)
    {
        if (!File.Exists(serverPath))
        {
            throw new FileNotFoundException("llama.cpp is not installed.", serverPath);
        }

        if (!File.Exists(modelPath))
        {
            throw new FileNotFoundException("The language model is not downloaded.", modelPath);
        }

        var port = FreePort();
        var key = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
        var start = new ProcessStartInfo(serverPath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(serverPath)!,
        };
        string[] arguments =
        [
            "--model", modelPath,
            "--host", "127.0.0.1",
            "--port", port.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "--ctx-size", contextSize.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "--parallel", "1",
            "--no-webui",
            "--offline",
            "--reasoning", "off",
            "--no-slots",
        ];
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        if (useGpu)
        {
            start.ArgumentList.Add("--n-gpu-layers");
            start.ArgumentList.Add("all");
        }
        else
        {
            start.ArgumentList.Add("--device");
            start.ArgumentList.Add("none");
            start.ArgumentList.Add("--n-gpu-layers");
            start.ArgumentList.Add("0");
        }

        start.Environment["LLAMA_API_KEY"] = key; // not on the command line, where other programs could read it

        var process = new Process { StartInfo = start, EnableRaisingEvents = true };
        var server = new LlamaServer(process, port, key, contextSize);
        process.OutputDataReceived += (_, e) => server.Remember(e.Data);
        process.ErrorDataReceived += (_, e) => server.Remember(e.Data);
        Log.Info($"Starting llama.cpp with {Path.GetFileName(modelPath)} ({(useGpu ? "graphics card" : "processor")}, context {contextSize}).");
        try
        {
            process.Start();
            ChildProcessJob.Add(process);
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            await server.WaitReadyAsync(cancellationToken);
            return server;
        }
        catch
        {
            await server.DisposeAsync();
            throw;
        }
    }

    /// <summary>How many tokens <paramref name="text"/> takes for this model.</summary>
    public async Task<int> CountTokensAsync(string text, CancellationToken cancellationToken)
    {
        using var response = await _http.PostAsync("tokenize", Json(new JsonObject { ["content"] = text }), cancellationToken);
        var body = await Read(response, cancellationToken);
        return body["tokens"]?.AsArray().Count ?? throw new InvalidDataException("llama.cpp did not return tokens.");
    }

    /// <summary>One answer to <paramref name="system"/> + <paramref name="user"/>, shaped by the JSON <paramref name="schema"/>.</summary>
    public async Task<string> CompleteJsonAsync(string system, string user, JsonObject schema, int maxTokens, CancellationToken cancellationToken)
    {
        var request = new JsonObject
        {
            ["messages"] = new JsonArray(
                new JsonObject { ["role"] = "system", ["content"] = system },
                new JsonObject { ["role"] = "user", ["content"] = user }),
            ["temperature"] = 0.2,
            ["top_p"] = 0.9,
            ["max_tokens"] = maxTokens,
            ["response_format"] = new JsonObject
            {
                ["type"] = "json_schema",
                ["json_schema"] = new JsonObject { ["name"] = "meeting_details", ["strict"] = true, ["schema"] = schema },
            },
            ["chat_template_kwargs"] = new JsonObject { ["enable_thinking"] = false },
        };
        using var response = await _http.PostAsync("v1/chat/completions", Json(request), cancellationToken);
        var body = await Read(response, cancellationToken);
        return body["choices"]?[0]?["message"]?["content"]?.GetValue<string>() ?? throw new InvalidDataException("llama.cpp returned no answer.");
    }

    public async ValueTask DisposeAsync()
    {
        _http.Dispose();
        try
        {
            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                await _process.WaitForExitAsync(timeout.Token);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or OperationCanceledException)
        {
            // Never started, already gone, or still stopping after 10 s.
        }

        _process.Dispose();
    }

    /// <summary>The last lines llama.cpp printed (for errors).</summary>
    public string LogTail
    {
        get
        {
            lock (_log)
            {
                var lines = _log.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
                return string.Join('\n', lines.TakeLast(12));
            }
        }
    }

    private void Remember(string? line)
    {
        if (line is null)
        {
            return;
        }

        lock (_log)
        {
            if (_log.Length > 64_000)
            {
                _log.Remove(0, 32_000);
            }

            _log.AppendLine(line);
        }

        // e.g. "load_tensors: offloaded 37/37 layers to GPU" / "using device Vulkan0 (NVIDIA GeForce RTX 3070 Laptop GPU)"
        if (line.Contains("using device", StringComparison.OrdinalIgnoreCase) && line.IndexOf('(') is > 0 and var open && line.LastIndexOf(')') is var close && close > open)
        {
            Device = line[(open + 1)..close];
        }
    }

    private async Task WaitReadyAsync(CancellationToken cancellationToken)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromMinutes(3);
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_process.HasExited)
            {
                throw new InvalidOperationException($"llama.cpp stopped while loading the model (exit code {_process.ExitCode}).\n{LogTail}");
            }

            try
            {
                using var response = await _http.GetAsync("health", cancellationToken);
                if (response.StatusCode == HttpStatusCode.OK)
                {
                    return;
                }
            }
            catch (HttpRequestException)
            {
            }

            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException($"llama.cpp did not load the model within 3 minutes.\n{LogTail}");
            }

            await Task.Delay(250, cancellationToken);
        }
    }

    private static StringContent Json(JsonObject body) => new(body.ToJsonString(), Encoding.UTF8, "application/json");

    private async Task<JsonNode> Read(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"llama.cpp answered {(int)response.StatusCode}: {Truncate(text)}");
        }

        try
        {
            return JsonNode.Parse(text) ?? throw new InvalidDataException("llama.cpp returned an empty answer.");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"llama.cpp returned something that is not JSON: {Truncate(text)}", ex);
        }
    }

    private static string Truncate(string text) => text.Length <= 400 ? text : text[..400] + "…";

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using OpenVCO.Bots.Behaviours;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Population;

/// <summary>
/// The local-model voice for full bots' chat (docs/bots.md "Local model option"): an OpenAI-compatible chat completions call
/// to a server on this machine only. Off unless Bots.LocalModel.Enabled; the endpoint must be a loopback host (localhost,
/// 127.0.0.1, ::1) — anything else is refused when the host starts. No proxy is used and redirects are not followed, so a
/// request cannot leave the machine through the HTTP stack. Answers are cached; at most MaxConcurrent requests run at once
/// (a bot that finds them busy says its template line); each request is cancelled after TimeoutMs.
/// Note: a loopback proxy that forwards to a cloud service (e.g. a LiteLLM proxy with cloud models or tracing callbacks)
/// would defeat this; point the endpoint at the model server itself.
/// </summary>
public sealed class LocalChatModel : IChatComposer, IDisposable
{
    private const string Tag = "LocalModel";
    private readonly LocalModelSettings _settings;
    private readonly HttpClient _http;
    private readonly Uri _endpoint;
    private readonly SemaphoreSlim _slots;
    private readonly object _cacheSync = new();
    private readonly Dictionary<string, (string Line, DateTime At)> _cache = new(StringComparer.Ordinal);

    public int Requests, Failures, CacheHits, Busy;

    private LocalChatModel(LocalModelSettings settings, Uri endpoint, HttpMessageHandler? handler)
    {
        _settings = settings;
        _endpoint = endpoint;
        _http = new HttpClient(handler ?? new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false, UseCookies = false })
        {
            Timeout = TimeSpan.FromMilliseconds(Math.Max(200, settings.TimeoutMs) + 500),
        };
        _slots = new SemaphoreSlim(Math.Max(1, settings.MaxConcurrent));
    }

    public double TimeoutSeconds => Math.Max(200, _settings.TimeoutMs) / 1000.0;

    /// <summary>Whether an endpoint is acceptable: http(s) to a loopback host. <paramref name="reason"/> says why not.</summary>
    public static bool IsLocal(string endpoint, out Uri? uri, out string reason)
    {
        uri = null;
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out Uri? parsed) || parsed.Scheme is not ("http" or "https"))
        {
            reason = $"endpoint '{endpoint}' is not an http(s) URL";
            return false;
        }
        string host = parsed.Host.Trim('[', ']');
        bool loopback = string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)
                        || IPAddress.TryParse(host, out IPAddress? address) && IPAddress.IsLoopback(address);
        if (!loopback)
        {
            reason = $"endpoint host '{parsed.Host}' is not this machine (only localhost, 127.0.0.1 or ::1 are allowed)";
            return false;
        }
        if (parsed.UserInfo.Length > 0)
        {
            reason = "endpoint must not carry credentials";
            return false;
        }
        uri = parsed;
        reason = "";
        return true;
    }

    /// <summary>The composer for these settings, or null (off, or refused: the reason is logged).</summary>
    public static LocalChatModel? Create(LocalModelSettings settings, HttpMessageHandler? handler = null)
    {
        if (!settings.Enabled) return null;
        if (!IsLocal(settings.Endpoint, out Uri? uri, out string reason))
        {
            Log.Warn(Tag, $"local model disabled: {reason}");
            return null;
        }
        Log.Info(Tag, $"bot chat may be rephrased by the local model '{settings.Model}' at {uri} (timeout {settings.TimeoutMs} ms)");
        return new LocalChatModel(settings, uri!, handler);
    }

    public Task<string?> ComposeAsync(ChatPrompt prompt)
    {
        string key = prompt.CacheKey;
        lock (_cacheSync)
        {
            if (_cache.TryGetValue(key, out var hit) && GameClock.UtcNow - hit.At < TimeSpan.FromMinutes(10))
            {
                Interlocked.Increment(ref CacheHits);
                return Task.FromResult<string?>(hit.Line);
            }
        }
        if (!_slots.Wait(0))
        {
            Interlocked.Increment(ref Busy);
            return Task.FromResult<string?>(null);
        }
        return Task.Run(() => RequestAsync(prompt, key));
    }

    private async Task<string?> RequestAsync(ChatPrompt prompt, string key)
    {
        try
        {
            Interlocked.Increment(ref Requests);
            var body = new JsonObject
            {
                ["model"] = _settings.Model.Length > 0 ? _settings.Model : "local-model",
                ["messages"] = new JsonArray
                {
                    new JsonObject { ["role"] = "system", ["content"] = prompt.SystemText() },
                    new JsonObject { ["role"] = "user", ["content"] = prompt.UserText() },
                },
                ["max_tokens"] = Math.Clamp(_settings.MaxTokens, 8, 200),
                ["temperature"] = _settings.Temperature,
                ["stream"] = false,
            };
            using var cancel = new CancellationTokenSource(Math.Max(200, _settings.TimeoutMs));
            using var content = new StringContent(body.ToJsonString(), Encoding.UTF8);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            using HttpResponseMessage response = await _http.PostAsync(_endpoint, content, cancel.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                Interlocked.Increment(ref Failures);
                return null;
            }
            string json = await response.Content.ReadAsStringAsync(cancel.Token).ConfigureAwait(false);
            string? line = JsonNode.Parse(json)?["choices"]?[0]?["message"]?["content"]?.GetValue<string>();
            if (line != null && ChatFilter.Accept(line, prompt) is { } accepted)
                lock (_cacheSync)
                {
                    if (_cache.Count > 500) _cache.Clear();
                    _cache[key] = (accepted, GameClock.UtcNow);
                }
            return line;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or OperationCanceledException or JsonException
                                              or InvalidOperationException or FormatException)
        {
            Interlocked.Increment(ref Failures);
            return null;
        }
        finally
        {
            _slots.Release();
        }
    }

    public void Dispose()
    {
        _http.Dispose();
        _slots.Dispose();
    }
}

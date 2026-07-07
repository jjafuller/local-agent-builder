using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using BasicTuiAgent.Tools;

namespace BasicTuiAgent.Engine;

internal sealed class OpenAiClient
{
    private readonly HttpClient _http = new();

    public async Task<OpenAiMessage> CompleteAsync(IReadOnlyList<Dictionary<string, object?>> messages, IReadOnlyList<ToolDefinition> tools, CancellationToken cancellationToken)
    {
        var baseUrl = Config.Current.Api.OpenAiBaseUrl.TrimEnd('/');
        var apiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY") ?? "dummy";

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/chat/completions");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

        var body = new Dictionary<string, object?>
        {
            ["model"] = Config.Current.Api.OpenAiModel,
            ["messages"] = messages,
            ["temperature"] = 0.0,
            ["tools"] = tools.Select(t => t.ToOpenAiSchema()).ToArray(),
            ["tool_choice"] = "auto"
        };

        if (Config.Current.Settings.EnableThinking && !baseUrl.Contains("api.openai.com", StringComparison.OrdinalIgnoreCase))
        {
            body["extra_body"] = new Dictionary<string, object?>
            {
                ["chat_template_kwargs"] = new Dictionary<string, object?> { ["enable_thinking"] = true }
            };
        }

        request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        HttpResponseMessage response;
        string json;
        try
        {
            response = await _http.SendAsync(request, cancellationToken);
            json = await response.Content.ReadAsStringAsync(cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            return OpenAiMessage.FromText($"Failed to reach OpenAI-compatible endpoint at {baseUrl}: {ex.Message}");
        }
        catch (TaskCanceledException ex)
        {
            return OpenAiMessage.FromText($"OpenAI-compatible endpoint request timed out at {baseUrl}: {ex.Message}");
        }

        using (response)
        {
        if (!response.IsSuccessStatusCode)
        {
            return OpenAiMessage.FromText($"OpenAI-compatible endpoint returned HTTP {(int)response.StatusCode}: {json}");
        }

        using var doc = JsonDocument.Parse(json);
        var message = doc.RootElement.GetProperty("choices")[0].GetProperty("message");
        return OpenAiMessage.FromJson(message);
        }
    }
}

internal sealed class OpenAiMessage
{
    public string Content { get; init; } = "";
    public List<ToolCall> ToolCalls { get; init; } = [];

    public static OpenAiMessage FromText(string text) => new() { Content = text };

    public static OpenAiMessage FromJson(JsonElement message)
    {
        var result = new OpenAiMessage
        {
            Content = message.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.String ? content.GetString() ?? "" : ""
        };

        if (message.TryGetProperty("tool_calls", out var calls) && calls.ValueKind == JsonValueKind.Array)
        {
            foreach (var call in calls.EnumerateArray())
            {
                var function = call.GetProperty("function");
                result.ToolCalls.Add(new ToolCall(
                    call.GetProperty("id").GetString() ?? Guid.NewGuid().ToString("N"),
                    function.GetProperty("name").GetString() ?? "",
                    function.TryGetProperty("arguments", out var args) ? args.GetString() ?? "{}" : "{}"));
            }
        }

        return result;
    }

    public Dictionary<string, object?> ToAssistantMessage()
    {
        var msg = new Dictionary<string, object?> { ["role"] = "assistant", ["content"] = Content };
        if (ToolCalls.Count > 0)
        {
            msg["tool_calls"] = ToolCalls.Select(c => new Dictionary<string, object?>
            {
                ["id"] = c.Id,
                ["type"] = "function",
                ["function"] = new Dictionary<string, object?>
                {
                    ["name"] = c.Name,
                    ["arguments"] = c.Arguments
                }
            }).ToArray();
        }
        return msg;
    }
}

internal sealed record ToolCall(string Id, string Name, string Arguments);

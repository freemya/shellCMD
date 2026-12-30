using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace GPT;

internal sealed record ChatMessage(string Role, string Content);

internal sealed class GroqChatClient
{
    private const string Endpoint = "https://api.groq.com/openai/v1/chat/completions";
    private const string Model = "openai/gpt-oss-20b";
    private readonly HttpClient _httpClient;

    public GroqChatClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<string> SendAsync(
        string apiKey,
        IReadOnlyList<ChatMessage> messages,
        CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

        string payload = JsonSerializer.Serialize(new
        {
            model = Model,
            messages = messages.Select(message => new
            {
                role = message.Role,
                content = message.Content
            }),
            temperature = 0.7,
            max_tokens = 1200,
            stream = false
        });

        request.Content = new StringContent(payload, Encoding.UTF8, "application/json");

        using HttpResponseMessage response = await _httpClient.SendAsync(
            request, HttpCompletionOption.ResponseContentRead, cancellationToken);
        string responseBody = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException(BuildErrorMessage(response.StatusCode, responseBody));

        using JsonDocument document = JsonDocument.Parse(responseBody);
        if (!document.RootElement.TryGetProperty("choices", out JsonElement choices) ||
            choices.GetArrayLength() == 0)
            throw new InvalidOperationException("模型返回了空响应，请稍后重试。");

        JsonElement message = choices[0].GetProperty("message");
        if (!message.TryGetProperty("content", out JsonElement contentElement))
            throw new InvalidOperationException("模型响应中没有文本内容。");

        string? answer = contentElement.GetString();
        return string.IsNullOrWhiteSpace(answer)
            ? "模型返回了空文本，请换一种方式提问。"
            : answer.Trim();
    }

    private static string BuildErrorMessage(HttpStatusCode statusCode, string body)
    {
        string? providerMessage = null;

        try
        {
            using JsonDocument document = JsonDocument.Parse(body);
            if (document.RootElement.TryGetProperty("error", out JsonElement error))
            {
                if (error.ValueKind == JsonValueKind.Object &&
                    error.TryGetProperty("message", out JsonElement message))
                    providerMessage = message.GetString();
                else if (error.ValueKind == JsonValueKind.String)
                    providerMessage = error.GetString();
            }
        }
        catch (JsonException)
        {
            // Use the status-specific explanation below when the body is not JSON.
        }

        return statusCode switch
        {
            HttpStatusCode.Unauthorized =>
                "API Key 无效或已失效。请打开左下角账户设置，重新保存 Groq API Key。",
            HttpStatusCode.TooManyRequests =>
                "已达到 Groq 免费额度或请求频率限制。请稍后再试；不会自动切换到付费服务。",
            HttpStatusCode.Forbidden =>
                "当前 API Key 没有调用此模型的权限。请检查 Groq 账户和模型可用性。",
            _ => $"联网请求失败（HTTP {(int)statusCode}）：{providerMessage ?? "请检查网络连接或稍后重试。"}"
        };
    }
}

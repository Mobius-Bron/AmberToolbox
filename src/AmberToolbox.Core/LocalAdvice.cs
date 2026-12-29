using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Net.Http;

namespace AmberToolbox.Core;

public static class LocalAdvice
{
    public static string Prompt(HealthCheck report)
    {
        // Do not forward arbitrary PnP names, evidence strings, logs or custom rule content.
        var sanitized = report.Findings.Where(f => !f.Id.StartsWith("custom.", StringComparison.Ordinal))
            .Select(f => new { f.Id, f.Level }).ToArray();
        return "请用简体中文给出简短的电脑排查建议。仅依据以下异常类别，按优先级说明可以安全核实的步骤。" +
            "不要断言部件损坏，不给出脚本或修改系统设置的指令。说明证据局限。数据：" + Inventory.Line(sanitized);
    }

    public static async Task<string> Explain(HealthCheck report, string model, CancellationToken token)
    {
        if (!Regex.IsMatch(model, @"\A[a-zA-Z0-9][a-zA-Z0-9.:_/-]{0,95}\z") || model.Contains("cloud", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("请填写已安装的本地模型名称，不支持云端模型。");
        using var handler = new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false };
        using var http = new HttpClient(handler)
        {
            BaseAddress = new Uri("http://127.0.0.1:11434/"),
            Timeout = TimeSpan.FromSeconds(90),
            MaxResponseContentBufferSize = 2_000_000
        };
        try
        {
            var list = await http.GetStringAsync("api/tags", token);
            using var doc = JsonDocument.Parse(list);
            if (!doc.RootElement.GetProperty("models").EnumerateArray().Any(e =>
                !e.TryGetProperty("remote_host", out _) && !e.TryGetProperty("remote_model", out _) &&
                e.TryGetProperty("name", out var name) && (name.GetString() == model || name.GetString() == model + ":latest")))
                throw new InvalidOperationException("本机未找到该模型。不会自动安装。");
            using var resp = await http.PostAsJsonAsync("api/generate", new
            {
                model,
                prompt = Prompt(report),
                stream = false,
                options = new { num_predict = 512, temperature = 0.15 }
            }, token);
            resp.EnsureSuccessStatusCode();
            using var answer = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(token));
            return answer.RootElement.GetProperty("response").GetString() ?? "模型未返回说明。";
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or KeyNotFoundException || (e is TaskCanceledException && !token.IsCancellationRequested))
        { throw new InvalidOperationException("无法取得本地 Ollama 响应，请核对服务、模型和端口。"); }
    }
}

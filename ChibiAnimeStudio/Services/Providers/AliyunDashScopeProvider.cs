using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using ChibiAnimeStudio.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ChibiAnimeStudio.Services.Providers;

public sealed class AliyunDashScopeProvider : IAnimeAiProvider
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromMinutes(5) };

    public async Task<List<StoryboardItem>> SplitScriptAsync(
        VendorProfile profile, string script, string stylePrompt, CancellationToken ct)
    {
        var url = "https://dashscope.aliyuncs.com/compatible-mode/v1/chat/completions";
        var payload = new
        {
            model = string.IsNullOrWhiteSpace(profile.LlmModel) ? "qwen-plus" : profile.LlmModel,
            messages = new[]
            {
                new { role = "system", content = "你是Q版动漫分镜导演，将故事拆解为3~5个分镜，严格输出JSON数组，字段: index, scene_prompt, camera_motion, narration, duration_seconds。" },
                new { role = "user", content = $"画风:{stylePrompt}\n剧本:{script}" }
            }
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", profile.ApiKey);
        req.Content = new StringContent(JsonConvert.SerializeObject(payload), Encoding.UTF8, "application/json");

        using var resp = await _http.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
        var content = JObject.Parse(await resp.Content.ReadAsStringAsync(ct))["choices"]?[0]?["message"]?["content"]?.ToString() ?? "[]";
        content = content.Trim().Trim('`');
        if (content.StartsWith("json", StringComparison.OrdinalIgnoreCase)) content = content[4..].Trim();

        return JsonConvert.DeserializeObject<List<StoryboardItem>>(content) ?? [];
    }

    public async Task<string> GenerateChibiKeyframeAsync(
        VendorProfile profile, StoryboardItem item, string refImagePath, string stylePrompt, string outDir, CancellationToken ct)
    {
        Directory.CreateDirectory(outDir);
        var outPath = Path.Combine(outDir, $"shot_{item.Index:D2}.png");
        var dataUri = $"data:image/png;base64,{Convert.ToBase64String(await File.ReadAllBytesAsync(refImagePath, ct))}";

        var payload = new
        {
            model = string.IsNullOrWhiteSpace(profile.ImageModel) ? "wanx2.1-imageedit" : profile.ImageModel,
            input = new
            {
                function = "description_edit",
                prompt = $"{stylePrompt}, {item.ScenePrompt}, Q版二头身动漫角色",
                base_image_url = dataUri
            },
            parameters = new { n = 1, size = "1280*720" }
        };

        var taskId = await SubmitAsyncTask(profile.ApiKey, "https://dashscope.aliyuncs.com/api/v1/services/aigc/image2image/image-synthesis", payload, ct);
        var imgUrl = await PollDashScopeTask(profile.ApiKey, taskId, "results", "url", ct);
        await File.WriteAllBytesAsync(outPath, await _http.GetByteArrayAsync(imgUrl, ct), ct);
        return outPath;
    }

    public async Task<string> GenerateVideoClipAsync(
        VendorProfile profile, StoryboardItem item, string outDir, CancellationToken ct)
    {
        Directory.CreateDirectory(outDir);
        var outPath = Path.Combine(outDir, $"shot_{item.Index:D2}.mp4");
        var dataUri = $"data:image/png;base64,{Convert.ToBase64String(await File.ReadAllBytesAsync(item.ImagePath!, ct))}";

        var payload = new
        {
            model = string.IsNullOrWhiteSpace(profile.VideoModel) ? "wanx2.1-i2v-turbo" : profile.VideoModel,
            input = new
            {
                prompt = $"{item.ScenePrompt}, {item.CameraMotion}, 2D Q版动画流畅运动",
                img_url = dataUri
            },
            parameters = new { resolution = "720P", prompt_extend = true }
        };

        var taskId = await SubmitAsyncTask(profile.ApiKey, "https://dashscope.aliyuncs.com/api/v1/services/aigc/video-generation/video-synthesis", payload, ct);
        var videoUrl = await PollDashScopeTask(profile.ApiKey, taskId, null, "video_url", ct);
        await File.WriteAllBytesAsync(outPath, await _http.GetByteArrayAsync(videoUrl, ct), ct);
        return outPath;
    }

    private async Task<string> SubmitAsyncTask(string apiKey, string url, object body, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        req.Headers.Add("X-DashScope-Async", "enable");
        req.Content = new StringContent(JsonConvert.SerializeObject(body), Encoding.UTF8, "application/json");

        using var resp = await _http.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
        var json = JObject.Parse(await resp.Content.ReadAsStringAsync(ct));
        return json["output"]?["task_id"]?.ToString() ?? throw new InvalidOperationException($"百炼提交失败: {json}");
    }

    private async Task<string> PollDashScopeTask(string apiKey, string taskId, string? arrayName, string urlField, CancellationToken ct)
    {
        for (int i = 0; i < 90; i++)
        {
            ct.ThrowIfCancellationRequested();
            await Task.Delay(TimeSpan.FromSeconds(3), ct);

            using var req = new HttpRequestMessage(HttpMethod.Get, $"https://dashscope.aliyuncs.com/api/v1/tasks/{taskId}");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

            using var resp = await _http.SendAsync(req, ct);
            resp.EnsureSuccessStatusCode();
            var json = JObject.Parse(await resp.Content.ReadAsStringAsync(ct));
            var status = json["output"]?["task_status"]?.ToString();

            if (status == "SUCCEEDED")
            {
                var output = json["output"];
                var resultUrl = arrayName != null
                    ? output?[arrayName]?[0]?[urlField]?.ToString()
                    : output?[urlField]?.ToString();
                return resultUrl ?? throw new InvalidOperationException("任务完成但未返回资源 URL");
            }
            if (status is "FAILED" or "CANCELED")
                throw new InvalidOperationException($"百炼任务失败: {json["output"]?["message"]}");
        }
        throw new TimeoutException("百炼任务轮询超时");
    }
}
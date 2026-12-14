using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using ChibiAnimeStudio.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ChibiAnimeStudio.Services.Providers;

public sealed class OpenAiCompatibleProvider : IAnimeAiProvider
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromMinutes(5) };

    public async Task<List<StoryboardItem>> SplitScriptAsync(
        VendorProfile profile, string script, string stylePrompt, CancellationToken ct)
    {
        var systemPrompt = """
            你是Q版动漫分镜导演。请将故事拆解为 3~6 个分镜，严格输出 JSON 数组，不要输出 Markdown 标记。
            每个元素包含: index (int), scene_prompt (英文绘画描述), camera_motion (镜头运动), narration (中文台词/旁白), duration_seconds (double, 3~6).
            """;

        var payload = new
        {
            model = profile.LlmModel,
            messages = new[]
            {
                new { role = "system", content = systemPrompt },
                new { role = "user", content = $"画风: {stylePrompt}\n剧本: {script}" }
            },
            temperature = 0.7
        };

        var json = await PostJsonAsync(profile, "/chat/completions", payload, ct);
        var content = JObject.Parse(json)["choices"]?[0]?["message"]?["content"]?.ToString() ?? "[]";
        content = content.Trim().Trim('`');
        if (content.StartsWith("json", StringComparison.OrdinalIgnoreCase))
            content = content[4..].Trim();

        var array = JArray.Parse(content);
        var list = new List<StoryboardItem>();
        int idx = 1;
        foreach (var token in array)
        {
            list.Add(new StoryboardItem
            {
                Index = token["index"]?.Value<int?>() ?? idx,
                ScenePrompt = token["scene_prompt"]?.ToString() ?? script,
                CameraMotion = token["camera_motion"]?.ToString() ?? "轻微推镜",
                Narration = token["narration"]?.ToString() ?? string.Empty,
                DurationSeconds = token["duration_seconds"]?.Value<double?>() ?? 4.0
            });
            idx++;
        }
        return list;
    }

    public async Task<string> GenerateChibiKeyframeAsync(
        VendorProfile profile, StoryboardItem item, string refImagePath, string stylePrompt, string outDir, CancellationToken ct)
    {
        Directory.CreateDirectory(outDir);
        var outPath = Path.Combine(outDir, $"shot_{item.Index:D2}.png");
        var refB64 = Convert.ToBase64String(await File.ReadAllBytesAsync(refImagePath, ct));

        var payload = new
        {
            model = profile.ImageModel,
            prompt = $"{stylePrompt}, keep exact character identity and outfit from reference image, {item.ScenePrompt}, consistent chibi proportions",
            image = $"data:image/png;base64,{refB64}",
            image_size = "1280x720"
        };

        var json = await PostJsonAsync(profile, "/images/generations", payload, ct);
        var root = JObject.Parse(json);

        var b64 = root["data"]?[0]?["b64_json"]?.ToString();
        if (!string.IsNullOrWhiteSpace(b64))
        {
            await File.WriteAllBytesAsync(outPath, Convert.FromBase64String(b64), ct);
            return outPath;
        }

        var url = root["data"]?[0]?["url"]?.ToString() ?? root["images"]?[0]?["url"]?.ToString()
            ?? throw new InvalidOperationException($"生图接口未返回图像 URL: {json}");
        await File.WriteAllBytesAsync(outPath, await _http.GetByteArrayAsync(url, ct), ct);
        return outPath;
    }

    public async Task<string> GenerateVideoClipAsync(
        VendorProfile profile, StoryboardItem item, string outDir, CancellationToken ct)
    {
        Directory.CreateDirectory(outDir);
        var outPath = Path.Combine(outDir, $"shot_{item.Index:D2}.mp4");
        var imgB64 = Convert.ToBase64String(await File.ReadAllBytesAsync(item.ImagePath!, ct));

        var isSiliconFlow = profile.BaseUrl.Contains("siliconflow", StringComparison.OrdinalIgnoreCase);
        var endpoint = isSiliconFlow ? "/video/submit" : "/videos/generations";

        var payload = new
        {
            model = profile.VideoModel,
            image = $"data:image/png;base64,{imgB64}",
            prompt = $"{item.ScenePrompt}, {item.CameraMotion}, smooth 2D chibi animation",
            image_size = "1280x720"
        };

        var json = await PostJsonAsync(profile, endpoint, payload, ct);
        var root = JObject.Parse(json);

        var directUrl = root["url"]?.ToString() ?? root["data"]?[0]?["url"]?.ToString();
        if (!string.IsNullOrWhiteSpace(directUrl))
        {
            await File.WriteAllBytesAsync(outPath, await _http.GetByteArrayAsync(directUrl, ct), ct);
            return outPath;
        }

        var requestId = root["requestId"]?.ToString() ?? root["id"]?.ToString()
            ?? throw new InvalidOperationException($"视频任务提交未返回任务 ID: {json}");

        for (int i = 0; i < 90; i++)
        {
            ct.ThrowIfCancellationRequested();
            await Task.Delay(TimeSpan.FromSeconds(3), ct);

            string pollRaw;
            if (isSiliconFlow)
            {
                pollRaw = await PostJsonAsync(profile, "/video/status", new { requestId }, ct);
            }
            else
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, $"{profile.BaseUrl.TrimEnd('/')}/videos/generations/{requestId}");
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", profile.ApiKey);
                using var resp = await _http.SendAsync(req, ct);
                resp.EnsureSuccessStatusCode();
                pollRaw = await resp.Content.ReadAsStringAsync(ct);
            }

            var pollJson = JObject.Parse(pollRaw);
            var status = pollJson["status"]?.ToString()?.ToLowerInvariant();
            if (status is "succeed" or "succeeded" or "completed")
            {
                var videoUrl = pollJson["results"]?["videos"]?[0]?["url"]?.ToString()
                    ?? pollJson["video_url"]?.ToString()
                    ?? pollJson["output"]?["url"]?.ToString()
                    ?? throw new InvalidOperationException("任务完成但缺少视频 URL");

                await File.WriteAllBytesAsync(outPath, await _http.GetByteArrayAsync(videoUrl, ct), ct);
                return outPath;
            }
            if (status is "failed" or "error")
                throw new InvalidOperationException($"视频生成失败: {pollJson}");
        }
        throw new TimeoutException("视频任务轮询超时");
    }

    private async Task<string> PostJsonAsync(VendorProfile profile, string path, object payload, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, $"{profile.BaseUrl.TrimEnd('/')}{path}");
        if (!string.IsNullOrWhiteSpace(profile.ApiKey))
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", profile.ApiKey);
        req.Content = new StringContent(JsonConvert.SerializeObject(payload), Encoding.UTF8, "application/json");

        using var resp = await _http.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
        return await resp.Content.ReadAsStringAsync(ct);
    }
}
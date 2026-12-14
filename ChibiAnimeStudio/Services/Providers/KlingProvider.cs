using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using ChibiAnimeStudio.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ChibiAnimeStudio.Services.Providers;

public sealed class KlingProvider : IAnimeAiProvider
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromMinutes(5) };

    public Task<List<StoryboardItem>> SplitScriptAsync(VendorProfile profile, string script, string stylePrompt, CancellationToken ct)
        => throw new NotSupportedException("可灵仅提供图像与视频接口，分镜 LLM 请选择阿里百炼、硅基流动或火山方舟。");

    public async Task<string> GenerateChibiKeyframeAsync(
        VendorProfile profile, StoryboardItem item, string refImagePath, string stylePrompt, string outDir, CancellationToken ct)
    {
        Directory.CreateDirectory(outDir);
        var outPath = Path.Combine(outDir, $"shot_{item.Index:D2}.png");
        var refB64 = Convert.ToBase64String(await File.ReadAllBytesAsync(refImagePath, ct));

        var payload = new
        {
            model_name = string.IsNullOrWhiteSpace(profile.ImageModel) ? "kling-v1-5" : profile.ImageModel,
            prompt = $"{stylePrompt}, {item.ScenePrompt}, chibi character, clean lineart",
            image = refB64,
            image_reference = "subject",
            aspect_ratio = "16:9",
            n = 1
        };

        var taskId = await SubmitTaskAsync(profile, "/v1/images/generations", payload, ct);
        var imageUrl = await PollResultUrlAsync(profile, $"/v1/images/generations/{taskId}", "images", ct);

        await File.WriteAllBytesAsync(outPath, await _http.GetByteArrayAsync(imageUrl, ct), ct);
        return outPath;
    }

    public async Task<string> GenerateVideoClipAsync(
        VendorProfile profile, StoryboardItem item, string outDir, CancellationToken ct)
    {
        Directory.CreateDirectory(outDir);
        var outPath = Path.Combine(outDir, $"shot_{item.Index:D2}.mp4");
        var imgB64 = Convert.ToBase64String(await File.ReadAllBytesAsync(item.ImagePath!, ct));

        var payload = new
        {
            model_name = string.IsNullOrWhiteSpace(profile.VideoModel) ? "kling-v1-6" : profile.VideoModel,
            image = imgB64,
            prompt = $"{item.ScenePrompt}, {item.CameraMotion}, smooth 2d chibi anime motion",
            duration = item.DurationSeconds > 5 ? "10" : "5",
            mode = "std"
        };

        var taskId = await SubmitTaskAsync(profile, "/v1/videos/image2video", payload, ct);
        var videoUrl = await PollResultUrlAsync(profile, $"/v1/videos/image2video/{taskId}", "videos", ct);

        await File.WriteAllBytesAsync(outPath, await _http.GetByteArrayAsync(videoUrl, ct), ct);
        return outPath;
    }

    private async Task<string> SubmitTaskAsync(VendorProfile profile, string path, object body, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, $"{profile.BaseUrl.TrimEnd('/')}{path}");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", BuildJwtToken(profile.ApiKey, profile.SecondaryKey));
        req.Content = new StringContent(JsonConvert.SerializeObject(body), Encoding.UTF8, "application/json");

        using var resp = await _http.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
        var json = JObject.Parse(await resp.Content.ReadAsStringAsync(ct));
        return json["data"]?["task_id"]?.ToString() ?? throw new InvalidOperationException($"可灵提交失败: {json}");
    }

    private async Task<string> PollResultUrlAsync(VendorProfile profile, string queryPath, string listKey, CancellationToken ct)
    {
        for (int i = 0; i < 90; i++)
        {
            ct.ThrowIfCancellationRequested();
            await Task.Delay(TimeSpan.FromSeconds(3), ct);

            using var req = new HttpRequestMessage(HttpMethod.Get, $"{profile.BaseUrl.TrimEnd('/')}{queryPath}");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", BuildJwtToken(profile.ApiKey, profile.SecondaryKey));

            using var resp = await _http.SendAsync(req, ct);
            resp.EnsureSuccessStatusCode();
            var json = JObject.Parse(await resp.Content.ReadAsStringAsync(ct));
            var status = json["data"]?["task_status"]?.ToString();

            if (status == "succeed")
            {
                return json["data"]?["task_result"]?[listKey]?[0]?["url"]?.ToString()
                    ?? throw new InvalidOperationException("任务成功但缺少输出 URL");
            }
            if (status == "failed")
                throw new InvalidOperationException($"可灵生成失败: {json["data"]?["task_status_msg"]}");
        }
        throw new TimeoutException("可灵任务轮询超时");
    }

    private static string BuildJwtToken(string accessKey, string secretKey)
    {
        if (string.IsNullOrWhiteSpace(secretKey)) return accessKey;

        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var header = Base64UrlEncode(Encoding.UTF8.GetBytes("{\"alg\":\"HS256\",\"typ\":\"JWT\"}"));
        var payload = Base64UrlEncode(Encoding.UTF8.GetBytes($"{{\"iss\":\"{accessKey}\",\"exp\":{now + 1800},\"nbf\":{now - 5}}}"));
        var signingInput = $"{header}.{payload}";

        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secretKey));
        var sig = Base64UrlEncode(hmac.ComputeHash(Encoding.UTF8.GetBytes(signingInput)));
        return $"{signingInput}.{sig}";
    }

    private static string Base64UrlEncode(byte[] bytes)
        => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
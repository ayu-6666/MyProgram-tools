using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using ChibiAnimeStudio.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ChibiAnimeStudio.Services.Providers;

public sealed class ComfyUiProvider : IAnimeAiProvider
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromMinutes(10) };
    private readonly string _clientId = Guid.NewGuid().ToString("N");

    public Task<List<StoryboardItem>> SplitScriptAsync(VendorProfile profile, string script, string stylePrompt, CancellationToken ct)
        => throw new NotSupportedException("本地 ComfyUI 不支持纯文本拆解，分镜 LLM 请选择在线大模型。");

    public async Task<string> GenerateChibiKeyframeAsync(
        VendorProfile profile, StoryboardItem item, string refImagePath, string stylePrompt, string outDir, CancellationToken ct)
    {
        Directory.CreateDirectory(outDir);
        var outPath = Path.Combine(outDir, $"shot_{item.Index:D2}.png");

        var uploadedName = await UploadImageAsync(profile.BaseUrl, refImagePath, ct);
        var workflow = JObject.Parse(await File.ReadAllTextAsync(profile.ImageModel, ct));

        SetNodeInput(workflow, "10", "image", uploadedName);
        SetNodeInput(workflow, "6", "text", $"{stylePrompt}, {item.ScenePrompt}, chibi anime character, consistent identity");
        SetNodeInput(workflow, "3", "seed", Random.Shared.NextInt64(1, 999_999_999));

        var promptId = await QueuePromptAsync(profile.BaseUrl, workflow, ct);
        var fileInfo = await WaitForOutputFileAsync(profile.BaseUrl, promptId, "9", "images", ct);
        await DownloadViewFileAsync(profile.BaseUrl, fileInfo, outPath, ct);
        return outPath;
    }

    public async Task<string> GenerateVideoClipAsync(
        VendorProfile profile, StoryboardItem item, string outDir, CancellationToken ct)
    {
        Directory.CreateDirectory(outDir);
        var outPath = Path.Combine(outDir, $"shot_{item.Index:D2}.mp4");

        var uploadedKeyframe = await UploadImageAsync(profile.BaseUrl, item.ImagePath!, ct);
        var workflow = JObject.Parse(await File.ReadAllTextAsync(profile.VideoModel, ct));

        SetNodeInput(workflow, "10", "image", uploadedKeyframe);
        SetNodeInput(workflow, "6", "text", $"{item.ScenePrompt}, {item.CameraMotion}, smooth 2d chibi animation");
        SetNodeInput(workflow, "3", "seed", Random.Shared.NextInt64(1, 999_999_999));

        var promptId = await QueuePromptAsync(profile.BaseUrl, workflow, ct);
        var fileInfo = await WaitForOutputFileAsync(profile.BaseUrl, promptId, "9", "gifs", ct);
        await DownloadViewFileAsync(profile.BaseUrl, fileInfo, outPath, ct);
        return outPath;
    }

    private async Task<string> UploadImageAsync(string serverUrl, string localImagePath, CancellationToken ct)
    {
        using var form = new MultipartFormDataContent();
        await using var fs = File.OpenRead(localImagePath);
        var fileContent = new StreamContent(fs);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(fileContent, "image", Path.GetFileName(localImagePath));
        form.Add(new StringContent("true"), "overwrite");

        using var resp = await _http.PostAsync($"{serverUrl.TrimEnd('/')}/upload/image", form, ct);
        resp.EnsureSuccessStatusCode();
        var json = JObject.Parse(await resp.Content.ReadAsStringAsync(ct));
        return json["name"]?.ToString() ?? throw new InvalidOperationException("ComfyUI 上传图片未返回文件名");
    }

    private static void SetNodeInput(JObject workflow, string nodeId, string field, JToken value)
    {
        if (workflow[nodeId]?["inputs"] is JObject inputs && inputs.ContainsKey(field))
            inputs[field] = value;
    }

    private async Task<string> QueuePromptAsync(string serverUrl, JObject workflow, CancellationToken ct)
    {
        var body = new { prompt = workflow, client_id = _clientId };
        using var content = new StringContent(JsonConvert.SerializeObject(body), Encoding.UTF8, "application/json");
        using var resp = await _http.PostAsync($"{serverUrl.TrimEnd('/')}/prompt", content, ct);
        resp.EnsureSuccessStatusCode();
        var json = JObject.Parse(await resp.Content.ReadAsStringAsync(ct));
        return json["prompt_id"]?.ToString() ?? throw new InvalidOperationException("ComfyUI 未返回 prompt_id");
    }

    private async Task<(string Filename, string Subfolder, string Type)> WaitForOutputFileAsync(
        string serverUrl, string promptId, string targetNodeId, string outputKey, CancellationToken ct)
    {
        var url = $"{serverUrl.TrimEnd('/')}/history/{promptId}";
        for (int i = 0; i < 300; i++)
        {
            ct.ThrowIfCancellationRequested();
            await Task.Delay(TimeSpan.FromSeconds(2), ct);

            var raw = await _http.GetStringAsync(url, ct);
            var taskNode = JObject.Parse(raw)[promptId];
            if (taskNode == null) continue;

            if (string.Equals(taskNode["status"]?["status_str"]?.ToString(), "error", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"ComfyUI 执行报错: {taskNode["status"]}");

            var outputs = taskNode["outputs"]?[targetNodeId];
            var items = outputs?[outputKey] as JArray ?? outputs?["images"] as JArray;
            if (items is { Count: > 0 })
            {
                var first = items[0];
                return (first["filename"]!.ToString(), first["subfolder"]?.ToString() ?? string.Empty, first["type"]?.ToString() ?? "output");
            }
        }
        throw new TimeoutException($"ComfyUI 任务 {promptId} 轮询超时");
    }

    private async Task DownloadViewFileAsync(
        string serverUrl, (string Filename, string Subfolder, string Type) file, string savePath, CancellationToken ct)
    {
        var query = $"/view?filename={Uri.EscapeDataString(file.Filename)}&subfolder={Uri.EscapeDataString(file.Subfolder)}&type={Uri.EscapeDataString(file.Type)}";
        await File.WriteAllBytesAsync(savePath, await _http.GetByteArrayAsync($"{serverUrl.TrimEnd('/')}{query}", ct), ct);
    }
}
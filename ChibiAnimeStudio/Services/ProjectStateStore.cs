using System.IO;
using ChibiAnimeStudio.Models;
using Newtonsoft.Json;

namespace ChibiAnimeStudio.Services;

public sealed class ProjectSnapshot
{
    public string? CharacterImagePath { get; set; }
    public string Script { get; set; } = string.Empty;
    public string StylePrompt { get; set; } = string.Empty;
    public List<StoryboardItem> Shots { get; set; } = [];
}

public static class ProjectStateStore
{
    public static async Task SaveAsync(string workspaceDir, ProjectSnapshot snapshot)
    {
        Directory.CreateDirectory(workspaceDir);
        var stateFile = Path.Combine(workspaceDir, "project_state.json");
        await File.WriteAllTextAsync(stateFile, JsonConvert.SerializeObject(snapshot, Formatting.Indented));
    }

    public static async Task<ProjectSnapshot?> LoadAsync(string workspaceDir)
    {
        var stateFile = Path.Combine(workspaceDir, "project_state.json");
        if (!File.Exists(stateFile)) return null;
        return JsonConvert.DeserializeObject<ProjectSnapshot>(await File.ReadAllTextAsync(stateFile));
    }

    public static void ReconcileCache(IEnumerable<StoryboardItem> shots)
    {
        foreach (var s in shots)
        {
            bool hasImg = !string.IsNullOrWhiteSpace(s.ImagePath) && File.Exists(s.ImagePath);
            bool hasVid = !string.IsNullOrWhiteSpace(s.VideoPath) && File.Exists(s.VideoPath);
            bool hasAud = !string.IsNullOrWhiteSpace(s.AudioPath) && File.Exists(s.AudioPath);

            if (hasImg && hasVid && hasAud) s.Status = "已完成(缓存)";
            else if (hasImg) s.Status = "待生成视频/配音";
            else s.Status = "待生成";
        }
    }
}
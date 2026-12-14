using ChibiAnimeStudio.Models;

namespace ChibiAnimeStudio.Services.Providers;

public interface IAnimeAiProvider
{
    Task<List<StoryboardItem>> SplitScriptAsync(VendorProfile profile, string script, string stylePrompt, CancellationToken ct);
    Task<string> GenerateChibiKeyframeAsync(VendorProfile profile, StoryboardItem item, string refImagePath, string stylePrompt, string outDir, CancellationToken ct);
    Task<string> GenerateVideoClipAsync(VendorProfile profile, StoryboardItem item, string outDir, CancellationToken ct);
}
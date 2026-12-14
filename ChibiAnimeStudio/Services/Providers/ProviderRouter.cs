using ChibiAnimeStudio.Models;

namespace ChibiAnimeStudio.Services.Providers;

public static class ProviderRouter
{
    private static readonly OpenAiCompatibleProvider OpenAiProvider = new();
    private static readonly AliyunDashScopeProvider AliyunProvider = new();
    private static readonly KlingProvider KlingProvider = new();
    private static readonly ComfyUiProvider ComfyProvider = new();

    public static IAnimeAiProvider Resolve(AiVendorType vendor) => vendor switch
    {
        AiVendorType.OpenAiCompatible => OpenAiProvider,
        AiVendorType.AliyunDashScope => AliyunProvider,
        AiVendorType.KlingAi => KlingProvider,
        AiVendorType.LocalComfyUi => ComfyProvider,
        _ => OpenAiProvider
    };
}
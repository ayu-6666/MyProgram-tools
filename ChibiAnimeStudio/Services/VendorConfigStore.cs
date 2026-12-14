using System.IO;
using System.Security.Cryptography;
using System.Text;
using ChibiAnimeStudio.Models;
using Newtonsoft.Json;

namespace ChibiAnimeStudio.Services;

public static class VendorConfigStore
{
    private static readonly string ConfigDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ChibiAnimeStudio");

    private static readonly string ConfigFile = Path.Combine(ConfigDir, "vendors.json");

    public static List<VendorProfile> CreateDefaultVendors() =>
    [
        new VendorProfile
        {
            Id = "aliyun",
            Vendor = AiVendorType.AliyunDashScope,
            DisplayName = "阿里百炼 (通义千问 + 万相)",
            BaseUrl = "https://dashscope.aliyuncs.com",
            LlmModel = "qwen-plus",
            ImageModel = "wanx2.1-imageedit",
            VideoModel = "wanx2.1-i2v-turbo",
            AvailableLlmModels = ["qwen-plus", "qwen-max", "qwen-turbo", "deepseek-v3"],
            AvailableImageModels = ["wanx2.1-imageedit", "wanx2.1-t2i-plus"],
            AvailableVideoModels = ["wanx2.1-i2v-turbo", "wanx2.1-i2v-plus"]
        },
        new VendorProfile
        {
            Id = "kling",
            Vendor = AiVendorType.KlingAi,
            DisplayName = "快手可灵 Kling (生图/视频)",
            BaseUrl = "https://api.klingai.com",
            ImageModel = "kling-v1-5",
            VideoModel = "kling-v1-6",
            AvailableLlmModels = [],
            AvailableImageModels = ["kling-v1-5", "kling-v1"],
            AvailableVideoModels = ["kling-v1-6", "kling-v1-5", "kling-v1"]
        },
        new VendorProfile
        {
            Id = "siliconflow",
            Vendor = AiVendorType.OpenAiCompatible,
            DisplayName = "硅基流动 SiliconFlow",
            BaseUrl = "https://api.siliconflow.cn/v1",
            LlmModel = "deepseek-ai/DeepSeek-V3",
            ImageModel = "black-forest-labs/FLUX.1-Kontext-dev",
            VideoModel = "Wan-AI/Wan2.1-I2V-14B-720P",
            AvailableLlmModels = ["deepseek-ai/DeepSeek-V3", "Qwen/Qwen2.5-72B-Instruct"],
            AvailableImageModels = ["black-forest-labs/FLUX.1-Kontext-dev", "black-forest-labs/FLUX.1-dev"],
            AvailableVideoModels = ["Wan-AI/Wan2.1-I2V-14B-720P"]
        },
        new VendorProfile
        {
            Id = "volcengine",
            Vendor = AiVendorType.OpenAiCompatible,
            DisplayName = "火山方舟 (豆包 / DeepSeek)",
            BaseUrl = "https://ark.cn-beijing.volces.com/api/v3",
            LlmModel = "doubao-1-5-pro-32k",
            ImageModel = "doubao-seedream-3-0-t2i",
            VideoModel = "doubao-seedance-1-0-lite-i2v",
            AvailableLlmModels = ["doubao-1-5-pro-32k", "deepseek-v3-250324"],
            AvailableImageModels = ["doubao-seedream-3-0-t2i"],
            AvailableVideoModels = ["doubao-seedance-1-0-lite-i2v", "doubao-seedance-1-0-pro"]
        },
        new VendorProfile
        {
            Id = "comfyui",
            Vendor = AiVendorType.LocalComfyUi,
            DisplayName = "本地 ComfyUI (零费用)",
            BaseUrl = "http://127.0.0.1:8188",
            ImageModel = "workflows/chibi_ipadapter_api.json",
            VideoModel = "workflows/chibi_i2v_api.json",
            AvailableImageModels = ["workflows/chibi_ipadapter_api.json"],
            AvailableVideoModels = ["workflows/chibi_i2v_api.json"]
        }
    ];

    public static VendorSettingsBundle Load()
    {
        var defaults = CreateDefaultVendors();
        if (!File.Exists(ConfigFile))
            return new VendorSettingsBundle { Vendors = defaults };

        try
        {
            var json = File.ReadAllText(ConfigFile, Encoding.UTF8);
            var bundle = JsonConvert.DeserializeObject<VendorSettingsBundle>(json) ?? new VendorSettingsBundle();

            foreach (var def in defaults)
            {
                var existing = bundle.Vendors.FirstOrDefault(v => v.Id == def.Id);
                if (existing == null)
                {
                    bundle.Vendors.Add(def);
                }
                else
                {
                    existing.ApiKey = UnprotectString(existing.EncryptedApiKey);
                    existing.SecondaryKey = UnprotectString(existing.EncryptedSecondaryKey);
                    if (existing.AvailableLlmModels.Count == 0) existing.AvailableLlmModels = def.AvailableLlmModels;
                    if (existing.AvailableImageModels.Count == 0) existing.AvailableImageModels = def.AvailableImageModels;
                    if (existing.AvailableVideoModels.Count == 0) existing.AvailableVideoModels = def.AvailableVideoModels;
                }
            }
            return bundle;
        }
        catch
        {
            return new VendorSettingsBundle { Vendors = defaults };
        }
    }

    public static void Save(VendorSettingsBundle bundle)
    {
        Directory.CreateDirectory(ConfigDir);
        foreach (var v in bundle.Vendors)
        {
            v.EncryptedApiKey = ProtectString(v.ApiKey);
            v.EncryptedSecondaryKey = ProtectString(v.SecondaryKey);
        }
        File.WriteAllText(ConfigFile, JsonConvert.SerializeObject(bundle, Formatting.Indented), Encoding.UTF8);
    }

    private static string? ProtectString(string? plain)
    {
        if (string.IsNullOrEmpty(plain)) return null;
        var protectedBytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), null, DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(protectedBytes);
    }

    private static string UnprotectString(string? cipher)
    {
        if (string.IsNullOrWhiteSpace(cipher)) return string.Empty;
        try
        {
            var plainBytes = ProtectedData.Unprotect(Convert.FromBase64String(cipher), null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(plainBytes);
        }
        catch { return string.Empty; }
    }
}
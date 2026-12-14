using System.ComponentModel;
using System.Runtime.CompilerServices;
using Newtonsoft.Json;

namespace ChibiAnimeStudio.Models;

public enum AiVendorType
{
    OpenAiCompatible,   // 硅基流动 / 火山方舟 / DeepSeek / 通用 OpenAI 兼容网关
    KlingAi,            // 快手可灵 (AccessKey + SecretKey JWT 鉴权)
    AliyunDashScope,    // 阿里百炼 (通义千问 + 万相)
    LocalComfyUi        // 本地 ComfyUI 工作流
}

public sealed class VendorProfile : INotifyPropertyChanged
{
    private string _baseUrl = string.Empty;
    private string _apiKey = string.Empty;
    private string _secondaryKey = string.Empty;
    private string _llmModel = string.Empty;
    private string _imageModel = string.Empty;
    private string _videoModel = string.Empty;

    public string Id { get; set; } = string.Empty;
    public AiVendorType Vendor { get; set; }
    public string DisplayName { get; set; } = string.Empty;

    public string BaseUrl
    {
        get => _baseUrl;
        set { _baseUrl = value; OnPropertyChanged(); }
    }

    [JsonIgnore]
    public string ApiKey
    {
        get => _apiKey;
        set { _apiKey = value; OnPropertyChanged(); }
    }

    [JsonIgnore]
    public string SecondaryKey
    {
        get => _secondaryKey;
        set { _secondaryKey = value; OnPropertyChanged(); }
    }

    public string? EncryptedApiKey { get; set; }
    public string? EncryptedSecondaryKey { get; set; }

    public string LlmModel
    {
        get => _llmModel;
        set { _llmModel = value; OnPropertyChanged(); }
    }

    public string ImageModel
    {
        get => _imageModel;
        set { _imageModel = value; OnPropertyChanged(); }
    }

    public string VideoModel
    {
        get => _videoModel;
        set { _videoModel = value; OnPropertyChanged(); }
    }

    public List<string> AvailableLlmModels { get; set; } = [];
    public List<string> AvailableImageModels { get; set; } = [];
    public List<string> AvailableVideoModels { get; set; } = [];

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class VendorSettingsBundle
{
    public string SelectedLlmVendorId { get; set; } = "aliyun";
    public string SelectedImageVendorId { get; set; } = "kling";
    public string SelectedVideoVendorId { get; set; } = "kling";
    public bool IsDarkTheme { get; set; } = true;
    public List<VendorProfile> Vendors { get; set; } = [];
}
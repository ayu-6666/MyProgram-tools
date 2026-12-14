using AyuUI.Controll.Controls;
using ChibiAnimeStudio.Models;
using ChibiAnimeStudio.Services;
using ChibiAnimeStudio.Services.Providers;
using Microsoft.Win32;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ChibiAnimeStudio;

public partial class MainWindow : AyuWindow
{
    private readonly string? _ffmpegExe;
    private readonly string? _ffprobeExe;
    private readonly ObservableCollection<StoryboardItem> _shots = [];
    private readonly ObservableCollection<VendorProfile> _vendors = [];
    private VendorSettingsBundle _settings = new();
    private bool _isBindingVendor;
    private bool _isInitialized;

    private readonly TtsAndTimelineService _ttsService = new();
    private readonly FfmpegComposerService _ffmpegService;
    private CancellationTokenSource? _cts;
    private string? _characterImagePath;
    private string? _lastOutputMp4;
    private readonly string _workspaceDir = Path.Combine(AppContext.BaseDirectory, "workspace");

    public MainWindow()
    {
        InitializeComponent();
        _ffmpegExe = ResolveExternalTool("ffmpeg.exe");
        _ffprobeExe = ResolveExternalTool("ffprobe.exe");

        _ffmpegService = new FfmpegComposerService(_ttsService);
        StoryboardList.ItemsSource = _shots;
        LoadVendorSettings();
        _isInitialized = true;

        if (_ffmpegExe == null || _ffprobeExe == null)
            StatusText.Text = "未找到 ffmpeg.exe / ffprobe.exe：设置 FFMPEG_PATH 或放到程序目录后才能导出成片";
    }

    /// <summary>按 FFMPEG_PATH 环境变量、程序目录、PATH 的顺序查找 ffmpeg / ffprobe。</summary>
    private static string? ResolveExternalTool(string fileName)
    {
        var candidates = new List<string>();

        var envPath = Environment.GetEnvironmentVariable("FFMPEG_PATH");
        if (!string.IsNullOrWhiteSpace(envPath))
        {
            if (Directory.Exists(envPath))
            {
                candidates.Add(Path.Combine(envPath, fileName));
            }
            else if (File.Exists(envPath))
            {
                var envDir = Path.GetDirectoryName(envPath);
                if (!string.IsNullOrWhiteSpace(envDir))
                    candidates.Add(Path.Combine(envDir, fileName));
            }
        }

        candidates.Add(Path.Combine(AppContext.BaseDirectory, fileName));

        var pathVar = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var dir in pathVar.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var trimmed = dir.Trim();
            if (trimmed.Length > 0)
                candidates.Add(Path.Combine(trimmed, fileName));
        }

        return candidates.FirstOrDefault(File.Exists);
    }

    protected override async void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        var saved = await ProjectStateStore.LoadAsync(_workspaceDir);
        if (saved == null) return;

        ScriptBox.Text = saved.Script;
        if (!string.IsNullOrWhiteSpace(saved.CharacterImagePath) && File.Exists(saved.CharacterImagePath))
            SetCharacterImage(saved.CharacterImagePath);

        ProjectStateStore.ReconcileCache(saved.Shots);
        _shots.Clear();
        foreach (var s in saved.Shots) _shots.Add(s);
        StatusText.Text = $"已从本地缓存恢复 {_shots.Count} 个分镜";
    }

    private void LoadVendorSettings()
    {
        _isBindingVendor = true;
        _settings = VendorConfigStore.Load();
        _vendors.Clear();
        foreach (var v in _settings.Vendors) _vendors.Add(v);

        EditVendorCombo.ItemsSource = _vendors;
        LlmVendorCombo.ItemsSource = _vendors;
        ImgVendorCombo.ItemsSource = _vendors;
        VidVendorCombo.ItemsSource = _vendors;

        EditVendorCombo.SelectedItem = _vendors.FirstOrDefault(v => v.Id == _settings.SelectedImageVendorId) ?? _vendors.FirstOrDefault();
        LlmVendorCombo.SelectedItem = _vendors.FirstOrDefault(v => v.Id == _settings.SelectedLlmVendorId) ?? _vendors.FirstOrDefault();
        ImgVendorCombo.SelectedItem = _vendors.FirstOrDefault(v => v.Id == _settings.SelectedImageVendorId) ?? _vendors.FirstOrDefault();
        VidVendorCombo.SelectedItem = _vendors.FirstOrDefault(v => v.Id == _settings.SelectedVideoVendorId) ?? _vendors.FirstOrDefault();

        SyncPasswordBoxesFromSelectedVendor();
        ThemeSwitch.IsChecked = _settings.IsDarkTheme;
        ApplyThemePalette(_settings.IsDarkTheme);
        _isBindingVendor = false;
    }

    private void OnThemeSwitchChanged(object sender, RoutedEventArgs e)
    {
        if (_isBindingVendor) return;
        _settings.IsDarkTheme = ThemeSwitch.IsChecked == true;
        ApplyThemePalette(_settings.IsDarkTheme);
        PersistVendorSettings();
    }

    private void ApplyThemePalette(bool isDark)
    {
        Resources["BackgroundBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isDark ? "#111318" : "#F3F5F8"));
        Resources["CardBackgroundBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isDark ? "#191C24" : "#FFFFFF"));
        Resources["SubPanelBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isDark ? "#212530" : "#F8FAFC"));
        Resources["BorderBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isDark ? "#2E3442" : "#E2E8F0"));
        Resources["ForegroundBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isDark ? "#F1F5F9" : "#1E293B"));
    }

    private void SetCharacterImage(string filePath)
    {
        _characterImagePath = filePath;
        CharacterPreviewImage.Source = new BitmapImage(new Uri(filePath));
        UploadPlaceholder.Visibility = Visibility.Collapsed;
    }

    private void OnUploadCharacterClick(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = "图片文件|*.png;*.jpg;*.jpeg;*.webp" };
        if (dlg.ShowDialog() == true)
            SetCharacterImage(dlg.FileName);
    }

    private void OnCharacterImageDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnCharacterImageDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
        {
            var ext = Path.GetExtension(files[0]).ToLowerInvariant();
            if (ext is ".png" or ".jpg" or ".jpeg" or ".webp")
                SetCharacterImage(files[0]);
        }
    }

    private void OnEditVendorChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isBindingVendor) SyncPasswordBoxesFromSelectedVendor();
    }

    private void SyncPasswordBoxesFromSelectedVendor()
    {
        if (EditVendorCombo.SelectedItem is not VendorProfile vp) return;
        _isBindingVendor = true;
        VendorApiKeyBox.Password = vp.ApiKey;
        VendorSecretBox.Password = vp.SecondaryKey;
        _isBindingVendor = false;
    }

    private void OnVendorKeyChanged(object sender, RoutedEventArgs e)
    {
        if (!_isBindingVendor && EditVendorCombo.SelectedItem is VendorProfile vp)
            vp.ApiKey = VendorApiKeyBox.Password;
    }

    private void OnVendorSecretChanged(object sender, RoutedEventArgs e)
    {
        if (!_isBindingVendor && EditVendorCombo.SelectedItem is VendorProfile vp)
            vp.SecondaryKey = VendorSecretBox.Password;
    }

    private void OnStageVendorChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isBindingVendor) PersistVendorSettings();
    }

    private void OnSaveVendorConfigClick(object sender, RoutedEventArgs e)
    {
        PersistVendorSettings();
        StatusText.Text = "模型列表与加密密钥已保存到本地";
        MessageBox.Show("厂商配置与密钥已安全持久化至本地！", "保存成功", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void PersistVendorSettings()
    {
        // XAML 加载阶段 ThemeSwitch 的初始值会触发一次 Checked，此时各下拉框尚未创建
        if (!_isInitialized) return;

        _settings.SelectedLlmVendorId = (LlmVendorCombo.SelectedItem as VendorProfile)?.Id ?? "aliyun";
        _settings.SelectedImageVendorId = (ImgVendorCombo.SelectedItem as VendorProfile)?.Id ?? "kling";
        _settings.SelectedVideoVendorId = (VidVendorCombo.SelectedItem as VendorProfile)?.Id ?? "kling";
        _settings.Vendors = [.. _vendors];
        VendorConfigStore.Save(_settings);
    }

    private async void OnSplitScriptClick(object sender, RoutedEventArgs e)
    {
        if (LlmVendorCombo.SelectedItem is not VendorProfile llmProfile) return;
        PersistVendorSettings();

        try
        {
            StatusText.Text = $"正在使用 [{llmProfile.DisplayName} / {llmProfile.LlmModel}] 拆解分镜...";
            var style = (StyleCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "chibi anime";
            var provider = ProviderRouter.Resolve(llmProfile.Vendor);

            var items = await provider.SplitScriptAsync(llmProfile, ScriptBox.Text, style, CancellationToken.None);
            _shots.Clear();
            foreach (var item in items) _shots.Add(item);
            await SaveSnapshotAsync(style);
            StatusText.Text = $"已生成 {_shots.Count} 个分镜";
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "分镜拆解失败", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void OnGenerateAllClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_characterImagePath) || !File.Exists(_characterImagePath))
        {
            MessageBox.Show("请先上传人物原型图。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (_shots.Count == 0)
        {
            MessageBox.Show("请先点击「① 拆解分镜」。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (ImgVendorCombo.SelectedItem is not VendorProfile imgProfile ||
            VidVendorCombo.SelectedItem is not VendorProfile vidProfile) return;

        PersistVendorSettings();
        _cts?.Dispose();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        CancelBtn.IsEnabled = true;

        var style = (StyleCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "chibi anime";
        var imgProvider = ProviderRouter.Resolve(imgProfile.Vendor);
        var vidProvider = ProviderRouter.Resolve(vidProfile.Vendor);

        try
        {
            for (int i = 0; i < _shots.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var shot = _shots[i];

                if (string.IsNullOrWhiteSpace(shot.ImagePath) || !File.Exists(shot.ImagePath))
                {
                    shot.Status = "生图中...";
                    StatusText.Text = $"镜头 #{shot.Index}: [{imgProfile.ImageModel}] 生成 Q版关键帧...";
                    shot.ImagePath = await imgProvider.GenerateChibiKeyframeAsync(imgProfile, shot, _characterImagePath, style, _workspaceDir, ct);
                    await SaveSnapshotAsync(style);
                }

                if (string.IsNullOrWhiteSpace(shot.AudioPath) || !File.Exists(shot.AudioPath))
                {
                    shot.Status = "配音中...";
                    StatusText.Text = $"镜头 #{shot.Index}: 生成台词配音与时长对齐...";
                    shot.AudioPath = await _ttsService.GenerateShotSpeechAsync(imgProfile, shot, _workspaceDir, _ffprobeExe ?? string.Empty, ct);
                    await SaveSnapshotAsync(style);
                }

                if (string.IsNullOrWhiteSpace(shot.VideoPath) || !File.Exists(shot.VideoPath))
                {
                    shot.Status = "生视频中...";
                    StatusText.Text = $"镜头 #{shot.Index}: [{vidProfile.VideoModel}] 生成动态视频...";
                    shot.VideoPath = await vidProvider.GenerateVideoClipAsync(vidProfile, shot, _workspaceDir, ct);
                    await SaveSnapshotAsync(style);
                }

                shot.Status = "已完成";
                MainProgress.Value = (i + 1) * 100.0 / _shots.Count;
            }
            StatusText.Text = "全部分镜素材生成完成";
        }
        catch (OperationCanceledException)
        {
            StatusText.Text = "已手动停止，已完成的分镜已保存缓存";
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "生成中断", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            CancelBtn.IsEnabled = false;
        }
    }

    private void OnCancelTaskClick(object sender, RoutedEventArgs e) => _cts?.Cancel();

    private async void OnResetSingleShotClick(object sender, RoutedEventArgs e)
    {
        if ((sender as MenuItem)?.DataContext is not StoryboardItem shot) return;
        if (!string.IsNullOrWhiteSpace(shot.ImagePath) && File.Exists(shot.ImagePath)) File.Delete(shot.ImagePath);
        if (!string.IsNullOrWhiteSpace(shot.VideoPath) && File.Exists(shot.VideoPath)) File.Delete(shot.VideoPath);
        if (!string.IsNullOrWhiteSpace(shot.AudioPath) && File.Exists(shot.AudioPath)) File.Delete(shot.AudioPath);

        shot.ImagePath = null;
        shot.VideoPath = null;
        shot.AudioPath = null;
        shot.Status = "待重绘";

        var style = (StyleCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "chibi anime";
        await SaveSnapshotAsync(style);
        StatusText.Text = $"已重置镜头 #{shot.Index}，点击「② 生成全片素材」将仅重绘该镜头";
    }

    private async void OnExportVideoClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_ffmpegExe) || string.IsNullOrWhiteSpace(_ffprobeExe))
        {
            MessageBox.Show("未找到 ffmpeg.exe 或 ffprobe.exe。请安装 FFmpeg 并设置 FFMPEG_PATH 环境变量，或把两个程序放到程序目录后重试。",
                "缺少 FFmpeg", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var dlg = new SaveFileDialog { Filter = "MP4 视频|*.mp4", FileName = "chibi_anime.mp4" };
        if (dlg.ShowDialog() != true) return;

        var progress = new Progress<(int Percent, string Message)>(p =>
        {
            MainProgress.Value = p.Percent;
            StatusText.Text = p.Message;
        });

        try
        {
            _lastOutputMp4 = await _ffmpegService.ComposeFinalVideoAsync(_ffmpegExe, _ffprobeExe, _shots, _workspaceDir, dlg.FileName, progress);
            OutputPathText.Text = $"成片: {_lastOutputMp4}";
            MessageBox.Show("MP4 成片导出成功！", "完成", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "导出失败", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OnStoryboardSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (StoryboardList.SelectedItem is not StoryboardItem item) return;
        VideoPreview.Stop();
        VideoPreview.Visibility = Visibility.Collapsed;
        KeyframePreview.Visibility = Visibility.Visible;

        if (!string.IsNullOrWhiteSpace(item.ImagePath) && File.Exists(item.ImagePath))
            KeyframePreview.Source = new BitmapImage(new Uri(item.ImagePath));
    }

    private void OnPlayVideoClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_lastOutputMp4) || !File.Exists(_lastOutputMp4)) return;
        KeyframePreview.Visibility = Visibility.Collapsed;
        VideoPreview.Visibility = Visibility.Visible;
        VideoPreview.Source = new Uri(_lastOutputMp4);
        VideoPreview.Play();
    }

    private void OnStopVideoClick(object sender, RoutedEventArgs e) => VideoPreview.Stop();

    private Task SaveSnapshotAsync(string style) => ProjectStateStore.SaveAsync(_workspaceDir, new ProjectSnapshot
    {
        CharacterImagePath = _characterImagePath,
        Script = ScriptBox.Text,
        StylePrompt = style,
        Shots = [.. _shots]
    });
}
using AyuUI.Controll.Commands;
using AyuUI.Controll.Dialogs;
using AyuUI.Controll.ViewModels;
using FavIconMaker.Models;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace FavIconMaker.ViewModels
{
    public class MainViewModel : ViewModelBase
    {

        private bool _isTextMode = true;
        public bool IsTextMode { get => _isTextMode; set { SetProperty(ref _isTextMode, value); OnPropertyChanged(nameof(IsImageMode)); RefreshPreview(); } }
        public bool IsImageMode { get => !_isTextMode; set => IsTextMode = !value; }

        private string _text = "AyuUI";
        public string Text { get => _text; set { SetProperty(ref _text, value); RefreshPreview(); } }

        private bool _useGradient = true;
        public bool UseGradient { get => _useGradient; set { SetProperty(ref _useGradient, value); RefreshPreview(); } }

        private double _gradientAngle = 45;
        public double GradientAngle { get => _gradientAngle; set { SetProperty(ref _gradientAngle, value); RefreshPreview(); } }

        // 圆角半径百分比：0 = 直角，50 = 正圆
        private double _cornerRadiusPercent = 22;
        public double CornerRadiusPercent { get => _cornerRadiusPercent; set { SetProperty(ref _cornerRadiusPercent, value); RefreshPreview(); } }

        private double _borderThicknessRatio = 0.03;
        public double BorderThicknessRatio { get => _borderThicknessRatio; set { SetProperty(ref _borderThicknessRatio, value); RefreshPreview(); } }

        private bool _enableShadow = true;
        public bool EnableShadow { get => _enableShadow; set { SetProperty(ref _enableShadow, value); RefreshPreview(); } }

        private Color _bgColor1 = Color.FromRgb(0, 120, 215);
        public Color BgColor1 { get => _bgColor1; set { SetProperty(ref _bgColor1, value); RefreshPreview(); } }

        private Color _bgColor2 = Color.FromRgb(107, 105, 214);
        public Color BgColor2 { get => _bgColor2; set { SetProperty(ref _bgColor2, value); RefreshPreview(); } }

        private Color _textColor = Colors.White;
        public Color TextColor { get => _textColor; set { SetProperty(ref _textColor, value); RefreshPreview(); } }

        // 导出模式：false = 合并为一个多尺寸 ICO；true = 每个尺寸保存为独立 ICO 文件
        private bool _exportAsSeparateFiles = false;
        public bool ExportAsSeparateFiles
        {
            get => _exportAsSeparateFiles;
            set { SetProperty(ref _exportAsSeparateFiles, value); }
        }

        private IconConfig BuildCurrentConfig() => new IconConfig()
        {
            IsTextMode = IsTextMode,
            Text = Text,
            UseGradient = UseGradient,
            BgColor1 = BgColor1,
            BgColor2 = BgColor2,
            GradientAngle = GradientAngle,
            TextColor = TextColor,
            CornerRadiusRatio = CornerRadiusPercent / 100.0,
            BorderThicknessRatio = BorderThicknessRatio,
            EnableShadow = EnableShadow,
            SourceImage = _loadedImage
        };


        public bool Size16 { get; set; } = true;
        public bool Size32 { get; set; } = true;
        public bool Size48 { get; set; } = true;
        public bool Size64 { get; set; } = true;
        public bool Size128 { get; set; } = true;
        public bool Size256 { get; set; } = true;
        public string CustomSizes { get; set; } = "24, 96";

        private BitmapSource? _preview128;
        public BitmapSource? Preview128 { get => _preview128; set {SetProperty(ref _preview128 , value) ;  } }

        private BitmapSource? _preview48;
        public BitmapSource? Preview48 { get => _preview48; set {SetProperty(ref _preview48 , value) ;  } }

        private BitmapSource? _preview32;
        public BitmapSource? Preview32 { get => _preview32; set {SetProperty(ref _preview32 , value);  } }

        private BitmapSource? _preview16;
        public BitmapSource? Preview16 { get => _preview16; set {SetProperty(ref _preview16 , value) ;  } }

        public ObservableCollection<BitmapSource> ExtractedFrames { get; } = new();

        private BitmapSource? _loadedImage;

        public ICommand LoadImageCommand { get; }
        public ICommand ExportIcoCommand { get; }
        public ICommand SplitIcoCommand { get; }
        public ICommand SaveExtractedPngsCommand { get; }
        public ICommand AboutCommand { get; }

        public MainViewModel()
        {
            LoadImageCommand = new RelayCommand(() => LoadImage());
            ExportIcoCommand = new RelayCommand(() => ExportIco());
            SplitIcoCommand = new RelayCommand(() => SplitIco());
            AboutCommand =new RelayCommand(() => ShowAbout());  
            SaveExtractedPngsCommand = new RelayCommand(( )=> SaveExtractedPngs(), () => ExtractedFrames.Count > 0);
            RefreshPreview();
        }

        private Color ParseColor(string hex, Color fallback)
        {
            try { return (Color)ColorConverter.ConvertFromString(hex); }
            catch { return fallback; }
        }


        private void ShowAbout()
        {
            var version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
            AyuMessageBox.Info($"FavIconMaker\n\n作者：yiyangyu\n版本：v{version}\n这是一个用于生成 favicon 的工具", $"关于v{version}");
        }
        private void RefreshPreview()
        {
            var frames = IconEngine.GenerateFrames(BuildCurrentConfig(), new[] { 128, 48, 32, 16 });
            if (frames.Count == 4)
            {
                Preview128 = frames[0];
                Preview48 = frames[1];
                Preview32 = frames[2];
                Preview16 = frames[3];
            }
        }

        private void LoadImage()
        {
            var dlg = new OpenFileDialog { Filter = "图片文件|*.png;*.jpg;*.jpeg;*.bmp;*.webp" };
            if (dlg.ShowDialog() == true)
            {
                var bmp = new BitmapImage(new Uri(dlg.FileName));
                bmp.Freeze();
                _loadedImage = bmp;
                IsTextMode = false;
                RefreshPreview();
            }
        }


        private void ExportIco()
        {
            var sizes = new SortedSet<int>();
            if (Size16) sizes.Add(16);
            if (Size32) sizes.Add(32);
            if (Size48) sizes.Add(48);
            if (Size64) sizes.Add(64);
            if (Size128) sizes.Add(128);
            if (Size256) sizes.Add(256);

            if (!string.IsNullOrWhiteSpace(CustomSizes))
            {
                foreach (var s in CustomSizes.Split(new[] { ',', '，', ' ' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (int.TryParse(s, out int val) && val >= 8 && val <= 256) sizes.Add(val);
                }
            }

            if (sizes.Count == 0)
            {
                AyuMessageBox.Info("请至少选择一个有效尺寸（8~256）！");
                return;
            }

            var frames = IconEngine.GenerateFrames(BuildCurrentConfig(), sizes);

            if (ExportAsSeparateFiles)
            {
                // 模式 B：拆分为多个独立的单尺寸 .ico 文件
                var folderDlg = new OpenFolderDialog { Title = "选择保存独立 ICO 文件的文件夹" };
                if (folderDlg.ShowDialog() == true)
                {
                    foreach (var frame in frames)
                    {
                        string filePath = Path.Combine(folderDlg.FolderName, $"icon_{frame.PixelWidth}x{frame.PixelHeight}.ico");
                        IconEngine.SaveAsIcon(new[] { frame }, filePath);
                    }
                    AyuMessageBox.Info($"已生成 {frames.Count} 个独立的 .ico 文件！");
                }
            }
            else
            {
                // 模式 A：合并为单个包含多尺寸的 .ico 文件
                var dlg = new SaveFileDialog { Filter = "ICO 图标 (*.ico)|*.ico", FileName = "favicon.ico" };
                if (dlg.ShowDialog() == true)
                {
                    IconEngine.SaveAsIcon(frames, dlg.FileName);
                    AyuMessageBox.Info($"导出成功！单个 .ico 文件内共包含 {frames.Count} 种尺寸帧。");
                }
            }
        }


        private void SplitIco()
        {
            var dlg = new OpenFileDialog { Filter = "ICO 图标 (*.ico)|*.ico" };
            if (dlg.ShowDialog() == true)
            {
                ExtractedFrames.Clear();
                foreach (var frame in IconEngine.ExtractFramesFromIco(dlg.FileName))
                {
                    ExtractedFrames.Add(frame);
                }
            }
        }

        private void SaveExtractedPngs()
        {
            var dlg = new OpenFolderDialog { Title = "选择保存拆分 PNG 的文件夹" };
            if (dlg.ShowDialog() == true)
            {
                foreach (var frame in ExtractedFrames)
                {
                    string path = Path.Combine(dlg.FolderName, $"icon_{frame.PixelWidth}x{frame.PixelHeight}.png");
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(frame));
                    using var fs = new FileStream(path, FileMode.Create);
                    encoder.Save(fs);
                }
                MessageBox.Show($"已将 {ExtractedFrames.Count} 张 PNG 导出至指定目录！");
            }
        }
    }
}

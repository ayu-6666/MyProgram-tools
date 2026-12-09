using AyuUI.Controll.Controls;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace FavIconMaker
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : CustomWindow
    {
        public MainWindow()
        {
            InitializeComponent();
            this.Loaded += (obj, e) =>
            {
                ApplyTitleBarIcon();
            };
        }

        private void ApplyTitleBarIcon()
        {
            ImageSource? iconSource = LoadAppIcon();
            if (iconSource == null)
            {
                return;
            }

            // 同时更新任务栏图标。
            AppIcon = iconSource;
            Icon = iconSource;

            ApplyTemplate();

            // AyuUI 的 ModernTool 标题栏模板内置的是硬编码星形 Logo（AppIcon 未被模板使用），
            // 这里把该 Logo 的背景替换为真实应用图标。
            if (Template?.FindName("Bar_ModernTool", this) is not Border bar ||
                bar.Child is not Grid barGrid ||
                barGrid.Children.Count == 0 ||
                barGrid.Children[0] is not StackPanel leftPanel ||
                leftPanel.Children.Count == 0 ||
                leftPanel.Children[0] is not Border logoBorder)
            {
                return;
            }

            logoBorder.Child = null;
            logoBorder.Background = new ImageBrush(iconSource)
            {
                Stretch = Stretch.UniformToFill
            };
        }

        private static ImageSource? LoadAppIcon()
        {
            try
            {
                var decoder = BitmapDecoder.Create(
                    new Uri("pack://application:,,,/favicon.ico", UriKind.Absolute),
                    BitmapCreateOptions.None,
                    BitmapCacheOption.OnLoad);

                // ICO 内含 24/64/96/128/256 多个尺寸，取最大帧以保证标题栏与任务栏清晰。
                BitmapFrame? best = null;
                foreach (var frame in decoder.Frames)
                {
                    if (best == null || frame.PixelWidth > best.PixelWidth)
                    {
                        best = frame;
                    }
                }

                best?.Freeze();
                return best;
            }
            catch
            {
                return null;
            }
        }
    }
}

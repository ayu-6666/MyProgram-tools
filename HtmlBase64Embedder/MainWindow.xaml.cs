using AyuUI.Controll.Commands;
using AyuUI.Controll.Controls;
using AyuUI.Controll.Dialogs;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace HtmlBase64Embedder
{
    public partial class MainWindow : BaseWindow
    {
        private readonly string _webViewDataFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "HtmlBase64Embedder",
            "WebView2");

        private WebView2 _preview;
        private bool _previewReady;
        private bool _suppressPreviewChange;
        private string _outputRoot = "";

        public MainWindow()
        {
            InitializeComponent();
            this.HelpCommand = new RelayCommand(ShowAbout);
        }
        private void ShowAbout()
        {
            var version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
            VersionText.Text = $"HTML 资源文件 转Base64文档转化工具 v{version}";
            AyuMessageBox.Info($"HTML 资源文件 转Base64文档转化工具\n\n作者：yiyangyu\n版本：v{version}\n这是一个用于HTML资源文件转换为Base64编码的工具", "关于v" + version);
        }

        private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                Directory.CreateDirectory(_webViewDataFolder);
                var environment = await CoreWebView2Environment.CreateAsync(null, _webViewDataFolder);
                _preview = new WebView2();
                PreviewHost.Children.Insert(0, _preview);
                await _preview.EnsureCoreWebView2Async(environment);
                _previewReady = true;
                PreviewPlaceholder.Text = "转换完成后在此预览网页。";
            }
            catch (Exception ex)
            {
                PreviewPlaceholder.Text = "无法初始化 WebView2。请安装 Microsoft Edge WebView2 运行时后重启本程序。"
                    + Environment.NewLine + ex.Message;
            }
        }

        private void BrowseSource_Click(object sender, RoutedEventArgs e)
        {
            using (var dialog = new System.Windows.Forms.FolderBrowserDialog { Description = "选择 HTML 项目根目录", ShowNewFolderButton = false })
            {
                if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                    SourceTextBox.Text = dialog.SelectedPath;
            }
        }

        private void BrowseOutput_Click(object sender, RoutedEventArgs e)
        {
            using (var dialog = new System.Windows.Forms.FolderBrowserDialog { Description = "选择转换结果输出目录", ShowNewFolderButton = true })
            {
                if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                    OutputTextBox.Text = dialog.SelectedPath;
            }
        }

        private async void Convert_Click(object sender, RoutedEventArgs e)
        {
            var source = SourceTextBox.Text;
            var output = OutputTextBox.Text;
            if (String.IsNullOrWhiteSpace(source) || !Directory.Exists(source))
            {
                System.Windows.MessageBox.Show("请先选择有效的 HTML 项目目录。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (String.IsNullOrWhiteSpace(output))
            {
                System.Windows.MessageBox.Show("请先选择输出目录。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (IsSameOrChild(output, source))
            {
                System.Windows.MessageBox.Show("输出目录不能与源目录相同，也不能位于源目录内部。", "目录冲突", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            ConvertButton.IsEnabled = false;
            LogTextBox.Clear();
            SummaryText.Text = "正在扫描依赖并转换...";
            var progress = new Progress<string>(AppendLog);
            try
            {
                var deleteEmbedded = DeleteImagesCheckBox.IsChecked == true;
                var result = await Task.Run(() => new ProjectConverter().Convert(source, output, deleteEmbedded, progress));
                _outputRoot = Path.GetFullPath(output);
                SummaryText.Text = String.Format(
                    "完成：HTML {0}，CSS {1}，JS {2}，JSON {3}，SVG {4}；嵌入图片 {5}，字体 {6}，其他 {7}；跟踪 {8}，未解析 {9}，未引用 {10}，失败 {11}。",
                    result.HtmlFiles, result.CssFiles, result.JsFiles, result.JsonFiles, result.SvgFiles,
                    result.EmbeddedImages, result.EmbeddedFonts, result.EmbeddedOther,
                    result.TrackedFiles, result.Unresolved, result.Unreferenced, result.Failures);
                ShowPreviewFiles(result);
                System.Windows.MessageBox.Show("转换完成。\n输出目录：" + output, "完成", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                SummaryText.Text = "转换失败";
                AppendLog("ERROR: " + ex);
                System.Windows.MessageBox.Show(ex.Message, "转换失败", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                ConvertButton.IsEnabled = true;
            }
        }

        private void ShowPreviewFiles(ConversionResult result)
        {
            _suppressPreviewChange = true;
            PreviewFileCombo.Items.Clear();
            foreach (var file in result.OutputHtmlFiles)
            {
                var label = file;
                if (!String.IsNullOrEmpty(_outputRoot))
                {
                    var root = _outputRoot.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                    if (file.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                        label = file.Substring(root.Length);
                }
                PreviewFileCombo.Items.Add(new PreviewItem { FullPath = file, Label = label });
            }
            _suppressPreviewChange = false;
            PreviewFileCombo.IsEnabled = PreviewFileCombo.Items.Count > 0;
            RefreshPreviewButton.IsEnabled = PreviewFileCombo.Items.Count > 0 && _previewReady;

            PreviewItem selected = null;
            foreach (PreviewItem item in PreviewFileCombo.Items)
            {
                if (String.Equals(item.FullPath, result.EntryHtml, StringComparison.OrdinalIgnoreCase))
                {
                    selected = item;
                    break;
                }
            }
            if (selected == null && PreviewFileCombo.Items.Count > 0)
                selected = (PreviewItem)PreviewFileCombo.Items[0];
            PreviewFileCombo.SelectedItem = selected;
            if (selected != null)
                NavigatePreview(selected.FullPath);
        }

        private void PreviewFile_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressPreviewChange)
                return;
            var item = PreviewFileCombo.SelectedItem as PreviewItem;
            if (item != null)
                NavigatePreview(item.FullPath);
        }

        private void RefreshPreview_Click(object sender, RoutedEventArgs e)
        {
            var item = PreviewFileCombo.SelectedItem as PreviewItem;
            if (item != null)
                NavigatePreview(item.FullPath);
        }

        private void NavigatePreview(string htmlPath)
        {
            if (!_previewReady || _preview == null || _preview.CoreWebView2 == null)
            {
                PreviewPlaceholder.Visibility = Visibility.Visible;
                PreviewPlaceholder.Text = "WebView2 尚未就绪，不能预览。" + Environment.NewLine + htmlPath;
                return;
            }
            if (String.IsNullOrWhiteSpace(htmlPath) || !File.Exists(htmlPath))
            {
                PreviewPlaceholder.Visibility = Visibility.Visible;
                PreviewPlaceholder.Text = "没有可预览的 HTML 文件。";
                return;
            }

            PreviewPlaceholder.Visibility = Visibility.Collapsed;
            _preview.Visibility = Visibility.Visible;
            _preview.CoreWebView2.Navigate(new Uri(htmlPath).AbsoluteUri);
        }

        private void AppendLog(string message)
        {
            LogTextBox.AppendText(message + Environment.NewLine);
            LogTextBox.ScrollToEnd();
        }

        private static bool IsSameOrChild(string candidate, string parent)
        {
            var child = Path.GetFullPath(candidate).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var root = Path.GetFullPath(parent).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return String.Equals(child.TrimEnd(Path.DirectorySeparatorChar), root.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase)
                || child.StartsWith(root, StringComparison.OrdinalIgnoreCase);
        }

        private sealed class PreviewItem
        {
            public string FullPath { get; set; }
            public string Label { get; set; }
            public override string ToString()
            {
                return Label;
            }
        }
    }
}

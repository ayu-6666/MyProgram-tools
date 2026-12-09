using AyuUI.Controll.Commands;
using AyuUI.Controll.Controls;
using AyuUI.Controll.Dialogs;
using ChmGenerator.Models;
using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ChmGenerator
{
    /// <summary>
    /// MainWindow.xaml 的交互逻辑
    /// </summary>
    public partial class MainWindow : CustomWindow
    {
        private static readonly SolidColorBrush ReadyBrush = CreateBrush(22, 163, 74);
        private static readonly SolidColorBrush MissingBrush = CreateBrush(220, 38, 38);

        private readonly ObservableCollection<ChmBuildTask> _tasks = new ObservableCollection<ChmBuildTask>();
        private bool _isBusy;

        public MainWindow()
        {
            InitializeComponent();
            TaskGrid.ItemsSource = _tasks;
            this.HelpCommand = new RelayCommand(ShowAbout);
            _tasks.CollectionChanged += (_, __) =>
            {
                UpdateTaskSummary();
                UpdateCommandState();
            };
            TaskGrid.SelectionChanged += (_, __) => UpdateCommandState();
            Loaded += OnWindowLoaded;
        }

        private void ShowAbout()
        {
            var version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
            AyuMessageBox.Info($"CHM 文档生成器\n\n作者：yiyangyu\n版本：v{version}\n这是一个用于HTML生成 CHM 帮助文档的工具", "关于v" + version);
        }
        private static SolidColorBrush CreateBrush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        private void ApplyTitleBarIcon()
        {
            if (AppIcon == null ||
                !(Template?.FindName("Bar_ModernPortal", this) is Border bar) ||
                !(bar.Child is Grid barGrid) ||
                barGrid.Children.Count == 0 ||
                !(barGrid.Children[0] is StackPanel leftPanel) ||
                leftPanel.Children.Count == 0)
            {
                return;
            }

            var icon = new Image
            {
                Source = AppIcon,
                Width = 18,
                Height = 18,
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Stretch = Stretch.Uniform
            };
            leftPanel.Children.RemoveAt(0);
            leftPanel.Children.Insert(0, icon);
        }

        private void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            ApplyTitleBarIcon();
            UpdateCompilerStatus();
            UpdateTaskSummary();
            UpdateCommandState();

            if (string.IsNullOrEmpty(LogTextBox.Text))
            {
                AppendLog("CHM 文档生成器已启动。");
                AppendLog("请确认 hhc.exe 路径，然后添加包含 HTML 文件的源目录。");
            }
        }

        private void UpdateCompilerStatus()
        {
            if (EnvStatusDot == null || EnvStatusText == null)
            {
                return;
            }

            bool available = ChmGeneratorService.IsCompilerAvailable(HhcPathTextBox.Text);
            var brush = available ? ReadyBrush : MissingBrush;
            string text = available ? "hhc.exe 已就绪" : "未找到 hhc.exe";

            EnvStatusDot.Fill = brush;
            EnvStatusText.Text = text;
            HhcStatusDot.Fill = brush;
            HhcStatusText.Text = text;
        }

        private void UpdateTaskSummary()
        {
            if (TaskCountText != null)
            {
                TaskCountText.Text = $"{_tasks.Count} 个任务";
            }
            if (EmptyHint != null)
            {
                EmptyHint.Visibility = _tasks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private void UpdateCommandState()
        {
            bool hasSelection = TaskGrid != null && TaskGrid.SelectedItem is ChmBuildTask;
            if (BuildSingleBtn != null)
            {
                BuildSingleBtn.IsEnabled = !_isBusy && hasSelection;
            }
            if (BuildBatchBtn != null)
            {
                BuildBatchBtn.IsEnabled = !_isBusy && _tasks.Count > 0;
            }
            if (RemoveTaskBtn != null)
            {
                RemoveTaskBtn.IsEnabled = !_isBusy && hasSelection;
            }
            if (AddTaskBtn != null)
            {
                AddTaskBtn.IsEnabled = !_isBusy;
            }
            if (BrowseHhcBtn != null)
            {
                BrowseHhcBtn.IsEnabled = !_isBusy;
            }
            if (ClearLogBtn != null)
            {
                ClearLogBtn.IsEnabled = !_isBusy;
            }
        }

        private void AppendLog(string msg)
        {
            Dispatcher.Invoke(() =>
            {
                LogTextBox.AppendText($"[{DateTime.Now:HH:mm:ss}] {msg}{Environment.NewLine}");
                LogTextBox.ScrollToEnd();
            });
        }

        private void OnHhcPathChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            UpdateCompilerStatus();
        }

        private void OnBrowseHhc_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "HTML Help Compiler (hhc.exe)|hhc.exe|可执行文件 (*.exe)|*.exe"
            };
            if (dlg.ShowDialog() == true)
            {
                HhcPathTextBox.Text = dlg.FileName;
                AppendLog($"已选择编译器：{dlg.FileName}");
            }
        }

        private async void OnAddTask_Click(object sender, RoutedEventArgs e)
        {
            string initialDirectory = (TaskGrid.SelectedItem as ChmBuildTask)?.SourceFolder;
            if (string.IsNullOrWhiteSpace(initialDirectory) && _tasks.Count > 0)
            {
                initialDirectory = _tasks[_tasks.Count - 1].SourceFolder;
            }

            var folderDlg = new FolderPickerWindow(initialDirectory)
            {
                Owner = this
            };

            if (folderDlg.ShowDialog() == true && !string.IsNullOrWhiteSpace(folderDlg.SelectedFolder))
            {
                string folder = folderDlg.SelectedFolder;
                string folderName = System.IO.Path.GetFileName(folder.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar));
                if (string.IsNullOrWhiteSpace(folderName)) folderName = "HelpDoc";

                string title = folderName;
                try
                {
                    // 读取默认页面的 H1，避免大文档目录读取阻塞 UI。
                    string heading = await Task.Run(() => ChmGeneratorService.GetPrimaryHeading(folder));
                    if (!string.IsNullOrWhiteSpace(heading))
                    {
                        title = heading.Trim();
                    }
                }
                catch
                {
                    // 读取失败时回退到目录名
                }

                string outDir = System.IO.Path.GetDirectoryName(folder) ?? folder;
                string fileName = ChmGeneratorService.SanitizeFileName(title);
                string outChm = System.IO.Path.Combine(outDir, fileName + ".chm");

                var task = new ChmBuildTask
                {
                    Title = title,
                    SourceFolder = folder,
                    OutputChmPath = outChm
                };
                _tasks.Add(task);
                TaskGrid.SelectedItem = task;
                TaskGrid.ScrollIntoView(task);
                AppendLog($"已添加任务：{title} -> {outChm}");
            }
        }

        private void OnRemoveTask_Click(object sender, RoutedEventArgs e)
        {
            if (TaskGrid.SelectedItem is ChmBuildTask selected)
            {
                _tasks.Remove(selected);
                AppendLog($"已移除任务：{selected.Title}");
            }
        }

        private async void OnBuildSingle_Click(object sender, RoutedEventArgs e)
        {
            if (!(TaskGrid.SelectedItem is ChmBuildTask selected))
            {
                AyuMessageBox.Info("请先在列表中选中一个任务。", "提示");
                return;
            }

            if (!ChmGeneratorService.IsCompilerAvailable(HhcPathTextBox.Text))
            {
                AyuMessageBox.Error("未找到 hhc.exe，请先选择正确的编译器路径。", "无法开始");
                return;
            }

            SetBusyState(true);
            BuildProgressBar.Value = 0;
            ProgressText.Text = "正在生成…";
            try
            {
                var service = new ChmGeneratorService(HhcPathTextBox.Text);
                var res = await service.BuildSingleAsync(selected, AppendLog);
                BuildProgressBar.Value = res.Success ? 100 : 0;
                ProgressText.Text = res.Success ? "生成完成" : "生成失败";
                AyuMessageBox.Info(res.Message, res.Success ? "完成" : "失败");
            }
            finally
            {
                SetBusyState(false);
            }
        }

        private async void OnBuildBatch_Click(object sender, RoutedEventArgs e)
        {
            if (_tasks.Count == 0)
            {
                AyuMessageBox.Info("任务列表为空，请先添加源目录任务。", "提示");
                return;
            }

            if (!ChmGeneratorService.IsCompilerAvailable(HhcPathTextBox.Text))
            {
                AyuMessageBox.Error("未找到 hhc.exe，请先选择正确的编译器路径。", "无法开始");
                return;
            }

            SetBusyState(true);
            BuildProgressBar.Value = 0;
            ProgressText.Text = "准备批量生成…";
            try
            {
                var service = new ChmGeneratorService(HhcPathTextBox.Text);
                var progress = new Progress<(int Completed, int Total, ChmBuildResult Current)>(p =>
                {
                    BuildProgressBar.Value = p.Total > 0 ? (double)p.Completed / p.Total * 100.0 : 0;
                    ProgressText.Text = $"已完成 {p.Completed} / {p.Total}";
                });

                var results = await service.BuildBatchAsync(_tasks, progress, AppendLog);
                int okCount = results.Count(r => r.Success);
                ProgressText.Text = $"批量完成：成功 {okCount} / {results.Count}";
                AyuMessageBox.Info($"批量生成结束：成功 {okCount} / {results.Count} 个。", "批量结果");
            }
            finally
            {
                SetBusyState(false);
            }
        }

        private void OnClearLog_Click(object sender, RoutedEventArgs e)
        {
            LogTextBox.Clear();
            ProgressText.Text = "就绪";
        }

        private void SetBusyState(bool busy)
        {
            _isBusy = busy;
            UpdateCommandState();
        }
    }
}

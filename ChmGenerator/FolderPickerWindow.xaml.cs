using AyuUI.Controll.Controls;
using AyuUI.Controll.Controls.PackIcon;
using AyuUI.Controll.Dialogs;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ChmGenerator
{
    /// <summary>
    /// 与主界面风格一致的文件夹选择窗口。磁盘和目录读取全部放到后台线程，避免界面卡死。
    /// </summary>
    public partial class FolderPickerWindow : CustomWindow
    {
        private sealed class FolderEntry
        {
            public string Name { get; set; }
            public string FullPath { get; set; }
            public AyuIconKind IconKind { get; set; }
        }

        private sealed class FolderSnapshot
        {
            public bool Success { get; set; }
            public string Error { get; set; }
            public string FullPath { get; set; }
            public string ParentPath { get; set; }
            public List<FolderEntry> Folders { get; } = new List<FolderEntry>();
        }

        private readonly ObservableCollection<FolderEntry> _quickLocations =
            new ObservableCollection<FolderEntry>();
        private readonly ObservableCollection<FolderEntry> _folders =
            new ObservableCollection<FolderEntry>();
        private readonly string _initialDirectory;

        private string _currentPath;
        private string _parentPath;
        private bool _isBusy;

        public FolderPickerWindow(string initialDirectory = null)
        {
            InitializeComponent();
            _initialDirectory = initialDirectory;
            QuickList.ItemsSource = _quickLocations;
            FolderList.ItemsSource = _folders;
            Loaded += OnWindowLoaded;
        }

        public string SelectedFolder { get; private set; }

        private async void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            Loaded -= OnWindowLoaded;

            try
            {
                SetBusy(true, "正在读取磁盘和文件夹…");

                var quickLocationsTask = Task.Run(() => BuildQuickLocations());
                string startDirectory = await Task.Run(() => ResolveInitialDirectory(_initialDirectory));

                // 先显示当前目录，快速访问列表在后台继续读取，避免磁盘较慢时一直等待。
                await NavigateToAsync(startDirectory);

                var quickLocations = await quickLocationsTask;
                foreach (var entry in quickLocations)
                {
                    _quickLocations.Add(entry);
                }
            }
            catch (Exception ex)
            {
                SetBusy(false);
                AyuMessageBox.Error($"读取文件夹失败：{ex.Message}", "无法打开目录");
            }
            finally
            {
                SetBusy(false);
                FolderList.Focus();
            }
        }

        private static string ResolveInitialDirectory(string initialDirectory)
        {
            if (!string.IsNullOrWhiteSpace(initialDirectory) && Directory.Exists(initialDirectory))
            {
                return initialDirectory;
            }

            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrWhiteSpace(profile) && Directory.Exists(profile))
            {
                return profile;
            }

            try
            {
                var drive = DriveInfo.GetDrives().FirstOrDefault();
                if (drive != null)
                {
                    return drive.Name;
                }
            }
            catch
            {
                // 忽略磁盘枚举异常
            }

            return AppDomain.CurrentDomain.BaseDirectory;
        }

        private static List<FolderEntry> BuildQuickLocations()
        {
            var result = new List<FolderEntry>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            AddQuickLocation(result, seen, "桌面", Environment.GetFolderPath(Environment.SpecialFolder.Desktop), AyuIconKind.Desktop);
            AddQuickLocation(result, seen, "文档", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), AyuIconKind.FileText);
            AddQuickLocation(result, seen, "下载", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"), AyuIconKind.Download);
            AddQuickLocation(result, seen, "图片", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), AyuIconKind.FileImage);
            AddQuickLocation(result, seen, "音乐", Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), AyuIconKind.Play);
            AddQuickLocation(result, seen, "视频", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), AyuIconKind.Video);
            AddQuickLocation(result, seen, "用户目录", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), AyuIconKind.User);

            try
            {
                // 不读取 IsReady / VolumeLabel，避免空光驱、断开的网络盘在枚举时长时间阻塞。
                foreach (var drive in DriveInfo.GetDrives().OrderBy(d => d.Name))
                {
                    string root = drive.Name;
                    if (!seen.Add(root))
                    {
                        continue;
                    }

                    string label;
                    switch (drive.DriveType)
                    {
                        case DriveType.Removable:
                            label = "可移动磁盘";
                            break;
                        case DriveType.Network:
                            label = "网络驱动器";
                            break;
                        case DriveType.CDRom:
                            label = "光盘驱动器";
                            break;
                        default:
                            label = "本地磁盘";
                            break;
                    }

                    result.Add(new FolderEntry
                    {
                        Name = $"{label} ({root.TrimEnd('\\')})",
                        FullPath = root,
                        IconKind = AyuIconKind.HardDrive
                    });
                }
            }
            catch
            {
                // 忽略无法访问的磁盘
            }

            return result;
        }

        private static void AddQuickLocation(
            ICollection<FolderEntry> target,
            ISet<string> seen,
            string name,
            string path,
            AyuIconKind iconKind)
        {
            if (string.IsNullOrWhiteSpace(path) || !seen.Add(path))
            {
                return;
            }

            target.Add(new FolderEntry
            {
                Name = name,
                FullPath = path,
                IconKind = iconKind
            });
        }

        private static FolderSnapshot ReadFolder(string path)
        {
            var snapshot = new FolderSnapshot();
            try
            {
                string fullPath = Path.GetFullPath(path);
                if (!Directory.Exists(fullPath))
                {
                    snapshot.Error = $"目录不存在：{fullPath}";
                    return snapshot;
                }

                snapshot.FullPath = fullPath;
                snapshot.ParentPath = Directory.GetParent(fullPath)?.FullName;

                var directories = Directory.EnumerateDirectories(fullPath).ToList();
                directories.Sort((a, b) =>
                    string.Compare(Path.GetFileName(a), Path.GetFileName(b), StringComparison.CurrentCultureIgnoreCase));

                foreach (string directory in directories)
                {
                    snapshot.Folders.Add(new FolderEntry
                    {
                        Name = Path.GetFileName(directory),
                        FullPath = directory,
                        IconKind = AyuIconKind.Folder
                    });
                }

                snapshot.Success = true;
            }
            catch (Exception ex)
            {
                snapshot.Error = ex.Message;
            }

            return snapshot;
        }

        private async Task NavigateToAsync(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            SetBusy(true, "正在读取文件夹…");
            FolderSnapshot snapshot;
            try
            {
                snapshot = await Task.Run(() => ReadFolder(path));
            }
            catch (Exception ex)
            {
                SetBusy(false);
                AyuMessageBox.Error($"读取文件夹失败：{ex.Message}", "无法打开目录");
                return;
            }

            if (!snapshot.Success)
            {
                SetBusy(false);
                AyuMessageBox.Error(snapshot.Error ?? "无法打开该目录。", "无法打开目录");
                return;
            }

            _currentPath = snapshot.FullPath;
            _parentPath = snapshot.ParentPath;
            PathText.Text = snapshot.FullPath;
            PathText.ToolTip = snapshot.FullPath;

            _folders.Clear();
            foreach (var folder in snapshot.Folders)
            {
                _folders.Add(folder);
            }

            FolderCountText.Text = _folders.Count == 0 ? string.Empty : $"{_folders.Count} 个";
            EmptyHint.Text = "此文件夹下没有子文件夹";
            EmptyHint.Visibility = _folders.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            SetBusy(false);
        }

        private void SetBusy(bool busy, string message = null)
        {
            _isBusy = busy;
            BusyOverlay.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            if (!string.IsNullOrEmpty(message))
            {
                BusyText.Text = message;
            }

            QuickList.IsEnabled = !busy;
            FolderList.IsEnabled = !busy;
            NewFolderButton.IsEnabled = !busy;
            ConfirmButton.IsEnabled = !busy;
            RefreshButton.IsEnabled = !busy;
            UpButton.IsEnabled = !busy && _parentPath != null;
        }

        private async void OnQuickMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (_isBusy)
            {
                return;
            }

            var container = ItemsControl.ContainerFromElement(QuickList, e.OriginalSource as DependencyObject);
            if (container is ListBoxItem item && item.DataContext is FolderEntry entry)
            {
                await NavigateToAsync(entry.FullPath);
            }
        }

        private async void OnFolderDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (_isBusy)
            {
                return;
            }

            if (FolderList.SelectedItem is FolderEntry entry)
            {
                await NavigateToAsync(entry.FullPath);
            }
        }

        private async void OnFolderKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && !_isBusy && FolderList.SelectedItem is FolderEntry entry)
            {
                e.Handled = true;
                await NavigateToAsync(entry.FullPath);
            }
        }

        private async void OnUpClick(object sender, RoutedEventArgs e)
        {
            if (_isBusy || _parentPath == null)
            {
                return;
            }

            await NavigateToAsync(_parentPath);
        }

        private async void OnRefreshClick(object sender, RoutedEventArgs e)
        {
            if (_isBusy || string.IsNullOrWhiteSpace(_currentPath))
            {
                return;
            }

            await NavigateToAsync(_currentPath);
        }

        private async void OnNewFolderClick(object sender, RoutedEventArgs e)
        {
            if (_isBusy || string.IsNullOrWhiteSpace(_currentPath))
            {
                return;
            }

            const string baseName = "新建文件夹";

            try
            {
                SetBusy(true, "正在新建文件夹…");
                string newPath = await Task.Run(() =>
                {
                    string candidate;
                    int index = 1;
                    do
                    {
                        string name = index == 1 ? baseName : $"{baseName} ({index})";
                        candidate = Path.Combine(_currentPath, name);
                        index++;
                    } while (Directory.Exists(candidate));

                    Directory.CreateDirectory(candidate);
                    return candidate;
                });

                await NavigateToAsync(_currentPath);

                var created = _folders.FirstOrDefault(f =>
                    string.Equals(f.FullPath, newPath, StringComparison.OrdinalIgnoreCase));
                if (created != null)
                {
                    FolderList.SelectedItem = created;
                    FolderList.ScrollIntoView(created);
                }
            }
            catch (Exception ex)
            {
                SetBusy(false);
                AyuMessageBox.Error($"无法创建文件夹：{ex.Message}", "新建文件夹");
            }
        }

        private async void OnConfirmClick(object sender, RoutedEventArgs e)
        {
            if (_isBusy)
            {
                return;
            }

            var selected = FolderList.SelectedItem as FolderEntry;
            string target = selected?.FullPath ?? _currentPath;
            if (string.IsNullOrWhiteSpace(target))
            {
                AyuMessageBox.Error("请选择一个有效的文件夹。", "无法选择");
                return;
            }

            bool exists;
            try
            {
                exists = await Task.Run(() => Directory.Exists(target));
            }
            catch
            {
                exists = false;
            }

            if (!exists)
            {
                AyuMessageBox.Error("请选择一个有效的文件夹。", "无法选择");
                return;
            }

            SelectedFolder = target;
            DialogResult = true;
        }
    }
}

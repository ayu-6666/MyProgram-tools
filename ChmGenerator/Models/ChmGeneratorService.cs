using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ChmGenerator.Models
{
    public class ChmGeneratorService
    {
        private sealed class HeadingNode
        {
            public HeadingAnchor Anchor { get; set; }
            public int DisplayLevel { get; set; }
            public List<HeadingNode> Children { get; } = new List<HeadingNode>();
        }

        private readonly string _hhcPath;
        private readonly Encoding _chmEncoding;

        public ChmGeneratorService(string hhcPath = null)
        {
#if NET6_0_OR_GREATER
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
#endif
            _hhcPath = string.IsNullOrWhiteSpace(hhcPath)
                ? @"C:\Program Files (x86)\HTML Help Workshop\hhc.exe"
                : hhcPath;

            try
            {
                _chmEncoding = Encoding.GetEncoding("GBK");
            }
            catch
            {
                _chmEncoding = Encoding.Default;
            }
        }

        public static bool IsCompilerAvailable(string hhcPath)
        {
            return !string.IsNullOrWhiteSpace(hhcPath) && File.Exists(hhcPath);
        }

        /// <summary>
        /// 读取源目录默认页面的第一个 H1，用于默认 CHM 文件名和文档标题。
        /// </summary>
        public static string GetPrimaryHeading(string sourceFolder)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(sourceFolder) || !Directory.Exists(sourceFolder))
                {
                    return string.Empty;
                }

                var files = Directory.GetFiles(sourceFolder, "*.html", SearchOption.AllDirectories)
                    .Concat(Directory.GetFiles(sourceFolder, "*.htm", SearchOption.AllDirectories))
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                string defaultFile = files.FirstOrDefault(f =>
                        string.Equals(Path.GetFileName(f), "index.html", StringComparison.OrdinalIgnoreCase))
                    ?? files.FirstOrDefault(f =>
                        string.Equals(Path.GetFileName(f), "index.htm", StringComparison.OrdinalIgnoreCase))
                    ?? files.FirstOrDefault();

                if (string.IsNullOrWhiteSpace(defaultFile))
                {
                    return string.Empty;
                }

                string html = File.ReadAllText(defaultFile, Encoding.UTF8);
                return HtmlHeadingExtractor.ExtractFirstH1Title(html);
            }
            catch
            {
                return string.Empty;
            }
        }

        public static string SanitizeFileName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return "帮助文档";
            }

            var invalidChars = Path.GetInvalidFileNameChars();
            var builder = new StringBuilder(name.Length);
            foreach (char c in name)
            {
                builder.Append(invalidChars.Contains(c) ? '_' : c);
            }

            string cleaned = builder.ToString().Trim().TrimEnd('.');
            while (cleaned.Contains("  "))
            {
                cleaned = cleaned.Replace("  ", " ");
            }

            if (cleaned.Length > 80)
            {
                cleaned = cleaned.Substring(0, 80).Trim().TrimEnd('.');
            }

            if (string.IsNullOrWhiteSpace(cleaned))
            {
                return "帮助文档";
            }

            string[] reservedNames =
            {
                "CON", "PRN", "AUX", "NUL",
                "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
                "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
            };
            if (reservedNames.Any(r => string.Equals(r, cleaned, StringComparison.OrdinalIgnoreCase)))
            {
                cleaned = "_" + cleaned;
            }

            return cleaned;
        }

        public Task<ChmBuildResult> BuildSingleAsync(
            ChmBuildTask task,
            Action<string> onLog = null,
            CancellationToken cancellationToken = default)
        {
            // 目录扫描、文件复制、HTML 处理都在后台线程执行，避免阻塞 UI。
            return Task.Run(() => BuildSingleCoreAsync(task, onLog, cancellationToken), cancellationToken);
        }

        private async Task<ChmBuildResult> BuildSingleCoreAsync(
            ChmBuildTask task,
            Action<string> onLog = null,
            CancellationToken cancellationToken = default)
        {
            var sw = Stopwatch.StartNew();
            var result = new ChmBuildResult
            {
                Title = task?.Title ?? "未命名",
                OutputChmPath = task?.OutputChmPath ?? string.Empty
            };

            if (!IsCompilerAvailable(_hhcPath))
            {
                sw.Stop();
                result.Elapsed = sw.Elapsed;
                result.Message = $"未找到 hhc.exe，请检查路径：{_hhcPath}";
                onLog?.Invoke($"[错误] {result.Message}");
                return result;
            }

            if (task == null || string.IsNullOrWhiteSpace(task.SourceFolder) || !Directory.Exists(task.SourceFolder))
            {
                sw.Stop();
                result.Elapsed = sw.Elapsed;
                result.Message = "源 HTML 目录不存在或为空。";
                onLog?.Invoke($"[错误] {result.Message}");
                return result;
            }

            if (string.IsNullOrWhiteSpace(task.OutputChmPath))
            {
                sw.Stop();
                result.Elapsed = sw.Elapsed;
                result.Message = "输出 CHM 文件路径不能为空。";
                onLog?.Invoke($"[错误] {result.Message}");
                return result;
            }

            try
            {
                string sourceDir = Path.GetFullPath(task.SourceFolder)
                    .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string outputChm = Path.GetFullPath(task.OutputChmPath);
                string outputDir = Path.GetDirectoryName(outputChm);
                if (!string.IsNullOrWhiteSpace(outputDir) && !Directory.Exists(outputDir))
                {
                    Directory.CreateDirectory(outputDir);
                }

                var rawHtmlFiles = Directory.GetFiles(sourceDir, "*.*", SearchOption.AllDirectories)
                    .Where(f => f.EndsWith(".html", StringComparison.OrdinalIgnoreCase) ||
                                f.EndsWith(".htm", StringComparison.OrdinalIgnoreCase))
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                if (rawHtmlFiles.Count == 0)
                {
                    sw.Stop();
                    result.Elapsed = sw.Elapsed;
                    result.Message = "源目录中未找到任何 .html 或 .htm 文件。";
                    onLog?.Invoke($"[错误] {result.Message}");
                    return result;
                }

                string workDir = Path.Combine(Path.GetTempPath(), "WpfChmBuild_" + Guid.NewGuid().ToString("N"));
                string stagedDir = Path.Combine(workDir, "staged");
                Directory.CreateDirectory(workDir);

                try
                {
                    CopyDirectory(sourceDir, stagedDir);

                    var stagedHtmlFiles = Directory.GetFiles(stagedDir, "*.*", SearchOption.AllDirectories)
                        .Where(f => f.EndsWith(".html", StringComparison.OrdinalIgnoreCase) ||
                                    f.EndsWith(".htm", StringComparison.OrdinalIgnoreCase))
                        .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                        .ToList();

                    var stagedAllFiles = Directory.GetFiles(stagedDir, "*.*", SearchOption.AllDirectories)
                        .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                        .ToList();

                    var fileAnchorsMap = new Dictionary<string, List<HeadingAnchor>>(StringComparer.OrdinalIgnoreCase);
                    foreach (var htmlFile in stagedHtmlFiles)
                    {
                        string htmlText = File.ReadAllText(htmlFile, Encoding.UTF8);
                        var anchors = HtmlHeadingExtractor.ExtractAndEnsureAnchors(
                            htmlText, out string updatedHtml, ensureIdInHtml: true);
                        File.WriteAllText(htmlFile, updatedHtml, Encoding.UTF8);
                        fileAnchorsMap[htmlFile] = anchors;
                    }

                    string hhpPath = Path.Combine(stagedDir, "project.hhp");
                    string hhcPathFile = Path.Combine(stagedDir, "toc.hhc");
                    string hhkPathFile = Path.Combine(stagedDir, "index.hhk");
                    string tempChmPath = Path.Combine(workDir, "output.chm");

                    string defaultTopicRel = ResolveDefaultTopic(task.DefaultTopic, stagedHtmlFiles, stagedDir);

                    WriteHhcFile(hhcPathFile, stagedHtmlFiles, stagedDir, fileAnchorsMap);
                    WriteHhkFile(hhkPathFile, stagedHtmlFiles, stagedDir);
                    WriteHhpFile(hhpPath, tempChmPath, hhcPathFile, hhkPathFile, defaultTopicRel, task.Title, stagedAllFiles, stagedDir);

                    onLog?.Invoke($"开始编译 [{task.Title}]（共 {stagedHtmlFiles.Count} 个 HTML 页面）...");

                    string compilerOutput = await RunHhcProcessAsync(_hhcPath, hhpPath, onLog, cancellationToken);

                    if (File.Exists(tempChmPath) && new FileInfo(tempChmPath).Length > 0)
                    {
                        File.Copy(tempChmPath, outputChm, overwrite: true);
                        sw.Stop();
                        result.Success = true;
                        result.Elapsed = sw.Elapsed;
                        result.Message = $"生成成功（耗时 {sw.Elapsed.TotalSeconds:F2}s）";
                        onLog?.Invoke($"[成功] {task.Title} -> {outputChm}");
                    }
                    else
                    {
                        sw.Stop();
                        result.Success = false;
                        result.Elapsed = sw.Elapsed;
                        result.Message = "编译器未生成有效 CHM 文件。";
                        onLog?.Invoke($"[失败] {task.Title}：{result.Message}");
                        if (!string.IsNullOrWhiteSpace(compilerOutput))
                        {
                            onLog?.Invoke(compilerOutput);
                        }
                    }
                }
                finally
                {
                    TryDeleteDirectory(workDir);
                }
            }
            catch (OperationCanceledException)
            {
                sw.Stop();
                result.Success = false;
                result.Elapsed = sw.Elapsed;
                result.Message = "任务已取消。";
                onLog?.Invoke($"[取消] {task.Title}");
            }
            catch (Exception ex)
            {
                sw.Stop();
                result.Success = false;
                result.Elapsed = sw.Elapsed;
                result.Message = ex.Message;
                onLog?.Invoke($"[异常] {task.Title}：{ex.Message}");
            }

            return result;
        }

        public async Task<List<ChmBuildResult>> BuildBatchAsync(
            IEnumerable<ChmBuildTask> tasks,
            IProgress<(int Completed, int Total, ChmBuildResult Current)> progress = null,
            Action<string> onLog = null,
            CancellationToken cancellationToken = default)
        {
            var taskList = tasks?.ToList() ?? new List<ChmBuildTask>();
            var results = new List<ChmBuildResult>(taskList.Count);
            int total = taskList.Count;

            for (int i = 0; i < total; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var res = await BuildSingleAsync(taskList[i], onLog, cancellationToken);
                results.Add(res);
                progress?.Report((i + 1, total, res));
            }

            return results;
        }

        private string ResolveDefaultTopic(string configuredTopic, List<string> htmlFiles, string sourceDir)
        {
            if (!string.IsNullOrWhiteSpace(configuredTopic))
            {
                string candidate = Path.IsPathRooted(configuredTopic)
                    ? configuredTopic
                    : Path.Combine(sourceDir, configuredTopic);
                if (File.Exists(candidate))
                {
                    return MakeRelativePath(sourceDir, candidate).Replace('\\', '/');
                }
            }

            var indexMatch = htmlFiles.FirstOrDefault(f =>
                Path.GetFileName(f).Equals("index.html", StringComparison.OrdinalIgnoreCase) ||
                Path.GetFileName(f).Equals("index.htm", StringComparison.OrdinalIgnoreCase));

            return MakeRelativePath(sourceDir, indexMatch ?? htmlFiles[0]).Replace('\\', '/');
        }

        private void WriteHhpFile(
            string hhpPath,
            string chmOutputPath,
            string hhcPath,
            string hhkPath,
            string defaultTopic,
            string title,
            IEnumerable<string> files,
            string sourceDir)
        {
            var sb = new StringBuilder();
            sb.AppendLine("[OPTIONS]");
            sb.AppendLine("Compatibility=1.1 or later");
            sb.AppendLine($"Compiled file={chmOutputPath}");
            sb.AppendLine($"Contents file={hhcPath}");
            sb.AppendLine($"Index file={hhkPath}");
            sb.AppendLine($"Default topic={defaultTopic}");
            sb.AppendLine($"Title={title}");
            sb.AppendLine("Display compile progress=No");
            sb.AppendLine("Language=0x804 中文 (简体，中国)");
            sb.AppendLine();
            sb.AppendLine("[FILES]");
            foreach (var file in files)
            {
                // 必须写入相对路径。绝对路径会让 hhc 把页面放进 CHM 的 staged\ 子目录，
                // 导致目录链接 index.html 找不到正文，出现只有侧边栏、内容区空白的问题。
                sb.AppendLine(MakeRelativePath(sourceDir, file).Replace('\\', '/'));
            }

            File.WriteAllText(hhpPath, sb.ToString(), _chmEncoding);
        }

        private void WriteHhkFile(string hhkPath, List<string> htmlFiles, string sourceDir)
        {
            var sb = new StringBuilder();
            sb.AppendLine("<!DOCTYPE HTML PUBLIC \"-//IETF//DTD HTML//EN\">");
            sb.AppendLine("<HTML><HEAD></HEAD><BODY><UL>");

            foreach (var file in htmlFiles)
            {
                string relPath = MakeRelativePath(sourceDir, file).Replace('\\', '/');
                string keyword = Path.GetFileNameWithoutExtension(file);
                sb.AppendLine("  <LI><OBJECT type=\"text/sitemap\">");
                sb.AppendLine($"    <param name=\"Name\" value=\"{EscapeHtmlAttr(keyword)}\">");
                sb.AppendLine($"    <param name=\"Local\" value=\"{EscapeHtmlAttr(relPath)}\">");
                sb.AppendLine("  </OBJECT>");
            }

            sb.AppendLine("</UL></BODY></HTML>");
            File.WriteAllText(hhkPath, sb.ToString(), _chmEncoding);
        }

        private void WriteHhcFile(
            string hhcPath,
            IEnumerable<string> htmlFiles,
            string sourceDir,
            IDictionary<string, List<HeadingAnchor>> fileAnchorsMap)
        {
            string fullBaseDir = Path.GetFullPath(sourceDir)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            var pages = (htmlFiles ?? Enumerable.Empty<string>())
                .Select(file =>
                {
                    string fullFile = Path.GetFullPath(file);
                    return new
                    {
                        FullPath = fullFile,
                        RelativePath = MakeRelativePath(fullBaseDir, fullFile).Replace('\\', '/')
                    };
                })
                .OrderBy(p => p.RelativePath, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var sb = new StringBuilder();
            sb.AppendLine("<!DOCTYPE HTML PUBLIC \"-//IETF//DTD HTML//EN\">");
            sb.AppendLine("<HTML><HEAD><meta name=\"GENERATOR\" content=\"WpfChmGenerator\"></HEAD><BODY>");
            sb.AppendLine("<OBJECT type=\"text/site properties\"><param name=\"Window Styles\" value=\"0x800025\"></OBJECT>");
            sb.AppendLine("<UL>");

            foreach (var page in pages)
            {
                fileAnchorsMap.TryGetValue(page.FullPath, out List<HeadingAnchor> anchors);
                anchors = anchors ?? new List<HeadingAnchor>();

                var pageTitleAnchor = anchors.FirstOrDefault(a => a.Level == 1);
                string pageTitle = !string.IsNullOrWhiteSpace(pageTitleAnchor?.Title)
                    ? pageTitleAnchor.Title
                    : Path.GetFileNameWithoutExtension(page.RelativePath);
                string pageUrl = string.IsNullOrWhiteSpace(pageTitleAnchor?.AnchorId)
                    ? page.RelativePath
                    : $"{page.RelativePath}#{pageTitleAnchor.AnchorId}";

                var headingRoots = BuildHeadingTree(anchors, pageTitleAnchor);

                sb.AppendLine("  <LI><OBJECT type=\"text/sitemap\">");
                sb.AppendLine($"    <param name=\"Name\" value=\"{EscapeHtmlAttr(pageTitle)}\">");
                sb.AppendLine($"    <param name=\"Local\" value=\"{EscapeHtmlAttr(pageUrl)}\">");
                sb.AppendLine("  </OBJECT>");

                if (headingRoots.Count > 0)
                {
                    sb.AppendLine("    <UL>");
                    WriteHeadingNodes(sb, page.RelativePath, headingRoots, 6);
                    sb.AppendLine("    </UL>");
                }

                sb.AppendLine("  </LI>");
            }

            sb.AppendLine("</UL></BODY></HTML>");
            File.WriteAllText(hhcPath, sb.ToString(), _chmEncoding);
        }

        /// <summary>
        /// 构建页面内的标题树。页面本身作为第 1 级，H2 为第 2 级，H3 及更深标题统一归入第 3 级。
        /// 页面首个 H1 用作页面标题，不再额外生成重复的目录节点。
        /// </summary>
        private static List<HeadingNode> BuildHeadingTree(
            List<HeadingAnchor> anchors,
            HeadingAnchor pageTitleAnchor)
        {
            var roots = new List<HeadingNode>();
            var stack = new Stack<HeadingNode>();

            foreach (var anchor in anchors)
            {
                if (ReferenceEquals(anchor, pageTitleAnchor))
                {
                    continue;
                }

                // 其余 H1 视为页面内的大章节，与 H2 同级；H3~H6 全部压到第 3 级。
                int displayLevel = anchor.Level <= 2 ? 2 : 3;
                var node = new HeadingNode
                {
                    Anchor = anchor,
                    DisplayLevel = displayLevel
                };

                while (stack.Count > 0 && stack.Peek().DisplayLevel >= displayLevel)
                {
                    stack.Pop();
                }

                if (stack.Count == 0)
                {
                    roots.Add(node);
                }
                else
                {
                    stack.Peek().Children.Add(node);
                }
                stack.Push(node);
            }

            return roots;
        }

        private static void WriteHeadingNodes(
            StringBuilder sb,
            string relFilePath,
            List<HeadingNode> nodes,
            int indentSpaces)
        {
            string pad = new string(' ', indentSpaces);
            foreach (var node in nodes)
            {
                string targetUrl = string.IsNullOrWhiteSpace(node.Anchor.AnchorId)
                    ? relFilePath
                    : $"{relFilePath}#{node.Anchor.AnchorId}";

                sb.AppendLine($"{pad}<LI><OBJECT type=\"text/sitemap\">");
                sb.AppendLine($"{pad}  <param name=\"Name\" value=\"{EscapeHtmlAttr(node.Anchor.Title)}\">");
                sb.AppendLine($"{pad}  <param name=\"Local\" value=\"{EscapeHtmlAttr(targetUrl)}\">");
                sb.AppendLine($"{pad}</OBJECT>");

                if (node.Children.Count > 0)
                {
                    sb.AppendLine($"{pad}  <UL>");
                    WriteHeadingNodes(sb, relFilePath, node.Children, indentSpaces + 4);
                    sb.AppendLine($"{pad}  </UL>");
                }

                sb.AppendLine($"{pad}</LI>");
            }
        }

        private static async Task<string> RunHhcProcessAsync(
            string hhcExe,
            string hhpFile,
            Action<string> onLog,
            CancellationToken cancellationToken)
        {
            var outputBuilder = new StringBuilder();

            var psi = new ProcessStartInfo
            {
                FileName = hhcExe,
                Arguments = $"\"{hhpFile}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            using (var process = new Process { StartInfo = psi, EnableRaisingEvents = true })
            {
                process.OutputDataReceived += (_, e) =>
                {
                    if (!string.IsNullOrWhiteSpace(e.Data))
                    {
                        outputBuilder.AppendLine(e.Data);
                        onLog?.Invoke(e.Data);
                    }
                };
                process.ErrorDataReceived += (_, e) =>
                {
                    if (!string.IsNullOrWhiteSpace(e.Data))
                    {
                        outputBuilder.AppendLine(e.Data);
                        onLog?.Invoke(e.Data);
                    }
                };

                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();

#if NET6_0_OR_GREATER
                await process.WaitForExitAsync(cancellationToken);
#else
                while (!process.HasExited)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await Task.Delay(100, cancellationToken);
                }
#endif
            }

            return outputBuilder.ToString();
        }

        private static string MakeRelativePath(string baseDir, string targetPath)
        {
            string normBase = baseDir.EndsWith(Path.DirectorySeparatorChar.ToString())
                ? baseDir
                : baseDir + Path.DirectorySeparatorChar;
            Uri baseUri = new Uri(normBase);
            Uri targetUri = new Uri(targetPath);
            return Uri.UnescapeDataString(baseUri.MakeRelativeUri(targetUri).ToString());
        }

        private static string EscapeHtmlAttr(string value)
        {
            return (value ?? string.Empty)
                .Replace("&", "&amp;")
                .Replace("\"", "&quot;")
                .Replace("<", "&lt;")
                .Replace(">", "&gt;");
        }

        private static void CopyDirectory(string sourceDir, string destDir)
        {
            Directory.CreateDirectory(destDir);
            foreach (var dir in Directory.GetDirectories(sourceDir, "*", SearchOption.AllDirectories))
            {
                string rel = dir.Substring(sourceDir.Length)
                    .TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                Directory.CreateDirectory(Path.Combine(destDir, rel));
            }
            foreach (var file in Directory.GetFiles(sourceDir, "*.*", SearchOption.AllDirectories))
            {
                string rel = file.Substring(sourceDir.Length)
                    .TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                File.Copy(file, Path.Combine(destDir, rel), overwrite: true);
            }
        }

        private static void TryDeleteDirectory(string path)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, recursive: true);
                }
            }
            catch
            {
                // 忽略临时目录清理异常
            }
        }
    }
}

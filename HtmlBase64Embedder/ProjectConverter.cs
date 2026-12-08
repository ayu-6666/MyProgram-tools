using HtmlAgilityPack;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace HtmlBase64Embedder
{
    public sealed class ConversionResult
    {
        public int HtmlFiles { get; set; }
        public int CssFiles { get; set; }
        public int JsFiles { get; set; }
        public int JsonFiles { get; set; }
        public int SvgFiles { get; set; }
        public int EmbeddedImages { get; set; }
        public int EmbeddedFonts { get; set; }
        public int EmbeddedOther { get; set; }
        public int TrackedFiles { get; set; }
        public int SkippedRemote { get; set; }
        public int Unresolved { get; set; }
        public int Unreferenced { get; set; }
        public int Failures { get; set; }
        public List<string> OutputHtmlFiles { get; } = new List<string>();
        public string EntryHtml { get; set; }

        public int EmbeddedReferences
        {
            get { return EmbeddedImages + EmbeddedFonts + EmbeddedOther; }
        }
    }

    public sealed class ProjectConverter
    {
        private static readonly HashSet<string> ImageExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".svg", ".ico", ".avif"
        };

        private static readonly HashSet<string> FontExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".woff", ".woff2", ".ttf", ".otf", ".eot"
        };

        private static readonly HashSet<string> ScriptExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".js", ".mjs"
        };

        private static readonly Regex CssUrl = new Regex(
            @"url\(\s*(?:(['""])(?<url>.*?)\1|(?<url>[^)]*?))\s*\)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.Singleline);

        private static readonly Regex CssImport = new Regex(
            @"@import\s+(?:url\(\s*)?(['""]?)(?<url>[^'""\);]+)\1",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex CssImportRule = new Regex(
            @"@import\s+(?:url\(\s*(?:""(?<urlDouble>[^""]*)""|'(?<urlSingle>[^']*)'|(?<urlBare>[^)\s]+))\s*\)|""(?<urlDouble>[^""]*)""|'(?<urlSingle>[^']*)')\s*(?<media>[^;]*);",
            RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.Singleline);

        private static readonly Regex QuotedLiteral = new Regex(
            @"'(?:\\.|[^'\\])*'|""(?:\\.|[^""\\])*""|`(?:\\.|[^`\\])*`",
            RegexOptions.Compiled);

        private static readonly Regex SrcsetDescriptor = new Regex(
            @"\d+(?:\.\d+)?[wx]\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex SvgRefAttribute = new Regex(
            @"(?<name>(?:xlink:)?href|src|style)\s*=\s*(?<q>['""])(?<value>.*?)\k<q>",
            RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.Singleline);

        private readonly Dictionary<string, string> _dataUriCache =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private readonly Dictionary<string, AssetUse> _assets =
            new Dictionary<string, AssetUse>(StringComparer.OrdinalIgnoreCase);

        private readonly HashSet<string> _remoteUrls =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private readonly HashSet<string> _unresolvedUrls =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private string _sourceRoot;
        private ConversionResult _result;
        private IProgress<string> _log;

        public ConversionResult Convert(string sourceRoot, string outputRoot, bool deleteEmbeddedFiles, IProgress<string> log)
        {
            _sourceRoot = Path.GetFullPath(sourceRoot);
            outputRoot = Path.GetFullPath(outputRoot);
            _result = new ConversionResult();
            _log = log ?? new NullProgress();
            _dataUriCache.Clear();
            _assets.Clear();
            _remoteUrls.Clear();
            _unresolvedUrls.Clear();

            Directory.CreateDirectory(outputRoot);
            var allFiles = Directory.GetFiles(_sourceRoot, "*", SearchOption.AllDirectories)
                .Where(f => !IsInside(f, outputRoot))
                .ToArray();

            foreach (var file in allFiles)
            {
                var relative = MakeRelative(_sourceRoot, file);
                var target = Path.Combine(outputRoot, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Copy(file, target, true);
            }

            foreach (var file in allFiles.Where(IsHtml))
            {
                var target = Path.Combine(outputRoot, MakeRelative(_sourceRoot, file));
                try
                {
                    if (RewriteHtmlFile(file, target))
                    {
                        _result.HtmlFiles++;
                        _result.OutputHtmlFiles.Add(target);
                        Log("HTML 已处理: " + MakeRelative(_sourceRoot, file));
                    }
                }
                catch (Exception ex)
                {
                    _result.Failures++;
                    Log("HTML 失败: " + file + " | " + ex.Message);
                }
            }

            foreach (var file in allFiles.Where(f => ImageExtensions.Contains(Path.GetExtension(f)) &&
                                                     String.Equals(Path.GetExtension(f), ".svg", StringComparison.OrdinalIgnoreCase)))
            {
                var target = Path.Combine(outputRoot, MakeRelative(_sourceRoot, file));
                try
                {
                    if (RewriteSvgFile(file, target))
                    {
                        _result.SvgFiles++;
                        Log("SVG 已处理: " + MakeRelative(_sourceRoot, file));
                    }
                }
                catch (Exception ex)
                {
                    _result.Failures++;
                    Log("SVG 失败: " + file + " | " + ex.Message);
                }
            }

            foreach (var file in allFiles.Where(f => String.Equals(Path.GetExtension(f), ".css", StringComparison.OrdinalIgnoreCase)))
            {
                var target = Path.Combine(outputRoot, MakeRelative(_sourceRoot, file));
                try
                {
                    var css = RewriteCss(ReadText(file), Path.GetDirectoryName(file));
                    File.WriteAllText(target, css, new UTF8Encoding(false));
                    _result.CssFiles++;
                    Log("CSS 已处理: " + MakeRelative(_sourceRoot, file));
                }
                catch (Exception ex)
                {
                    _result.Failures++;
                    Log("CSS 失败: " + file + " | " + ex.Message);
                }
            }

            foreach (var file in allFiles.Where(f => ScriptExtensions.Contains(Path.GetExtension(f))))
            {
                var target = Path.Combine(outputRoot, MakeRelative(_sourceRoot, file));
                try
                {
                    var js = RewriteJs(ReadText(file), Path.GetDirectoryName(file));
                    File.WriteAllText(target, js, new UTF8Encoding(false));
                    _result.JsFiles++;
                    Log("JS 已处理: " + MakeRelative(_sourceRoot, file));
                }
                catch (Exception ex)
                {
                    _result.Failures++;
                    Log("JS 失败: " + file + " | " + ex.Message);
                }
            }

            foreach (var file in allFiles.Where(IsJsonLike))
            {
                var target = Path.Combine(outputRoot, MakeRelative(_sourceRoot, file));
                try
                {
                    var json = RewriteJs(ReadText(file), Path.GetDirectoryName(file));
                    File.WriteAllText(target, json, new UTF8Encoding(false));
                    _result.JsonFiles++;
                    Log("清单/JSON 已处理: " + MakeRelative(_sourceRoot, file));
                }
                catch (Exception ex)
                {
                    _result.Failures++;
                    Log("JSON 失败: " + file + " | " + ex.Message);
                }
            }

            var unreferenced = new List<string>();
            foreach (var file in allFiles)
            {
                var kind = Classify(Path.GetExtension(file));
                if (kind != AssetKind.Image && kind != AssetKind.Font && kind != AssetKind.Cursor)
                    continue;
                AssetUse use;
                if (_assets.TryGetValue(file, out use))
                    continue;
                unreferenced.Add(file);
            }

            _result.Unreferenced = unreferenced.Count;
            foreach (var file in unreferenced.Take(80))
                Log("未被引用: " + MakeRelative(_sourceRoot, file));
            if (unreferenced.Count > 80)
                Log("其余 " + (unreferenced.Count - 80) + " 个未引用文件已省略。");

            if (deleteEmbeddedFiles)
            {
                var removed = 0;
                foreach (var pair in _assets)
                {
                    if (!pair.Value.Embedded || pair.Value.Kept)
                        continue;
                    var dest = Path.Combine(outputRoot, MakeRelative(_sourceRoot, pair.Key));
                    if (!File.Exists(dest))
                        continue;
                    File.Delete(dest);
                    removed++;
                    Log("已删除输出副本: " + MakeRelative(_sourceRoot, pair.Key));
                }
                Log("已删除 " + removed + " 个已嵌入且没有保留文件引用的资源。");
            }

            _result.EntryHtml = _result.OutputHtmlFiles
                .OrderBy(EntryRank)
                .ThenBy(p => p, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();

            Log(string.Format(
                "依赖分析：嵌入图片 {0}，嵌入字体 {1}，嵌入其他 {2}，跟踪文件引用 {3}，远程跳过 {4}，未解析 {5}，未被引用 {6}。",
                _result.EmbeddedImages, _result.EmbeddedFonts, _result.EmbeddedOther,
                _result.TrackedFiles, _result.SkippedRemote, _result.Unresolved, _result.Unreferenced));
            Log("转换结束。");
            return _result;
        }

        private bool RewriteHtmlFile(string sourceFile, string targetFile)
        {
            var baseDir = Path.GetDirectoryName(sourceFile);
            var doc = new HtmlDocument();
            doc.OptionFixNestedTags = true;
            doc.OptionAutoCloseOnEnd = true;
            doc.OptionWriteEmptyNodes = true;
            doc.LoadHtml(ReadText(sourceFile));
            var nodes = doc.DocumentNode.Descendants()
                .Where(n => n.NodeType == HtmlNodeType.Element)
                .ToList();
            foreach (var node in nodes)
                RewriteElement(node, baseDir);
            EnsureCompatibilityMeta(doc);
            doc.Save(targetFile, Encoding.UTF8);
            return true;
        }

        private static void EnsureCompatibilityMeta(HtmlDocument doc)
        {
            var head = doc.DocumentNode.SelectSingleNode("//head");
            if (head == null)
            {
                head = doc.CreateElement("head");
                var html = doc.DocumentNode.SelectSingleNode("//html");
                if (html != null)
                    html.PrependChild(head);
                else
                    doc.DocumentNode.PrependChild(head);
            }

            var existing = head.SelectNodes(".//meta");
            if (existing != null)
            {
                foreach (var meta in existing)
                {
                    if (String.Equals(meta.GetAttributeValue("http-equiv", ""), "X-UA-Compatible", StringComparison.OrdinalIgnoreCase))
                        return;
                }
            }

            var node = doc.CreateElement("meta");
            node.SetAttributeValue("http-equiv", "X-UA-Compatible");
            node.SetAttributeValue("content", "IE=edge");
            head.PrependChild(node);
            head.PrependChild(doc.CreateTextNode(Environment.NewLine + "  "));
        }

        private bool RewriteSvgFile(string sourceFile, string targetFile)
        {
            var original = ReadText(sourceFile);
            var updated = RewriteSvgText(original, Path.GetDirectoryName(sourceFile));
            if (String.Equals(original, updated, StringComparison.Ordinal))
                return false;
            File.WriteAllText(targetFile, updated, new UTF8Encoding(false));
            return true;
        }

        private string RewriteSvgText(string svg, string baseDir)
        {
            svg = Regex.Replace(svg, @"<style\b[^>]*>(?<body>.*?)</style>", m =>
            {
                var body = RewriteCss(m.Groups["body"].Value, baseDir);
                var local = m.Groups["body"].Index - m.Index;
                return m.Value.Substring(0, local) + body + m.Value.Substring(local + m.Groups["body"].Length);
            }, RegexOptions.IgnoreCase | RegexOptions.Singleline);

            return SvgRefAttribute.Replace(svg, match =>
            {
                var name = match.Groups["name"].Value;
                var quote = match.Groups["q"].Value;
                var value = match.Groups["value"].Value;
                if (name.Equals("style", StringComparison.OrdinalIgnoreCase))
                {
                    var css = RewriteCss(value, baseDir);
                    return name + "=" + quote + css + quote;
                }
                if (HasFragment(value))
                {
                    NoteReference(value, baseDir, false);
                    return match.Value;
                }
                var data = ToDataUri(value, baseDir, true);
                if (data == null)
                    return match.Value;
                return name + "=" + quote + data + quote;
            });
        }

        private void RewriteElement(HtmlNode node, string baseDir)
        {
            var tag = node.Name.ToLowerInvariant();
            if (tag == "link" && IsStyleSheetLink(node))
            {
                if (InlineStyleSheetLink(node, baseDir))
                    return;
            }
            else if (tag == "script" && node.Attributes["src"] != null)
            {
                if (InlineScriptElement(node, baseDir))
                    return;
            }

            foreach (var attr in node.Attributes.ToList())
            {
                var name = attr.Name.ToLowerInvariant();
                if (name == "style")
                {
                    attr.Value = RewriteCss(attr.Value, baseDir);
                    continue;
                }
                if (name.StartsWith("on") && name.Length > 2)
                {
                    attr.Value = RewriteJs(attr.Value, baseDir);
                    continue;
                }

                var srcset = name == "srcset" || name == "data-srcset";
                var srcLike = name == "src" || name == "data-src" || name == "data-original" || name == "data-lazy" || name == "poster";
                var href = name == "href" || name.EndsWith(":href");
                if (!srcset && !srcLike && !href)
                    continue;

                if (srcset)
                {
                    bool changed;
                    attr.Value = RewriteSrcset(attr.Value, baseDir, out changed);
                    continue;
                }

                if (href && !ShouldEmbedHref(node, attr.Value))
                {
                    NoteReference(attr.Value, baseDir, false);
                    continue;
                }

                if (srcLike && IsMediaTag(tag) && name != "poster" && !HasEmbeddableExtension(attr.Value))
                {
                    NoteReference(attr.Value, baseDir, false);
                    continue;
                }

                var embedded = ToDataUri(attr.Value, baseDir, true);
                if (embedded != null)
                    attr.Value = embedded;
            }

            if (tag == "style")
                SetElementText(node, RewriteCss(node.InnerText, baseDir));
            else if (tag == "script" && node.Attributes["src"] == null)
                SetElementText(node, RewriteJs(node.InnerText, baseDir));
        }

        private static bool IsStyleSheetLink(HtmlNode node)
        {
            var rel = node.GetAttributeValue("rel", "");
            return rel.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Any(token => token.Equals("stylesheet", StringComparison.OrdinalIgnoreCase));
        }

        private bool InlineStyleSheetLink(HtmlNode link, string baseDir)
        {
            var href = link.GetAttributeValue("href", "");
            string fullPath;
            AssetKind kind;
            if (!TryResolve(href, baseDir, out fullPath, out kind) || kind != AssetKind.Stylesheet)
                return false;

            try
            {
                var css = BuildInlinedCss(fullPath, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
                var doc = link.OwnerDocument;
                var style = doc.CreateElement("style");
                var media = link.GetAttributeValue("media", "");
                if (!String.IsNullOrWhiteSpace(media))
                    style.SetAttributeValue("media", media);
                style.AppendChild(doc.CreateTextNode(css));
                link.ParentNode.ReplaceChild(style, link);
                Log("内联样式表: " + MakeRelative(_sourceRoot, fullPath));
                return true;
            }
            catch (Exception ex)
            {
                Log("内联样式表失败: " + MakeRelative(_sourceRoot, fullPath) + " | " + ex.Message);
                return false;
            }
        }

        private bool InlineScriptElement(HtmlNode script, string baseDir)
        {
            var src = script.GetAttributeValue("src", "");
            string fullPath;
            AssetKind kind;
            if (!TryResolve(src, baseDir, out fullPath, out kind) || kind != AssetKind.Script)
                return false;

            try
            {
                var js = RewriteJs(ReadText(fullPath), Path.GetDirectoryName(fullPath));
                js = Regex.Replace(js, "</script", "<\\/script", RegexOptions.IgnoreCase);
                script.Attributes.Remove("src");
                script.Attributes.Remove("integrity");
                script.Attributes.Remove("crossorigin");
                SetElementText(script, js);
                Log("内联脚本: " + MakeRelative(_sourceRoot, fullPath));
                return true;
            }
            catch (Exception ex)
            {
                Log("内联脚本失败: " + MakeRelative(_sourceRoot, fullPath) + " | " + ex.Message);
                return false;
            }
        }

        private string BuildInlinedCss(string fullPath, HashSet<string> stack)
        {
            var normalized = Path.GetFullPath(fullPath);
            if (!stack.Add(normalized))
                return "";
            try
            {
                var baseDir = Path.GetDirectoryName(normalized);
                var css = InlineCssImports(ReadText(normalized), baseDir, stack);
                return RewriteCss(css, baseDir);
            }
            finally
            {
                stack.Remove(normalized);
            }
        }

        private string InlineCssImports(string css, string baseDir, HashSet<string> stack)
        {
            if (String.IsNullOrEmpty(css))
                return css;
            return CssImportRule.Replace(css, match =>
            {
                var url = match.Groups["urlDouble"].Success
                    ? match.Groups["urlDouble"].Value
                    : match.Groups["urlSingle"].Success
                        ? match.Groups["urlSingle"].Value
                        : match.Groups["urlBare"].Value;
                var media = match.Groups["media"].Value.Trim();
                string fullPath;
                AssetKind kind;
                if (!TryResolve(url, baseDir, out fullPath, out kind) || kind != AssetKind.Stylesheet)
                    return match.Value;

                try
                {
                    var imported = BuildInlinedCss(fullPath, stack);
                    Log("内联 @import: " + MakeRelative(_sourceRoot, fullPath));
                    if (media.Length > 0 && !media.Equals("all", StringComparison.OrdinalIgnoreCase))
                        return "@media " + media + " {" + Environment.NewLine + imported + Environment.NewLine + "}";
                    return imported;
                }
                catch (Exception ex)
                {
                    Log("内联 @import 失败: " + MakeRelative(_sourceRoot, fullPath) + " | " + ex.Message);
                    return match.Value;
                }
            });
        }

        private static bool ShouldEmbedHref(HtmlNode node, string value)
        {
            var tag = node.Name.ToLowerInvariant();
            if (tag == "image" || tag == "use" || tag == "feimage" || tag == "cursor")
                return true;
            if (tag != "link")
                return false;
            var rel = node.GetAttributeValue("rel", "");
            var asValue = node.GetAttributeValue("as", "");
            if (rel.IndexOf("icon", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            if (asValue.Equals("image", StringComparison.OrdinalIgnoreCase) ||
                asValue.Equals("font", StringComparison.OrdinalIgnoreCase))
                return true;
            return HasEmbeddableExtension(value) &&
                   rel.IndexOf("stylesheet", StringComparison.OrdinalIgnoreCase) < 0 &&
                   rel.IndexOf("preload", StringComparison.OrdinalIgnoreCase) < 0 &&
                   rel.IndexOf("modulepreload", StringComparison.OrdinalIgnoreCase) < 0;
        }

        private static bool IsMediaTag(string tag)
        {
            return tag == "video" || tag == "audio" || tag == "source" || tag == "track";
        }

        private static void SetElementText(HtmlNode node, string text)
        {
            node.RemoveAllChildren();
            node.AppendChild(node.OwnerDocument.CreateTextNode(text ?? ""));
        }

        private string RewriteCss(string css, string baseDir)
        {
            if (String.IsNullOrEmpty(css))
                return css ?? "";
            foreach (Match import in CssImport.Matches(css))
                NoteReference(import.Groups["url"].Value, baseDir, false);
            css = CssUrl.Replace(css, m => RewriteCssUrlMatch(m, baseDir));
            css = RewriteImageSets(css, baseDir);
            return css;
        }

        private string RewriteCssUrlMatch(Match match, string baseDir)
        {
            var raw = match.Groups["url"].Value.Trim();
            var data = ToDataUri(UnescapeCss(raw), baseDir, true);
            if (data == null)
                return match.Value;
            var quote = match.Groups[1].Success ? match.Groups[1].Value : "\"";
            return "url(" + quote + data + quote + ")";
        }

        private string RewriteImageSets(string css, string baseDir)
        {
            var sb = new StringBuilder();
            var index = 0;
            while (index < css.Length)
            {
                string functionName;
                var found = NextImageSet(css, index, out functionName);
                if (found < 0)
                {
                    sb.Append(css, index, css.Length - index);
                    break;
                }
                var paren = css.IndexOf('(', found);
                if (paren < 0)
                {
                    sb.Append(css, index, css.Length - index);
                    break;
                }
                var end = FindMatchingParen(css, paren);
                if (end < 0)
                {
                    sb.Append(css, index, css.Length - index);
                    break;
                }
                sb.Append(css, index, found - index);
                sb.Append(css, found, paren - found);
                sb.Append('(');
                sb.Append(RewriteImageSetBody(css.Substring(paren + 1, end - paren - 1), baseDir));
                sb.Append(')');
                index = end + 1;
            }
            return sb.ToString();
        }

        private string RewriteImageSetBody(string body, string baseDir)
        {
            var parts = SplitTopLevel(body, ',');
            var rewritten = new string[parts.Count];
            for (var i = 0; i < parts.Count; i++)
                rewritten[i] = RewriteImageSetPart(parts[i], baseDir);
            return string.Join(",", rewritten);
        }

        private string RewriteImageSetPart(string part, string baseDir)
        {
            var urlMatch = CssUrl.Match(part);
            if (urlMatch.Success)
                return CssUrl.Replace(part, m => RewriteCssUrlMatch(m, baseDir));

            var quoted = Regex.Match(part, @"^(?<lead>\s*)(?<q>['""])(?<url>.*?)(?<end>\k<q>)(?<rest>.*)$", RegexOptions.Singleline);
            if (quoted.Success)
            {
                var data = ToDataUri(UnescapeCss(quoted.Groups["url"].Value), baseDir, true);
                if (data == null)
                    return part;
                return quoted.Groups["lead"].Value + quoted.Groups["q"].Value + data + quoted.Groups["q"].Value + quoted.Groups["rest"].Value;
            }

            var bare = Regex.Match(part, @"^(?<lead>\s*)(?<url>[^\s]+)(?<rest>\s.*)?$", RegexOptions.Singleline);
            if (!bare.Success)
                return part;
            var bareData = ToDataUri(UnescapeCss(bare.Groups["url"].Value), baseDir, true);
            if (bareData == null)
                return part;
            return bare.Groups["lead"].Value + "\"" + bareData + "\"" + bare.Groups["rest"].Value;
        }

        private string RewriteJs(string script, string baseDir)
        {
            if (String.IsNullOrEmpty(script))
                return script ?? "";
            return QuotedLiteral.Replace(script, match =>
            {
                var token = match.Value;
                if (token.Length < 2)
                    return token;
                var quote = token[0];
                var body = token.Substring(1, token.Length - 2);
                if (body.IndexOf('\n') >= 0 || body.IndexOf('\r') >= 0 || body.Length > 4096)
                    return token;
                if (quote == '`' && body.IndexOf("${", StringComparison.Ordinal) >= 0)
                    return token;
                var decoded = UnescapeJs(body);
                if (decoded.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                    return token;

                var replaced = TryRewriteScriptLiteral(decoded, baseDir);
                if (replaced == null)
                    return token;
                return quote.ToString() + replaced + quote;
            });
        }

        private string TryRewriteScriptLiteral(string body, string baseDir)
        {
            if (body.IndexOf(',') >= 0 || SrcsetDescriptor.IsMatch(body))
            {
                bool changed;
                var srcset = RewriteSrcset(body, baseDir, out changed);
                if (changed)
                    return srcset;
            }
            if (!LooksLikeAssetPath(body))
                return null;
            return ToDataUri(body, baseDir, true);
        }

        private static bool LooksLikeAssetPath(string value)
        {
            if (String.IsNullOrWhiteSpace(value))
                return false;
            var path = value.Trim();
            if (HasEmbeddableExtension(path))
                return true;
            return path.StartsWith("./", StringComparison.Ordinal)
                || path.StartsWith("../", StringComparison.Ordinal)
                || path.StartsWith("/", StringComparison.Ordinal)
                || path.IndexOf('/') >= 0
                || path.IndexOf('\\') >= 0;
        }

        private string RewriteSrcset(string srcset, string baseDir, out bool changed)
        {
            changed = false;
            if (String.IsNullOrWhiteSpace(srcset))
                return srcset;
            var parts = ParseSrcset(srcset);
            if (parts.Count == 0)
                return srcset;
            var builder = new StringBuilder();
            for (var i = 0; i < parts.Count; i++)
            {
                if (i > 0)
                    builder.Append(", ");
                var url = parts[i].Url;
                var data = ToDataUri(url, baseDir, true);
                if (data != null)
                {
                    changed = true;
                    url = data;
                }
                builder.Append(url);
                if (!String.IsNullOrEmpty(parts[i].Descriptor))
                {
                    builder.Append(' ');
                    builder.Append(parts[i].Descriptor);
                }
            }
            return changed ? builder.ToString() : srcset;
        }

        private string ToDataUri(string value, string baseDir, bool allowEmbed)
        {
            string fullPath;
            AssetKind kind;
            if (!TryResolve(value, baseDir, out fullPath, out kind))
                return null;
            if (!allowEmbed || !CanEmbed(kind) || HasFragment(value))
            {
                Mark(fullPath, false, true);
                _result.TrackedFiles++;
                return null;
            }

            string data;
            if (!_dataUriCache.TryGetValue(fullPath, out data))
            {
                var bytes = File.ReadAllBytes(fullPath);
                data = "data:" + GetMime(Path.GetExtension(fullPath)) + ";base64," + System.Convert.ToBase64String(bytes);
                _dataUriCache[fullPath] = data;
                Log("嵌入" + KindLabel(kind) + ": " + MakeRelative(_sourceRoot, fullPath) + " (" + bytes.Length + " bytes)");
            }

            Mark(fullPath, true, false);
            if (kind == AssetKind.Image)
                _result.EmbeddedImages++;
            else if (kind == AssetKind.Font)
                _result.EmbeddedFonts++;
            else
                _result.EmbeddedOther++;
            return data;
        }

        private void NoteReference(string value, string baseDir, bool allowEmbed)
        {
            ToDataUri(value, baseDir, allowEmbed);
        }

        private bool TryResolve(string value, string baseDir, out string fullPath, out AssetKind kind)
        {
            fullPath = null;
            kind = AssetKind.Other;
            if (String.IsNullOrWhiteSpace(value))
                return false;
            var raw = value.Trim().Trim('"', '\'');
            if (IsIgnorable(raw))
                return false;
            if (IsRemote(raw))
            {
                if (_remoteUrls.Add(raw))
                {
                    _result.SkippedRemote++;
                    if (_remoteUrls.Count <= 40)
                        Log("跳过远程: " + raw);
                }
                return false;
            }

            var pathPart = raw;
            var cut = pathPart.IndexOfAny(new[] { '?', '#' });
            if (cut >= 0)
                pathPart = pathPart.Substring(0, cut);
            try
            {
                pathPart = Uri.UnescapeDataString(pathPart.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar));
                if (pathPart.Length == 0)
                    return false;

                if (Path.IsPathRooted(pathPart) && !pathPart.StartsWith(Path.DirectorySeparatorChar.ToString()))
                {
                    Log("跳过绝对路径: " + raw);
                    return false;
                }

                if (pathPart.StartsWith(Path.DirectorySeparatorChar.ToString()))
                    fullPath = Path.GetFullPath(Path.Combine(_sourceRoot, pathPart.TrimStart(Path.DirectorySeparatorChar)));
                else
                    fullPath = Path.GetFullPath(Path.Combine(baseDir, pathPart));

                if (!IsInside(fullPath, _sourceRoot) && !String.Equals(Path.GetFullPath(fullPath), Path.GetFullPath(_sourceRoot), StringComparison.OrdinalIgnoreCase))
                {
                    if (!IsInside(fullPath, _sourceRoot))
                    {
                        Log("跳过项目外文件: " + raw);
                        return false;
                    }
                }
            }
            catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException ||
                                       ex is UriFormatException || ex is PathTooLongException)
            {
                Log("跳过非法路径: " + raw);
                return false;
            }

            kind = Classify(Path.GetExtension(fullPath));
            if (!File.Exists(fullPath))
            {
                if (_unresolvedUrls.Add(baseDir + "|" + raw))
                {
                    _result.Unresolved++;
                    if (_unresolvedUrls.Count <= 80)
                        Log("未解析: " + raw);
                }
                return false;
            }
            return true;
        }

        private void Mark(string fullPath, bool embedded, bool kept)
        {
            AssetUse use;
            if (!_assets.TryGetValue(fullPath, out use))
            {
                use = new AssetUse();
                _assets[fullPath] = use;
            }
            if (embedded)
                use.Embedded = true;
            if (kept)
                use.Kept = true;
        }

        private static List<SrcsetPart> ParseSrcset(string srcset)
        {
            var parts = new List<SrcsetPart>();
            var i = 0;
            while (i < srcset.Length)
            {
                while (i < srcset.Length && Char.IsWhiteSpace(srcset[i]))
                    i++;
                if (i >= srcset.Length)
                    break;
                if (srcset[i] == ',')
                {
                    i++;
                    continue;
                }

                var start = i;
                var isData = srcset.Length - i >= 5 && srcset.Substring(i, 5).Equals("data:", StringComparison.OrdinalIgnoreCase);
                if (isData)
                {
                    while (i < srcset.Length && !Char.IsWhiteSpace(srcset[i]))
                        i++;
                }
                else
                {
                    while (i < srcset.Length && !Char.IsWhiteSpace(srcset[i]) && srcset[i] != ',')
                        i++;
                }

                var url = srcset.Substring(start, i - start).Trim().TrimEnd(',');
                if (url.Length == 0)
                    continue;

                while (i < srcset.Length && Char.IsWhiteSpace(srcset[i]))
                    i++;
                var descriptor = "";
                if (i < srcset.Length && srcset[i] != ',')
                {
                    var descStart = i;
                    while (i < srcset.Length && !Char.IsWhiteSpace(srcset[i]) && srcset[i] != ',')
                        i++;
                    descriptor = srcset.Substring(descStart, i - descStart).Trim().TrimEnd(',');
                }
                parts.Add(new SrcsetPart(url, descriptor));
                while (i < srcset.Length && (Char.IsWhiteSpace(srcset[i]) || srcset[i] == ','))
                    i++;
            }
            return parts;
        }

        private static int NextImageSet(string css, int start, out string functionName)
        {
            functionName = null;
            var best = -1;
            string[] names = { "-webkit-image-set", "image-set" };
            foreach (var name in names)
            {
                var from = start;
                while (from < css.Length)
                {
                    var index = css.IndexOf(name, from, StringComparison.OrdinalIgnoreCase);
                    if (index < 0)
                        break;
                    var after = index + name.Length;
                    var leftOk = index == 0 || !IsCssIdent(css[index - 1]);
                    var rightOk = after >= css.Length || !IsCssIdent(css[after]);
                    if (leftOk && rightOk && (best < 0 || index < best))
                    {
                        best = index;
                        functionName = css.Substring(index, name.Length);
                        break;
                    }
                    from = index + 1;
                }
            }
            return best;
        }

        private static int FindMatchingParen(string text, int open)
        {
            var depth = 0;
            var quote = '\0';
            for (var i = open; i < text.Length; i++)
            {
                var c = text[i];
                if (quote != '\0')
                {
                    if (c == '\\' && i + 1 < text.Length)
                    {
                        i++;
                        continue;
                    }
                    if (c == quote)
                        quote = '\0';
                    continue;
                }
                if (c == '"' || c == '\'')
                {
                    quote = c;
                    continue;
                }
                if (c == '(')
                    depth++;
                else if (c == ')')
                {
                    depth--;
                    if (depth == 0)
                        return i;
                }
            }
            return -1;
        }

        private static List<string> SplitTopLevel(string text, char separator)
        {
            var parts = new List<string>();
            var depth = 0;
            var quote = '\0';
            var start = 0;
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (quote != '\0')
                {
                    if (c == '\\' && i + 1 < text.Length)
                    {
                        i++;
                        continue;
                    }
                    if (c == quote)
                        quote = '\0';
                    continue;
                }
                if (c == '"' || c == '\'')
                {
                    quote = c;
                    continue;
                }
                if (c == '(')
                    depth++;
                else if (c == ')' && depth > 0)
                    depth--;
                else if (c == separator && depth == 0)
                {
                    parts.Add(text.Substring(start, i - start));
                    start = i + 1;
                }
            }
            parts.Add(text.Substring(start));
            return parts;
        }

        private static bool HasEmbeddableExtension(string value)
        {
            if (String.IsNullOrWhiteSpace(value) || IsRemote(value) || IsIgnorable(value))
                return false;
            var path = value.Trim();
            var cut = path.IndexOfAny(new[] { '?', '#' });
            if (cut >= 0)
                path = path.Substring(0, cut);
            try
            {
                return CanEmbed(Classify(Path.GetExtension(path)));
            }
            catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException)
            {
                return false;
            }
        }

        private static bool HasFragment(string value)
        {
            if (String.IsNullOrEmpty(value))
                return false;
            var hash = value.IndexOf('#');
            return hash >= 0;
        }

        private static bool CanEmbed(AssetKind kind)
        {
            return kind == AssetKind.Image || kind == AssetKind.Font || kind == AssetKind.Cursor;
        }

        private static AssetKind Classify(string extension)
        {
            if (ImageExtensions.Contains(extension))
                return AssetKind.Image;
            if (FontExtensions.Contains(extension))
                return AssetKind.Font;
            if (String.Equals(extension, ".cur", StringComparison.OrdinalIgnoreCase))
                return AssetKind.Cursor;
            if (String.Equals(extension, ".css", StringComparison.OrdinalIgnoreCase))
                return AssetKind.Stylesheet;
            if (ScriptExtensions.Contains(extension))
                return AssetKind.Script;
            if (String.Equals(extension, ".html", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(extension, ".htm", StringComparison.OrdinalIgnoreCase))
                return AssetKind.Page;
            if (String.Equals(extension, ".mp4", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(extension, ".webm", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(extension, ".ogg", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(extension, ".mp3", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(extension, ".wav", StringComparison.OrdinalIgnoreCase))
                return AssetKind.Media;
            return AssetKind.Other;
        }

        private static string KindLabel(AssetKind kind)
        {
            if (kind == AssetKind.Font)
                return "字体";
            if (kind == AssetKind.Cursor)
                return "光标";
            return "图片";
        }

        private static string GetMime(string extension)
        {
            switch (extension.ToLowerInvariant())
            {
                case ".jpg":
                case ".jpeg": return "image/jpeg";
                case ".png": return "image/png";
                case ".gif": return "image/gif";
                case ".bmp": return "image/bmp";
                case ".webp": return "image/webp";
                case ".svg": return "image/svg+xml";
                case ".ico": return "image/x-icon";
                case ".avif": return "image/avif";
                case ".woff": return "font/woff";
                case ".woff2": return "font/woff2";
                case ".ttf": return "font/ttf";
                case ".otf": return "font/otf";
                case ".eot": return "application/vnd.ms-fontobject";
                case ".cur": return "image/x-icon";
                default: return "application/octet-stream";
            }
        }

        private static bool IsIgnorable(string value)
        {
            if (value.Length == 0 || value[0] == '#')
                return true;
            return value.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase)
                || value.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)
                || value.StartsWith("tel:", StringComparison.OrdinalIgnoreCase)
                || value.StartsWith("data:", StringComparison.OrdinalIgnoreCase)
                || value.StartsWith("about:", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsRemote(string value)
        {
            return value.StartsWith("http:", StringComparison.OrdinalIgnoreCase)
                || value.StartsWith("https:", StringComparison.OrdinalIgnoreCase)
                || value.StartsWith("blob:", StringComparison.OrdinalIgnoreCase)
                || value.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
                || value.StartsWith("//");
        }

        private static bool IsHtml(string file)
        {
            var ext = Path.GetExtension(file);
            return String.Equals(ext, ".html", StringComparison.OrdinalIgnoreCase)
                || String.Equals(ext, ".htm", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsJsonLike(string file)
        {
            var ext = Path.GetExtension(file);
            return String.Equals(ext, ".json", StringComparison.OrdinalIgnoreCase)
                || String.Equals(ext, ".webmanifest", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsCssIdent(char c)
        {
            return Char.IsLetterOrDigit(c) || c == '_' || c == '-';
        }

        private static string UnescapeCss(string value)
        {
            if (String.IsNullOrEmpty(value) || value.IndexOf('\\') < 0)
                return value;
            var sb = new StringBuilder(value.Length);
            for (var i = 0; i < value.Length; i++)
            {
                if (value[i] == '\\' && i + 1 < value.Length)
                {
                    sb.Append(value[i + 1]);
                    i++;
                    continue;
                }
                sb.Append(value[i]);
            }
            return sb.ToString();
        }

        private static string UnescapeJs(string value)
        {
            if (String.IsNullOrEmpty(value) || value.IndexOf('\\') < 0)
                return value;
            var sb = new StringBuilder(value.Length);
            for (var i = 0; i < value.Length; i++)
            {
                if (value[i] != '\\' || i + 1 >= value.Length)
                {
                    sb.Append(value[i]);
                    continue;
                }
                var next = value[i + 1];
                if (next == '/' || next == '\\' || next == '\'' || next == '"' || next == '`')
                {
                    sb.Append(next);
                    i++;
                    continue;
                }
                sb.Append(value[i]);
            }
            return sb.ToString();
        }

        private static string ReadText(string path)
        {
            var bytes = File.ReadAllBytes(path);
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
                return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
                return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
            if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
                return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
            try
            {
                return new UTF8Encoding(false, true).GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                return Encoding.Default.GetString(bytes);
            }
        }

        private static int EntryRank(string path)
        {
            var name = Path.GetFileName(path);
            if (name.Equals("index.html", StringComparison.OrdinalIgnoreCase) || name.Equals("index.htm", StringComparison.OrdinalIgnoreCase))
                return 0;
            if (name.Equals("default.html", StringComparison.OrdinalIgnoreCase) || name.Equals("default.htm", StringComparison.OrdinalIgnoreCase))
                return 1;
            return 2;
        }

        private static bool IsInside(string file, string directory)
        {
            var child = Path.GetFullPath(file);
            var root = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return child.StartsWith(root, StringComparison.OrdinalIgnoreCase);
        }

        private static string MakeRelative(string root, string file)
        {
            var rootUri = new Uri(Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar);
            return Uri.UnescapeDataString(rootUri.MakeRelativeUri(new Uri(Path.GetFullPath(file))).ToString())
                .Replace('/', Path.DirectorySeparatorChar);
        }

        private void Log(string message)
        {
            _log.Report(message);
        }

        private enum AssetKind
        {
            Other,
            Image,
            Font,
            Cursor,
            Stylesheet,
            Script,
            Media,
            Page
        }

        private sealed class AssetUse
        {
            public bool Embedded { get; set; }
            public bool Kept { get; set; }
        }

        private struct SrcsetPart
        {
            public SrcsetPart(string url, string descriptor)
            {
                Url = url;
                Descriptor = descriptor;
            }

            public string Url { get; private set; }
            public string Descriptor { get; private set; }
        }

        private sealed class NullProgress : IProgress<string>
        {
            public void Report(string value)
            {
            }
        }
    }
}

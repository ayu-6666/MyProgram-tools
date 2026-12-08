using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace ChmGenerator.Models
{
    public static class HtmlHeadingExtractor
    {
        // 抓取 h1~h6，但在生成目录时统一压缩到最多 3 级。
        private static readonly Regex HeadingRegex = new Regex(
            @"<h([1-6])\b([^>]*)>(.*?)</h\1>",
            RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

        private static readonly Regex IdAttrRegex = new Regex(
            @"\b(?:id|name)\s*=\s*[""']([^""']+)[""']",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex TagStripRegex = new Regex(
            @"<[^>]+>",
            RegexOptions.Compiled);

        public static List<HeadingAnchor> ExtractAndEnsureAnchors(
            string html,
            out string updatedHtml,
            bool ensureIdInHtml = true)
        {
            var anchors = new List<HeadingAnchor>();
            if (string.IsNullOrEmpty(html))
            {
                updatedHtml = html ?? string.Empty;
                return anchors;
            }

            int autoIndex = 1;
            updatedHtml = HeadingRegex.Replace(html, match =>
            {
                int rawLevel = int.Parse(match.Groups[1].Value);
                int normalizedLevel = Math.Min(rawLevel, 3);
                string attrs = match.Groups[2].Value;
                string innerHtml = match.Groups[3].Value;

                string cleanTitle = CleanHeadingText(innerHtml);
                if (string.IsNullOrWhiteSpace(cleanTitle))
                {
                    return match.Value;
                }

                string anchorId = null;
                var idMatch = IdAttrRegex.Match(attrs);
                if (idMatch.Success)
                {
                    anchorId = idMatch.Groups[1].Value.Trim();
                }
                else if (ensureIdInHtml)
                {
                    anchorId = $"sec-{normalizedLevel}-{autoIndex++}";
                    attrs = $"{attrs} id=\"{anchorId}\"";
                }

                anchors.Add(new HeadingAnchor
                {
                    Level = normalizedLevel,
                    Title = cleanTitle,
                    AnchorId = anchorId
                });

                // 保留原始 h4~h6 标签，只补充锚点，不改变页面语义。
                return ensureIdInHtml
                    ? $"<h{rawLevel}{attrs}>{innerHtml}</h{rawLevel}>"
                    : match.Value;
            });

            return anchors;
        }

        /// <summary>
        /// 读取页面中的第一个 H1 文本，用于默认 CHM 文件名和文档标题。
        /// </summary>
        public static string ExtractFirstH1Title(string html)
        {
            if (string.IsNullOrEmpty(html))
            {
                return string.Empty;
            }

            var match = HeadingRegex.Match(html);
            while (match.Success)
            {
                if (match.Groups[1].Value == "1")
                {
                    string title = CleanHeadingText(match.Groups[3].Value);
                    if (!string.IsNullOrWhiteSpace(title))
                    {
                        return title;
                    }
                }
                match = match.NextMatch();
            }

            return string.Empty;
        }

        private static string CleanHeadingText(string innerHtml)
        {
            string text = WebUtility.HtmlDecode(TagStripRegex.Replace(innerHtml, string.Empty)).Trim();
            return Regex.Replace(text, @"\s+", " ");
        }
    }
}

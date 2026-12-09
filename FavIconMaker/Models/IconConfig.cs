using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace FavIconMaker.Models
{
    public class IconConfig
    {
        public bool IsTextMode { get; set; } = true;

        // 文字设置
        public string Text { get; set; } = "App";
        public string FontFamilyName { get; set; } = "Microsoft YaHei";
        public Color TextColor { get; set; } = Colors.White;

        // 背景与渐变设置
        public bool UseGradient { get; set; } = true;
        public Color BgColor1 { get; set; } = Color.FromRgb(0, 120, 215);
        public Color BgColor2 { get; set; } = Color.FromRgb(107, 105, 214);
        public double GradientAngle { get; set; } = 45;

        // 形状与描边阴影
        public double CornerRadiusRatio { get; set; } = 0.22; // 0 ~ 0.5，0.5 即正圆
        public double BorderThicknessRatio { get; set; } = 0.03; // 相对画布的比例
        public Color BorderColor { get; set; } = Colors.White;
        public bool EnableShadow { get; set; } = true;

        // 图片设置
        public BitmapSource? SourceImage { get; set; }
    }

    public static class IconEngine
    {
        /// <summary>
        /// 渲染多尺寸位图帧（支持渐变、描边、阴影、圆形裁剪）
        /// </summary>
        public static List<BitmapSource> GenerateFrames(IconConfig config, IEnumerable<int> sizes)
        {
            var frames = new List<BitmapSource>();

            foreach (int size in sizes.Distinct().OrderByDescending(x => x))
            {
                if (size < 8 || size > 256) continue;

                var visual = new DrawingVisual();
                double margin = config.EnableShadow ? size * 0.08 : 0;
                double contentSize = size - margin * 2;
                var contentRect = new Rect(margin, margin, contentSize, contentSize);

                if (config.EnableShadow)
                {
                    visual.Effect = new DropShadowEffect
                    {
                        Color = Colors.Black,
                        Direction = 315,
                        ShadowDepth = size * 0.03,
                        BlurRadius = size * 0.08,
                        Opacity = 0.45
                    };
                }

                using (DrawingContext dc = visual.RenderOpen())
                {
                    RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);

                    double radius = contentSize * Math.Clamp(config.CornerRadiusRatio, 0, 0.5);

                    Geometry clipGeo = new RectangleGeometry(contentRect, radius, radius);

                    if (config.IsTextMode)
                    {
                        DrawTextContent(dc, config, contentRect, radius);
                    }
                    else if (config.SourceImage != null)
                    {
                        dc.PushClip(clipGeo);
                        DrawImageContent(dc, config.SourceImage, contentRect);
                        dc.Pop();
                    }

                    if (config.BorderThicknessRatio > 0)
                    {
                        double strokeWidth = Math.Max(1.0, contentSize * config.BorderThicknessRatio);
                        var pen = new Pen(new SolidColorBrush(config.BorderColor), strokeWidth);
                        var strokeRect = new Rect(
                            contentRect.X + strokeWidth / 2,
                            contentRect.Y + strokeWidth / 2,
                            contentRect.Width - strokeWidth,
                            contentRect.Height - strokeWidth);

                        dc.DrawRoundedRectangle(null, pen, strokeRect, Math.Max(0, radius - strokeWidth / 2), Math.Max(0, radius - strokeWidth / 2));
                    }
                }

                var rtb = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(visual);
                rtb.Freeze();
                frames.Add(rtb);
            }

            return frames;
        }

        private static void DrawTextContent(DrawingContext dc, IconConfig config, Rect rect, double radius)
        {
            Brush bgBrush = config.UseGradient
                ? new LinearGradientBrush(config.BgColor1, config.BgColor2, config.GradientAngle)
                : new SolidColorBrush(config.BgColor1);

            dc.DrawRoundedRectangle(bgBrush, null, rect, radius, radius);

            if (string.IsNullOrWhiteSpace(config.Text)) return;

            double baseFontSize = rect.Height * (config.Text.Length == 1 ? 0.58 : 0.42);
            var typeface = new Typeface(new FontFamily(config.FontFamilyName), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

            var ft = new FormattedText(
                config.Text,
                CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                typeface,
                baseFontSize,
                new SolidColorBrush(config.TextColor),
                1.0);

            if (ft.Width > rect.Width * 0.82)
            {
                ft.SetFontSize(baseFontSize * ((rect.Width * 0.82) / ft.Width));
            }

            double x = rect.X + (rect.Width - ft.Width) / 2.0;
            double y = rect.Y + (rect.Height - ft.Height) / 2.0;
            dc.DrawText(ft, new Point(x, y));
        }

        private static void DrawImageContent(DrawingContext dc, BitmapSource image, Rect rect)
        {
            double scale = Math.Max(rect.Width / image.PixelWidth, rect.Height / image.PixelHeight);
            double w = image.PixelWidth * scale;
            double h = image.PixelHeight * scale;
            double x = rect.X + (rect.Width - w) / 2.0;
            double y = rect.Y + (rect.Height - h) / 2.0;
            dc.DrawImage(image, new Rect(x, y, w, h));
        }

        /// <summary>
        /// 打包保存为多尺寸 .ico 文件
        /// </summary>
        public static void SaveAsIcon(IEnumerable<BitmapSource> frames, string outputFilePath)
        {
            var pngList = new List<(int Width, int Height, byte[] Data)>();
            foreach (var frame in frames)
            {
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(frame));
                using var ms = new MemoryStream();
                encoder.Save(ms);
                pngList.Add((frame.PixelWidth, frame.PixelHeight, ms.ToArray()));
            }

            using var fs = new FileStream(outputFilePath, FileMode.Create, FileAccess.Write);
            using var writer = new BinaryWriter(fs);

            writer.Write((short)0);
            writer.Write((short)1);
            writer.Write((short)pngList.Count);

            int offset = 6 + 16 * pngList.Count;
            foreach (var item in pngList)
            {
                writer.Write((byte)(item.Width >= 256 ? 0 : item.Width));
                writer.Write((byte)(item.Height >= 256 ? 0 : item.Height));
                writer.Write((byte)0);
                writer.Write((byte)0);
                writer.Write((short)1);
                writer.Write((short)32);
                writer.Write(item.Data.Length);
                writer.Write(offset);
                offset += item.Data.Length;
            }

            foreach (var item in pngList)
            {
                writer.Write(item.Data);
            }
        }

        /// <summary>
        /// 反向拆分现有 .ico 文件中的所有尺寸帧
        /// </summary>
        public static List<BitmapSource> ExtractFramesFromIco(string icoFilePath)
        {
            var result = new List<BitmapSource>();
            using var fs = new FileStream(icoFilePath, FileMode.Open, FileAccess.Read);
            var decoder = new IconBitmapDecoder(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);

            foreach (var frame in decoder.Frames.OrderByDescending(f => f.PixelWidth))
            {
                frame.Freeze();
                result.Add(frame);
            }
            return result;
        }
    }
}

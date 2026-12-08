using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows;

namespace HtmlBase64Embedder
{
    public partial class App : Application
    {
        private void App_Startup(object sender, StartupEventArgs e)
        {
            if (e.Args.Length >= 3 && String.Equals(e.Args[0], "--convert", StringComparison.OrdinalIgnoreCase))
            {
                var code = RunConvert(e.Args);
                Shutdown(code);
                return;
            }

            var window = new MainWindow();
            MainWindow = window;
            window.Show();
        }

        private static int RunConvert(string[] args)
        {
            var source = args[1];
            var output = args[2];
            var deleteEmbedded = false;
            for (var i = 3; i < args.Length; i++)
            {
                if (String.Equals(args[i], "--delete", StringComparison.OrdinalIgnoreCase))
                    deleteEmbedded = true;
            }

            Directory.CreateDirectory(output);
            var lines = new List<string>();
            var logPath = Path.Combine(output, "_convert-log.txt");
            ConversionResult result = null;
            Exception error = null;
            try
            {
                result = new ProjectConverter().Convert(source, output, deleteEmbedded, new ListProgress(lines));
            }
            catch (Exception ex)
            {
                error = ex;
            }

            var report = new StringBuilder();
            foreach (var line in lines)
                report.AppendLine(line);
            if (result != null)
            {
                report.AppendLine(string.Format(
                    "HTML={0} CSS={1} JS={2} JSON={3} SVG={4} IMAGES={5} FONTS={6} OTHER={7} TRACK={8} REMOTE={9} UNRESOLVED={10} UNREF={11} FAIL={12}",
                    result.HtmlFiles, result.CssFiles, result.JsFiles, result.JsonFiles, result.SvgFiles,
                    result.EmbeddedImages, result.EmbeddedFonts, result.EmbeddedOther, result.TrackedFiles,
                    result.SkippedRemote, result.Unresolved, result.Unreferenced, result.Failures));
                report.AppendLine("ENTRY=" + (result.EntryHtml ?? ""));
            }
            if (error != null)
                report.AppendLine(error.ToString());
            File.WriteAllText(logPath, report.ToString(), new UTF8Encoding(false));
            if (error != null)
                return 1;
            return result != null && result.Failures > 0 ? 2 : 0;
        }

        private sealed class ListProgress : IProgress<string>
        {
            private readonly List<string> _lines;

            public ListProgress(List<string> lines)
            {
                _lines = lines;
            }

            public void Report(string value)
            {
                _lines.Add(value);
            }
        }
    }
}

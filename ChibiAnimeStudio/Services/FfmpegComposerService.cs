using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using ChibiAnimeStudio.Models;

namespace ChibiAnimeStudio.Services;

public sealed class FfmpegComposerService(TtsAndTimelineService timelineService)
{
    public async Task<string> ComposeFinalVideoAsync(
        string ffmpegExePath,
        string ffprobeExePath,
        IReadOnlyList<StoryboardItem> shots,
        string workDir,
        string outputMp4Path,
        IProgress<(int Percent, string Message)>? progress = null,
        CancellationToken ct = default)
    {
        if (shots.Count == 0)
            throw new InvalidOperationException("没有可合成的分镜片段");

        Directory.CreateDirectory(workDir);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputMp4Path))!);

        var normVideos = new List<string>();
        var normAudios = new List<string>();

        for (int i = 0; i < shots.Count; i++)
        {
            var shot = shots[i];
            if (string.IsNullOrWhiteSpace(shot.VideoPath) || !File.Exists(shot.VideoPath))
                throw new FileNotFoundException($"镜头 #{shot.Index} 缺少视频文件", shot.VideoPath);

            var targetDur = Math.Max(1.0, shot.DurationSeconds);
            var rawVidDur = await timelineService.ProbeDurationSecondsAsync(ffprobeExePath, shot.VideoPath, ct);
            var ptsFactor = (rawVidDur > 0.1 && Math.Abs(rawVidDur - targetDur) > 0.15)
                ? (targetDur / rawVidDur).ToString("F4", CultureInfo.InvariantCulture)
                : "1.0";

            var normVid = Path.Combine(workDir, $"norm_v_{i:D2}.mp4");
            var vArgs = $"-y -i \"{shot.VideoPath}\" " +
                        $"-vf \"setpts={ptsFactor}*PTS,scale=1280:720:force_original_aspect_ratio=decrease,pad=1280:720:(ow-iw)/2:(oh-ih)/2,fps=24\" " +
                        $"-t {targetDur.ToString("F2", CultureInfo.InvariantCulture)} " +
                        $"-c:v libx264 -pix_fmt yuv420p -preset fast -crf 20 -an \"{normVid}\"";

            progress?.Report((i * 50 / shots.Count, $"对齐镜头 #{shot.Index} 画面时长 ({targetDur:F1}s)..."));
            await RunFfmpegAsync(ffmpegExePath, vArgs, ct);
            normVideos.Add(normVid);

            var normAud = Path.Combine(workDir, $"norm_a_{i:D2}.m4a");
            if (!string.IsNullOrWhiteSpace(shot.AudioPath) && File.Exists(shot.AudioPath))
            {
                var aArgs = $"-y -i \"{shot.AudioPath}\" -af \"apad\" -t {targetDur.ToString("F2", CultureInfo.InvariantCulture)} -ar 44100 -ac 2 -c:a aac -b:a 192k \"{normAud}\"";
                await RunFfmpegAsync(ffmpegExePath, aArgs, ct);
                normAudios.Add(normAud);
            }
        }

        var vListFile = Path.Combine(workDir, "concat_v.txt");
        await File.WriteAllLinesAsync(vListFile, normVideos.Select(p => $"file '{p.Replace("\\", "/").Replace("'", "'\\''")}'"), Encoding.UTF8, ct);
        var mergedVideo = Path.Combine(workDir, "merged_video.mp4");
        progress?.Report((60, "拼接视频轨道..."));
        await RunFfmpegAsync(ffmpegExePath, $"-y -f concat -safe 0 -i \"{vListFile}\" -c copy \"{mergedVideo}\"", ct);

        string? mergedAudio = null;
        if (normAudios.Count == normVideos.Count)
        {
            var aListFile = Path.Combine(workDir, "concat_a.txt");
            await File.WriteAllLinesAsync(aListFile, normAudios.Select(p => $"file '{p.Replace("\\", "/").Replace("'", "'\\''")}'"), Encoding.UTF8, ct);
            mergedAudio = Path.Combine(workDir, "merged_audio.m4a");
            progress?.Report((72, "拼接配音轨道..."));
            await RunFfmpegAsync(ffmpegExePath, $"-y -f concat -safe 0 -i \"{aListFile}\" -c copy \"{mergedAudio}\"", ct);
        }

        var srtPath = Path.Combine(workDir, "subtitles.srt");
        await WriteSrtAsync(shots, srtPath, ct);
        var escapedSrt = srtPath.Replace("\\", "/").Replace(":", "\\:");

        progress?.Report((85, "压制字幕与音画合成 MP4..."));
        var finalArgs = mergedAudio != null
            ? $"-y -i \"{mergedVideo}\" -i \"{mergedAudio}\" -vf \"subtitles='{escapedSrt}':force_style='FontName=Microsoft YaHei,FontSize=22,PrimaryColour=&H00FFFFFF,OutlineColour=&H80000000,Outline=2'\" -c:v libx264 -crf 18 -c:a copy -movflags +faststart \"{outputMp4Path}\""
            : $"-y -i \"{mergedVideo}\" -vf \"subtitles='{escapedSrt}':force_style='FontName=Microsoft YaHei,FontSize=22,PrimaryColour=&H00FFFFFF,OutlineColour=&H80000000,Outline=2'\" -c:v libx264 -crf 18 -movflags +faststart \"{outputMp4Path}\"";

        await RunFfmpegAsync(ffmpegExePath, finalArgs, ct);
        progress?.Report((100, "导出完成"));
        return outputMp4Path;
    }

    private static async Task WriteSrtAsync(IReadOnlyList<StoryboardItem> shots, string srtPath, CancellationToken ct)
    {
        var sb = new StringBuilder();
        double cursor = 0;
        int seq = 1;

        foreach (var shot in shots)
        {
            var dur = Math.Max(1.0, shot.DurationSeconds);
            var start = TimeSpan.FromSeconds(cursor);
            var end = TimeSpan.FromSeconds(cursor + dur);
            cursor += dur;

            if (string.IsNullOrWhiteSpace(shot.Narration)) continue;
            sb.AppendLine(seq.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine($"{(int)start.TotalHours:D2}:{start.Minutes:D2}:{start.Seconds:D2},{start.Milliseconds:D3} --> {(int)end.TotalHours:D2}:{end.Minutes:D2}:{end.Seconds:D2},{end.Milliseconds:D3}");
            sb.AppendLine(shot.Narration.Trim());
            sb.AppendLine();
            seq++;
        }
        await File.WriteAllTextAsync(srtPath, sb.ToString(), new UTF8Encoding(false), ct);
    }

    private static async Task RunFfmpegAsync(string exePath, string arguments, CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            FileName = exePath,
            Arguments = arguments,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true
        };
        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("无法启动 FFmpeg 进程");
        var stderr = await proc.StandardError.ReadToEndAsync(ct);
        await proc.WaitForExitAsync(ct);
        if (proc.ExitCode != 0)
            throw new InvalidOperationException($"FFmpeg 错误 (ExitCode={proc.ExitCode}): {stderr}");
    }
}
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using ChibiAnimeStudio.Models;
using Newtonsoft.Json;

namespace ChibiAnimeStudio.Services;

public sealed class TtsAndTimelineService : IDisposable
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromMinutes(2) };

    public async Task<string> GenerateShotSpeechAsync(
        VendorProfile profile, StoryboardItem item, string outputDir, string ffprobeExe, CancellationToken ct)
    {
        Directory.CreateDirectory(outputDir);
        var wavPath = Path.Combine(outputDir, $"shot_{item.Index:D2}.wav");

        if (string.IsNullOrWhiteSpace(item.Narration))
        {
            await GenerateSilenceWavAsync(wavPath, item.DurationSeconds, ct);
            return wavPath;
        }

        if (profile.Vendor == AiVendorType.OpenAiCompatible && !string.IsNullOrWhiteSpace(profile.ApiKey))
        {
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Post, $"{profile.BaseUrl.TrimEnd('/')}/audio/speech");
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", profile.ApiKey);
                var payload = new { model = "tts-1", input = item.Narration, voice = "nova", response_format = "wav" };
                req.Content = new StringContent(JsonConvert.SerializeObject(payload), Encoding.UTF8, "application/json");
                using var resp = await _http.SendAsync(req, ct);
                resp.EnsureSuccessStatusCode();
                await File.WriteAllBytesAsync(wavPath, await resp.Content.ReadAsByteArrayAsync(ct), ct);
            }
            catch
            {
                await SynthesizeWithWindowsSapiAsync(item.Narration, wavPath, ct);
            }
        }
        else
        {
            await SynthesizeWithWindowsSapiAsync(item.Narration, wavPath, ct);
        }

        var actualDuration = await ProbeDurationSecondsAsync(ffprobeExe, wavPath, ct);
        if (actualDuration > 0.2)
            item.DurationSeconds = Math.Round(actualDuration + 0.25, 2);

        return wavPath;
    }

    public async Task<double> ProbeDurationSecondsAsync(string ffprobeExe, string mediaPath, CancellationToken ct)
    {
        // 未安装 FFmpeg 时无法探测真实时长，返回 0 由调用方沿用分镜预设时长
        if (string.IsNullOrWhiteSpace(ffprobeExe) || !File.Exists(ffprobeExe))
            return 0;

        var psi = new ProcessStartInfo
        {
            FileName = ffprobeExe,
            Arguments = $"-v error -show_entries format=duration -of default=noprint_wrappers=1:nokey=1 \"{mediaPath}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true
        };
        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("无法启动 ffprobe.exe");
        var text = await proc.StandardOutput.ReadToEndAsync(ct);
        await proc.WaitForExitAsync(ct);
        return double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var sec) ? sec : 0;
    }

    private static async Task SynthesizeWithWindowsSapiAsync(string text, string wavPath, CancellationToken ct)
    {
        var safeText = text.Replace("'", "''");
        var safePath = wavPath.Replace("'", "''");
        var psScript = $"Add-Type -AssemblyName System.Speech; " +
                       $"$s = New-Object System.Speech.Synthesis.SpeechSynthesizer; " +
                       $"$s.SetOutputToWaveFile('{safePath}'); " +
                       $"$s.Speak('{safeText}'); $s.Dispose();";

        var psi = new ProcessStartInfo
        {
            FileName = "powershell",
            Arguments = $"-NoProfile -Command \"{psScript}\"",
            UseShellExecute = false,
            CreateNoWindow = true
        };
        using var proc = Process.Start(psi)!;
        await proc.WaitForExitAsync(ct);
    }

    private static async Task GenerateSilenceWavAsync(string wavPath, double seconds, CancellationToken ct)
    {
        int sampleRate = 24000;
        int numSamples = (int)(sampleRate * Math.Max(1.0, seconds));
        int dataBytes = numSamples * 2;
        await using var fs = File.Create(wavPath);
        await using var bw = new BinaryWriter(fs);
        bw.Write(Encoding.ASCII.GetBytes("RIFF"));
        bw.Write(36 + dataBytes);
        bw.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
        bw.Write(16);
        bw.Write((short)1);
        bw.Write((short)1);
        bw.Write(sampleRate);
        bw.Write(sampleRate * 2);
        bw.Write((short)2);
        bw.Write((short)16);
        bw.Write(Encoding.ASCII.GetBytes("data"));
        bw.Write(dataBytes);
        await fs.WriteAsync(new byte[dataBytes], ct);
    }

    public void Dispose() => _http.Dispose();
}
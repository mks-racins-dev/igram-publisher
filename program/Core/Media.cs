using System.Diagnostics;
using System.Globalization;

namespace Publisher.Core;

/// <summary>ffmpeg/ffprobe helpers and image size reading (no NuGet packages).</summary>
internal static class Media
{
    public const int MaxAudioSampleRate = 48000; // Instagram rejects higher rates

    public static string Tool(Settings s, string name)
    {
        // FFMPEG may point to ffmpeg.exe or to its bin folder; ffprobe sits next to it.
        var configured = s.Get("FFMPEG");
        if (configured is null) return name;
        var dir = Directory.Exists(configured) ? configured : Path.GetDirectoryName(configured)!;
        var exe = OperatingSystem.IsWindows() ? $"{name}.exe" : name;
        return Path.Combine(dir, exe);
    }

    public static bool IsAvailable(Settings s, string name)
    {
        try
        {
            var (code, _, _) = RunAsync(Tool(s, name), ["-version"]).GetAwaiter().GetResult();
            return code == 0;
        }
        catch
        {
            return false;
        }
    }

    public static async Task<(int ExitCode, string StdOut, string StdErr)> RunAsync(string exe, IEnumerable<string> args)
    {
        var psi = new ProcessStartInfo(exe)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);

        Process process;
        try
        {
            process = Process.Start(psi) ?? throw new InvalidOperationException($"{exe} не запустился.");
        }
        catch (System.ComponentModel.Win32Exception)
        {
            throw new InvalidOperationException(
                $"Не найден {exe}. Установи ffmpeg (winget install Gyan.FFmpeg) или укажи FFMPEG=путь\\к\\bin в .env.");
        }

        using (process)
        {
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            return (process.ExitCode, await stdout, await stderr);
        }
    }

    /// <summary>Sample rate and channel count of the first audio stream, or null if there is none.</summary>
    public static async Task<(int SampleRate, int Channels)?> ProbeAudioAsync(Settings s, string video)
    {
        var (code, stdout, stderr) = await RunAsync(Tool(s, "ffprobe"),
            ["-v", "error", "-select_streams", "a:0", "-show_entries", "stream=sample_rate,channels", "-of", "csv=p=0", video]);
        if (code != 0) throw new InvalidOperationException($"ffprobe: {stderr.Trim()}");
        var parts = stdout.Trim().Split(',');
        if (parts.Length < 2) return null;
        return (int.Parse(parts[0], CultureInfo.InvariantCulture), int.Parse(parts[1], CultureInfo.InvariantCulture));
    }

    /// <summary>Copy the video stream, re-encode audio to AAC 48 kHz stereo, moov atom first.</summary>
    public static async Task NormalizeVideoAsync(Settings s, string input, string output)
    {
        var (code, _, stderr) = await RunAsync(Tool(s, "ffmpeg"),
        [
            "-y", "-hide_banner", "-loglevel", "error", "-i", input,
            "-c:v", "copy", "-c:a", "aac", "-ar", "48000", "-ac", "2", "-b:a", "192k",
            "-movflags", "+faststart", output,
        ]);
        if (code != 0) throw new InvalidOperationException($"ffmpeg: {stderr.Trim()}");
    }

    public static async Task ConvertToJpegAsync(Settings s, string input, string output)
    {
        var (code, _, stderr) = await RunAsync(Tool(s, "ffmpeg"),
            ["-y", "-hide_banner", "-loglevel", "error", "-i", input, "-q:v", "2", output]);
        if (code != 0) throw new InvalidOperationException($"ffmpeg: {stderr.Trim()}");
    }

    /// <summary>Width/height of a PNG or JPEG file without decoding it.</summary>
    public static (int Width, int Height)? ImageSize(string path)
    {
        using var fs = File.OpenRead(path);
        using var r = new BinaryReader(fs);
        var head = r.ReadBytes(24);
        if (head.Length >= 24 && head[0] == 0x89 && head[1] == (byte)'P' && head[2] == (byte)'N' && head[3] == (byte)'G')
            return (BigEndian(head, 16), BigEndian(head, 20));

        if (head.Length < 2 || head[0] != 0xFF || head[1] != 0xD8) return null;
        fs.Position = 2;
        while (fs.Position < fs.Length)
        {
            if (r.ReadByte() != 0xFF) continue;
            var marker = r.ReadByte();
            while (marker == 0xFF) marker = r.ReadByte();
            if (marker is 0xD8 or 0x01 || marker is >= 0xD0 and <= 0xD7) continue;
            var len = (r.ReadByte() << 8) | r.ReadByte();
            if (marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
            {
                r.ReadByte(); // precision
                var h = (r.ReadByte() << 8) | r.ReadByte();
                var w = (r.ReadByte() << 8) | r.ReadByte();
                return (w, h);
            }
            fs.Position += len - 2;
        }
        return null;
    }

    private static int BigEndian(byte[] b, int o) => (b[o] << 24) | (b[o + 1] << 16) | (b[o + 2] << 8) | b[o + 3];
}

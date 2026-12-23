using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Hosting;
using System.Diagnostics;
using System.ComponentModel;

namespace Dega.Team.WebApp.Services;

/// <summary>
/// Stores uploaded event media outside the deployed wwwroot tree and exposes
/// stable public URL prefixes through the static-file middleware.
/// </summary>
public sealed class EventMediaStorage
{
    public const string ImageRequestPath = "/images/events";
    public const string VideoRequestPath = "/media/events";

    public string RootPath { get; }
    public string ImagesDirectory { get; }
    public string VideosDirectory { get; }

    private readonly string _ffmpegPath;
    private readonly ILogger<EventMediaStorage> _logger;

    public EventMediaStorage(
        IWebHostEnvironment environment,
        IConfiguration configuration,
        ILogger<EventMediaStorage> logger)
    {
        var configuredPath = configuration["EventMedia:StoragePath"]
            ?? Environment.GetEnvironmentVariable("DEGATEAM_EVENT_MEDIA_PATH");

        var storagePath = string.IsNullOrWhiteSpace(configuredPath)
            ? Path.Combine(environment.ContentRootPath, "App_Data", "event-media")
            : Path.IsPathRooted(configuredPath)
                ? configuredPath
                : Path.Combine(environment.ContentRootPath, configuredPath);

        RootPath = Path.GetFullPath(storagePath);
        ImagesDirectory = Path.Combine(RootPath, "images");
        VideosDirectory = Path.Combine(RootPath, "videos");
        _ffmpegPath = configuration["EventMedia:FfmpegPath"]
            ?? Environment.GetEnvironmentVariable("DEGATEAM_FFMPEG_PATH")
            ?? "ffmpeg";
        _logger = logger;

        Directory.CreateDirectory(ImagesDirectory);
        Directory.CreateDirectory(VideosDirectory);
    }

    public Task<(string Url, string PhysicalPath)> SaveImageAsync(
        IBrowserFile file,
        string extension,
        long maxBytes) => SaveAsync(file, extension, ImagesDirectory, ImageRequestPath, maxBytes, validateVideoContainer: false);

    public async Task<(string Url, string PhysicalPath)> SaveVideoAsync(
        IBrowserFile file,
        string extension,
        long maxBytes)
    {
        var saved = await SaveAsync(file, extension, VideosDirectory, VideoRequestPath, maxBytes, validateVideoContainer: true);
        if (extension.Equals(".mp4", StringComparison.OrdinalIgnoreCase))
            await TryNormalizeMp4ForMobileAsync(saved.PhysicalPath);
        return saved;
    }

    private async Task TryNormalizeMp4ForMobileAsync(string sourcePath)
    {
        var temporaryPath = Path.Combine(
            Path.GetDirectoryName(sourcePath)!,
            $"{Path.GetFileNameWithoutExtension(sourcePath)}.mobile.mp4");

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = _ffmpegPath,
                UseShellExecute = false,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            foreach (var argument in new[]
            {
                "-hide_banner", "-loglevel", "error", "-y", "-i", sourcePath,
                "-map", "0:v:0", "-map", "0:a?",
                "-vf", "scale=w='min(1920,iw)':h='min(1920,ih)':force_original_aspect_ratio=decrease:force_divisible_by=2,fps=30",
                "-c:v", "libx264", "-preset", "ultrafast", "-crf", "23",
                "-profile:v", "main", "-level:v", "4.1", "-pix_fmt", "yuv420p", "-color_range", "tv",
                "-maxrate", "8M", "-bufsize", "16M",
                "-c:a", "aac", "-b:a", "128k", "-ac", "2", "-ar", "48000",
                "-movflags", "+faststart", temporaryPath
            })
                startInfo.ArgumentList.Add(argument);

            using var process = Process.Start(startInfo);
            if (process is null)
            {
                _logger.LogWarning("FFmpeg did not start while normalizing event video {VideoFile}; the original MP4 will be kept.", Path.GetFileName(sourcePath));
                return;
            }

            var errorOutputTask = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            var errorOutput = await errorOutputTask;
            if (process.ExitCode != 0 || !File.Exists(temporaryPath) || new FileInfo(temporaryPath).Length == 0)
            {
                _logger.LogWarning(
                    "FFmpeg could not normalize event video {VideoFile} (exit code {ExitCode}): {FfmpegError}. The original MP4 will be kept.",
                    Path.GetFileName(sourcePath), process.ExitCode, errorOutput.Trim());
                return;
            }

            File.Move(temporaryPath, sourcePath, overwrite: true);
            _logger.LogInformation("Normalized event MP4 for mobile playback: {VideoFile}.", Path.GetFileName(sourcePath));
        }
        catch (Win32Exception ex)
        {
            _logger.LogWarning(ex, "FFmpeg is not available at {FfmpegPath}; the uploaded MP4 will be kept without transcoding.", _ffmpegPath);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Could not normalize uploaded MP4 {VideoFile}; the original upload will be kept.", Path.GetFileName(sourcePath));
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    private static async Task<(string Url, string PhysicalPath)> SaveAsync(
        IBrowserFile file,
        string extension,
        string directory,
        string requestPath,
        long maxBytes,
        bool validateVideoContainer)
    {
        if (file.Size is <= 0 || file.Size > maxBytes)
            throw new InvalidDataException("The uploaded media file has an invalid size.");

        extension = extension.ToLowerInvariant();
        var allowedExtensions = validateVideoContainer
            ? new[] { ".mp4", ".webm" }
            : new[] { ".png", ".jpg", ".jpeg", ".webp" };
        if (!allowedExtensions.Contains(extension, StringComparer.Ordinal))
            throw new InvalidDataException("The uploaded media file has an unsupported extension.");

        Directory.CreateDirectory(directory);
        var fileName = $"manual-{Guid.NewGuid():N}{extension}";
        var physicalPath = Path.Combine(directory, fileName);
        var completed = false;

        try
        {
            await using var source = file.OpenReadStream(maxBytes);
            await using var destination = new FileStream(
                physicalPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                81920,
                useAsync: true);

            if (validateVideoContainer)
            {
                var header = new byte[12];
                var count = 0;
                while (count < header.Length)
                {
                    var read = await source.ReadAsync(header.AsMemory(count));
                    if (read == 0) break;
                    count += read;
                }

                var isMp4 = extension == ".mp4" && count >= 8 &&
                    header.AsSpan(4, 4).SequenceEqual("ftyp"u8);
                var isWebm = extension == ".webm" && count >= 4 &&
                    header[0] == 0x1A && header[1] == 0x45 && header[2] == 0xDF && header[3] == 0xA3;
                if (!isMp4 && !isWebm)
                    throw new InvalidDataException("The uploaded video is not a valid MP4 or WebM container.");

                await destination.WriteAsync(header.AsMemory(0, count));
            }

            await source.CopyToAsync(destination);
            await destination.FlushAsync();
            completed = true;
            return ($"{requestPath}/{fileName}", physicalPath);
        }
        finally
        {
            if (!completed && File.Exists(physicalPath))
                File.Delete(physicalPath);
        }
    }
}

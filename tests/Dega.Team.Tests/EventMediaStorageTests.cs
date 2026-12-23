using Dega.Team.WebApp.Services;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;

namespace Dega.Team.Tests;

public sealed class EventMediaStorageTests
{
    [Fact]
    public async Task Uploaded_image_is_written_to_persistent_media_directory_and_keeps_public_url()
    {
        var root = Path.Combine(Path.GetTempPath(), $"dega-event-media-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var storage = CreateStorage(root);
            var bytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10 };
            var file = new TestBrowserFile("event.jpg", "image/jpeg", bytes);

            var saved = await storage.SaveImageAsync(file, ".jpg", 1024);

            Assert.StartsWith("/images/events/manual-", saved.Url, StringComparison.Ordinal);
            Assert.EndsWith(".jpg", saved.Url, StringComparison.Ordinal);
            Assert.StartsWith(storage.ImagesDirectory, saved.PhysicalPath, StringComparison.Ordinal);
            Assert.Equal(bytes, await File.ReadAllBytesAsync(saved.PhysicalPath));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Uploaded_mp4_is_written_to_persistent_media_directory_and_keeps_public_url()
    {
        var root = Path.Combine(Path.GetTempPath(), $"dega-event-media-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var storage = CreateStorage(root);
            var bytes = new byte[] { 0, 0, 0, 24, (byte)'f', (byte)'t', (byte)'y', (byte)'p', (byte)'i', (byte)'s', (byte)'o', (byte)'m' };
            var file = new TestBrowserFile("event.mp4", "video/mp4", bytes);

            var saved = await storage.SaveVideoAsync(file, ".mp4", 1024);

            Assert.StartsWith("/media/events/manual-", saved.Url, StringComparison.Ordinal);
            Assert.EndsWith(".mp4", saved.Url, StringComparison.Ordinal);
            Assert.StartsWith(storage.VideosDirectory, saved.PhysicalPath, StringComparison.Ordinal);
            Assert.Equal(bytes, await File.ReadAllBytesAsync(saved.PhysicalPath));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Uploaded_webm_is_checked_for_ebml_container_signature()
    {
        var root = Path.Combine(Path.GetTempPath(), $"dega-event-media-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var storage = CreateStorage(root);
            var bytes = new byte[] { 0x1A, 0x45, 0xDF, 0xA3, 0x93, 0x42, 0x82, 0x86 };
            var file = new TestBrowserFile("event.webm", "video/webm", bytes);

            var saved = await storage.SaveVideoAsync(file, ".webm", 1024);

            Assert.StartsWith("/media/events/manual-", saved.Url, StringComparison.Ordinal);
            Assert.EndsWith(".webm", saved.Url, StringComparison.Ordinal);
            Assert.Equal(bytes, await File.ReadAllBytesAsync(saved.PhysicalPath));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Uploaded_video_with_wrong_container_signature_is_rejected_without_leaving_file()
    {
        var root = Path.Combine(Path.GetTempPath(), $"dega-event-media-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var storage = CreateStorage(root);
            var file = new TestBrowserFile("event.mp4", "video/mp4", [0x01, 0x02, 0x03, 0x04, 0x05]);

            await Assert.ThrowsAsync<InvalidDataException>(() => storage.SaveVideoAsync(file, ".mp4", 1024));
            Assert.Empty(Directory.GetFiles(storage.VideosDirectory));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    private static EventMediaStorage CreateStorage(string root)
    {
        var environment = new TestWebHostEnvironment
        {
            ContentRootPath = root,
            WebRootPath = Path.Combine(root, "wwwroot")
        };
        return new EventMediaStorage(environment, new ConfigurationBuilder().Build(), NullLogger<EventMediaStorage>.Instance);
    }

    private sealed class TestBrowserFile(string name, string contentType, byte[] bytes) : IBrowserFile
    {
        public string Name { get; } = name;
        public DateTimeOffset LastModified { get; } = DateTimeOffset.UtcNow;
        public long Size => bytes.Length;
        public string ContentType { get; } = contentType;

        public Stream OpenReadStream(long maxAllowedSize = 512000, CancellationToken cancellationToken = default)
        {
            if (bytes.LongLength > maxAllowedSize)
                throw new IOException("File exceeds the configured read limit.");
            return new MemoryStream(bytes, writable: false);
        }
    }

    private sealed class TestWebHostEnvironment : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "Dega.Team.Tests";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = string.Empty;
        public string EnvironmentName { get; set; } = "Development";
        public string ContentRootPath { get; set; } = string.Empty;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}

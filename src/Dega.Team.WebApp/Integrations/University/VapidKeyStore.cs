using System.Security.Cryptography;
using System.Text.Json;

namespace Dega.Team.WebApp.Integrations.University;

public sealed record VapidKeyPair(string PublicKey, string PrivateKey, string Subject);

/// <summary>Creates a valid VAPID key pair once and persists it outside the web root.</summary>
public sealed class VapidKeyStore
{
    private readonly string _path;
    private readonly IConfiguration _configuration;
    private readonly ILogger<VapidKeyStore> _logger;
    private readonly Lazy<VapidKeyPair> _keys;

    public VapidKeyStore(IWebHostEnvironment environment, IConfiguration configuration, ILogger<VapidKeyStore> logger)
    {
        _configuration = configuration;
        _logger = logger;
        var configuredPath = configuration["Push:KeyStorePath"]
            ?? Environment.GetEnvironmentVariable("DEGATEAM_VAPID_KEY_PATH");
        _path = string.IsNullOrWhiteSpace(configuredPath)
            ? Path.Combine(environment.ContentRootPath, "App_Data", "vapid-keys.json")
            : Path.GetFullPath(configuredPath);
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        _keys = new Lazy<VapidKeyPair>(LoadOrCreate, LazyThreadSafetyMode.ExecutionAndPublication);
    }

    public VapidKeyPair Get() => _keys.Value;

    private VapidKeyPair LoadOrCreate()
    {
        var configuredPublic = _configuration["Push:PublicKey"];
        var configuredPrivate = _configuration["Push:PrivateKey"];
        var subject = _configuration["Push:Subject"];
        if (VapidKeyValidation.IsValidPublicKey(configuredPublic) &&
            VapidKeyValidation.IsValidPrivateKey(configuredPrivate) && !string.IsNullOrWhiteSpace(subject))
            return new(configuredPublic!.Trim(), configuredPrivate!.Trim(), subject.Trim());

        try
        {
            if (File.Exists(_path))
            {
                var existing = JsonSerializer.Deserialize<VapidKeyPair>(File.ReadAllText(_path));
                if (existing is not null && VapidKeyValidation.IsValidPublicKey(existing.PublicKey) &&
                    VapidKeyValidation.IsValidPrivateKey(existing.PrivateKey) && !string.IsNullOrWhiteSpace(existing.Subject))
                    return existing;
            }

            using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var parameters = ecdsa.ExportParameters(true);
            var publicBytes = new byte[65];
            publicBytes[0] = 4;
            Buffer.BlockCopy(parameters.Q.X!, 0, publicBytes, 1, 32);
            Buffer.BlockCopy(parameters.Q.Y!, 0, publicBytes, 33, 32);
            var generated = new VapidKeyPair(Base64Url(publicBytes), Base64Url(parameters.D!),
                string.IsNullOrWhiteSpace(subject) ? "mailto:degateamsupport@gmail.com" : subject.Trim());
            var tempPath = _path + ".tmp";
            File.WriteAllText(tempPath, JsonSerializer.Serialize(generated));
            File.Move(tempPath, _path, true);
            _logger.LogInformation("Generated and persisted a VAPID key pair at {Path}", _path);
            return generated;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unable to initialize VAPID keys");
            throw;
        }
    }

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

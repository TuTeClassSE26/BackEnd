using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TuteClass.Application.Common.Interfaces;

namespace TuteClass.Infrastructure.FileStorage;

public sealed class LocalFileStorage(
    IOptions<LocalFileStorageOptions> options,
    IHostEnvironment environment,
    IHttpContextAccessor httpContextAccessor,
    ILogger<LocalFileStorage> logger) : IFileStorage
{
    private readonly LocalFileStorageOptions _options = options.Value;

    public async Task<string> UploadAsync(
        Stream content,
        string fileName,
        string contentType,
        string subFolder = "avatars",
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var safeSubFolder = ResolveSubFolder(subFolder);

        var extension = ResolveExtension(fileName, contentType);
        var storedFileName = $"{Guid.NewGuid():N}{extension}";
        var relativeUnderUploads = Path.Combine(safeSubFolder, storedFileName);

        var root = Path.GetFullPath(GetRootDirectory());
        var absolutePath = Path.GetFullPath(Path.Combine(root, relativeUnderUploads));
        if (!IsDescendantOf(root, absolutePath))
        {
            throw new InvalidOperationException("The upload target is outside the configured storage root.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(absolutePath)!);

        await using (var fileStream = new FileStream(
            absolutePath,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 81920,
            useAsync: true))
        {
            await content.CopyToAsync(fileStream, cancellationToken);
        }

        var publicRelative = $"{_options.RequestPath.TrimEnd('/')}/{safeSubFolder}/{storedFileName}"
            .Replace('\\', '/');

        return BuildPublicUrl(publicRelative);
    }

    public Task DeleteAsync(string fileUrl, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(fileUrl))
        {
            return Task.CompletedTask;
        }

        if (!TryMapToAbsolutePath(fileUrl, out var absolutePath))
        {
            logger.LogDebug("Skip delete — URL is not a local upload: {FileUrl}", fileUrl);
            return Task.CompletedTask;
        }

        try
        {
            if (File.Exists(absolutePath))
            {
                File.Delete(absolutePath);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to delete local file {Path}", absolutePath);
        }

        return Task.CompletedTask;
    }

    private string GetRootDirectory()
    {
        var root = Path.IsPathRooted(_options.RootFolder)
            ? _options.RootFolder
            : Path.Combine(environment.ContentRootPath, _options.RootFolder);

        Directory.CreateDirectory(root);
        return root;
    }

    private string BuildPublicUrl(string publicRelativePath)
    {
        var path = publicRelativePath.StartsWith('/') ? publicRelativePath : $"/{publicRelativePath}";

        if (!string.IsNullOrWhiteSpace(_options.PublicBaseUrl))
        {
            return $"{_options.PublicBaseUrl.TrimEnd('/')}{path}";
        }

        var request = httpContextAccessor.HttpContext?.Request;
        if (request is not null)
        {
            return $"{request.Scheme}://{request.Host}{path}";
        }

        return path;
    }

    private bool TryMapToAbsolutePath(string fileUrl, out string absolutePath)
    {
        absolutePath = string.Empty;

        if (!Uri.TryCreate(fileUrl, UriKind.RelativeOrAbsolute, out var uri))
        {
            return false;
        }

        var path = uri.IsAbsoluteUri ? uri.AbsolutePath : fileUrl;
        var requestPath = _options.RequestPath.TrimEnd('/');
        if (!path.StartsWith($"{requestPath}/", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var relative = Uri.UnescapeDataString(path[requestPath.Length..]).TrimStart('/');
        if (string.IsNullOrWhiteSpace(relative) ||
            relative.Contains("..", StringComparison.Ordinal) ||
            Path.IsPathRooted(relative))
        {
            return false;
        }

        absolutePath = Path.GetFullPath(Path.Combine(GetRootDirectory(), relative.Replace('/', Path.DirectorySeparatorChar)));
        var rootFull = Path.GetFullPath(GetRootDirectory());
        return IsDescendantOf(rootFull, absolutePath);
    }

    private static string ResolveExtension(string fileName, string contentType)
    {
        var canonicalExtension = contentType.Trim().ToLowerInvariant() switch
        {
            "image/jpeg" or "image/jpg" => ".jpg",
            "image/png" => ".png",
            "image/webp" => ".webp",
            "image/gif" => ".gif",
            _ => null
        };

        if (canonicalExtension is not null)
        {
            return canonicalExtension;
        }

        var fromName = Path.GetExtension(Path.GetFileName(fileName));
        return !string.IsNullOrWhiteSpace(fromName) &&
               fromName.Length <= 10 &&
               fromName[1..].All(char.IsLetterOrDigit)
            ? fromName.ToLowerInvariant()
            : ".bin";
    }

    private static string ResolveSubFolder(string subFolder)
    {
        var candidate = subFolder?.Trim() ?? string.Empty;
        return candidate.Length > 0 &&
               candidate is not "." and not ".." &&
               string.Equals(candidate, Path.GetFileName(candidate), StringComparison.Ordinal) &&
               candidate.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
            ? candidate
            : "uploads";
    }

    private static bool IsDescendantOf(string root, string candidate)
    {
        var rootWithSeparator = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) +
                                Path.DirectorySeparatorChar;
        return candidate.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase);
    }
}

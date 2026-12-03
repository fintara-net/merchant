using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PermissionApp.Application.Common.Storage;

namespace PermissionApp.Infrastructure.Storage;

public static class StorageSetup
{
    /// <summary>
    /// Registers the storage named by Storage:Provider. Returns the local folder when files are
    /// kept on this server, so the API can serve it; null otherwise.
    /// </summary>
    public static LocalStorageRoot? AddFileStorage(
        this IServiceCollection services, IConfiguration configuration, string contentRootPath, bool isProduction)
    {
        var section = configuration.GetSection(StorageOptions.Section);
        services.Configure<StorageOptions>(section);
        var options = section.Get<StorageOptions>() ?? new StorageOptions();

        switch (options.Provider)
        {
            case "Local":
                // A folder inside the app would be wiped by the next deploy
                if (isProduction && !Path.IsPathRooted(options.Local.RootPath))
                {
                    throw new InvalidOperationException(
                        "Storage:Local:RootPath must be an absolute folder outside the app in production (Storage__Local__RootPath).");
                }
                var root = new LocalStorageRoot(
                    Path.GetFullPath(Path.Combine(contentRootPath, options.Local.RootPath)).TrimEnd(Path.DirectorySeparatorChar));
                Directory.CreateDirectory(root.Path);
                services.AddSingleton(root);
                services.AddSingleton<IFileStorage, LocalFileStorage>();
                return root;
            case "S3":
                throw new InvalidOperationException("Storage:Provider \"S3\" isn't available yet. Use \"Local\".");
            default:
                throw new InvalidOperationException($"Storage:Provider must be \"Local\" (or \"S3\" later), not \"{options.Provider}\".");
        }
    }
}

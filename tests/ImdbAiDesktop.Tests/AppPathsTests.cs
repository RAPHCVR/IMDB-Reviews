using ImdbAiDesktop.Infrastructure.Support;

namespace ImdbAiDesktop.Tests;

public sealed class AppPathsTests
{
    [Fact]
    public void TryResolvePortableAppDataRoot_returns_null_when_portable_mode_markers_are_absent()
    {
        var root = Path.Combine(Path.GetTempPath(), "ImdbAiDesktopTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        try
        {
            var resolved = AppPaths.TryResolvePortableAppDataRoot(root);

            Assert.Null(resolved);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void TryResolvePortableAppDataRoot_returns_portable_data_directory_when_marker_exists()
    {
        var root = Path.Combine(Path.GetTempPath(), "ImdbAiDesktopTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        try
        {
            File.WriteAllText(Path.Combine(root, AppPaths.PortableModeMarkerFileName), "portable");

            var resolved = AppPaths.TryResolvePortableAppDataRoot(root);

            Assert.Equal(Path.Combine(root, AppPaths.PortableDataDirectoryName), resolved);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void TryResolvePortableAppDataRoot_returns_portable_data_directory_when_directory_exists()
    {
        var root = Path.Combine(Path.GetTempPath(), "ImdbAiDesktopTests", Guid.NewGuid().ToString("N"));
        var portableDataRoot = Path.Combine(root, AppPaths.PortableDataDirectoryName);
        Directory.CreateDirectory(portableDataRoot);

        try
        {
            var resolved = AppPaths.TryResolvePortableAppDataRoot(root);

            Assert.Equal(portableDataRoot, resolved);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

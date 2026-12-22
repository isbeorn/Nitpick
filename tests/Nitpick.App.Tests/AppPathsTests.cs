using NUnit.Framework;

namespace Nitpick.App.Tests;

public sealed class AppPathsTests
{
    [TestCase(true)]
    [TestCase(false)]
    public void FindRoot_InstalledApp_IsAboveTheReplacedFolder(bool isInstalled)
    {
        string root = Directory.CreateTempSubdirectory("nitpick-tests").FullName;
        try
        {
            string current = Directory.CreateDirectory(Path.Combine(root, "current")).FullName;
            if (isInstalled)
                File.WriteAllText(Path.Combine(root, "Update.exe"), "");

            Assert.That(AppPaths.FindRoot(current + Path.DirectorySeparatorChar), Is.EqualTo(isInstalled ? root : current));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

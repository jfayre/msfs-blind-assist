using System.Text;
using System.Text.Json;
using MSFSBlindAssist.Database;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Patching
{
    /// <summary>
    /// BA's display reader package for the iniBuilds Global 6000 (docs/global-6000.md, "The FMS window").
    /// The Global's display units run ini-g6000-du.js, which the Coherent debugger does not reliably
    /// list; this Community package overrides the display's HTML with iniBuilds' own template plus one
    /// script, BA's loader, which answers over the aircraft's synced EventBus. The loader holds no reader
    /// logic: BA sends the FMS reader over the bus, so only a loader change needs a new
    /// <see cref="Version"/> (and the simulator restart that loading a package takes).
    /// The files ship in BA's output under Resources\G6000DuBridge.
    /// </summary>
    public static class Global6000DuBridgePackage
    {
        public const string FolderName = "zzz-msfsba-g6000-du-bridge";
        public const string VersionFileName = "msfsba-version.txt";
        public const int Version = 2;

        public enum PackageState { Missing, Outdated, Current }

        /// <summary>The package as shipped with BA.</summary>
        public static string SourceDirectory => Path.Combine(AppContext.BaseDirectory, "Resources", "G6000DuBridge");

        /// <summary>Missing, an older version (the prototype has no version file), or this one.</summary>
        public static PackageState GetState(string communityPath)
        {
            string dir = Path.Combine(communityPath, FolderName);
            if (!Directory.Exists(dir)) return PackageState.Missing;
            try
            {
                string file = Path.Combine(dir, VersionFileName);
                if (File.Exists(file) && int.TryParse(File.ReadAllText(file).Trim(), System.Globalization.NumberStyles.Integer,
                        System.Globalization.CultureInfo.InvariantCulture, out int v) && v >= Version)
                    return PackageState.Current;
            }
            catch (Exception ex) { Log.Debug("Patching", $"Global 6000 display package version unreadable: {ex.Message}"); }
            return PackageState.Outdated;
        }

        /// <summary>
        /// Copies the package from <paramref name="sourceDir"/> into the Community folder, replacing any
        /// older copy whole, and writes its layout.json. The new copy is built beside the old one first,
        /// so a failure leaves the old package as it was.
        /// </summary>
        public static bool Install(string communityPath, string sourceDir)
        {
            if (!Directory.Exists(sourceDir)) return false;
            string target = Path.Combine(communityPath, FolderName);
            string staging = target + ".new";
            try
            {
                if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
                CopyTree(sourceDir, staging);
                File.WriteAllText(Path.Combine(staging, "layout.json"), BuildLayout(staging), new UTF8Encoding(false));
                if (Directory.Exists(target)) Directory.Delete(target, recursive: true);
                Directory.Move(staging, target);
                return true;
            }
            catch (Exception ex)
            {
                Log.Warn("Patching", $"Could not install the Global 6000 display package: {ex.Message}");
                try { if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true); } catch { }
                return false;
            }
        }

        /// <summary>The MSFS 2024 Community folder (the Global is a 2024 aircraft), or null.</summary>
        public static string? FindCommunityFolder()
        {
            var paths = MsfsPackagesLocator.TryGetCommunityPaths("FS2024", out _);
            foreach (string p in paths)
                if (string.Equals(Path.GetFileName(p.TrimEnd('\\', '/')), "Community", StringComparison.OrdinalIgnoreCase)) return p;
            if (paths.Count > 0) return paths[0];
            return EFBModPackageManager.FindCommunityFolderPath();
        }

        private static void CopyTree(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (string dir in Directory.GetDirectories(from, "*", SearchOption.AllDirectories))
                Directory.CreateDirectory(Path.Combine(to, Path.GetRelativePath(from, dir)));
            foreach (string file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
            {
                if (string.Equals(Path.GetFileName(file), "layout.json", StringComparison.OrdinalIgnoreCase)) continue;
                File.Copy(file, Path.Combine(to, Path.GetRelativePath(from, file)), overwrite: true);
            }
        }

        // MSFS reads a package's files from its layout.json: every file but layout.json itself.
        private static string BuildLayout(string root)
        {
            var content = Directory.GetFiles(root, "*", SearchOption.AllDirectories)
                .Where(f => !string.Equals(Path.GetFileName(f), "layout.json", StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => f, StringComparer.Ordinal)
                .Select(f => new
                {
                    path = Path.GetRelativePath(root, f).Replace('\\', '/'),
                    size = new FileInfo(f).Length,
                    date = File.GetLastWriteTimeUtc(f).ToFileTimeUtc()
                });
            return JsonSerializer.Serialize(new { content }, new JsonSerializerOptions { WriteIndented = true });
        }
    }
}

using System.Text;
using System.Text.Json;
using MSFSBlindAssist.Database;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Patching
{
    /// <summary>
    /// BA's display reader package for the iniBuilds Global 6000 (docs/global-6000.md, "The FMS window").
    /// The Global's display units run ini-g6000-du.js, which the Coherent debugger does not list (still
    /// so on aircraft 1.0.3); this Community package overrides the display's HTML with iniBuilds' own
    /// page, read from the installed aircraft (<see cref="Global6000DuTemplate"/>), plus one script, BA's
    /// loader, which answers over the aircraft's synced EventBus. The loader holds no reader
    /// logic: BA sends the FMS reader over the bus, so only a loader change needs a new
    /// <see cref="Version"/> (and the simulator restart that loading a package takes).
    /// The files ship in BA's output under Resources\G6000DuBridge.
    /// </summary>
    public static class Global6000DuBridgePackage
    {
        public const string FolderName = "zzz-msfsba-g6000-du-bridge";
        public const string VersionFileName = "msfsba-version.txt";
        // 3: the loader also goes into the EMS (ini-g6000-ems.html) and answers there on its own topics.
        public const int Version = 3;

        public enum PackageState { Missing, Outdated, Current }

        /// <summary>The package as shipped with BA.</summary>
        public static string SourceDirectory => Path.Combine(AppContext.BaseDirectory, "Resources", "G6000DuBridge");

        /// <summary>The display page inside the package, over the aircraft's own.</summary>
        public static readonly string PageRelativePath =
            Path.Combine("html_ui", "pages", "vcockpit", "instruments", "ini-g6000-du", "ini-g6000-du.html");

        /// <summary>The EMS page inside the package, over the aircraft's own.</summary>
        public static readonly string EmsPageRelativePath =
            Path.Combine("html_ui", "pages", "vcockpit", "instruments", "ini-g6000-ems", "ini-g6000-ems.html");

        /// <summary>
        /// Missing, an older version (the prototype has no version file), or this one. With
        /// <paramref name="expectedPage"/> (<see cref="Global6000DuTemplate.BuildPage"/>) or
        /// <paramref name="expectedEmsPage"/> (<see cref="Global6000DuTemplate.BuildEmsPage"/>), a package whose
        /// page differs from it is Outdated too: the aircraft was updated since the install.
        /// </summary>
        public static PackageState GetState(string communityPath, string? expectedPage = null, string? expectedEmsPage = null)
        {
            string dir = Path.Combine(communityPath, FolderName);
            if (!Directory.Exists(dir)) return PackageState.Missing;
            try
            {
                string file = Path.Combine(dir, VersionFileName);
                if (File.Exists(file) && int.TryParse(File.ReadAllText(file).Trim(), System.Globalization.NumberStyles.Integer,
                        System.Globalization.CultureInfo.InvariantCulture, out int v) && v >= Version)
                {
                    if (PageMatches(dir, PageRelativePath, expectedPage) && PageMatches(dir, EmsPageRelativePath, expectedEmsPage))
                        return PackageState.Current;
                    Log.Info("Patching", "The Global's display or EMS page changed since BA's display package was installed.");
                }
            }
            catch (Exception ex) { Log.Debug("Patching", $"Global 6000 display package unreadable: {ex.Message}"); }
            return PackageState.Outdated;
        }

        // No page to compare goes by the version alone.
        private static bool PageMatches(string dir, string relativePath, string? expected)
        {
            if (expected == null) return true;
            string page = Path.Combine(dir, relativePath);
            return File.Exists(page) && SamePage(File.ReadAllText(page), expected);
        }

        private static bool SamePage(string a, string b)
            => string.Equals(a.Replace("\r\n", "\n").TrimEnd(), b.Replace("\r\n", "\n").TrimEnd(), StringComparison.Ordinal);

        /// <summary>
        /// Removes a staging or old copy left beside the Community folder by an install whose clean-up
        /// failed (a file held open). Best effort; they are outside Community, so the simulator never loads them.
        /// </summary>
        public static void CleanUpLeftovers(string communityPath)
        {
            string aside = Path.GetDirectoryName(Path.GetFullPath(communityPath).TrimEnd('\\', '/')) ?? communityPath;
            foreach (string suffix in new[] { ".msfsba-old", ".msfsba-new" })
            {
                string dir = Path.Combine(aside, FolderName + suffix);
                try { if (Directory.Exists(dir)) DeleteTree(dir); }
                catch (Exception ex) { Log.Debug("Patching", $"Could not remove {dir}: {ex.Message}"); }
            }
        }

        /// <summary>
        /// Copies the package from <paramref name="sourceDir"/> into the Community folder, replacing any
        /// older copy whole, and writes its layout.json. The new copy is built and the old one set aside
        /// BESIDE the Community folder (same drive, so each step is a rename; never inside it, where MSFS
        /// would load a leftover as a second package). The old copy is renamed away, never deleted in
        /// place: a file held open fails the rename cleanly and leaves the old package whole.
        /// <paramref name="page"/>, the display page built from the installed aircraft, replaces the
        /// shipped copy, and <paramref name="emsPage"/> the EMS's; null keeps the shipped copy.
        /// </summary>
        public static bool Install(string communityPath, string sourceDir, string? page = null, string? emsPage = null)
        {
            if (!Directory.Exists(sourceDir)) return false;
            string target = Path.Combine(communityPath, FolderName);
            string aside = Path.GetDirectoryName(Path.GetFullPath(communityPath).TrimEnd('\\', '/')) ?? communityPath;
            string staging = Path.Combine(aside, FolderName + ".msfsba-new");
            string backup = Path.Combine(aside, FolderName + ".msfsba-old");
            bool movedOld = false;
            try
            {
                if (Directory.Exists(staging)) DeleteTree(staging);
                if (Directory.Exists(backup)) DeleteTree(backup);
                CopyTree(sourceDir, staging);
                WritePage(staging, PageRelativePath, page);
                WritePage(staging, EmsPageRelativePath, emsPage);
                File.WriteAllText(Path.Combine(staging, "layout.json"), BuildLayout(staging), new UTF8Encoding(false));
                if (Directory.Exists(target)) { Directory.Move(target, backup); movedOld = true; }
                Directory.Move(staging, target);
            }
            catch (Exception ex)
            {
                Log.Warn("Patching", $"Could not install the Global 6000 display package: {ex.Message}");
                try { if (movedOld && !Directory.Exists(target)) Directory.Move(backup, target); }
                catch (Exception restore) { Log.Warn("Patching", $"Could not put the old Global 6000 display package back: {restore.Message}"); }
                try { if (Directory.Exists(staging)) DeleteTree(staging); } catch { }
                return false;
            }
            try { if (Directory.Exists(backup)) DeleteTree(backup); }
            catch (Exception ex) { Log.Debug("Patching", $"Old Global 6000 display package left at {backup}: {ex.Message}"); }
            return true;
        }

        private static void WritePage(string root, string relativePath, string? page)
        {
            if (page == null) return;
            string pagePath = Path.Combine(root, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(pagePath)!);
            File.WriteAllText(pagePath, page, new UTF8Encoding(false));
        }

        // The Store simulator's package folders can carry the read-only mark (measured 2026-12-16 on a
        // leftover copy: every folder read-only and encrypted), which Directory.Delete refuses as "Access
        // denied". Only ever called on BA's own staging and backup copies, never on the live package.
        private static void DeleteTree(string dir)
        {
            var root = new DirectoryInfo(dir);
            foreach (var entry in root.EnumerateFileSystemInfos("*", SearchOption.AllDirectories))
                if ((entry.Attributes & FileAttributes.ReadOnly) != 0) entry.Attributes &= ~FileAttributes.ReadOnly;
            if ((root.Attributes & FileAttributes.ReadOnly) != 0) root.Attributes &= ~FileAttributes.ReadOnly;
            root.Delete(recursive: true);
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

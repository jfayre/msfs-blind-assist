using System.Text;
using System.Text.Json;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Patching
{
    /// <summary>
    /// The display page BA's package puts over the Global's ini-g6000-du.html, and the EMS page over its
    /// ini-g6000-ems.html, each built from the installed aircraft's own page plus BA's loader line
    /// (docs/global-6000.md, "The FMS window" and "The EMS window"). Built afresh at each open, so an iniBuilds update that changes the page only asks for a reinstall and a restart,
    /// never leaves the displays on a stale copy. When the aircraft's files cannot be found or read, the
    /// copy shipped in Resources\G6000DuBridge stays the fallback.
    /// </summary>
    public static class Global6000DuTemplate
    {
        /// <summary>BA's one line: the loader, started after the display's own script.</summary>
        public const string LoaderTag =
            "<script type=\"text/html\" import-script=\"/Pages/VCockpit/Instruments/msfsba-g6000/msfsba-g6000-du-agent.js\"></script>";

        private const string DisplayScript = "/Pages/VCockpit/Instruments/ini-g6000-du/ini-g6000-du.js\"";
        private const string EmsScript = "/Pages/VCockpit/Instruments/ini-g6000-ems/ini-g6000-ems.js\"";
        private const string LoaderScript = "/Pages/VCockpit/Instruments/msfsba-g6000/msfsba-g6000-du-agent.js\"";
        private const string AircraftFolder = "inibuilds-aircraft-glex";
        private const string PagePath = "pages/vcockpit/instruments/ini-g6000-du/ini-g6000-du.html";
        private const string EmsPagePath = "pages/vcockpit/instruments/ini-g6000-ems/ini-g6000-ems.html";

        /// <summary>The aircraft's page with the loader line, or null when the aircraft cannot be read.</summary>
        public static string? BuildPage(string communityPath)
        {
            string? page = FindAircraftPage(communityPath);
            if (page == null) return null;
            string? built = AddLoader(page);
            if (built == null) Log.Warn("Patching", "The Global's display page no longer starts ini-g6000-du.js: using BA's own copy.");
            return built;
        }

        /// <summary>The aircraft's EMS page (ini-g6000-ems.html) with the loader line, or null when it cannot be read.</summary>
        public static string? BuildEmsPage(string communityPath)
        {
            string? page = FindAircraftEmsPage(communityPath);
            if (page == null) return null;
            string? built = AddEmsLoader(page);
            if (built == null) Log.Warn("Patching", "The Global's EMS page no longer starts ini-g6000-ems.js: using BA's own copy.");
            return built;
        }

        /// <summary>
        /// Puts <see cref="LoaderTag"/> on its own line right after the line that imports the display's
        /// script, in the page's own line endings. A page that already loads it is returned as it is; one
        /// that does not import the display script is not one BA knows how to extend (null).
        /// </summary>
        public static string? AddLoader(string page) => AddLoaderAfter(page, DisplayScript);

        /// <summary>As <see cref="AddLoader"/>, after the EMS page's ini-g6000-ems.js import.</summary>
        public static string? AddEmsLoader(string page) => AddLoaderAfter(page, EmsScript);

        private static string? AddLoaderAfter(string page, string script)
        {
            if (page.Contains(LoaderScript, StringComparison.OrdinalIgnoreCase)) return page;
            int at = page.IndexOf(script, StringComparison.OrdinalIgnoreCase);
            if (at < 0) return null;
            string newline = page.Contains("\r\n") ? "\r\n" : "\n";
            int lineEnd = page.IndexOf('\n', at);
            if (lineEnd < 0) return page + newline + LoaderTag;
            int insertAt = lineEnd > 0 && page[lineEnd - 1] == '\r' ? lineEnd - 1 : lineEnd;
            return page.Insert(insertAt, newline + LoaderTag);
        }

        /// <summary>
        /// The installed Global's ini-g6000-du.html: a loose copy in an aircraft folder, else the one in
        /// its html_ui.fsarchive. Looks in Community and in the official folders beside it
        /// (Official2024\OneStore for the Marketplace aircraft). Null when none is found.
        /// </summary>
        public static string? FindAircraftPage(string communityPath) => FindAircraftFile(communityPath, PagePath, "display page");

        /// <summary>The installed Global's ini-g6000-ems.html, found as <see cref="FindAircraftPage"/> finds the display's.</summary>
        public static string? FindAircraftEmsPage(string communityPath) => FindAircraftFile(communityPath, EmsPagePath, "EMS page");

        private static string? FindAircraftFile(string communityPath, string pagePath, string what)
        {
            foreach (string dir in AircraftFolders(communityPath))
            {
                try
                {
                    string loose = Path.Combine(dir, "html_ui", pagePath.Replace('/', Path.DirectorySeparatorChar));
                    if (File.Exists(loose)) return File.ReadAllText(loose);
                    string archive = Path.Combine(dir, "html_ui", "html_ui.fsarchive");
                    if (File.Exists(archive))
                    {
                        string? page = ReadArchiveEntry(archive, pagePath);
                        if (page != null) return page;
                    }
                }
                catch (Exception ex) { Log.Debug("Patching", $"Could not read the Global's {what} in {dir}: {ex.Message}"); }
            }
            Log.Info("Patching", $"The Global's own {what} was not found: using BA's own copy.");
            return null;
        }

        private static IEnumerable<string> AircraftFolders(string communityPath)
        {
            string community = Path.GetFullPath(communityPath).TrimEnd('\\', '/');
            yield return Path.Combine(community, AircraftFolder);
            string? packages = Path.GetDirectoryName(community);
            if (packages == null) yield break;
            foreach (string official in new[] { "Official2024", "Official" })
            {
                string root = Path.Combine(packages, official);
                if (!Directory.Exists(root)) continue;
                string[] stores;
                try { stores = Directory.GetDirectories(root); }
                catch { continue; }
                foreach (string store in stores) yield return Path.Combine(store, AircraftFolder);
            }
        }

        /// <summary>
        /// One file of an MSFS 2024 "RASA" archive as UTF-8 text: the uint32 at byte 12 is the length of a
        /// JSON index starting at byte 32, whose entries give each file's offset past the index. Null when
        /// the file is not such an archive, the entry is missing, or it is stored compressed.
        /// </summary>
        public static string? ReadArchiveEntry(string archivePath, string entryPath)
        {
            try
            {
                using var f = new FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                var header = new byte[32];
                if (f.Read(header, 0, 32) != 32 || Encoding.ASCII.GetString(header, 0, 4) != "RASA") return null;
                long indexLength = BitConverter.ToUInt32(header, 12);
                if (indexLength <= 0 || 32 + indexLength > f.Length) return null;
                var index = new byte[indexLength];
                f.ReadExactly(index);
                using var doc = JsonDocument.Parse(index.AsMemory().TrimEnd((byte)0));
                string wanted = entryPath.Replace('\\', '/');
                foreach (var e in doc.RootElement.GetProperty("fileInfoList").EnumerateArray())
                {
                    string? path = e.GetProperty("path").GetString();
                    if (path == null || !string.Equals(path.Replace('\\', '/'), wanted, StringComparison.OrdinalIgnoreCase)) continue;
                    long offset = e.GetProperty("byteOffset").GetInt64();
                    long size = e.GetProperty("byteSize").GetInt64();
                    if (e.TryGetProperty("uncompressed_size", out var full) && full.GetInt64() != size) return null;
                    long start = 32 + indexLength + offset;
                    if (size < 0 || size > 16 * 1024 * 1024 || start + size > f.Length) return null;
                    var bytes = new byte[size];
                    f.Position = start;
                    f.ReadExactly(bytes);
                    return Encoding.UTF8.GetString(bytes).TrimStart('﻿');
                }
                return null;
            }
            catch (Exception ex)
            {
                Log.Debug("Patching", $"Could not read {entryPath} from {archivePath}: {ex.Message}");
                return null;
            }
        }
    }
}

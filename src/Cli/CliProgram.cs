using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace AutoMediasDownloader
{
    internal static class CliProgram
    {
        private const string WebsiteUrl = "https://gaugoth-corp.pages-perso.free.fr/";
        private const string GitHubRepoUrl = "https://github.com/GauGoth-Corp/Auto-Medias-Downloader";

        [STAThread]
        private static int Main(string[] args)
        {
            Console.InputEncoding = Encoding.UTF8;
            Console.OutputEncoding = Encoding.UTF8;

            if (args == null || args.Length == 0)
            {
                PrintCliHelp();
                return 0;
            }

            bool showHelp = false;
            bool showVersion = false;
            bool showStatus = false;
            bool runUpdate = false;
            bool openFolder = false;
            bool createShortcut = false;
            bool runUninstall = false;
            bool showLicense = false;
            bool launchGui = false;
            bool verbose = false;
            bool acceptLicense = false;
            bool noSubfolder = false;
            bool saveConfig = false;

            string overrideMode = null;
            string overrideFormat = null;
            string overrideOutput = null;
            List<string> targets = new List<string>();

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                switch (arg)
                {
                    case "-h":
                    case "--help":
                        showHelp = true; break;
                    case "-V":
                    case "--version":
                        showVersion = true; break;
                    case "-s":
                    case "--status":
                        showStatus = true; break;
                    case "-u":
                    case "--update":
                        runUpdate = true; break;
                    case "-O":
                    case "--open":
                        openFolder = true; break;
                    case "--shortcut":
                        createShortcut = true; break;
                    case "--uninstall":
                        runUninstall = true; break;
                    case "--license":
                        showLicense = true; break;
                    case "--gui":
                        launchGui = true; break;
                    case "--verbose":
                        verbose = true; break;
                    case "--accept-license":
                        acceptLicense = true; break;
                    case "--no-subfolder":
                        noSubfolder = true; break;
                    case "--save":
                        saveConfig = true; break;
                    case "-a":
                    case "--audio":
                        overrideMode = "audio"; break;
                    case "-v":
                    case "--video":
                        overrideMode = "video"; break;
                    case "-f":
                    case "--format":
                        if (i + 1 >= args.Length) { Console.Error.WriteLine("Missing value for " + arg); return 2; }
                        overrideFormat = args[++i].Trim().ToLowerInvariant();
                        break;
                    case "-o":
                    case "--output":
                    case "--saveto":
                        if (i + 1 >= args.Length) { Console.Error.WriteLine("Missing value for " + arg); return 2; }
                        overrideOutput = args[++i];
                        break;
                    default:
                        if (arg.StartsWith("-"))
                        {
                            WindowsHelper.WriteLineColored("Unknown option: " + arg + " (run 'amd --help')", ConsoleColor.Red);
                            return 2;
                        }
                        targets.Add(arg);
                        break;
                }
            }

            if (showHelp) { PrintCliHelp(); return 0; }
            if (showVersion) { Console.WriteLine("Auto Medias Downloader CLI v" + AppInfo.FullVersion + " (" + AppInfo.ReleaseDate + ")"); return 0; }
            if (showLicense) { PrintCliLicense(); return 0; }

            if (launchGui)
            {
                string guiExe = Path.Combine(ConfigManager.GetAppRoot(), "Auto-Medias-Downloader.exe");
                if (!File.Exists(guiExe))
                {
                    WindowsHelper.WriteLineColored("ERROR: Auto-Medias-Downloader.exe not found next to amd.exe.", ConsoleColor.Red);
                    return 1;
                }
                Process.Start(guiExe, WindowsHelper.JoinArguments(targets));
                return 0;
            }

            AppConfig config = ConfigManager.LoadOrCreate();

            if (runUninstall)
            {
                WindowsHelper.RemoveDesktopShortcut();
                WindowsHelper.RemoveDirectoryFromUserPath(ConfigManager.GetAppRoot());
                string cfg = ConfigManager.GetConfigFilePath();
                if (File.Exists(cfg)) File.Delete(cfg);
                WindowsHelper.WriteLineColored("[OK] Shortcut, user PATH entry, and config.ini removed.", ConsoleColor.Green);
                return 0;
            }

            if (createShortcut)
            {
                string targetExe = Path.Combine(ConfigManager.GetAppRoot(), "Auto-Medias-Downloader.exe");
                if (!File.Exists(targetExe)) targetExe = System.Reflection.Assembly.GetExecutingAssembly().Location;
                string ico = Path.Combine(ConfigManager.GetSourcesDirectory(), "amd-icon.ico");
                bool ok = WindowsHelper.CreateDesktopShortcut(targetExe, ConfigManager.GetAppRoot(), ico);
                WindowsHelper.WriteLineColored(ok ? "[OK] Desktop shortcut created." : "[ERROR] Failed to create shortcut.", ok ? ConsoleColor.Green : ConsoleColor.Red);
                return ok ? 0 : 1;
            }

            if (!config.LicenseAccepted)
            {
                if (acceptLicense)
                {
                    config.LicenseAccepted = true;
                    ConfigManager.Save(config);
                }
                else
                {
                    PrintCliLicense();
                    Console.Write("Accept license terms? (y/n): ");
                    string ans = (Console.ReadLine() ?? string.Empty).Trim().ToLowerInvariant();
                    if (ans != "y" && ans != "yes") return 1;
                    config.LicenseAccepted = true;
                    ConfigManager.Save(config);
                }
            }

            if (!string.IsNullOrEmpty(overrideMode)) config.MediaType = overrideMode;
            if (!string.IsNullOrEmpty(overrideOutput)) config.SavePath = overrideOutput;
            if (noSubfolder) config.PlaylistSubfolder = false;

            if (!string.IsNullOrEmpty(overrideFormat))
            {
                if (overrideFormat == "mp3" || overrideFormat == "m4a" || overrideFormat == "flac" || overrideFormat == "opus" || overrideFormat == "wav")
                {
                    config.MediaType = "audio";
                    config.AudioFormat = overrideFormat;
                }
                else if (overrideFormat == "best" || overrideFormat == "1080p" || overrideFormat == "720p" || overrideFormat == "480p")
                {
                    config.MediaType = "video";
                    config.VideoQuality = overrideFormat;
                }
                else
                {
                    WindowsHelper.WriteLineColored("Invalid format/quality '" + overrideFormat + "'. Use mp3/m4a/flac/opus/wav or best/1080p/720p/480p.", ConsoleColor.Red);
                    return 2;
                }
            }

            if (saveConfig)
            {
                if (!string.IsNullOrEmpty(overrideOutput)) config.SavePathChosen = true;
                ConfigManager.Save(config);
            }

            if (openFolder)
            {
                return WindowsHelper.OpenFolderInExplorer(config.SavePath) ? 0 : 1;
            }

            if (showStatus)
            {
                PrintStatus(config);
                return 0;
            }

            ToolPaths tools = DownloaderService.GetToolPaths();
            if (!tools.AreRequiredToolsReady)
            {
                WindowsHelper.WriteLineColored("ERROR: yt-dlp.exe and/or ffmpeg.exe missing in " + ConfigManager.GetSourcesDirectory(), ConsoleColor.Red);
                return 1;
            }

            if (runUpdate)
            {
                WindowsHelper.WriteLineColored("Updating yt-dlp...", ConsoleColor.Cyan);
                OperationResult upRes = DownloaderService.UpdateYtDlp(tools, BuildCliCallbacks(verbose));
                if (upRes.ExitCode == 0)
                {
                    WindowsHelper.WriteLineColored("[OK] yt-dlp is up to date.", ConsoleColor.Green);
                    return 0;
                }
                WindowsHelper.WriteLineColored("[ERROR] " + upRes.ErrorMessage, ConsoleColor.Red);
                return 1;
            }

            if (targets.Count == 0)
            {
                if (saveConfig)
                {
                    WindowsHelper.WriteLineColored("[OK] Settings saved.", ConsoleColor.Green);
                    return 0;
                }
                PrintCliHelp();
                return 0;
            }

            if (!Directory.Exists(config.SavePath))
            {
                Directory.CreateDirectory(config.SavePath);
            }

            Console.CancelKeyPress += delegate(object s, ConsoleCancelEventArgs e)
            {
                e.Cancel = true;
                DownloaderService.CancelCurrentOperation();
            };

            int overallCode = 0;
            for (int i = 0; i < targets.Count; i++)
            {
                int code = ProcessTarget(config, tools, targets[i], verbose);
                if (code != 0) overallCode = code;
            }
            return overallCode;
        }

        private static int ProcessTarget(AppConfig config, ToolPaths tools, string rawTarget, bool verbose)
        {
            InputKind kind = DownloaderService.ClassifyInput(rawTarget);
            if (kind == InputKind.Invalid)
            {
                WindowsHelper.WriteLineColored("[ERROR] Invalid URL, YouTube ID, or .txt path: " + rawTarget, ConsoleColor.Red);
                return 2;
            }
            if (kind == InputKind.MissingBatchFile)
            {
                WindowsHelper.WriteLineColored("[ERROR] Batch file not found: " + rawTarget, ConsoleColor.Red);
                return 2;
            }

            if (kind == InputKind.LocalBatchFile || kind == InputKind.RemoteBatchUrl)
            {
                List<string> lines = DownloaderService.LoadBatchEntries(rawTarget, kind == InputKind.RemoteBatchUrl);
                int code = 0;
                for (int i = 0; i < lines.Count; i++)
                {
                    if (ProcessTarget(config, tools, lines[i], verbose) != 0) code = 1;
                }
                return code;
            }

            if (kind == InputKind.StreamingServiceUrl)
            {
                ResolvedCollection col = StreamingResolver.ResolveStreamingInput(rawTarget);
                string folder = config.SavePath;
                if (col.IsPlaylistOrAlbum && config.PlaylistSubfolder && !string.IsNullOrWhiteSpace(col.CollectionTitle))
                {
                    string safe = Sanitize(col.CollectionTitle);
                    if (!string.IsNullOrEmpty(safe))
                    {
                        folder = Path.Combine(config.SavePath, safe);
                        Directory.CreateDirectory(folder);
                    }
                }

                int failed = 0;
                for (int i = 0; i < col.Tracks.Count; i++)
                {
                    string q = StreamingResolver.FormatQuery(col.Tracks[i]);
                    WindowsHelper.WriteLineColored("[" + (i + 1) + "/" + col.Tracks.Count + "] " + col.PlatformName + " -> " + q, ConsoleColor.Cyan);
                    YouTubeCandidate match = StreamingResolver.FindBestYouTubeMatch(col.Tracks[i]);
                    string ytTarget = (match != null && !string.IsNullOrEmpty(match.Url)) ? match.Url : ("ytsearch1:" + q);
                    OperationResult r = DownloaderService.DownloadTarget(config, tools, ytTarget, false, folder, BuildCliCallbacks(verbose));
                    ClearProgressLine();
                    if (r.ExitCode != 0)
                    {
                        failed++;
                        WindowsHelper.WriteLineColored("  [ERROR] " + r.ErrorMessage, ConsoleColor.Red);
                    }
                }
                return failed == 0 ? 0 : 1;
            }

            OperationResult res = DownloaderService.DownloadTarget(config, tools, rawTarget, null, null, BuildCliCallbacks(verbose));
            ClearProgressLine();
            if (res.ExitCode == 0)
            {
                WindowsHelper.WriteLineColored("[OK] Saved to " + config.SavePath, ConsoleColor.Green);
                return 0;
            }
            WindowsHelper.WriteLineColored("[ERROR] " + res.ErrorMessage, ConsoleColor.Red);
            return 1;
        }

        private static DownloadCallbacks BuildCliCallbacks(bool verbose)
        {
            DownloadCallbacks cb = new DownloadCallbacks();
            cb.VerboseRawLogs = verbose;
            cb.OnStage = delegate(string stage)
            {
                ClearProgressLine();
                WindowsHelper.WriteLineColored("  -> " + stage, ConsoleColor.Gray);
            };
            cb.OnProgress = delegate(DownloadProgressInfo p)
            {
                if (Console.IsOutputRedirected) return;
                string bar = BuildAsciiBar(p.Percent);
                string pct = p.Percent.HasValue ? p.Percent.Value.ToString("0.0") + "%" : "...";
                string text = string.Format("\r  {0} {1,6} | {2} | {3} | ETA {4}", bar, pct, p.TotalText, p.SpeedText, p.EtaText);
                if (text.Length < 78) text = text.PadRight(78);
                Console.Write(text);
            };
            cb.OnRawLog = delegate(string line)
            {
                ClearProgressLine();
                Console.WriteLine("  [raw] " + line);
            };
            return cb;
        }

        private static string BuildAsciiBar(double? percent)
        {
            const int width = 20;
            if (!percent.HasValue) return "[....................]";
            int filled = (int)Math.Round((percent.Value / 100.0) * width);
            if (filled < 0) filled = 0;
            if (filled > width) filled = width;
            return "[" + new string('#', filled) + new string('-', width - filled) + "]";
        }

        private static void ClearProgressLine()
        {
            if (!Console.IsOutputRedirected)
            {
                Console.Write("\r" + new string(' ', 79) + "\r");
            }
        }

        private static void PrintStatus(AppConfig config)
        {
            ToolPaths t = DownloaderService.GetToolPaths();
            Console.WriteLine("Auto Medias Downloader v" + AppInfo.FullVersion + " (" + AppInfo.ReleaseDate + ")");
            Console.WriteLine("  Mode       : " + config.MediaType + " (audio=" + config.AudioFormat + ", video=" + config.VideoQuality + ")");
            Console.WriteLine("  SavePath   : " + config.SavePath);
            Console.WriteLine("  In PATH    : " + (WindowsHelper.IsDirectoryInUserPath(ConfigManager.GetAppRoot()) ? "Yes" : "No"));
            Console.WriteLine("  yt-dlp     : " + DownloaderService.GetToolVersion(t.YtDlpPath, "--version"));
            Console.WriteLine("  ffmpeg     : " + (t.FfmpegPath ?? "Missing"));
            Console.WriteLine("  deno       : " + (string.IsNullOrEmpty(t.DenoPath) ? "Missing (optional)" : DownloaderService.GetToolVersion(t.DenoPath, "--version")));
        }

        private static void PrintCliHelp()
        {
            WindowsHelper.WriteLineColored("Auto Medias Downloader CLI (v" + AppInfo.DisplayVersion + ") - GauGoth Corp.", ConsoleColor.Cyan);
            Console.WriteLine("Usage: amd [OPTIONS] [URL | ID | BATCH_FILE.txt ...]");
            Console.WriteLine();
            Console.WriteLine("Options:");
            Console.WriteLine("  -a, --audio             Download in audio mode");
            Console.WriteLine("  -v, --video             Download in video mode");
            Console.WriteLine("  -f, --format <FMT>      Audio (mp3|m4a|flac|opus|wav) or Video (best|1080p|720p|480p)");
            Console.WriteLine("  -o, --output <DIR>      Custom output directory (alias: --saveto)");
            Console.WriteLine("      --no-subfolder      Do not create playlist subfolders");
            Console.WriteLine("      --save              Persist -a/-v/-f/-o options into amd\\config.ini");
            Console.WriteLine("  -u, --update            Update yt-dlp.exe");
            Console.WriteLine("  -s, --status            Show settings and tool versions (yt-dlp, ffmpeg, deno)");
            Console.WriteLine("  -O, --open              Open save folder in Explorer");
            Console.WriteLine("      --shortcut          Create Desktop shortcut");
            Console.WriteLine("      --uninstall         Remove shortcut, user PATH entry, and config.ini");
            Console.WriteLine("      --gui               Launch the graphical dark window (Auto-Medias-Downloader.exe)");
            Console.WriteLine("      --verbose           Show raw yt-dlp output lines");
            Console.WriteLine("      --accept-license    Accept license automatically for scripting");
            Console.WriteLine("      --license           Display license summary");
            Console.WriteLine("  -V, --version           Show version");
            Console.WriteLine("  -h, --help              Show this help");
            Console.WriteLine();
            Console.WriteLine("Examples:");
            Console.WriteLine("  amd -u");
            Console.WriteLine("  amd -a -f flac \"https://open.spotify.com/track/4PTG3Z6ehGkBFwjybzWkR8\"");
            Console.WriteLine("  amd -v -f 1080p -o \"D:\\Videos\" dQw4w9WgXcQ");
            Console.WriteLine("  amd \"https://example.com/my-playlist.txt\"");
            Console.WriteLine();
            Console.WriteLine("Tip: Run 'Auto-Medias-Downloader.exe' (or 'amd --gui') to open the dark GUI window.");
        }

        private static void PrintCliLicense()
        {
            Console.WriteLine("Auto Medias Downloader v" + AppInfo.DisplayVersion + " (" + AppInfo.ReleaseDate + ")");
            Console.WriteLine("Copyright (c) 2021-" + AppInfo.CopyrightYear + " GauGoth Corp. All rights reserved.");
            Console.WriteLine("Free for personal use on Windows 10/11. Provided AS IS without warranty.");
            Console.WriteLine("Website: " + WebsiteUrl + " | Source: " + GitHubRepoUrl);
        }

        private static string Sanitize(string name)
        {
            char[] inv = Path.GetInvalidFileNameChars();
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < name.Length; i++) sb.Append(Array.IndexOf(inv, name[i]) >= 0 ? '_' : name[i]);
            return sb.ToString().Trim().Trim('.');
        }
    }
}

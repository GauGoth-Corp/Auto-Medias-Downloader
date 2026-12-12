using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace AutoMediasDownloader
{
    internal enum InputKind
    {
        Invalid,
        MissingBatchFile,
        LocalBatchFile,
        RemoteBatchUrl,
        StreamingServiceUrl,
        WebUrl,
        YouTubeId
    }

    internal sealed class ToolPaths
    {
        public string YtDlpPath;
        public string FfmpegPath;
        public string DenoPath;

        public bool AreRequiredToolsReady
        {
            get { return !string.IsNullOrEmpty(YtDlpPath) && !string.IsNullOrEmpty(FfmpegPath); }
        }
    }

    internal sealed class DownloadProgressInfo
    {
        public double? Percent;
        public string StreamKind;
        public string DownloadedText;
        public string TotalText;
        public string SpeedText;
        public string EtaText;
    }

    internal sealed class OperationResult
    {
        public int ExitCode;
        public bool Cancelled;
        public bool AlreadyDownloaded;
        public string ErrorMessage;
    }

    internal sealed class DownloadCallbacks
    {
        public bool VerboseRawLogs;
        public Action<string> OnStage;
        public Action<DownloadProgressInfo> OnProgress;
        public Action<string> OnRawLog;
    }

    internal static class DownloaderService
    {
        private static readonly object ProcessLock = new object();
        private static Process _activeProcess;
        private static volatile bool _cancelRequested;

        public static string FindTool(string exeName)
        {
            string inSources = Path.Combine(ConfigManager.GetSourcesDirectory(), exeName);
            if (File.Exists(inSources)) return inSources;

            string inRoot = Path.Combine(ConfigManager.GetAppRoot(), exeName);
            if (File.Exists(inRoot)) return inRoot;

            string envPath = Environment.GetEnvironmentVariable("PATH");
            if (!string.IsNullOrEmpty(envPath))
            {
                string[] dirs = envPath.Split(Path.PathSeparator);
                for (int i = 0; i < dirs.Length; i++)
                {
                    string dir = dirs[i].Trim().Trim('"');
                    if (string.IsNullOrEmpty(dir)) continue;
                    try
                    {
                        string candidate = Path.Combine(dir, exeName);
                        if (File.Exists(candidate)) return candidate;
                    }
                    catch { }
                }
            }

            return null;
        }

        public static ToolPaths GetToolPaths()
        {
            ToolPaths paths = new ToolPaths();
            paths.YtDlpPath = FindTool("yt-dlp.exe");
            paths.FfmpegPath = FindTool("ffmpeg.exe");
            paths.DenoPath = FindTool("deno.exe");
            return paths;
        }

        public static string GetToolVersion(string exePath, string versionFlag)
        {
            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath))
            {
                return "Not found";
            }

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = exePath;
                psi.Arguments = versionFlag;
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.CreateNoWindow = true;

                using (Process process = Process.Start(psi))
                {
                    string output = process.StandardOutput.ReadLine();
                    process.WaitForExit(5000);
                    return string.IsNullOrWhiteSpace(output) ? "Unknown" : output.Trim();
                }
            }
            catch
            {
                return "Unknown";
            }
        }

        public static InputKind ClassifyInput(string rawInput)
        {
            if (string.IsNullOrWhiteSpace(rawInput))
            {
                return InputKind.Invalid;
            }

            string cleaned = rawInput.Trim().Trim('"');

            if (StreamingResolver.IsSupportedStreamingUrl(cleaned))
            {
                return InputKind.StreamingServiceUrl;
            }

            Uri uri;
            if (Uri.TryCreate(cleaned, UriKind.Absolute, out uri)
                && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
                && !string.IsNullOrWhiteSpace(uri.Host)
                && (uri.Host.Contains(".") || uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)))
            {
                if (uri.AbsolutePath.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
                {
                    return InputKind.RemoteBatchUrl;
                }
                return InputKind.WebUrl;
            }

            if (cleaned.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
            {
                return File.Exists(cleaned) ? InputKind.LocalBatchFile : InputKind.MissingBatchFile;
            }

            // ID YouTube vidéo (11 car.) ou playlist (PL..., UU..., LL..., FL..., OLAK5uy_...)
            if (Regex.IsMatch(cleaned, @"^[a-zA-Z0-9_-]{11}$") ||
                Regex.IsMatch(cleaned, @"^(PL|UU|LL|FL|OLAK5uy_|RDCLAK5uy_)[a-zA-Z0-9_-]{10,}$"))
            {
                return InputKind.YouTubeId;
            }

            return InputKind.Invalid;
        }

        public static List<string> LoadBatchEntries(string sourcePathOrUrl, bool isRemote)
        {
            string content;
            if (isRemote)
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(sourcePathOrUrl.Trim());
                req.Method = "GET";
                req.UserAgent = "AutoMediasDownloader/" + AppInfo.DisplayVersion;
                req.Timeout = 15000;
                req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;

                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    if (resp.ContentLength > 5 * 1024 * 1024)
                    {
                        throw new InvalidOperationException("Remote .txt file exceeds the 5 MB safety limit.");
                    }
                    using (Stream stream = resp.GetResponseStream())
                    using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                    {
                        content = reader.ReadToEnd();
                    }
                }
            }
            else
            {
                string localPath = sourcePathOrUrl.Trim().Trim('"');
                content = File.ReadAllText(localPath, Encoding.UTF8);
            }

            List<string> entries = new List<string>();
            using (StringReader sr = new StringReader(content))
            {
                string line;
                while ((line = sr.ReadLine()) != null)
                {
                    string trimmed = line.Trim();
                    if (trimmed.Length == 0 || trimmed.StartsWith("#") || trimmed.StartsWith(";"))
                    {
                        continue;
                    }
                    entries.Add(trimmed);
                }
            }
            return entries;
        }

        public static bool IsYouTubeWatchWithPlaylist(string input)
        {
            Uri uri;
            if (!Uri.TryCreate(input.Trim(), UriKind.Absolute, out uri)) return false;

            string host = uri.Host.ToLowerInvariant();
            bool isYouTube = host == "youtube.com" || host.EndsWith(".youtube.com") || host == "youtu.be";
            if (!isYouTube) return false;

            string query = uri.Query;
            return query.IndexOf("list=", StringComparison.OrdinalIgnoreCase) >= 0
                && (query.IndexOf("v=", StringComparison.OrdinalIgnoreCase) >= 0 || host == "youtu.be");
        }

        public static bool LooksLikePlaylist(string input)
        {
            string trimmed = input.Trim();
            if (trimmed.StartsWith("PL", StringComparison.OrdinalIgnoreCase) && trimmed.Length >= 16 && !trimmed.Contains(" "))
            {
                return true;
            }
            string lower = trimmed.ToLowerInvariant();
            return lower.Contains("list=") || lower.Contains("/playlist") || lower.Contains("/sets/") || lower.Contains("/album/");
        }

        public static void CancelCurrentOperation()
        {
            _cancelRequested = true;
            lock (ProcessLock)
            {
                if (_activeProcess != null)
                {
                    try
                    {
                        if (!_activeProcess.HasExited)
                        {
                            _activeProcess.Kill();
                        }
                    }
                    catch { }
                }
            }
        }

        public static OperationResult UpdateYtDlp(ToolPaths tools, DownloadCallbacks callbacks)
        {
            List<string> args = new List<string>();
            args.Add("-U");
            return RunMonitoredYtDlp(tools, args, callbacks, true);
        }

        public static OperationResult DownloadTarget(
            AppConfig config,
            ToolPaths tools,
            string targetOrSearch,
            bool? playlistChoiceOverride,
            string customOutputDirectory,
            DownloadCallbacks callbacks)
        {
            List<string> args = new List<string>();
            args.Add("--newline");
            args.Add("--no-colors");
            args.Add("--progress-template");
            args.Add("download:AMD_PROG|%(progress.status)s|%(progress.downloaded_bytes)s|%(progress.total_bytes)s|%(progress.total_bytes_estimate)s|%(progress.speed)s|%(progress.eta)s|%(info.vcodec)s|%(info.acodec)s");

            string ffmpegDir = Path.GetDirectoryName(tools.FfmpegPath);
            if (!string.IsNullOrEmpty(ffmpegDir))
            {
                args.Add("--ffmpeg-location");
                args.Add(ffmpegDir);
            }

            if (!string.IsNullOrEmpty(tools.DenoPath))
            {
                args.Add("--js-runtimes");
                args.Add("deno:" + tools.DenoPath);
            }

            if (config.MediaType == "audio")
            {
                args.Add("-f");
                args.Add("bestaudio/best");
                args.Add("-x");
                args.Add("--audio-format");
                args.Add(config.AudioFormat);
                args.Add("--embed-metadata");

                if (config.AudioFormat != "wav")
                {
                    args.Add("--embed-thumbnail");
                    args.Add("--convert-thumbnails");
                    args.Add("jpg");
                }
            }
            else
            {
                args.Add("-f");
                args.Add(GetVideoFormatSelector(config.VideoQuality));
                args.Add("--merge-output-format");
                args.Add("mp4");
                args.Add("--embed-metadata");
                args.Add("--embed-thumbnail");
                args.Add("--convert-thumbnails");
                args.Add("jpg");
                args.Add("-S");
                args.Add("ext:mp4:m4a");
            }

            if (playlistChoiceOverride.HasValue)
            {
                args.Add(playlistChoiceOverride.Value ? "--yes-playlist" : "--no-playlist");
            }

            bool isPlaylistDownload =
                (playlistChoiceOverride.HasValue && playlistChoiceOverride.Value) ||
                (!playlistChoiceOverride.HasValue && LooksLikePlaylist(targetOrSearch));

            string baseSaveDir = string.IsNullOrEmpty(customOutputDirectory) ? config.SavePath : customOutputDirectory;
            string outputTemplate = (isPlaylistDownload && config.PlaylistSubfolder && string.IsNullOrEmpty(customOutputDirectory))
                ? Path.Combine(baseSaveDir, "%(playlist_title,Playlist)s", "%(title)s.%(ext)s")
                : Path.Combine(baseSaveDir, "%(title)s.%(ext)s");

            args.Add("-o");
            args.Add(outputTemplate);

            args.Add("--");
            args.Add(targetOrSearch.Trim().Trim('"'));

            return RunMonitoredYtDlp(tools, args, callbacks, false);
        }

        private static OperationResult RunMonitoredYtDlp(
            ToolPaths tools,
            IList<string> args,
            DownloadCallbacks callbacks,
            bool isUpdateMode)
        {
            OperationResult result = new OperationResult();
            List<string> capturedLines = new List<string>();
            object captureLock = new object();
            string lastStage = null;
            _cancelRequested = false;

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = tools.YtDlpPath;
                psi.Arguments = WindowsHelper.JoinArguments(args);
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.StandardOutputEncoding = Encoding.UTF8;
                psi.StandardErrorEncoding = Encoding.UTF8;
                psi.CreateNoWindow = true;
                psi.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";

                // Permet à yt-dlp de détecter deno.exe et ffmpeg.exe dans amd\sources\ sans modifier le PATH global
                string sourcesDir = ConfigManager.GetSourcesDirectory();
                string currentEnvPath = psi.EnvironmentVariables["PATH"] ?? string.Empty;
                if (!string.IsNullOrEmpty(sourcesDir) && Directory.Exists(sourcesDir))
                {
                    psi.EnvironmentVariables["PATH"] = sourcesDir + ";" + currentEnvPath;
                }

                using (Process process = new Process())
                {
                    process.StartInfo = psi;

                    Action<string> handleLine = delegate(string line)
                    {
                        if (string.IsNullOrWhiteSpace(line)) return;

                        if (line.StartsWith("AMD_PROG|", StringComparison.Ordinal))
                        {
                            DownloadProgressInfo prog = ParseProgressTemplate(line);
                            if (prog != null && callbacks != null && callbacks.OnProgress != null)
                            {
                                callbacks.OnProgress(prog);
                            }
                            return;
                        }

                        lock (captureLock)
                        {
                            capturedLines.Add(line);
                        }

                        if (callbacks != null && callbacks.VerboseRawLogs && callbacks.OnRawLog != null)
                        {
                            callbacks.OnRawLog(line);
                        }

                        if (line.IndexOf("has already been downloaded", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            result.AlreadyDownloaded = true;
                        }

                        // Fallback progress regex si un vieil extracteur n'utilise pas le template
                        if (line.StartsWith("[download]", StringComparison.OrdinalIgnoreCase) && line.Contains("%"))
                        {
                            DownloadProgressInfo fallbackProg = ParseClassicProgressLine(line);
                            if (fallbackProg != null && callbacks != null && callbacks.OnProgress != null)
                            {
                                callbacks.OnProgress(fallbackProg);
                                return;
                            }
                        }

                        string stage = isUpdateMode ? DetectUpdateStage(line) : DetectDownloadStage(line);
                        if (!string.IsNullOrEmpty(stage) && stage != lastStage)
                        {
                            lastStage = stage;
                            if (callbacks != null && callbacks.OnStage != null)
                            {
                                callbacks.OnStage(stage);
                            }
                        }
                    };

                    process.OutputDataReceived += delegate(object s, DataReceivedEventArgs e)
                    {
                        if (e.Data != null) handleLine(e.Data);
                    };
                    process.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e)
                    {
                        if (e.Data != null) handleLine(e.Data);
                    };

                    lock (ProcessLock)
                    {
                        _activeProcess = process;
                    }

                    process.Start();
                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();
                    process.WaitForExit();

                    result.ExitCode = process.ExitCode;
                }
            }
            catch (Exception ex)
            {
                result.ExitCode = -1;
                result.ErrorMessage = "Failed to launch yt-dlp.exe: " + ex.Message;
                return result;
            }
            finally
            {
                lock (ProcessLock)
                {
                    _activeProcess = null;
                }
            }

            if (_cancelRequested)
            {
                result.Cancelled = true;
                result.ErrorMessage = "Operation cancelled by user.";
                return result;
            }

            if (result.ExitCode != 0)
            {
                result.ErrorMessage = AnalyzeYtDlpError(capturedLines, result.ExitCode);
            }

            return result;
        }

        private static string DetectUpdateStage(string line)
        {
            if (line.IndexOf("Current version", StringComparison.OrdinalIgnoreCase) >= 0) return line.Trim();
            if (line.IndexOf("Updating to", StringComparison.OrdinalIgnoreCase) >= 0) return "Downloading new yt-dlp release...";
            if (line.IndexOf("up to date", StringComparison.OrdinalIgnoreCase) >= 0) return "yt-dlp is already up to date.";
            if (line.IndexOf("Updated yt-dlp", StringComparison.OrdinalIgnoreCase) >= 0) return line.Trim();
            return null;
        }

        private static string DetectDownloadStage(string line)
        {
            if (line.IndexOf("Extracting URL", StringComparison.OrdinalIgnoreCase) >= 0 ||
                line.IndexOf("Downloading webpage", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "Fetching media information...";
            }
            if (line.IndexOf("Downloading video thumbnail", StringComparison.OrdinalIgnoreCase) >= 0 ||
                line.StartsWith("[ThumbnailsConvertor]", StringComparison.OrdinalIgnoreCase))
            {
                return "Downloading & preparing cover art...";
            }
            if (line.IndexOf("has already been downloaded", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "Media already exists in save folder (skipped).";
            }
            if (line.StartsWith("[ExtractAudio]", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("[Merger]", StringComparison.OrdinalIgnoreCase))
            {
                return "Converting & merging media (ffmpeg)...";
            }
            if (line.StartsWith("[Metadata]", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("[EmbedThumbnail]", StringComparison.OrdinalIgnoreCase))
            {
                return "Embedding metadata & cover art...";
            }
            return null;
        }

        private static DownloadProgressInfo ParseProgressTemplate(string line)
        {
            // Format: AMD_PROG|status|downloaded|total|estimate|speed|eta|vcodec|acodec
            string[] p = line.Split('|');
            if (p.Length < 9) return null;

            DownloadProgressInfo info = new DownloadProgressInfo();
            string status = p[1].Trim();

            double downloaded = ParseDoubleOrNa(p[2]);
            double total = ParseDoubleOrNa(p[3]);
            if (double.IsNaN(total) || total <= 0) total = ParseDoubleOrNa(p[4]);
            double speed = ParseDoubleOrNa(p[5]);
            double eta = ParseDoubleOrNa(p[6]);

            string vcodec = p[7].Trim().ToLowerInvariant();
            string acodec = p[8].Trim().ToLowerInvariant();

            if (vcodec != "none" && vcodec != "na" && acodec == "none") info.StreamKind = "Video";
            else if (acodec != "none" && acodec != "na" && vcodec == "none") info.StreamKind = "Audio";
            else info.StreamKind = "Media";

            if (status == "finished")
            {
                info.Percent = 100.0;
            }
            else if (!double.IsNaN(downloaded) && !double.IsNaN(total) && total > 0)
            {
                double pct = (downloaded / total) * 100.0;
                if (pct < 0) pct = 0;
                if (pct > 100) pct = 100;
                info.Percent = pct;
            }

            info.DownloadedText = double.IsNaN(downloaded) ? "?" : FormatBytes(downloaded);
            info.TotalText = (double.IsNaN(total) || total <= 0) ? "?" : FormatBytes(total);
            info.SpeedText = (double.IsNaN(speed) || speed <= 0) ? "--" : (FormatBytes(speed) + "/s");
            info.EtaText = (double.IsNaN(eta) || eta < 0) ? "--:--" : FormatEta((int)Math.Round(eta));

            return info;
        }

        private static DownloadProgressInfo ParseClassicProgressLine(string line)
        {
            Match m = Regex.Match(line, @"\[download\]\s+(\d+(?:\.\d+)?)%\s+of\s+~?\s*([^\s]+)(?:\s+at\s+([^\s]+))?(?:\s+ETA\s+([^\s]+))?");
            if (!m.Success) return null;

            double pct;
            DownloadProgressInfo info = new DownloadProgressInfo();
            info.StreamKind = "Media";
            if (double.TryParse(m.Groups[1].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out pct))
            {
                info.Percent = pct;
            }
            info.TotalText = m.Groups[2].Value;
            info.DownloadedText = "";
            info.SpeedText = m.Groups[3].Success ? m.Groups[3].Value : "--";
            info.EtaText = m.Groups[4].Success ? m.Groups[4].Value : "--:--";
            return info;
        }

        private static double ParseDoubleOrNa(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw) || raw.Equals("NA", StringComparison.OrdinalIgnoreCase))
            {
                return double.NaN;
            }
            double val;
            return double.TryParse(raw.Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out val) ? val : double.NaN;
        }

        private static string FormatBytes(double bytes)
        {
            string[] units = { "B", "KiB", "MiB", "GiB" };
            int idx = 0;
            while (bytes >= 1024.0 && idx < units.Length - 1)
            {
                bytes /= 1024.0;
                idx++;
            }
            return bytes.ToString(idx == 0 ? "0" : "0.00", CultureInfo.InvariantCulture) + " " + units[idx];
        }

        private static string FormatEta(int seconds)
        {
            if (seconds < 0) return "--:--";
            int h = seconds / 3600;
            int m = (seconds % 3600) / 60;
            int s = seconds % 60;
            return (h > 0)
                ? string.Format("{0:00}:{1:00}:{2:00}", h, m, s)
                : string.Format("{0:00}:{1:00}", m, s);
        }

        private static string AnalyzeYtDlpError(IList<string> lines, int exitCode)
        {
            string joined = string.Join("\n", lines);
            string firstErrorLine = null;
            for (int i = 0; i < lines.Count; i++)
            {
                if (lines[i].TrimStart().StartsWith("ERROR:", StringComparison.OrdinalIgnoreCase))
                {
                    firstErrorLine = lines[i].Trim();
                    break;
                }
            }

            if (ContainsAny(joined, "Video unavailable", "This video is not available", "has been removed"))
                return "Unavailable: This media has been removed or is not available in your country.";

            if (ContainsAny(joined, "Private video", "This video is private"))
                return "Private media: This video is private and cannot be downloaded.";

            if (ContainsAny(joined, "Sign in to confirm you're not a bot", "Sign in to confirm your age", "cookies"))
                return "Access blocked by platform (anti-bot check, sign-in, or age restriction).";

            if (ContainsAny(joined, "Members-only", "Join this channel"))
                return "Restricted: This content is reserved for channel members / subscribers.";

            if (ContainsAny(joined, "HTTP Error 403", "403: Forbidden"))
                return "Forbidden (HTTP 403): Access denied by server. Try running 'update' to refresh yt-dlp.";

            if (ContainsAny(joined, "HTTP Error 429", "Too Many Requests", "rate limit"))
                return "Rate limited (HTTP 429): Too many requests sent. Wait a few minutes before trying again.";

            if (ContainsAny(joined, "HTTP Error 404", "404: Not Found"))
                return "Not found (HTTP 404): This URL no longer exists.";

            if (ContainsAny(joined, "Unsupported URL"))
                return "Unsupported URL: This link or website is not supported by yt-dlp.";

            if (ContainsAny(joined, "NameResolutionError", "getaddrinfo failed", "timed out", "Unable to download webpage", "ConnectionRefusedError"))
                return "Network error: Could not connect to the server. Check your internet connection, DNS, or VPN.";

            if (ContainsAny(joined, "No space left on device", "PermissionError", "Access is denied"))
                return "Disk error: Not enough free disk space or write permission denied in your save folder.";

            if (ContainsAny(joined, "ffmpeg not found", "ffprobe and ffmpeg not found", "Postprocessing"))
                return "Conversion failed (ffmpeg): Verify that ffmpeg.exe in amd\\sources\\ is intact.";

            if (!string.IsNullOrEmpty(firstErrorLine))
                return firstErrorLine;

            return "Operation failed (yt-dlp exit code " + exitCode + "). Enable 'Show Raw Logs' or '--verbose' for full details.";
        }

        private static bool ContainsAny(string source, params string[] needles)
        {
            for (int i = 0; i < needles.Length; i++)
            {
                if (source.IndexOf(needles[i], StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }
            return false;
        }

        private static string GetVideoFormatSelector(string videoQuality)
        {
            switch (videoQuality)
            {
                case "1080p":
                    return "bestvideo[height<=1080][ext=mp4]+bestaudio[ext=m4a]/bestvideo[height<=1080]+bestaudio/best[height<=1080]/best";
                case "720p":
                    return "bestvideo[height<=720][ext=mp4]+bestaudio[ext=m4a]/bestvideo[height<=720]+bestaudio/best[height<=720]/best";
                case "480p":
                    return "bestvideo[height<=480][ext=mp4]+bestaudio[ext=m4a]/bestvideo[height<=480]+bestaudio/best[height<=480]/best";
                default:
                    return "bestvideo[ext=mp4]+bestaudio[ext=m4a]/bestvideo+bestaudio/best[ext=mp4]/best";
            }
        }
    }
}
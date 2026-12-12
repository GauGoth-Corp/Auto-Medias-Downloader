using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace AutoMediasDownloader
{
    internal static class DownloaderService
    {
        /// <summary>
        /// Cherche d'abord un outil dans amd\sources\, puis à côté de l'exécutable,
        /// puis dans le PATH système (aucun droit admin requis).
        /// </summary>
        public static string FindTool(string exeName)
        {
            string inSources = Path.Combine(ConfigManager.GetSourcesDirectory(), exeName);
            if (File.Exists(inSources))
            {
                return inSources;
            }

            string inRoot = Path.Combine(ConfigManager.GetAppRoot(), exeName);
            if (File.Exists(inRoot))
            {
                return inRoot;
            }

            string envPath = Environment.GetEnvironmentVariable("PATH");
            if (!string.IsNullOrEmpty(envPath))
            {
                string[] dirs = envPath.Split(Path.PathSeparator);
                for (int i = 0; i < dirs.Length; i++)
                {
                    string dir = dirs[i].Trim().Trim('"');
                    if (string.IsNullOrEmpty(dir))
                    {
                        continue;
                    }

                    try
                    {
                        string candidate = Path.Combine(dir, exeName);
                        if (File.Exists(candidate))
                        {
                            return candidate;
                        }
                    }
                    catch
                    {
                        // Ignore une entrée PATH invalide
                    }
                }
            }

            return null;
        }

        public static bool AreToolsReady(out string ytDlpPath, out string ffmpegPath)
        {
            ytDlpPath = FindTool("yt-dlp.exe");
            ffmpegPath = FindTool("ffmpeg.exe");
            return !string.IsNullOrEmpty(ytDlpPath) && !string.IsNullOrEmpty(ffmpegPath);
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

        public static int UpdateYtDlp(string ytDlpPath)
        {
            List<string> args = new List<string>();
            args.Add("-U");
            return RunInteractiveProcess(ytDlpPath, args);
        }

        public static bool IsYouTubeWatchWithPlaylist(string input)
        {
            Uri uri;
            if (!Uri.TryCreate(input.Trim(), UriKind.Absolute, out uri))
            {
                return false;
            }

            string host = uri.Host.ToLowerInvariant();
            bool isYouTube = host == "youtube.com" || host.EndsWith(".youtube.com") || host == "youtu.be";
            if (!isYouTube)
            {
                return false;
            }

            string query = uri.Query;
            bool hasList = query.IndexOf("list=", StringComparison.OrdinalIgnoreCase) >= 0;
            bool hasVideo = query.IndexOf("v=", StringComparison.OrdinalIgnoreCase) >= 0 || host == "youtu.be";

            return hasList && hasVideo;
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

        public static bool TryResolveBatchFile(string rawInput, out string resolvedPath)
        {
            resolvedPath = null;
            if (string.IsNullOrWhiteSpace(rawInput))
            {
                return false;
            }

            string cleaned = rawInput.Trim().Trim('"');
            if (cleaned.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) && File.Exists(cleaned))
            {
                resolvedPath = cleaned;
                return true;
            }

            return false;
        }

        public static int Download(
            AppConfig config,
            string ytDlpPath,
            string ffmpegPath,
            string rawInput,
            bool? playlistChoiceOverride)
        {
            return Download(config, ytDlpPath, ffmpegPath, rawInput, playlistChoiceOverride, null);
        }

        public static int Download(
            AppConfig config,
            string ytDlpPath,
            string ffmpegPath,
            string rawInput,
            bool? playlistChoiceOverride,
            string customOutputDirectory)
        {
            List<string> args = new List<string>();

            // Indique explicitement à yt-dlp où trouver ffmpeg.exe sans toucher au PATH système
            string ffmpegDir = Path.GetDirectoryName(ffmpegPath);
            if (!string.IsNullOrEmpty(ffmpegDir))
            {
                args.Add("--ffmpeg-location");
                args.Add(ffmpegDir);
            }

            if (config.MediaType == "audio")
            {
                args.Add("-f");
                args.Add("bestaudio/best");
                args.Add("-x");
                args.Add("--audio-format");
                args.Add(config.AudioFormat);
                args.Add("--embed-metadata");

                // Le conteneur WAV ne supporte pas les miniatures intégrées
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

            string batchFile;
            bool isBatchFile = TryResolveBatchFile(rawInput, out batchFile);

            bool isPlaylistDownload = !isBatchFile && (
                (playlistChoiceOverride.HasValue && playlistChoiceOverride.Value) ||
                (!playlistChoiceOverride.HasValue && LooksLikePlaylist(rawInput)));

            string baseSaveDir = string.IsNullOrEmpty(customOutputDirectory) ? config.SavePath : customOutputDirectory;
            string outputTemplate = (isPlaylistDownload && config.PlaylistSubfolder && string.IsNullOrEmpty(customOutputDirectory))
                ? Path.Combine(baseSaveDir, "%(playlist_title,Playlist)s", "%(title)s.%(ext)s")
                : Path.Combine(baseSaveDir, "%(title)s.%(ext)s");

            args.Add("-o");
            args.Add(outputTemplate);

            if (isBatchFile)
            {
                args.Add("-a");
                args.Add(batchFile);
            }
            else
            {
                // "--" empêche yt-dlp d'interpréter un ID commençant par '-' comme une option CLI
                args.Add("--");
                args.Add(rawInput.Trim());
            }

            return RunInteractiveProcess(ytDlpPath, args);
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

        private static int RunInteractiveProcess(string exePath, IList<string> args)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = exePath;
                psi.Arguments = WindowsHelper.JoinArguments(args);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = false;

                using (Process process = Process.Start(psi))
                {
                    process.WaitForExit();
                    return process.ExitCode;
                }
            }
            catch (Exception ex)
            {
                WindowsHelper.WriteLineColored("ERROR: Failed to run process: " + ex.Message, ConsoleColor.Red);
                return -1;
            }
        }
    }
}
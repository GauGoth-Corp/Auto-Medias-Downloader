using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace AutoMediasDownloader
{
    internal sealed class AppConfig
    {
        public bool LicenseAccepted;
        public string SavePath;
        public bool SavePathChosen;
        public string MediaType;
        public string AudioFormat;
        public string VideoQuality;
        public bool PlaylistSubfolder;
        public bool InstallChecked;
        public bool UserPathPrompted;

        public AppConfig()
        {
            LicenseAccepted = false;
            SavePath = Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
            if (string.IsNullOrEmpty(SavePath))
            {
                SavePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Music");
            }
            SavePathChosen = false;
            MediaType = "audio";
            AudioFormat = "mp3";
            VideoQuality = "best";
            PlaylistSubfolder = true;
            InstallChecked = false;
            UserPathPrompted = false;
        }
    }

    internal static class ConfigManager
    {
        private static readonly string[] ValidAudioFormats = { "mp3", "m4a", "flac", "opus", "wav" };
        private static readonly string[] ValidVideoQualities = { "best", "1080p", "720p", "480p" };

        public static string GetAppRoot()
        {
            return AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        public static string GetDataDirectory()
        {
            return Path.Combine(GetAppRoot(), "amd");
        }

        public static string GetSourcesDirectory()
        {
            return Path.Combine(GetDataDirectory(), "sources");
        }

        public static string GetConfigFilePath()
        {
            return Path.Combine(GetDataDirectory(), "config.ini");
        }

        public static void EnsureDirectoriesExist()
        {
            Directory.CreateDirectory(GetDataDirectory());
            Directory.CreateDirectory(GetSourcesDirectory());
        }

        public static AppConfig LoadOrCreate()
        {
            EnsureDirectoriesExist();
            string path = GetConfigFilePath();
            AppConfig config = new AppConfig();

            if (!File.Exists(path))
            {
                Save(config);
                return config;
            }

            Dictionary<string, string> values = ParseIni(path);

            config.LicenseAccepted = ReadBool(values, "LicenseAccepted", false);
            config.SavePathChosen = ReadBool(values, "SavePathChosen", false);
            config.PlaylistSubfolder = ReadBool(values, "PlaylistSubfolder", true);
            config.InstallChecked = ReadBool(values, "InstallChecked", false);
            config.UserPathPrompted = ReadBool(values, "UserPathPrompted", false);

            string savePath;
            if (values.TryGetValue("SavePath", out savePath) && !string.IsNullOrWhiteSpace(savePath))
            {
                config.SavePath = Environment.ExpandEnvironmentVariables(savePath.Trim());
            }

            string mediaType;
            if (values.TryGetValue("MediaType", out mediaType))
            {
                mediaType = mediaType.Trim().ToLowerInvariant();
                if (mediaType == "audio" || mediaType == "video")
                {
                    config.MediaType = mediaType;
                }
            }

            string audioFormat;
            if (values.TryGetValue("AudioFormat", out audioFormat))
            {
                audioFormat = audioFormat.Trim().ToLowerInvariant();
                if (Array.IndexOf(ValidAudioFormats, audioFormat) >= 0)
                {
                    config.AudioFormat = audioFormat;
                }
            }

            string videoQuality;
            if (values.TryGetValue("VideoQuality", out videoQuality))
            {
                videoQuality = videoQuality.Trim().ToLowerInvariant();
                if (Array.IndexOf(ValidVideoQualities, videoQuality) >= 0)
                {
                    config.VideoQuality = videoQuality;
                }
            }

            return config;
        }

        public static void Save(AppConfig config)
        {
            EnsureDirectoriesExist();
            string path = GetConfigFilePath();

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("[General]");
            sb.AppendLine("LicenseAccepted=" + (config.LicenseAccepted ? "true" : "false"));
            sb.AppendLine("SavePathChosen=" + (config.SavePathChosen ? "true" : "false"));
            sb.AppendLine("SavePath=" + config.SavePath);
            sb.AppendLine("MediaType=" + config.MediaType);
            sb.AppendLine("AudioFormat=" + config.AudioFormat);
            sb.AppendLine("VideoQuality=" + config.VideoQuality);
            sb.AppendLine("PlaylistSubfolder=" + (config.PlaylistSubfolder ? "true" : "false"));
            sb.AppendLine("InstallChecked=" + (config.InstallChecked ? "true" : "false"));
            sb.AppendLine("UserPathPrompted=" + (config.UserPathPrompted ? "true" : "false"));

            // UTF-8 sans BOM pour compatibilité maximale avec les éditeurs INI
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }

        private static Dictionary<string, string> ParseIni(string filePath)
        {
            Dictionary<string, string> dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string[] lines = File.ReadAllLines(filePath, Encoding.UTF8);

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line.StartsWith(";") || line.StartsWith("#") || line.StartsWith("["))
                {
                    continue;
                }

                int eqIndex = line.IndexOf('=');
                if (eqIndex <= 0)
                {
                    continue;
                }

                string key = line.Substring(0, eqIndex).Trim();
                string val = line.Substring(eqIndex + 1).Trim();
                dict[key] = val;
            }

            return dict;
        }

        private static bool ReadBool(Dictionary<string, string> values, string key, bool defaultValue)
        {
            string raw;
            if (!values.TryGetValue(key, out raw))
            {
                return defaultValue;
            }
            bool parsed;
            return bool.TryParse(raw.Trim(), out parsed) ? parsed : defaultValue;
        }
    }
}
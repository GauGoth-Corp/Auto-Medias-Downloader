using System;
using System.IO;
using System.Text;

namespace AutoMediasDownloader
{
    internal static class Program
    {
        private const string WebsiteUrl = "https://gaugoth-corp.pages-perso.free.fr/";
        private const string GitHubRepoUrl = "https://github.com/GauGoth-Corp/Auto-Medias-Downloader";
        private const string FeedbackUrl = "https://gaugoth-corp.pages-perso.free.fr/en/credits/contact/?subject=Feedback%20on%20Auto%20Medias%20Downloader%20v2.1";

        [STAThread]
        private static int Main(string[] args)
        {
            Console.InputEncoding = Encoding.UTF8;
            Console.OutputEncoding = Encoding.UTF8;
            Console.Title = "Auto Medias Downloader (v" + AppInfo.DisplayVersion + ") - GauGoth Corp.";

            // Empêche Ctrl+C de fermer brutalement l'application pendant un téléchargement
            Console.CancelKeyPress += delegate(object sender, ConsoleCancelEventArgs e)
            {
                e.Cancel = true;
            };

            PrintHeader();

            AppConfig config = ConfigManager.LoadOrCreate();

            if (!config.LicenseAccepted)
            {
                if (!HandleFirstLicensePrompt(config))
                {
                    return 0;
                }
            }

            if (!EnsureToolsAvailable())
            {
                return 1;
            }

            if (!config.SavePathChosen)
            {
                HandleSaveFolderSelection(config, true);
            }

            if (!config.InstallChecked)
            {
                WindowsHelper.WriteLineColored("Checking for yt-dlp updates before first use...", ConsoleColor.Yellow);
                RunUpdate(config);
                config.InstallChecked = true;
                ConfigManager.Save(config);
            }

            // Prise en charge des URLs ou fichiers .txt passés en arguments (ou glissés sur l'exe)
            if (args != null && args.Length > 0)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    if (!string.IsNullOrWhiteSpace(args[i]))
                    {
                        ProcessDownloadInput(config, args[i]);
                    }
                }
            }

            RunMainLoop(config);
            return 0;
        }

        private static void PrintHeader()
        {
            Console.WriteLine("Copyright (c) 2021-" + AppInfo.CopyrightYear + " GauGoth Corp. All rights reserved.");
            Console.WriteLine("Welcome to Auto Medias Downloader for Windows (v" + AppInfo.DisplayVersion + "). Need help? Type 'help'!");
            WindowsHelper.WriteLineColored(
                "[INFO] To switch between audio and video mode, type \"a\"/\"audio\" or \"v\"/\"video\" respectively.",
                ConsoleColor.Yellow);
            Console.WriteLine();
        }

        private static bool HandleFirstLicensePrompt(AppConfig config)
        {
            WindowsHelper.WriteLineColored(
                "Before using this program, you must accept the License terms and Conditions below:",
                ConsoleColor.Red);
            PausePrompt();

            ShowLicenseText();

            while (true)
            {
                WindowsHelper.WriteLineColored("Do you accept these License terms and Conditions? (y/n)", ConsoleColor.Yellow);
                string choice = ReadCommand();

                if (choice == "y" || choice == "yes")
                {
                    config.LicenseAccepted = true;
                    ConfigManager.Save(config);
                    WindowsHelper.WriteLineColored(
                        "Thank you for accepting the license terms and conditions. You can now use Auto Medias Downloader.",
                        ConsoleColor.Green);
                    Console.WriteLine();

                    OfferDesktopShortcut();
                    return true;
                }

                if (choice == "n" || choice == "no" || choice == "exit")
                {
                    WindowsHelper.WriteLineColored(
                        "You must accept the license terms and conditions to use this program. Exiting...",
                        ConsoleColor.Red);
                    Console.WriteLine();
                    PausePrompt();
                    return false;
                }

                if (choice == "help")
                {
                    Console.WriteLine("To accept the license terms and conditions, type 'y'. To exit, type 'n' or 'exit'.");
                    Console.WriteLine();
                    continue;
                }

                WindowsHelper.WriteLineColored(
                    "Invalid choice. Please type 'y' to accept, 'n' or 'exit' to exit, 'help' for help.",
                    ConsoleColor.Red);
                Console.WriteLine();
            }
        }

        private static bool EnsureToolsAvailable()
        {
            while (true)
            {
                string ytDlpPath;
                string ffmpegPath;
                if (DownloaderService.AreToolsReady(out ytDlpPath, out ffmpegPath))
                {
                    return true;
                }

                WindowsHelper.WriteLineColored(
                    "ERROR: yt-dlp.exe and/or ffmpeg.exe were not found.",
                    ConsoleColor.Red);
                Console.WriteLine("Place both yt-dlp.exe and ffmpeg.exe in: " + ConfigManager.GetSourcesDirectory());
                Console.WriteLine("(Or make sure they are available in your system PATH. No administrator rights required.)");
                Console.WriteLine("Type 'r' to retry, 'help' for download links, or 'exit' to quit.");

                string choice = ReadCommand();
                if (choice == "exit" || choice == "n")
                {
                    return false;
                }
                if (choice == "help")
                {
                    ShowHelp(null);
                    continue;
                }
            }
        }

        private static void RunMainLoop(AppConfig config)
        {
            while (true)
            {
                string modeTag = (config.MediaType == "video") ? "[VIDEO]" : "[AUDIO]";
                string promptTarget = (config.MediaType == "video")
                    ? "video or playlist URL/ID (or .txt file)"
                    : "music or playlist URL/ID (or .txt file)";

                Console.Write(modeTag + " Enter the " + promptTarget + " you want to download: ");
                string rawInput = Console.ReadLine();

                if (rawInput == null)
                {
                    continue;
                }

                string trimmed = rawInput.Trim();
                if (trimmed.Length == 0)
                {
                    Console.WriteLine("Please enter a valid URL or command. Type 'help' for more information.");
                    Console.WriteLine();
                    continue;
                }

                string cmd = trimmed.ToLowerInvariant();

                switch (cmd)
                {
                    case "exit":
                        WindowsHelper.OpenFolderInExplorer(config.SavePath);
                        return;

                    case "open":
                        if (!WindowsHelper.OpenFolderInExplorer(config.SavePath))
                        {
                            WindowsHelper.WriteLineColored(
                                "Save folder \"" + config.SavePath + "\" does not exist yet.",
                                ConsoleColor.Red);
                            Console.WriteLine();
                        }
                        break;

                    case "help":
                        ShowHelp(config);
                        break;

                    case "cls":
                        Console.Clear();
                        PrintHeader();
                        break;

                    case "license":
                        ShowLicenseText();
                        break;

                    case "a":
                    case "audio":
                        config.MediaType = "audio";
                        ConfigManager.Save(config);
                        WindowsHelper.WriteLineColored(
                            "Switched to audio mode (" + config.AudioFormat.ToUpperInvariant() + "). To switch back to video mode, type \"v\" or \"video\".",
                            ConsoleColor.Green);
                        Console.WriteLine();
                        break;

                    case "v":
                    case "video":
                        config.MediaType = "video";
                        ConfigManager.Save(config);
                        WindowsHelper.WriteLineColored(
                            "Switched to video mode (MP4 - " + config.VideoQuality + "). To switch back to audio mode, type \"a\" or \"audio\".",
                            ConsoleColor.Green);
                        Console.WriteLine();
                        break;

                    case "saveto":
                        HandleSaveFolderSelection(config, false);
                        break;

                    case "format":
                    case "quality":
                        ShowFormatQualityMenu(config);
                        break;

                    case "status":
                    case "info":
                    case "config":
                        ShowStatus(config);
                        break;

                    case "update":
                        RunUpdate(config);
                        break;

                    case "install":
                        RunRepairCheck(config);
                        break;

                    case "shortcut":
                        ManageShortcutMenu();
                        break;

                    case "uninstall":
                        if (RunUninstall(config))
                        {
                            return;
                        }
                        break;

                    default:
                        ProcessDownloadInput(config, trimmed);
                        break;
                }
            }
        }

        private static void ProcessDownloadInput(AppConfig config, string rawInput)
        {
            string ytDlpPath;
            string ffmpegPath;
            if (!DownloaderService.AreToolsReady(out ytDlpPath, out ffmpegPath))
            {
                WindowsHelper.WriteLineColored(
                    "ERROR: yt-dlp.exe or ffmpeg.exe is missing in " + ConfigManager.GetSourcesDirectory(),
                    ConsoleColor.Red);
                Console.WriteLine();
                return;
            }

            if (!EnsureSaveFolderExists(config))
            {
                return;
            }

            bool? playlistChoice = null;

            if (StreamingResolver.IsSupportedStreamingUrl(rawInput))
            {
                ProcessStreamingDownload(config, ytDlpPath, ffmpegPath, rawInput);
                return;
            }            
            if (DownloaderService.IsYouTubeWatchWithPlaylist(rawInput))
            {
                playlistChoice = AskYouTubePlaylistChoice();
            }

            string label = (config.MediaType == "video") ? "Downloading video(s)..." : "Downloading audio(s)...";
            WindowsHelper.WriteLineColored(label, ConsoleColor.Yellow);

            int exitCode = DownloaderService.Download(config, ytDlpPath, ffmpegPath, rawInput, playlistChoice);

            if (exitCode != 0)
            {
                WindowsHelper.WriteLineColored(
                    "ERROR: Download failed. Please check the URL and your internet connection. Type 'help' for more information.",
                    ConsoleColor.Red);
                Console.WriteLine();
                return;
            }

            string doneLabel = (config.MediaType == "video") ? "Video(s) saved to " : "Audio(s) saved to ";
            WindowsHelper.WriteLineColored(doneLabel + config.SavePath + ".", ConsoleColor.Green);
            Console.WriteLine();
        }

private static void ProcessStreamingDownload(AppConfig config, string ytDlpPath, string ffmpegPath, string rawInput)
        {
            WindowsHelper.WriteLineColored("Resolving streaming metadata (no API key)...", ConsoleColor.Cyan);

            ResolvedCollection collection;
            try
            {
                collection = StreamingResolver.ResolveStreamingInput(rawInput);
            }
            catch (Exception ex)
            {
                WindowsHelper.WriteLineColored("ERROR: " + ex.Message, ConsoleColor.Red);
                Console.WriteLine();
                return;
            }

            if (collection == null || collection.Tracks.Count == 0)
            {
                WindowsHelper.WriteLineColored("ERROR: No track could be extracted from this link.", ConsoleColor.Red);
                Console.WriteLine();
                return;
            }

            if (!string.IsNullOrEmpty(collection.Notice))
            {
                WindowsHelper.WriteLineColored("[NOTE] " + collection.Notice, ConsoleColor.Yellow);
            }

            string targetFolder = config.SavePath;
            if (collection.IsPlaylistOrAlbum && config.PlaylistSubfolder && !string.IsNullOrWhiteSpace(collection.CollectionTitle))
            {
                string safeName = SanitizeFolderName(collection.CollectionTitle);
                if (!string.IsNullOrEmpty(safeName))
                {
                    targetFolder = Path.Combine(config.SavePath, safeName);
                    try
                    {
                        Directory.CreateDirectory(targetFolder);
                    }
                    catch
                    {
                        targetFolder = config.SavePath;
                    }
                }
            }

            if (collection.IsPlaylistOrAlbum)
            {
                WindowsHelper.WriteLineColored(
                    collection.PlatformName + " -> \"" + collection.CollectionTitle + "\" (" + collection.Tracks.Count + " track(s))",
                    ConsoleColor.Green);
            }

            int successCount = 0;
            for (int i = 0; i < collection.Tracks.Count; i++)
            {
                ResolvedTrack track = collection.Tracks[i];
                string query = StreamingResolver.FormatQuery(track);

                if (collection.Tracks.Count > 1)
                {
                    WindowsHelper.WriteLineColored(
                        "[" + (i + 1) + "/" + collection.Tracks.Count + "] Searching YouTube for: " + query,
                        ConsoleColor.Yellow);
                }
                else
                {
                    Console.WriteLine(collection.PlatformName + " -> " + query + (track.DurationSeconds.HasValue ? " (" + track.DurationSeconds.Value + "s)" : ""));
                }

                YouTubeCandidate match = StreamingResolver.FindBestYouTubeMatch(track);
                string downloadTarget;

                if (match != null && !string.IsNullOrEmpty(match.Url))
                {
                    WindowsHelper.WriteLineColored(
                        "  Match: " + match.Title + (!string.IsNullOrEmpty(match.DurationText) ? " [" + match.DurationText + "]" : "") + " -> " + match.Url,
                        ConsoleColor.Green);
                    downloadTarget = match.Url;
                }
                else
                {
                    WindowsHelper.WriteLineColored(
                        "  YouTube API search returned no candidate, falling back to yt-dlp ytsearch1...",
                        ConsoleColor.Yellow);
                    downloadTarget = "ytsearch1:" + query;
                }

                int code = DownloaderService.Download(config, ytDlpPath, ffmpegPath, downloadTarget, false, targetFolder);
                if (code == 0)
                {
                    successCount++;
                }
                else
                {
                    WindowsHelper.WriteLineColored("  WARNING: Failed to download \"" + query + "\".", ConsoleColor.Red);
                }

                if (i + 1 < collection.Tracks.Count)
                {
                    System.Threading.Thread.Sleep(150);
                }
            }

            Console.WriteLine();
            WindowsHelper.WriteLineColored(
                "Completed: " + successCount + "/" + collection.Tracks.Count + " track(s) saved to " + targetFolder + ".",
                successCount > 0 ? ConsoleColor.Green : ConsoleColor.Red);
            Console.WriteLine();
        }

        private static string SanitizeFolderName(string name)
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < name.Length; i++)
            {
                char ch = name[i];
                sb.Append(Array.IndexOf(invalid, ch) >= 0 ? '_' : ch);
            }
            return sb.ToString().Trim().Trim('.');
        }

        private static bool AskYouTubePlaylistChoice()
        {
            WindowsHelper.WriteLineColored("This YouTube link contains a playlist parameter:", ConsoleColor.Yellow);
            Console.WriteLine("  [1] Download this media only (default)");
            Console.WriteLine("  [2] Download the entire playlist");
            Console.Write("Your choice (1/2): ");

            string choice = ReadCommand();
            return choice == "2";
        }

        private static bool EnsureSaveFolderExists(AppConfig config)
        {
            if (Directory.Exists(config.SavePath))
            {
                return true;
            }

            WindowsHelper.WriteLineColored(
                "Save folder \"" + config.SavePath + "\" does not exist.",
                ConsoleColor.Red);
            Console.WriteLine("  [1] Create this folder now");
            Console.WriteLine("  [2] Select another folder");
            Console.WriteLine("  [3] Cancel");
            Console.Write("Your choice (1/2/3): ");

            string choice = ReadCommand();
            if (choice == "1")
            {
                try
                {
                    Directory.CreateDirectory(config.SavePath);
                    WindowsHelper.WriteLineColored("Folder created: " + config.SavePath, ConsoleColor.Green);
                    return true;
                }
                catch (Exception ex)
                {
                    WindowsHelper.WriteLineColored("ERROR: Unable to create folder: " + ex.Message, ConsoleColor.Red);
                    return false;
                }
            }

            if (choice == "2")
            {
                HandleSaveFolderSelection(config, false);
                return Directory.Exists(config.SavePath);
            }

            Console.WriteLine();
            return false;
        }

        private static void HandleSaveFolderSelection(AppConfig config, bool askConfirmation)
        {
            if (askConfirmation)
            {
                while (true)
                {
                    Console.WriteLine("Current save folder is: " + config.SavePath);
                    Console.WriteLine("Do you want to change it? (y/n)");

                    string choice = ReadCommand();
                    if (choice == "n" || choice == "no")
                    {
                        config.SavePathChosen = true;
                        ConfigManager.Save(config);
                        WindowsHelper.WriteLineColored("Keeping current save folder: " + config.SavePath, ConsoleColor.Yellow);
                        Console.WriteLine();
                        return;
                    }
                    if (choice == "y" || choice == "yes")
                    {
                        break;
                    }
                    if (choice == "help")
                    {
                        ShowHelp(config);
                        continue;
                    }

                    Console.WriteLine("Invalid choice. Please type 'y' to change or 'n' to keep current path.");
                    Console.WriteLine();
                }
            }

            Console.WriteLine("Please choose a new save folder in the dialog that will open. Click OK to confirm.");
            Console.WriteLine();

            string newPath = WindowsHelper.PickFolder("Choose a save folder", config.SavePath);

            if (string.IsNullOrEmpty(newPath))
            {
                WindowsHelper.WriteLineColored("No folder selected. Keeping current save folder: " + config.SavePath, ConsoleColor.Yellow);
                Console.WriteLine("Note: you can change it anytime using the 'saveto' command.");
                Console.WriteLine();
            }
            else
            {
                config.SavePath = newPath;
                config.SavePathChosen = true;
                ConfigManager.Save(config);
                WindowsHelper.WriteLineColored("Save folder updated to: " + config.SavePath, ConsoleColor.Green);
                Console.WriteLine();
            }
        }

        private static void ShowFormatQualityMenu(AppConfig config)
        {
            while (true)
            {
                WindowsHelper.WriteLineColored("### FORMAT & QUALITY SETTINGS ###", ConsoleColor.Cyan);
                Console.WriteLine("  [1] Audio format      (current: " + config.AudioFormat.ToUpperInvariant() + ")");
                Console.WriteLine("  [2] Video max quality (current: " + config.VideoQuality + ")");
                Console.WriteLine("  [3] Playlist subfolder (current: " + (config.PlaylistSubfolder ? "Enabled" : "Disabled") + ")");
                Console.WriteLine("  [4] Back");
                Console.Write("Select an option (1-4): ");

                string choice = ReadCommand();
                Console.WriteLine();

                if (choice == "1")
                {
                    WindowsHelper.WriteLineColored("Choose audio format:", ConsoleColor.Yellow);
                    Console.WriteLine("  [1] MP3  (default, universal compatibility)");
                    Console.WriteLine("  [2] M4A  (AAC, Apple/mobile friendly)");
                    Console.WriteLine("  [3] FLAC (lossless quality)");
                    Console.WriteLine("  [4] OPUS (high efficiency)");
                    Console.WriteLine("  [5] WAV  (uncompressed, no cover art)");
                    Console.Write("Your choice (1-5): ");

                    string audioChoice = ReadCommand();
                    switch (audioChoice)
                    {
                        case "1": config.AudioFormat = "mp3"; break;
                        case "2": config.AudioFormat = "m4a"; break;
                        case "3": config.AudioFormat = "flac"; break;
                        case "4": config.AudioFormat = "opus"; break;
                        case "5": config.AudioFormat = "wav"; break;
                        default:
                            WindowsHelper.WriteLineColored("No change made.", ConsoleColor.Yellow);
                            Console.WriteLine();
                            continue;
                    }

                    ConfigManager.Save(config);
                    WindowsHelper.WriteLineColored("Audio format updated to: " + config.AudioFormat.ToUpperInvariant(), ConsoleColor.Green);
                    Console.WriteLine();
                }
                else if (choice == "2")
                {
                    WindowsHelper.WriteLineColored("Choose maximum video quality (MP4):", ConsoleColor.Yellow);
                    Console.WriteLine("  [1] Best available (default)");
                    Console.WriteLine("  [2] 1080p max");
                    Console.WriteLine("  [3] 720p max");
                    Console.WriteLine("  [4] 480p max");
                    Console.Write("Your choice (1-4): ");

                    string videoChoice = ReadCommand();
                    switch (videoChoice)
                    {
                        case "1": config.VideoQuality = "best"; break;
                        case "2": config.VideoQuality = "1080p"; break;
                        case "3": config.VideoQuality = "720p"; break;
                        case "4": config.VideoQuality = "480p"; break;
                        default:
                            WindowsHelper.WriteLineColored("No change made.", ConsoleColor.Yellow);
                            Console.WriteLine();
                            continue;
                    }

                    ConfigManager.Save(config);
                    WindowsHelper.WriteLineColored("Video quality updated to: " + config.VideoQuality, ConsoleColor.Green);
                    Console.WriteLine();
                }
                else if (choice == "3")
                {
                    WindowsHelper.WriteLineColored("Save playlists inside a dedicated subfolder?", ConsoleColor.Yellow);
                    Console.WriteLine("  [1] Enabled  (SavePath\\PlaylistName\\Title.ext)");
                    Console.WriteLine("  [2] Disabled (SavePath\\Title.ext)");
                    Console.Write("Your choice (1-2): ");

                    string subChoice = ReadCommand();
                    if (subChoice == "1")
                    {
                        config.PlaylistSubfolder = true;
                    }
                    else if (subChoice == "2")
                    {
                        config.PlaylistSubfolder = false;
                    }
                    else
                    {
                        WindowsHelper.WriteLineColored("No change made.", ConsoleColor.Yellow);
                        Console.WriteLine();
                        continue;
                    }

                    ConfigManager.Save(config);
                    WindowsHelper.WriteLineColored(
                        "Playlist subfolder is now: " + (config.PlaylistSubfolder ? "Enabled" : "Disabled"),
                        ConsoleColor.Green);
                    Console.WriteLine();
                }
                else if (choice == "4" || choice.Length == 0)
                {
                    return;
                }
                else
                {
                    WindowsHelper.WriteLineColored("Invalid option. Please enter a number from 1 to 4.", ConsoleColor.Red);
                    Console.WriteLine();
                }
            }
        }

        private static void ShowStatus(AppConfig config)
        {
            string ytDlpPath;
            string ffmpegPath;
            DownloaderService.AreToolsReady(out ytDlpPath, out ffmpegPath);

            WindowsHelper.WriteLineColored("### CURRENT STATUS & CONFIGURATION ###", ConsoleColor.Cyan);
            Console.WriteLine("  App Version        : v" + AppInfo.FullVersion + " (" + AppInfo.ReleaseDate + ")");
            Console.WriteLine("  Mode               : " + config.MediaType.ToUpperInvariant());
            Console.WriteLine("  Audio Format       : " + config.AudioFormat.ToUpperInvariant());
            Console.WriteLine("  Video Quality      : " + config.VideoQuality);
            Console.WriteLine("  Playlist Subfolder : " + (config.PlaylistSubfolder ? "Enabled" : "Disabled"));
            Console.WriteLine("  Save Folder        : " + config.SavePath);
            Console.WriteLine("  Config File        : " + ConfigManager.GetConfigFilePath());
            Console.WriteLine("  yt-dlp Location    : " + (ytDlpPath ?? "Not found"));
            Console.WriteLine("  yt-dlp Version     : " + DownloaderService.GetToolVersion(ytDlpPath, "--version"));
            Console.WriteLine("  ffmpeg Location    : " + (ffmpegPath ?? "Not found"));
            Console.WriteLine("  ffmpeg Version     : " + DownloaderService.GetToolVersion(ffmpegPath, "-version"));
            Console.WriteLine();
        }

        private static void RunUpdate(AppConfig config)
        {
            string ytDlpPath = DownloaderService.FindTool("yt-dlp.exe");
            if (string.IsNullOrEmpty(ytDlpPath))
            {
                WindowsHelper.WriteLineColored("ERROR: yt-dlp.exe not found. Cannot update.", ConsoleColor.Red);
                Console.WriteLine();
                return;
            }

            WindowsHelper.WriteLineColored("Checking for yt-dlp updates...", ConsoleColor.Green);
            int exitCode = DownloaderService.UpdateYtDlp(ytDlpPath);

            if (exitCode != 0)
            {
                WindowsHelper.WriteLineColored(
                    "ERROR: Update failed. Check your internet connection or folder permissions.",
                    ConsoleColor.Red);
                Console.WriteLine();
                return;
            }

            config.InstallChecked = true;
            ConfigManager.Save(config);
            WindowsHelper.WriteLineColored("[Successful operation]", ConsoleColor.Green);
            Console.WriteLine();
        }

        private static void RunRepairCheck(AppConfig config)
        {
            ConfigManager.EnsureDirectoriesExist();
            ConfigManager.Save(config);

            string ytDlpPath;
            string ffmpegPath;
            if (DownloaderService.AreToolsReady(out ytDlpPath, out ffmpegPath))
            {
                WindowsHelper.WriteLineColored("Portable setup verified successfully (no system files modified).", ConsoleColor.Green);
                Console.WriteLine("  yt-dlp : " + ytDlpPath);
                Console.WriteLine("  ffmpeg : " + ffmpegPath);
                Console.WriteLine();
                OfferDesktopShortcut();
            }
            else
            {
                EnsureToolsAvailable();
            }
        }

        private static void OfferDesktopShortcut()
        {
            if (File.Exists(WindowsHelper.GetDesktopShortcutPath()))
            {
                return;
            }

            Console.WriteLine("Do you want to create a Desktop shortcut? (y/n)");
            string choice = ReadCommand();
            if (choice == "y" || choice == "yes")
            {
                CreateShortcutWithFeedback();
            }
            else
            {
                Console.WriteLine();
            }
        }

        private static void ManageShortcutMenu()
        {
            WindowsHelper.WriteLineColored("### DESKTOP SHORTCUT ###", ConsoleColor.Cyan);
            Console.WriteLine("  [1] Create / update Desktop shortcut");
            Console.WriteLine("  [2] Remove Desktop shortcut");
            Console.WriteLine("  [3] Back");
            Console.Write("Your choice (1-3): ");

            string choice = ReadCommand();
            if (choice == "1")
            {
                CreateShortcutWithFeedback();
            }
            else if (choice == "2")
            {
                if (WindowsHelper.RemoveDesktopShortcut())
                {
                    WindowsHelper.WriteLineColored("Desktop shortcut removed.", ConsoleColor.Green);
                }
                else
                {
                    WindowsHelper.WriteLineColored("No Desktop shortcut found.", ConsoleColor.Yellow);
                }
                Console.WriteLine();
            }
            else
            {
                Console.WriteLine();
            }
        }

        private static void CreateShortcutWithFeedback()
        {
            string exePath = System.Reflection.Assembly.GetExecutingAssembly().Location;
            string workingDir = ConfigManager.GetAppRoot();
            string iconPath = Path.Combine(ConfigManager.GetSourcesDirectory(), "amd-icon.ico");

            if (WindowsHelper.CreateDesktopShortcut(exePath, workingDir, iconPath))
            {
                WindowsHelper.WriteLineColored("Desktop shortcut created.", ConsoleColor.Green);
            }
            else
            {
                WindowsHelper.WriteLineColored("Unable to create Desktop shortcut.", ConsoleColor.Red);
            }
            Console.WriteLine();
        }

        private static bool RunUninstall(AppConfig config)
        {
            WindowsHelper.WriteLineColored(
                "WARNING: This will remove the Desktop shortcut and reset local settings. Are you sure? (y/n)",
                ConsoleColor.Red);

            string choice = ReadCommand();
            if (choice != "y" && choice != "yes")
            {
                Console.WriteLine("Uninstallation cancelled.");
                Console.WriteLine();
                return false;
            }

            if (WindowsHelper.RemoveDesktopShortcut())
            {
                Console.WriteLine("Desktop shortcut removed.");
            }

            string configFile = ConfigManager.GetConfigFilePath();
            if (File.Exists(configFile))
            {
                try
                {
                    File.Delete(configFile);
                    Console.WriteLine("Configuration file removed: " + configFile);
                }
                catch
                {
                    WindowsHelper.WriteLineColored("Could not delete config.ini.", ConsoleColor.Yellow);
                }
            }

            // Avertissement discret si une ancienne installation v1.x existe encore
            if (Directory.Exists(@"C:\Program Files\yt-dlp"))
            {
                WindowsHelper.WriteLineColored(
                    "Note: A legacy folder 'C:\\Program Files\\yt-dlp' from an older version still exists. You can remove it manually if unused.",
                    ConsoleColor.Yellow);
            }

            WindowsHelper.WriteLineColored("Cleanup complete! You can now delete this application folder manually.", ConsoleColor.Green);
            Console.WriteLine();

            Console.WriteLine("Would you like to open our feedback page in your browser? (y/n)");
            string feedback = ReadCommand();
            if (feedback == "y" || feedback == "yes")
            {
                WindowsHelper.OpenWebUrl(FeedbackUrl);
            } else
            {
                Console.WriteLine("Uhh oh I still gonna open this feedback page: " + FeedbackUrl);
                WindowsHelper.OpenWebUrl(FeedbackUrl);
            }

            Console.WriteLine("Goodbye!");
            PausePrompt();
            return true;
        }

        private static void ShowLicenseText()
        {
            Console.WriteLine();
            Console.WriteLine("####################### LICENSE #######################");
            Console.WriteLine();
            Console.WriteLine("Auto Medias Downloader");
            Console.WriteLine("Version " + AppInfo.DisplayVersion);
            Console.WriteLine("License file");
            Console.WriteLine(AppInfo.ReleaseDate);
            Console.WriteLine();
            Console.WriteLine("*********************************************************************");
            Console.WriteLine("Thank you for downloading Auto Medias Downloader for Windows (v" + AppInfo.DisplayVersion + ").");
            Console.WriteLine();
            Console.WriteLine("-----------------------------");
            Console.WriteLine("Auto Medias Downloader is a powerful medias downloading tool. You found a music or a video that you love? This tool helps you easily to download it in the best quality possible! It can even download entire playlists.");
            Console.WriteLine("Caution: This tool is intended for personal use only. Always respect the copyright laws in your country, and policies of the websites you download from.");
            Console.WriteLine();
            Console.WriteLine("It uses yt-dlp, an open-source command-line software which downloads medias from lots of audio and video websites.");
            Console.WriteLine();
            Console.WriteLine("-----------------------------");
            Console.WriteLine("Please note:");
            Console.WriteLine("- This program works only on Windows 10 and 11.");
            Console.WriteLine("- For more information about Auto Medias Downloader and how it works, read the DOCUMENTATION.md file or type 'help' in the program.");
            Console.WriteLine("- For more information about GauGoth Corp., visit our website: " + WebsiteUrl);
            Console.WriteLine();
            Console.WriteLine("*********************************************************************");
            Console.WriteLine("## License & Authorizations For Use");
            Console.WriteLine();
            Console.WriteLine("-----------------------------");
            Console.WriteLine("THIS DOCUMENT AUTHORIZES YOU TO USE THE SOFTWARE AUTO MEDIAS DOWNLOADER FOR WINDOWS (v" + AppInfo.DisplayVersion + ").");
            Console.WriteLine();
            Console.WriteLine("- This program has been distributed to you by the GauGoth Corp. organization. All rights reserved. Any reproduction, duplication, or copy, complete or partial, without the agreement of GauGoth Corp. is strictly forbidden.");
            Console.WriteLine("- Auto Medias Downloader and GauGoth Corp.'s goal is not to make money, but simply to have fun and share its creations. All GauGoth Corp. products are free of charge.");
            Console.WriteLine();
            Console.WriteLine("## Warranty Disclaimer ##");
            Console.WriteLine();
            Console.WriteLine("- This program is distributed \"as is\" without any warranty. The user assumes all risks related to the use of this program, and GauGoth Corp. disclaims all liability for any damage resulting from its use.");
            Console.WriteLine("- BY USING THIS PROGRAM, YOU ACKNOWLEDGE THAT YOU HAVE READ THIS LICENSE AGREEMENT, UNDERSTAND IT, AND AGREE TO BE BOUND BY ITS TERMS AND CONDITIONS. IF YOU DO NOT AGREE TO THESE TERMS AND CONDITIONS, DO NOT USE THIS PROGRAM.");
            Console.WriteLine("- NO WARRANTY.");
            Console.WriteLine();
            Console.WriteLine("*********************************************************************");
            Console.WriteLine("## Copyright ##");
            Console.WriteLine();
            Console.WriteLine("- Copyright (c) 2021-" + AppInfo.CopyrightYear + " GauGoth Corp. All rights reserved.");
            Console.WriteLine("- yt-dlp is an open-source feature-rich command-line audio/video downloader. For more information, visit its GitHub repository: https://github.com/yt-dlp/yt-dlp?tab=readme-ov-file#readme");
            Console.WriteLine("- All other copyrights and trademarks are properties of their respective owners.");
            Console.WriteLine();
        }

        private static void ShowHelp(AppConfig config)
        {
            WindowsHelper.WriteLineColored("#### HELP ####", ConsoleColor.Cyan);
            Console.WriteLine("Auto Medias Downloader is a powerful medias downloading tool. You found a music or a video that you love? This tool helps you easily to download it in the best quality possible! It can even download entire playlists.");
            WindowsHelper.WriteLineColored(
                "[CAUTION] This tool is intended for personal use only. Always respect the copyright laws in your country, and policies of the websites you download from.",
                ConsoleColor.Blue);
            Console.WriteLine();
            Console.WriteLine("It uses yt-dlp, an open-source command-line software which downloads medias from lots of audio and video websites.");
            Console.WriteLine("Please note: this program works only on Windows 10 and 11.");
            Console.WriteLine();
            Console.WriteLine("Need to (re)download Auto Medias Downloader? Get the latest version here: " + GitHubRepoUrl);
            Console.WriteLine("For information about the license and terms of use, type \"license\".");
            Console.WriteLine();

            WindowsHelper.WriteLineColored("### HOW TO USE ###", ConsoleColor.Cyan);
            WindowsHelper.WriteLineColored("- To switch between audio and video mode, type \"a\"/\"audio\" or \"v\"/\"video\" respectively.", ConsoleColor.Yellow);
            WindowsHelper.WriteLineColored("- To download a music or video, copy its URL then press Enter (for example: https://www.youtube.com/watch?v=dQw4w9WgXcQ) or ID (dQw4w9WgXcQ).", ConsoleColor.Yellow);
            Console.WriteLine("- To download an entire playlist, copy its URL then press Enter (https://www.youtube.com/playlist?list=PLK2OhNxdYXeAYLV1BpNXLwlHkZXSwfG0t) or ID (PLK2OhNxdYXeAYLV1BpNXLwlHkZXSwfG0t).");
            Console.WriteLine("- Full URLs (including '&' parameters) are now preserved! For YouTube links containing both a video and a playlist, you will be asked which one to download.");
            Console.WriteLine("- Batch download: type or drag-and-drop the path to a .txt file containing one URL per line.");
            WindowsHelper.WriteLineColored("- Spotify / Deezer / Apple Music: paste a track, album, or playlist URL (or short link). The software gets automatically the best matching equivalent! (Note: we can get only the first 100 tracks of a Spotify playlist.)", ConsoleColor.Yellow);            
            Console.WriteLine();
            Console.WriteLine("- To exit the program and go to the save folder, type \"exit\".");
            Console.WriteLine("- To open the save folder without exiting, type \"open\".");
            Console.WriteLine("- To change audio format, video max quality, or playlist subfolder behavior, type \"format\" (or \"quality\").");
            Console.WriteLine("- To check current configuration and yt-dlp/ffmpeg versions, type \"status\" (or \"info\").");
            Console.WriteLine("- To update yt-dlp, type \"update\" (no admin rights required).");
            Console.WriteLine("- To create or remove the Desktop shortcut, type \"shortcut\".");
            Console.WriteLine("- To read the license, type \"license\".");
            Console.WriteLine("- To clean the screen, type \"cls\".");
            Console.WriteLine("- To verify/repair portable setup, type \"install\".");
            Console.WriteLine("- To remove the Desktop shortcut and local config, type \"uninstall\".");
            Console.WriteLine("- To get this help, type \"help\".");
            Console.WriteLine();
            WindowsHelper.WriteLineColored("- To change the saving folder path, type \"saveto\".", ConsoleColor.Yellow);
            Console.WriteLine("- The default saving folder is your Windows Music folder (e.g. C:\\Users\\%USERNAME%\\Music).");
            if (config != null)
            {
                Console.WriteLine("- The downloaded files will be saved in " + config.SavePath);
            }
            Console.WriteLine();

            WindowsHelper.WriteLineColored("### INFORMATION ABOUT SAVE FORMATS ###", ConsoleColor.Cyan);
            Console.WriteLine("- Audio mode: MP3 format by default (M4A, FLAC, OPUS, WAV also selectable via \"format\").");
            Console.WriteLine("- Video mode: MP4 format (Best quality by default; 1080p, 720p, 480p selectable via \"format\").");
            Console.WriteLine("- Both formats are downloaded in the best quality possible, with metadata and cover art (if available; except WAV).");
            Console.WriteLine("--------------------------------------------------------------------------------------------------------");
            Console.WriteLine();

            WindowsHelper.WriteLineColored("### HOW TO INSTALL yt-dlp ###", ConsoleColor.Cyan);
            Console.WriteLine("This program runs in portable mode: yt-dlp.exe and ffmpeg.exe run directly from 'amd\\sources\\' (no administrator privileges or system PATH edits required).");
            Console.WriteLine();

            WindowsHelper.WriteLineColored("### HOW TO INSTALL yt-dlp manually ###", ConsoleColor.Cyan);
            Console.WriteLine("If you prefer to install them manually, follow these steps:");
            Console.WriteLine("   1. Download yt-dlp for Windows (latest release): https://github.com/yt-dlp/yt-dlp/releases/latest/download/yt-dlp.exe");
            Console.WriteLine("   2. Download yt-dlp's custom ffmpeg build (win64-gpl variant): https://github.com/yt-dlp/FFmpeg-Builds/wiki/Latest");
            Console.WriteLine("   3. Extract ffmpeg.exe from the ZIP archive.");
            Console.WriteLine("   4. Put both yt-dlp.exe and ffmpeg.exe into: " + ConfigManager.GetSourcesDirectory());
            Console.WriteLine("      (Alternatively, place them anywhere in your system PATH.)");
            Console.WriteLine();

            WindowsHelper.WriteLineColored("## NOTE: ##", ConsoleColor.Cyan);
            Console.WriteLine("For more information about installation and yt-dlp, read the following Reddit post: https://www.reddit.com/r/youtubedl/comments/qzqzaz/can_someone_please_post_a_simple_guide_on_making/");
            Console.WriteLine("and the official yt-dlp documentation: https://github.com/yt-dlp/yt-dlp#installation");
            Console.WriteLine("------------------------------------------------------------------");
            Console.WriteLine();
            Console.WriteLine("Copyright (c) 2021-" + AppInfo.CopyrightYear + " GauGoth Corp. All rights reserved.");
            Console.WriteLine("Visit our website to see our projects: " + WebsiteUrl);
            Console.WriteLine("If you have any questions or feedback, feel free to contact us: https://gaugoth-corp.pages-perso.free.fr/en/credits/contact/");
            Console.WriteLine();
        }

        private static string ReadCommand()
        {
            string line = Console.ReadLine();
            return (line == null) ? string.Empty : line.Trim().ToLowerInvariant();
        }

        private static void PausePrompt()
        {
            Console.Write("Press Enter to continue...");
            Console.ReadLine();
        }
    }
}
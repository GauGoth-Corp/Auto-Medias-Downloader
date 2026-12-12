using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace AutoMediasDownloader
{
    internal sealed class MainForm : Form
    {
        private const string WebsiteUrl = "https://gaugoth-corp.pages-perso.free.fr/";
        private const string GitHubRepoUrl = "https://github.com/GauGoth-Corp/Auto-Medias-Downloader";
        private static string FeedbackUrl
        {
            get { return "https://gaugoth-corp.pages-perso.free.fr/en/credits/contact/?subject=Feedback%20on%20Auto%20Medias%20Downloader%20v" + AppInfo.DisplayVersion; }
        }

        private readonly string[] _startupArgs;
        private AppConfig _config;
        private bool _verboseRawLogs;
        private bool _isClosing;
        private bool _isBusy;

        private readonly Queue<string> _downloadQueue = new Queue<string>();
        private Action<string> _pendingInputHandler;
        private AutoResetEvent _inlineWaitEvent;

        private readonly List<string> _commandHistory = new List<string>();
        private int _historyIndex = -1;

        private MenuStrip _menuStrip;
        private ToolStripMenuItem _audioModeMenuItem;
        private ToolStripMenuItem _videoModeMenuItem;
        private ToolStripMenuItem _playlistSubMenuItem;
        private ToolStripMenuItem _rawLogsMenuItem;

        private RichTextBox _outputBox;
        private Panel _progressPanel;
        private Label _stageLabel;
        private Label _progressStatsLabel;
        private DarkProgressBar _progressBar;
        private Button _stopButton;

        private Label _promptBadge;
        private TextBox _inputBox;
        private Button _sendButton;

        private readonly Font _monoRegular;
        private readonly Font _monoBold;
        private readonly Font _monoTitle;

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm(args));
        }

        public MainForm(string[] startupArgs)
        {
            _startupArgs = startupArgs ?? new string[0];
            _monoRegular = DarkTheme.CreateMonoFont(10f, FontStyle.Regular);
            _monoBold = DarkTheme.CreateMonoFont(10f, FontStyle.Bold);
            _monoTitle = DarkTheme.CreateMonoFont(11.5f, FontStyle.Bold);

            InitializeWindow();
            Load += OnFormLoad;
            FormClosing += OnFormClosing;
        }

        private void InitializeWindow()
        {
            Text = "Auto Medias Downloader (v" + AppInfo.DisplayVersion + ") - GauGoth Corp.";
            Size = new Size(980, 680);
            MinimumSize = new Size(760, 500);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = DarkTheme.WindowBg;
            ForeColor = DarkTheme.TextPrimary;
            AllowDrop = true;
            KeyPreview = true;

            string iconPath = Path.Combine(ConfigManager.GetSourcesDirectory(), "amd-icon.ico");
            if (File.Exists(iconPath))
            {
                try { Icon = new Icon(iconPath); } catch { }
            }
            else
            {
                try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            }

            BuildMenuBar();
            BuildMainLayout();

            DragEnter += OnDragEnterHandler;
            DragDrop += OnDragDropHandler;
            KeyDown += OnFormKeyDown;
        }

        private void BuildMenuBar()
        {
            _menuStrip = new MenuStrip();
            _menuStrip.Renderer = new DarkMenuRenderer();
            _menuStrip.BackColor = DarkTheme.PanelBg;
            _menuStrip.ForeColor = DarkTheme.TextPrimary;
            _menuStrip.Font = DarkTheme.CreateUiFont(9.5f, FontStyle.Regular);
            _menuStrip.Dock = DockStyle.Top;

            ToolStripMenuItem fileMenu = new ToolStripMenuItem("&File");
            ToolStripMenuItem openFolderItem = new ToolStripMenuItem("Open Save Folder", null, delegate { ExecuteUiCommand("open"); });
            openFolderItem.ShortcutKeys = Keys.Control | Keys.O;
            ToolStripMenuItem changeFolderItem = new ToolStripMenuItem("Change Save Folder...", null, delegate { ExecuteUiCommand("saveto"); });
            ToolStripMenuItem importBatchItem = new ToolStripMenuItem("Import .txt Batch...", null, delegate { ImportBatchFileFromDialog(); });
            ToolStripMenuItem exitItem = new ToolStripMenuItem("Exit", null, delegate { ExecuteUiCommand("exit"); });
            exitItem.ShortcutKeys = Keys.Alt | Keys.F4;
            fileMenu.DropDownItems.AddRange(new ToolStripItem[] { openFolderItem, changeFolderItem, importBatchItem, new ToolStripSeparator(), exitItem });

            ToolStripMenuItem modeMenu = new ToolStripMenuItem("&Mode");
            _audioModeMenuItem = new ToolStripMenuItem("Audio Mode", null, delegate { ExecuteUiCommand("audio"); });
            _videoModeMenuItem = new ToolStripMenuItem("Video Mode", null, delegate { ExecuteUiCommand("video"); });
            ToolStripMenuItem formatItem = new ToolStripMenuItem("Format & Quality Settings...", null, delegate { ExecuteUiCommand("format"); });
            _playlistSubMenuItem = new ToolStripMenuItem("Use Playlist Subfolders", null, delegate { TogglePlaylistSubfolder(); });
            modeMenu.DropDownItems.AddRange(new ToolStripItem[] { _audioModeMenuItem, _videoModeMenuItem, new ToolStripSeparator(), formatItem, _playlistSubMenuItem });

            ToolStripMenuItem toolsMenu = new ToolStripMenuItem("&Tools");
            ToolStripMenuItem updateItem = new ToolStripMenuItem("Update yt-dlp", null, delegate { ExecuteUiCommand("update"); });
            ToolStripMenuItem statusItem = new ToolStripMenuItem("Status & Versions", null, delegate { ExecuteUiCommand("status"); });
            ToolStripMenuItem shortcutItem = new ToolStripMenuItem("Desktop Shortcut...", null, delegate { ExecuteUiCommand("shortcut"); });
            ToolStripMenuItem addPathItem = new ToolStripMenuItem("Add 'amd' CLI to User PATH", null, delegate { AddCliToUserPathFromMenu(); });
            _rawLogsMenuItem = new ToolStripMenuItem("Show Raw yt-dlp Logs", null, delegate { ToggleRawLogs(); });
            ToolStripMenuItem clearItem = new ToolStripMenuItem("Clear Screen", null, delegate { ExecuteUiCommand("cls"); });
            clearItem.ShortcutKeys = Keys.Control | Keys.L;
            ToolStripMenuItem repairItem = new ToolStripMenuItem("Verify Portable Setup (install)", null, delegate { ExecuteUiCommand("install"); });
            ToolStripMenuItem uninstallItem = new ToolStripMenuItem("Uninstall / Cleanup...", null, delegate { ExecuteUiCommand("uninstall"); });
            toolsMenu.DropDownItems.AddRange(new ToolStripItem[]
            {
                updateItem, statusItem, new ToolStripSeparator(),
                shortcutItem, addPathItem, _rawLogsMenuItem, new ToolStripSeparator(),
                clearItem, repairItem, uninstallItem
            });

            ToolStripMenuItem helpMenu = new ToolStripMenuItem("&Help");
            ToolStripMenuItem helpCmdItem = new ToolStripMenuItem("Commands Help", null, delegate { ExecuteUiCommand("help"); });
            helpCmdItem.ShortcutKeys = Keys.F1;
            ToolStripMenuItem licenseItem = new ToolStripMenuItem("View License", null, delegate { ExecuteUiCommand("license"); });
            ToolStripMenuItem websiteItem = new ToolStripMenuItem("GauGoth Corp. Website", null, delegate { WindowsHelper.OpenWebUrl(WebsiteUrl); });
            ToolStripMenuItem githubItem = new ToolStripMenuItem("GitHub Repository", null, delegate { WindowsHelper.OpenWebUrl(GitHubRepoUrl); });
            ToolStripMenuItem aboutItem = new ToolStripMenuItem("About", null, delegate { ShowAboutPanel(); });
            helpMenu.DropDownItems.AddRange(new ToolStripItem[] { helpCmdItem, licenseItem, new ToolStripSeparator(), websiteItem, githubItem, aboutItem });

            _menuStrip.Items.AddRange(new ToolStripItem[] { fileMenu, modeMenu, toolsMenu, helpMenu });
            MainMenuStrip = _menuStrip;
            Controls.Add(_menuStrip);
        }

        private void BuildMainLayout()
        {
            // Barre de saisie en bas
            Panel inputPanel = new Panel();
            inputPanel.Dock = DockStyle.Bottom;
            inputPanel.Height = 44;
            inputPanel.Padding = new Padding(10, 7, 10, 7);
            inputPanel.BackColor = DarkTheme.PanelBg;

            _promptBadge = new Label();
            _promptBadge.Dock = DockStyle.Left;
            _promptBadge.AutoSize = false;
            _promptBadge.Width = 96;
            _promptBadge.TextAlign = ContentAlignment.MiddleCenter;
            _promptBadge.Font = _monoBold;
            _promptBadge.ForeColor = DarkTheme.AccentCyan;
            _promptBadge.Text = "[AUDIO] >";

            _sendButton = new Button();
            _sendButton.Dock = DockStyle.Right;
            _sendButton.Width = 86;
            _sendButton.FlatStyle = FlatStyle.Flat;
            _sendButton.FlatAppearance.BorderColor = DarkTheme.BorderColor;
            _sendButton.BackColor = DarkTheme.InputBg;
            _sendButton.ForeColor = DarkTheme.TextPrimary;
            _sendButton.Font = DarkTheme.CreateUiFont(9.5f, FontStyle.Bold);
            _sendButton.Text = "Run";
            _sendButton.Click += delegate { SubmitInputBox(); };

            _inputBox = new TextBox();
            _inputBox.Dock = DockStyle.Fill;
            _inputBox.BorderStyle = BorderStyle.FixedSingle;
            _inputBox.BackColor = DarkTheme.InputBg;
            _inputBox.ForeColor = DarkTheme.TextPrimary;
            _inputBox.Font = _monoRegular;
            _inputBox.KeyDown += OnInputKeyDown;
            _inputBox.AllowDrop = true;
            _inputBox.DragEnter += OnDragEnterHandler;
            _inputBox.DragDrop += OnDragDropHandler;

            inputPanel.Controls.Add(_inputBox);
            inputPanel.Controls.Add(_promptBadge);
            inputPanel.Controls.Add(_sendButton);

            // Panneau de progression temps réel (juste au-dessus de la saisie)
            _progressPanel = new Panel();
            _progressPanel.Dock = DockStyle.Bottom;
            _progressPanel.Height = 56;
            _progressPanel.Padding = new Padding(12, 6, 12, 6);
            _progressPanel.BackColor = DarkTheme.PanelBg;
            _progressPanel.Visible = false;

            Panel topProgRow = new Panel();
            topProgRow.Dock = DockStyle.Top;
            topProgRow.Height = 22;

            _stopButton = new Button();
            _stopButton.Dock = DockStyle.Right;
            _stopButton.Width = 68;
            _stopButton.FlatStyle = FlatStyle.Flat;
            _stopButton.FlatAppearance.BorderColor = DarkTheme.AccentRed;
            _stopButton.BackColor = DarkTheme.InputBg;
            _stopButton.ForeColor = DarkTheme.AccentRed;
            _stopButton.Font = DarkTheme.CreateUiFont(8.5f, FontStyle.Bold);
            _stopButton.Text = "Stop";
            _stopButton.Click += delegate { RequestCancel(); };

            _progressStatsLabel = new Label();
            _progressStatsLabel.Dock = DockStyle.Right;
            _progressStatsLabel.Width = 340;
            _progressStatsLabel.TextAlign = ContentAlignment.MiddleRight;
            _progressStatsLabel.Font = _monoRegular;
            _progressStatsLabel.ForeColor = DarkTheme.TextMuted;

            _stageLabel = new Label();
            _stageLabel.Dock = DockStyle.Fill;
            _stageLabel.TextAlign = ContentAlignment.MiddleLeft;
            _stageLabel.Font = DarkTheme.CreateUiFont(9.5f, FontStyle.Bold);
            _stageLabel.ForeColor = DarkTheme.AccentYellow;
            _stageLabel.Text = "Idle";

            topProgRow.Controls.Add(_stageLabel);
            topProgRow.Controls.Add(_progressStatsLabel);
            topProgRow.Controls.Add(_stopButton);

            _progressBar = new DarkProgressBar();
            _progressBar.Dock = DockStyle.Bottom;
            _progressBar.Height = 14;

            _progressPanel.Controls.Add(topProgRow);
            _progressPanel.Controls.Add(_progressBar);

            // Zone RichTextBox centrale
            _outputBox = new RichTextBox();
            _outputBox.Dock = DockStyle.Fill;
            _outputBox.ReadOnly = true;
            _outputBox.BorderStyle = BorderStyle.None;
            _outputBox.BackColor = DarkTheme.ConsoleBg;
            _outputBox.ForeColor = DarkTheme.TextPrimary;
            _outputBox.Font = _monoRegular;
            _outputBox.DetectUrls = true;
            _outputBox.WordWrap = true;
            _outputBox.ScrollBars = RichTextBoxScrollBars.Vertical;
            _outputBox.AllowDrop = true;
            _outputBox.DragEnter += OnDragEnterHandler;
            _outputBox.DragDrop += OnDragDropHandler;
            _outputBox.LinkClicked += delegate(object s, LinkClickedEventArgs e) { WindowsHelper.OpenWebUrl(e.LinkText); };

            Controls.Add(_outputBox);
            Controls.Add(_progressPanel);
            Controls.Add(inputPanel);
            Controls.SetChildIndex(_menuStrip, Controls.Count - 1);
        }

        private void OnFormLoad(object sender, EventArgs e)
        {
            WindowsHelper.EnableDarkTitleBar(Handle);
            _config = ConfigManager.LoadOrCreate();
            RefreshUiState();
            PrintHeader();
            _inputBox.Focus();

            RunBackgroundTask(delegate()
            {
                if (!RunStartupSequence())
                {
                    return;
                }

                for (int i = 0; i < _startupArgs.Length; i++)
                {
                    if (!string.IsNullOrWhiteSpace(_startupArgs[i]))
                    {
                        EnqueueInputOnUi(_startupArgs[i]);
                    }
                }
            });
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            _isClosing = true;
            DownloaderService.CancelCurrentOperation();
            if (_inlineWaitEvent != null)
            {
                try { _inlineWaitEvent.Set(); } catch { }
            }
        }

        private void OnFormKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape && _isBusy)
            {
                RequestCancel();
                e.Handled = true;
            }
        }

        private void OnInputKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                SubmitInputBox();
                return;
            }

            if (e.KeyCode == Keys.Up && _commandHistory.Count > 0)
            {
                if (_historyIndex < 0) _historyIndex = _commandHistory.Count - 1;
                else if (_historyIndex > 0) _historyIndex--;
                _inputBox.Text = _commandHistory[_historyIndex];
                _inputBox.SelectionStart = _inputBox.Text.Length;
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Down && _commandHistory.Count > 0)
            {
                if (_historyIndex >= 0 && _historyIndex < _commandHistory.Count - 1)
                {
                    _historyIndex++;
                    _inputBox.Text = _commandHistory[_historyIndex];
                    _inputBox.SelectionStart = _inputBox.Text.Length;
                }
                else
                {
                    _historyIndex = -1;
                    _inputBox.Clear();
                }
                e.SuppressKeyPress = true;
            }
        }

        private void OnDragEnterHandler(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent(DataFormats.UnicodeText))
            {
                e.Effect = DragDropEffects.Copy;
            }
        }

        private void OnDragDropHandler(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Length > 0)
                {
                    for (int i = 0; i < files.Length; i++)
                    {
                        HandleSubmittedText(files[i]);
                    }
                }
            }
            else if (e.Data.GetDataPresent(DataFormats.UnicodeText))
            {
                string dropped = e.Data.GetData(DataFormats.UnicodeText) as string;
                if (!string.IsNullOrWhiteSpace(dropped))
                {
                    HandleSubmittedText(dropped);
                }
            }
        }

        private void SubmitInputBox()
        {
            string raw = _inputBox.Text;
            _inputBox.Clear();
            _historyIndex = -1;

            if (_pendingInputHandler != null)
            {
                Action<string> handler = _pendingInputHandler;
                _pendingInputHandler = null;
                ResetPromptBadge();
                AppendLine("> " + raw.Trim(), DarkTheme.TextMuted, false);
                handler(raw.Trim());
                return;
            }

            if (!string.IsNullOrWhiteSpace(raw))
            {
                _commandHistory.Add(raw.Trim());
            }
            HandleSubmittedText(raw);
        }

        private void ExecuteUiCommand(string cmd)
        {
            if (!_config.LicenseAccepted && cmd != "exit" && cmd != "license" && cmd != "help")
            {
                AppendLine("Please accept the license terms first.", DarkTheme.AccentYellow, true);
                return;
            }
            HandleSubmittedText(cmd);
        }

        private void HandleSubmittedText(string rawInput)
        {
            if (rawInput == null) return;
            string trimmed = rawInput.Trim();
            if (trimmed.Length == 0)
            {
                AppendLine("Please enter a valid URL or command. Type 'help' for more information.", DarkTheme.TextMuted, false);
                AppendBlankLine();
                return;
            }

            string cmd = trimmed.ToLowerInvariant();
            switch (cmd)
            {
                case "exit":
                    WindowsHelper.OpenFolderInExplorer(_config.SavePath);
                    Close();
                    return;
                case "open":
                    if (!WindowsHelper.OpenFolderInExplorer(_config.SavePath))
                    {
                        AppendLine("Save folder \"" + _config.SavePath + "\" does not exist yet.", DarkTheme.AccentRed, true);
                        AppendBlankLine();
                    }
                    return;
                case "cls":
                    _outputBox.Clear();
                    PrintHeader();
                    return;
                case "help":
                    ShowHelp();
                    return;
                case "license":
                    ShowLicenseText();
                    return;
                case "a":
                case "audio":
                    _config.MediaType = "audio";
                    ConfigManager.Save(_config);
                    RefreshUiState();
                    AppendLine("[OK] Switched to audio mode (" + _config.AudioFormat.ToUpperInvariant() + ").", DarkTheme.AccentGreen, true);
                    AppendBlankLine();
                    return;
                case "v":
                case "video":
                    _config.MediaType = "video";
                    ConfigManager.Save(_config);
                    RefreshUiState();
                    AppendLine("[OK] Switched to video mode (MP4 - " + _config.VideoQuality + ").", DarkTheme.AccentGreen, true);
                    AppendBlankLine();
                    return;
                case "status":
                case "info":
                case "config":
                    ShowStatus();
                    return;
            }

            if (_isBusy)
            {
                InputKind kind = DownloaderService.ClassifyInput(trimmed);
                if (kind == InputKind.Invalid)
                {
                    AppendLine("An operation is currently running. Only URLs, YouTube IDs, or .txt paths can be queued.", DarkTheme.AccentYellow, false);
                    return;
                }
                _downloadQueue.Enqueue(trimmed);
                AppendLine("[QUEUE] Added to queue (" + _downloadQueue.Count + " pending): " + trimmed, DarkTheme.AccentCyan, false);
                return;
            }

            switch (cmd)
            {
                case "saveto":
                    RunBackgroundTask(delegate { HandleSaveFolderSelection(false); });
                    return;
                case "format":
                case "quality":
                    RunBackgroundTask(delegate { ShowFormatQualityMenu(); });
                    return;
                case "update":
                    RunBackgroundTask(delegate { RunUpdate(); });
                    return;
                case "install":
                    RunBackgroundTask(delegate { RunRepairCheck(); });
                    return;
                case "shortcut":
                    RunBackgroundTask(delegate { ManageShortcutMenu(); });
                    return;
                case "uninstall":
                    RunBackgroundTask(delegate { RunUninstall(); });
                    return;
                default:
                    _downloadQueue.Enqueue(trimmed);
                    StartNextQueuedDownload();
                    return;
            }
        }

        private void StartNextQueuedDownload()
        {
            if (_isBusy || _downloadQueue.Count == 0 || _isClosing)
            {
                return;
            }

            string nextTarget = _downloadQueue.Dequeue();
            RunBackgroundTask(delegate { ProcessDownloadInput(nextTarget); });
        }

        private void RunBackgroundTask(Action work)
        {
            _isBusy = true;
            Thread t = new Thread(delegate()
            {
                try
                {
                    work();
                }
                finally
                {
                    RunOnUi(delegate()
                    {
                        _isBusy = false;
                        HideProgress();
                        if (_downloadQueue.Count > 0 && !_isClosing)
                        {
                            StartNextQueuedDownload();
                        }
                    });
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        private bool RunStartupSequence()
        {
            if (!_config.LicenseAccepted)
            {
                AppendLine("Before using this program, you must accept the License terms and Conditions below:", DarkTheme.AccentRed, true);
                ShowLicenseText();

                while (!_isClosing)
                {
                    AppendLine("Do you accept these License terms and Conditions? (y/n)", DarkTheme.AccentYellow, true);
                    string choice = AskInline("Accept (y/n) >");
                    if (_isClosing) return false;

                    if (choice == "y" || choice == "yes")
                    {
                        _config.LicenseAccepted = true;
                        ConfigManager.Save(_config);
                        AppendLine("[OK] Thank you for accepting the license terms. You can now use Auto Medias Downloader.", DarkTheme.AccentGreen, true);
                        AppendBlankLine();
                        OfferDesktopShortcut();
                        OfferAddCliToUserPath();
                        break;
                    }
                    if (choice == "n" || choice == "no" || choice == "exit")
                    {
                        AppendLine("You must accept the license terms to use this program. Closing...", DarkTheme.AccentRed, true);
                        Thread.Sleep(900);
                        RunOnUi(delegate { Close(); });
                        return false;
                    }
                    AppendLine("Invalid choice. Type 'y' to accept or 'n' to exit.", DarkTheme.AccentRed, false);
                }
            }

            if (!EnsureToolsAvailable())
            {
                return false;
            }

            if (!_config.SavePathChosen)
            {
                HandleSaveFolderSelection(true);
            }

            if (!_config.UserPathPrompted)
            {
                OfferAddCliToUserPath();
            }

            if (!_config.InstallChecked)
            {
                AppendLine("Checking for yt-dlp updates before first use...", DarkTheme.AccentYellow, false);
                RunUpdate();
                _config.InstallChecked = true;
                ConfigManager.Save(_config);
            }

            return true;
        }

        private bool EnsureToolsAvailable()
        {
            while (!_isClosing)
            {
                ToolPaths tools = DownloaderService.GetToolPaths();
                if (tools.AreRequiredToolsReady)
                {
                    return true;
                }

                AppendLine("[ERROR] yt-dlp.exe and/or ffmpeg.exe were not found.", DarkTheme.AccentRed, true);
                AppendLine("Place yt-dlp.exe and ffmpeg.exe (and optionally deno.exe) in: " + ConfigManager.GetSourcesDirectory(), DarkTheme.TextPrimary, false);
                AppendLine("Type 'r' to retry, 'help' for download links, or 'exit' to quit.", DarkTheme.TextMuted, false);

                string choice = AskInline("Tools >");
                if (choice == "exit" || choice == "n")
                {
                    RunOnUi(delegate { Close(); });
                    return false;
                }
                if (choice == "help")
                {
                    ShowHelp();
                }
            }
            return false;
        }

        private void ProcessDownloadInput(string rawInput)
        {
            InputKind kind = DownloaderService.ClassifyInput(rawInput);

            if (kind == InputKind.Invalid)
            {
                AppendLine("[ERROR] Invalid input: \"" + rawInput + "\" is neither a known command, a valid URL, a YouTube ID, nor a .txt file.", DarkTheme.AccentRed, true);
                AppendLine("Type 'help' to see available commands and supported link formats.", DarkTheme.TextMuted, false);
                AppendBlankLine();
                return;
            }

            if (kind == InputKind.MissingBatchFile)
            {
                AppendLine("[ERROR] Batch file not found: \"" + rawInput + "\".", DarkTheme.AccentRed, true);
                AppendBlankLine();
                return;
            }

            ToolPaths tools = DownloaderService.GetToolPaths();
            if (!tools.AreRequiredToolsReady)
            {
                AppendLine("[ERROR] yt-dlp.exe or ffmpeg.exe is missing in " + ConfigManager.GetSourcesDirectory(), DarkTheme.AccentRed, true);
                AppendBlankLine();
                return;
            }

            if (!EnsureSaveFolderExists())
            {
                return;
            }

            if (kind == InputKind.LocalBatchFile || kind == InputKind.RemoteBatchUrl)
            {
                ProcessBatchDownload(tools, rawInput, kind == InputKind.RemoteBatchUrl);
                return;
            }

            if (kind == InputKind.StreamingServiceUrl)
            {
                ProcessStreamingDownload(tools, rawInput);
                return;
            }

            bool? playlistChoice = null;
            if (DownloaderService.IsYouTubeWatchWithPlaylist(rawInput))
            {
                AppendLine("This YouTube link contains a playlist parameter:", DarkTheme.AccentYellow, true);
                AppendLine("  [1] Download this media only (default)", DarkTheme.TextPrimary, false);
                AppendLine("  [2] Download the entire playlist", DarkTheme.TextPrimary, false);
                string choice = AskInline("Choice (1/2) >");
                playlistChoice = (choice == "2");
            }

            string startLabel = (_config.MediaType == "video") ? "Starting video download..." : "Starting audio download...";
            AppendLine(startLabel, DarkTheme.AccentYellow, true);

            OperationResult res = DownloaderService.DownloadTarget(_config, tools, rawInput, playlistChoice, null, BuildCallbacks());
            ReportSingleResult(res, _config.SavePath);
        }

        private void ProcessBatchDownload(ToolPaths tools, string source, bool isRemote)
        {
            AppendLine((isRemote ? "Fetching remote batch file: " : "Reading batch file: ") + source, DarkTheme.AccentCyan, true);
            List<string> entries;
            try
            {
                entries = DownloaderService.LoadBatchEntries(source, isRemote);
            }
            catch (Exception ex)
            {
                AppendLine("[ERROR] Unable to read batch file: " + ex.Message, DarkTheme.AccentRed, true);
                AppendBlankLine();
                return;
            }

            if (entries.Count == 0)
            {
                AppendLine("[INFO] The batch file contains no URLs.", DarkTheme.AccentYellow, false);
                AppendBlankLine();
                return;
            }

            AppendLine("[BATCH] Found " + entries.Count + " entry(ies) to process.", DarkTheme.AccentGreen, true);
            int okCount = 0;

            for (int i = 0; i < entries.Count; i++)
            {
                if (_isClosing) break;
                string entry = entries[i];
                AppendLine("[" + (i + 1) + "/" + entries.Count + "] Processing: " + entry, DarkTheme.AccentCyan, true);

                InputKind k = DownloaderService.ClassifyInput(entry);
                if (k == InputKind.StreamingServiceUrl)
                {
                    if (ProcessStreamingDownload(tools, entry) > 0) okCount++;
                }
                else if (k == InputKind.WebUrl || k == InputKind.YouTubeId)
                {
                    OperationResult res = DownloaderService.DownloadTarget(_config, tools, entry, null, null, BuildCallbacks());
                    if (res.Cancelled) break;
                    if (res.ExitCode == 0)
                    {
                        okCount++;
                        AppendLine("  [OK] Downloaded.", DarkTheme.AccentGreen, false);
                    }
                    else
                    {
                        AppendLine("  [ERROR] " + res.ErrorMessage, DarkTheme.AccentRed, false);
                    }
                }
                else
                {
                    AppendLine("  [SKIPPED] Invalid URL or ID in batch file: " + entry, DarkTheme.AccentYellow, false);
                }
            }

            AppendPanel(
                "Batch Summary",
                new string[] { "Completed: " + okCount + "/" + entries.Count + " item(s) saved to " + _config.SavePath },
                okCount > 0 ? DarkTheme.AccentGreen : DarkTheme.AccentRed);
        }

        private int ProcessStreamingDownload(ToolPaths tools, string rawInput)
        {
            AppendLine("Resolving streaming metadata (no API key)...", DarkTheme.AccentCyan, true);
            UpdateProgressUi("Resolving streaming metadata...", null, "", "", "", "");

            ResolvedCollection collection;
            try
            {
                collection = StreamingResolver.ResolveStreamingInput(rawInput);
            }
            catch (Exception ex)
            {
                AppendLine("[ERROR] " + ex.Message, DarkTheme.AccentRed, true);
                AppendBlankLine();
                return 0;
            }

            if (collection == null || collection.Tracks.Count == 0)
            {
                AppendLine("[ERROR] No track could be extracted from this link.", DarkTheme.AccentRed, true);
                AppendBlankLine();
                return 0;
            }

            if (!string.IsNullOrEmpty(collection.Notice))
            {
                AppendLine("[NOTE] " + collection.Notice, DarkTheme.AccentYellow, false);
            }

            string targetFolder = _config.SavePath;
            if (collection.IsPlaylistOrAlbum && _config.PlaylistSubfolder && !string.IsNullOrWhiteSpace(collection.CollectionTitle))
            {
                string safeName = SanitizeFolderName(collection.CollectionTitle);
                if (!string.IsNullOrEmpty(safeName))
                {
                    targetFolder = Path.Combine(_config.SavePath, safeName);
                    try { Directory.CreateDirectory(targetFolder); } catch { targetFolder = _config.SavePath; }
                }
            }

            if (collection.IsPlaylistOrAlbum)
            {
                AppendLine("[" + collection.PlatformName.ToUpperInvariant() + "] \"" + collection.CollectionTitle + "\" (" + collection.Tracks.Count + " track(s))", DarkTheme.AccentGreen, true);
            }

            int successCount = 0;
            for (int i = 0; i < collection.Tracks.Count; i++)
            {
                if (_isClosing) break;
                ResolvedTrack track = collection.Tracks[i];
                string query = StreamingResolver.FormatQuery(track);

                if (collection.Tracks.Count > 1)
                {
                    AppendLine("[" + (i + 1) + "/" + collection.Tracks.Count + "] Matching: " + query, DarkTheme.AccentYellow, false);
                }
                else
                {
                    AppendLine(collection.PlatformName + " -> " + query + (track.DurationSeconds.HasValue ? " (" + track.DurationSeconds.Value + "s)" : ""), DarkTheme.TextPrimary, false);
                }

                UpdateProgressUi("Searching YouTube for: " + query, null, "", "", "", "");
                YouTubeCandidate match = StreamingResolver.FindBestYouTubeMatch(track);
                string downloadTarget;

                if (match != null && !string.IsNullOrEmpty(match.Url))
                {
                    AppendLine("  Match: " + match.Title + (!string.IsNullOrEmpty(match.DurationText) ? " [" + match.DurationText + "]" : "") + " -> " + match.Url, DarkTheme.AccentGreen, false);
                    downloadTarget = match.Url;
                }
                else
                {
                    AppendLine("  Fallback: searching via yt-dlp ytsearch1...", DarkTheme.AccentYellow, false);
                    downloadTarget = "ytsearch1:" + query;
                }

                OperationResult res = DownloaderService.DownloadTarget(_config, tools, downloadTarget, false, targetFolder, BuildCallbacks());
                if (res.Cancelled)
                {
                    AppendLine("  [CANCELLED] Remaining items aborted.", DarkTheme.AccentYellow, true);
                    break;
                }
                if (res.ExitCode == 0)
                {
                    successCount++;
                }
                else
                {
                    AppendLine("  [ERROR] " + res.ErrorMessage, DarkTheme.AccentRed, false);
                }

                if (i + 1 < collection.Tracks.Count) Thread.Sleep(150);
            }

            AppendPanel(
                collection.PlatformName + " Summary",
                new string[] { "Completed: " + successCount + "/" + collection.Tracks.Count + " track(s) saved to " + targetFolder },
                successCount > 0 ? DarkTheme.AccentGreen : DarkTheme.AccentRed);

            return successCount;
        }

        private DownloadCallbacks BuildCallbacks()
        {
            DownloadCallbacks cb = new DownloadCallbacks();
            cb.VerboseRawLogs = _verboseRawLogs;
            cb.OnStage = delegate(string stage)
            {
                AppendLine("  -> " + stage, DarkTheme.TextMuted, false);
                UpdateProgressUi(stage, null, "", "", "", "");
            };
            cb.OnProgress = delegate(DownloadProgressInfo p)
            {
                string pctStr = p.Percent.HasValue ? p.Percent.Value.ToString("0.0") + "%" : "...";
                string sizeStr = (!string.IsNullOrEmpty(p.DownloadedText) && !string.IsNullOrEmpty(p.TotalText))
                    ? (p.DownloadedText + " / " + p.TotalText)
                    : p.TotalText;
                UpdateProgressUi("Downloading " + p.StreamKind + " stream...", p.Percent, pctStr, sizeStr, p.SpeedText, p.EtaText);
            };
            cb.OnRawLog = delegate(string line)
            {
                AppendLine("  [raw] " + line, DarkTheme.TextMuted, false);
            };
            return cb;
        }

        private void ReportSingleResult(OperationResult res, string saveDir)
        {
            if (res.Cancelled)
            {
                AppendLine("[CANCELLED] Download stopped by user.", DarkTheme.AccentYellow, true);
            }
            else if (res.ExitCode != 0)
            {
                AppendLine("[ERROR] " + res.ErrorMessage, DarkTheme.AccentRed, true);
            }
            else
            {
                string doneLabel = (_config.MediaType == "video") ? "Video(s) saved to " : "Audio(s) saved to ";
                AppendLine("[OK] " + doneLabel + saveDir + ".", DarkTheme.AccentGreen, true);
            }
            AppendBlankLine();
        }

        private bool EnsureSaveFolderExists()
        {
            if (Directory.Exists(_config.SavePath)) return true;

            AppendLine("[ERROR] Save folder \"" + _config.SavePath + "\" does not exist.", DarkTheme.AccentRed, true);
            AppendLine("  [1] Create this folder now", DarkTheme.TextPrimary, false);
            AppendLine("  [2] Select another folder", DarkTheme.TextPrimary, false);
            AppendLine("  [3] Cancel", DarkTheme.TextPrimary, false);

            string choice = AskInline("Choice (1-3) >");
            if (choice == "1")
            {
                try
                {
                    Directory.CreateDirectory(_config.SavePath);
                    AppendLine("[OK] Folder created: " + _config.SavePath, DarkTheme.AccentGreen, false);
                    return true;
                }
                catch (Exception ex)
                {
                    AppendLine("[ERROR] Unable to create folder: " + ex.Message, DarkTheme.AccentRed, true);
                    return false;
                }
            }
            if (choice == "2")
            {
                HandleSaveFolderSelection(false);
                return Directory.Exists(_config.SavePath);
            }
            AppendBlankLine();
            return false;
        }

        private void HandleSaveFolderSelection(bool askFirst)
        {
            if (askFirst)
            {
                AppendLine("Current save folder is: " + _config.SavePath, DarkTheme.TextPrimary, false);
                AppendLine("Do you want to change it? (y/n)", DarkTheme.AccentYellow, false);
                string choice = AskInline("Change (y/n) >");
                if (choice != "y" && choice != "yes")
                {
                    _config.SavePathChosen = true;
                    ConfigManager.Save(_config);
                    AppendLine("Keeping current save folder: " + _config.SavePath, DarkTheme.AccentYellow, false);
                    AppendBlankLine();
                    return;
                }
            }

            AppendLine("Opening Windows Explorer folder picker...", DarkTheme.TextMuted, false);
            IntPtr owner = IntPtr.Zero;
            RunOnUi(delegate { owner = Handle; });
            string picked = WindowsHelper.PickFolder("Choose a save folder", _config.SavePath, owner);

            if (string.IsNullOrEmpty(picked))
            {
                AppendLine("No folder selected. Keeping current save folder: " + _config.SavePath, DarkTheme.AccentYellow, false);
            }
            else
            {
                _config.SavePath = picked;
                _config.SavePathChosen = true;
                ConfigManager.Save(_config);
                AppendLine("[OK] Save folder updated to: " + _config.SavePath, DarkTheme.AccentGreen, true);
            }
            AppendBlankLine();
        }

        private void ShowFormatQualityMenu()
        {
            while (!_isClosing)
            {
                AppendPanel("Format & Quality Settings", new string[]
                {
                    "[1] Audio format       (current: " + _config.AudioFormat.ToUpperInvariant() + ")",
                    "[2] Video max quality  (current: " + _config.VideoQuality + ")",
                    "[3] Playlist subfolder (current: " + (_config.PlaylistSubfolder ? "Enabled" : "Disabled") + ")",
                    "[4] Back"
                }, DarkTheme.AccentCyan);

                string choice = AskInline("Option (1-4) >");
                if (choice == "1")
                {
                    AppendLine("Choose audio format: [1] MP3  [2] M4A  [3] FLAC  [4] OPUS  [5] WAV", DarkTheme.AccentYellow, false);
                    string a = AskInline("Audio (1-5) >");
                    switch (a)
                    {
                        case "1": _config.AudioFormat = "mp3"; break;
                        case "2": _config.AudioFormat = "m4a"; break;
                        case "3": _config.AudioFormat = "flac"; break;
                        case "4": _config.AudioFormat = "opus"; break;
                        case "5": _config.AudioFormat = "wav"; break;
                        default: continue;
                    }
                    ConfigManager.Save(_config);
                    RefreshUiState();
                    AppendLine("[OK] Audio format updated to: " + _config.AudioFormat.ToUpperInvariant(), DarkTheme.AccentGreen, true);
                    AppendBlankLine();
                }
                else if (choice == "2")
                {
                    AppendLine("Choose max video quality: [1] Best  [2] 1080p  [3] 720p  [4] 480p", DarkTheme.AccentYellow, false);
                    string v = AskInline("Video (1-4) >");
                    switch (v)
                    {
                        case "1": _config.VideoQuality = "best"; break;
                        case "2": _config.VideoQuality = "1080p"; break;
                        case "3": _config.VideoQuality = "720p"; break;
                        case "4": _config.VideoQuality = "480p"; break;
                        default: continue;
                    }
                    ConfigManager.Save(_config);
                    RefreshUiState();
                    AppendLine("[OK] Video quality updated to: " + _config.VideoQuality, DarkTheme.AccentGreen, true);
                    AppendBlankLine();
                }
                else if (choice == "3")
                {
                    AppendLine("Save playlists in a subfolder? [1] Enabled  [2] Disabled", DarkTheme.AccentYellow, false);
                    string p = AskInline("Subfolder (1-2) >");
                    if (p == "1") _config.PlaylistSubfolder = true;
                    else if (p == "2") _config.PlaylistSubfolder = false;
                    else continue;
                    ConfigManager.Save(_config);
                    RefreshUiState();
                    AppendLine("[OK] Playlist subfolder: " + (_config.PlaylistSubfolder ? "Enabled" : "Disabled"), DarkTheme.AccentGreen, true);
                    AppendBlankLine();
                }
                else
                {
                    AppendBlankLine();
                    return;
                }
            }
        }

        private void RunUpdate()
        {
            ToolPaths tools = DownloaderService.GetToolPaths();
            if (string.IsNullOrEmpty(tools.YtDlpPath))
            {
                AppendLine("[ERROR] yt-dlp.exe not found. Cannot update.", DarkTheme.AccentRed, true);
                AppendBlankLine();
                return;
            }

            AppendLine("Checking for yt-dlp updates...", DarkTheme.AccentGreen, true);
            UpdateProgressUi("Updating yt-dlp.exe...", null, "", "", "", "");
            OperationResult res = DownloaderService.UpdateYtDlp(tools, BuildCallbacks());

            if (res.ExitCode == 0)
            {
                _config.InstallChecked = true;
                ConfigManager.Save(_config);
                AppendLine("[OK] yt-dlp update check complete.", DarkTheme.AccentGreen, true);
            }
            else
            {
                AppendLine("[ERROR] " + res.ErrorMessage, DarkTheme.AccentRed, true);
            }
            AppendBlankLine();
        }

        private void RunRepairCheck()
        {
            ConfigManager.EnsureDirectoriesExist();
            ConfigManager.Save(_config);
            ToolPaths tools = DownloaderService.GetToolPaths();

            if (tools.AreRequiredToolsReady)
            {
                AppendLine("[OK] Portable setup verified successfully.", DarkTheme.AccentGreen, true);
                AppendLine("  yt-dlp : " + tools.YtDlpPath, DarkTheme.TextPrimary, false);
                AppendLine("  ffmpeg : " + tools.FfmpegPath, DarkTheme.TextPrimary, false);
                AppendLine("  deno   : " + (tools.DenoPath ?? "Not found (optional, recommended for YouTube)"), DarkTheme.TextMuted, false);
                AppendBlankLine();
                OfferDesktopShortcut();
                OfferAddCliToUserPath();
            }
            else
            {
                EnsureToolsAvailable();
            }
        }

        private void OfferDesktopShortcut()
        {
            if (File.Exists(WindowsHelper.GetDesktopShortcutPath())) return;
            AppendLine("Do you want to create a Desktop shortcut? (y/n)", DarkTheme.AccentYellow, false);
            string choice = AskInline("Shortcut (y/n) >");
            if (choice == "y" || choice == "yes")
            {
                CreateShortcutFeedback();
            }
            else
            {
                AppendBlankLine();
            }
        }

        private void OfferAddCliToUserPath()
        {
            string appRoot = ConfigManager.GetAppRoot();
            string cliExe = Path.Combine(appRoot, "amd.exe");
            if (!File.Exists(cliExe) || WindowsHelper.IsDirectoryInUserPath(appRoot))
            {
                _config.UserPathPrompted = true;
                ConfigManager.Save(_config);
                return;
            }

            AppendLine("Do you want to add 'amd.exe' (CLI) to your Windows user PATH so you can type 'amd' from any terminal? (y/n)", DarkTheme.AccentYellow, false);
            string choice = AskInline("Add to PATH (y/n) >");
            _config.UserPathPrompted = true;
            ConfigManager.Save(_config);

            if (choice == "y" || choice == "yes")
            {
                if (WindowsHelper.AddDirectoryToUserPath(appRoot))
                {
                    AppendLine("[OK] Added to user PATH (no admin required). Open a new terminal to use 'amd'.", DarkTheme.AccentGreen, true);
                }
                else
                {
                    AppendLine("[ERROR] Could not update user PATH.", DarkTheme.AccentRed, false);
                }
            }
            AppendBlankLine();
        }

        private void AddCliToUserPathFromMenu()
        {
            string appRoot = ConfigManager.GetAppRoot();
            if (WindowsHelper.AddDirectoryToUserPath(appRoot))
            {
                _config.UserPathPrompted = true;
                ConfigManager.Save(_config);
                AppendLine("[OK] '" + appRoot + "' is in your user PATH. Open a new terminal to run 'amd'.", DarkTheme.AccentGreen, true);
            }
            else
            {
                AppendLine("[ERROR] Unable to modify user PATH.", DarkTheme.AccentRed, true);
            }
            AppendBlankLine();
        }

        private void ManageShortcutMenu()
        {
            AppendLine("### DESKTOP SHORTCUT ###", DarkTheme.AccentCyan, true);
            AppendLine("  [1] Create / update Desktop shortcut", DarkTheme.TextPrimary, false);
            AppendLine("  [2] Remove Desktop shortcut", DarkTheme.TextPrimary, false);
            AppendLine("  [3] Cancel", DarkTheme.TextPrimary, false);
            string choice = AskInline("Shortcut (1-3) >");
            if (choice == "1") CreateShortcutFeedback();
            else if (choice == "2")
            {
                AppendLine(WindowsHelper.RemoveDesktopShortcut() ? "[OK] Desktop shortcut removed." : "No Desktop shortcut found.", DarkTheme.AccentYellow, false);
            }
            AppendBlankLine();
        }

        private void CreateShortcutFeedback()
        {
            string exePath = Application.ExecutablePath;
            string workingDir = ConfigManager.GetAppRoot();
            string iconPath = Path.Combine(ConfigManager.GetSourcesDirectory(), "amd-icon.ico");
            if (WindowsHelper.CreateDesktopShortcut(exePath, workingDir, iconPath))
            {
                AppendLine("[OK] Desktop shortcut created.", DarkTheme.AccentGreen, true);
            }
            else
            {
                AppendLine("[ERROR] Unable to create Desktop shortcut.", DarkTheme.AccentRed, true);
            }
            AppendBlankLine();
        }

        private void RunUninstall()
        {
            AppendLine("WARNING: This will remove the Desktop shortcut, user PATH entry, and local config.ini. Are you sure? (y/n)", DarkTheme.AccentRed, true);
            string choice = AskInline("Confirm (y/n) >");
            if (choice != "y" && choice != "yes")
            {
                AppendLine("Uninstallation cancelled.", DarkTheme.TextMuted, false);
                AppendBlankLine();
                return;
            }

            if (WindowsHelper.RemoveDesktopShortcut()) AppendLine("Desktop shortcut removed.", DarkTheme.TextPrimary, false);
            if (WindowsHelper.RemoveDirectoryFromUserPath(ConfigManager.GetAppRoot())) AppendLine("Removed folder from user PATH.", DarkTheme.TextPrimary, false);

            string cfg = ConfigManager.GetConfigFilePath();
            if (File.Exists(cfg))
            {
                try { File.Delete(cfg); AppendLine("Configuration removed: " + cfg, DarkTheme.TextPrimary, false); } catch { }
            }

            if (Directory.Exists(@"C:\Program Files\yt-dlp"))
            {
                AppendLine("Note: Legacy folder 'C:\\Program Files\\yt-dlp' still exists and can be deleted manually.", DarkTheme.AccentYellow, false);
            }

            AppendLine("[OK] Cleanup complete! You can now delete this application folder manually.", DarkTheme.AccentGreen, true);
            AppendLine("Would you like to open our feedback page in your browser? (y/n)", DarkTheme.AccentYellow, false);
            string fb = AskInline("Feedback (y/n) >");
            if (fb != "y" && fb != "yes")
            {
                AppendLine("Uhh oh I still gonna open this feedback page: " + FeedbackUrl, DarkTheme.TextMuted, false);
            }
            WindowsHelper.OpenWebUrl(FeedbackUrl);
            Thread.Sleep(600);
            RunOnUi(delegate { Close(); });
        }

        private void ImportBatchFileFromDialog()
        {
            string file = WindowsHelper.PickTextFile("Select a .txt file with URLs", Handle);
            if (!string.IsNullOrEmpty(file))
            {
                HandleSubmittedText(file);
            }
        }

        private void TogglePlaylistSubfolder()
        {
            _config.PlaylistSubfolder = !_config.PlaylistSubfolder;
            ConfigManager.Save(_config);
            RefreshUiState();
            AppendLine("[OK] Playlist subfolders: " + (_config.PlaylistSubfolder ? "Enabled" : "Disabled"), DarkTheme.AccentGreen, false);
            AppendBlankLine();
        }

        private void ToggleRawLogs()
        {
            _verboseRawLogs = !_verboseRawLogs;
            _rawLogsMenuItem.Checked = _verboseRawLogs;
            AppendLine("[INFO] Raw yt-dlp logs: " + (_verboseRawLogs ? "Enabled" : "Disabled"), DarkTheme.AccentCyan, false);
            AppendBlankLine();
        }

        private void PrintHeader()
        {
            AppendPanel("Auto Medias Downloader v" + AppInfo.DisplayVersion + " - GauGoth Corp.", new string[]
            {
                "Copyright (c) 2021-" + AppInfo.CopyrightYear + " GauGoth Corp. All rights reserved.",
                "Portable Media Downloader (YouTube, Spotify, Deezer, Apple Music & 1000+ sites)",
                "Type 'help' or press F1 for commands. Use 'a'/'audio' or 'v'/'video' to switch mode."
            }, DarkTheme.AccentCyan);
        }

        private void ShowStatus()
        {
            ToolPaths tools = DownloaderService.GetToolPaths();
            bool inPath = WindowsHelper.IsDirectoryInUserPath(ConfigManager.GetAppRoot());

            AppendPanel("Current Status & Configuration", new string[]
            {
                "App Version        : v" + AppInfo.FullVersion + " (" + AppInfo.ReleaseDate + ")",
                "Mode               : " + _config.MediaType.ToUpperInvariant(),
                "Audio Format       : " + _config.AudioFormat.ToUpperInvariant(),
                "Video Quality      : " + _config.VideoQuality,
                "Playlist Subfolder : " + (_config.PlaylistSubfolder ? "Enabled" : "Disabled"),
                "Save Folder        : " + _config.SavePath,
                "Config File        : " + ConfigManager.GetConfigFilePath(),
                "CLI in User PATH   : " + (inPath ? "Yes ('amd' ready)" : "No"),
                "yt-dlp             : " + DownloaderService.GetToolVersion(tools.YtDlpPath, "--version") + " (" + (tools.YtDlpPath ?? "Missing") + ")",
                "ffmpeg             : " + (tools.FfmpegPath ?? "Missing"),
                "deno (JS runtime)  : " + (string.IsNullOrEmpty(tools.DenoPath) ? "Missing (optional)" : DownloaderService.GetToolVersion(tools.DenoPath, "--version"))
            }, DarkTheme.AccentCyan);
        }

        private void ShowAboutPanel()
        {
            AppendPanel("About Auto Medias Downloader", new string[]
            {
                "Version " + AppInfo.FullVersion + " (" + AppInfo.ReleaseDate + ")",
                "Developed by GauGoth Corp. | " + WebsiteUrl,
                "Source & Releases: " + GitHubRepoUrl
            }, DarkTheme.AccentBlue);
        }

        private void ShowHelp()
        {
            AppendPanel("HELP - Auto Medias Downloader (v" + AppInfo.DisplayVersion + ")", new string[]
            {
                "Auto Medias Downloader is a powerful medias downloading tool powered by yt-dlp and ffmpeg.",
                "[CAUTION] Intended for personal use only. Respect copyright laws and website policies.",
                "Portable mode: runs from amd\\sources\\ (yt-dlp.exe, ffmpeg.exe, optional deno.exe) without admin rights."
            }, DarkTheme.AccentCyan);

            AppendLine("### HOW TO USE ###", DarkTheme.AccentCyan, true);
            AppendLine("- Switch mode : type 'a'/'audio' or 'v'/'video' (or use the Mode menu).", DarkTheme.AccentYellow, false);
            AppendLine("- Media / ID  : paste any URL (including '&' parameters) or YouTube ID and press Enter.", DarkTheme.AccentYellow, false);
            AppendLine("- Batch .txt  : paste, drag-and-drop, or enter a local path OR http/https URL to a .txt file.", DarkTheme.TextPrimary, false);
            AppendLine("- Spotify / Deezer / Apple Music : paste a track, album, or playlist URL (or short link). Note: Spotify embeds expose up to 100 tracks per playlist.", DarkTheme.AccentYellow, false);
            AppendLine("- Commands    : saveto | open | format | status | update | shortcut | install | uninstall | cls | license | exit", DarkTheme.TextPrimary, false);
            AppendLine("- CLI tool    : run 'amd --help' in a terminal for command-line flags (-u, -a, -v, -f, -o...).", DarkTheme.TextMuted, false);
            AppendLine("- Save folder : " + _config.SavePath + " (" + _config.AudioFormat.ToUpperInvariant() + " / MP4 " + _config.VideoQuality + ")", DarkTheme.TextPrimary, false);
            AppendBlankLine();
        }

        private void ShowLicenseText()
        {
            AppendPanel("LICENSE - Auto Medias Downloader v" + AppInfo.DisplayVersion, new string[]
            {
                "License file (" + AppInfo.ReleaseDate + ") - Copyright (c) 2021-" + AppInfo.CopyrightYear + " GauGoth Corp.",
                "Free for personal, non-commercial use on Windows 10 and 11.",
                "All rights reserved. Reproduction or redistribution without GauGoth Corp. agreement is forbidden.",
                "Distributed \"AS IS\" without warranty of any kind. Users assume all risks.",
                "Uses yt-dlp (https://github.com/yt-dlp/yt-dlp) and FFmpeg. Website: " + WebsiteUrl
            }, DarkTheme.AccentCyan);
        }

        private void RefreshUiState()
        {
            RunOnUi(delegate()
            {
                bool isVideo = (_config.MediaType == "video");
                _audioModeMenuItem.Checked = !isVideo;
                _videoModeMenuItem.Checked = isVideo;
                _playlistSubMenuItem.Checked = _config.PlaylistSubfolder;
                if (_pendingInputHandler == null) ResetPromptBadge();
            });
        }

        private void ResetPromptBadge()
        {
            bool isVideo = (_config != null && _config.MediaType == "video");
            _promptBadge.Text = isVideo ? "[VIDEO] >" : "[AUDIO] >";
            _promptBadge.ForeColor = isVideo ? DarkTheme.AccentYellow : DarkTheme.AccentCyan;
        }

        private void RequestCancel()
        {
            DownloaderService.CancelCurrentOperation();
            _downloadQueue.Clear();
            AppendLine("[STOP] Cancelling active operation and clearing queue...", DarkTheme.AccentYellow, true);
        }

        private string AskInline(string customBadge)
        {
            using (AutoResetEvent wait = new AutoResetEvent(false))
            {
                string answer = string.Empty;
                _inlineWaitEvent = wait;

                RunOnUi(delegate()
                {
                    _promptBadge.Text = customBadge;
                    _promptBadge.ForeColor = DarkTheme.AccentYellow;
                    _pendingInputHandler = delegate(string text)
                    {
                        answer = (text ?? string.Empty).Trim().ToLowerInvariant();
                        wait.Set();
                    };
                    _inputBox.Focus();
                });

                wait.WaitOne();
                _inlineWaitEvent = null;
                return answer;
            }
        }

        private void EnqueueInputOnUi(string text)
        {
            RunOnUi(delegate { HandleSubmittedText(text); });
        }

        private void UpdateProgressUi(string stage, double? percent, string pctText, string sizeText, string speedText, string etaText)
        {
            RunOnUi(delegate()
            {
                if (!_progressPanel.Visible) _progressPanel.Visible = true;
                _stageLabel.Text = stage;
                _progressBar.SetProgress(percent, true);
                List<string> stats = new List<string>();
                if (!string.IsNullOrEmpty(pctText)) stats.Add(pctText);
                if (!string.IsNullOrEmpty(sizeText)) stats.Add(sizeText);
                if (!string.IsNullOrEmpty(speedText)) stats.Add(speedText);
                if (!string.IsNullOrEmpty(etaText)) stats.Add("ETA " + etaText);
                _progressStatsLabel.Text = string.Join(" | ", stats.ToArray());
            });
        }

        private void HideProgress()
        {
            _progressBar.SetProgress(null, false);
            _progressPanel.Visible = false;
        }

        private void AppendPanel(string title, string[] lines, Color borderColor)
        {
            int maxLen = title.Length + 4;
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].Length > maxLen) maxLen = lines[i].Length;
            }
            if (maxLen > 92) maxLen = 92;

            string top = "+-- " + title + " " + new string('-', Math.Max(2, maxLen - title.Length - 2)) + "+";
            string bottom = "+" + new string('-', top.Length - 2) + "+";

            AppendLine(top, borderColor, true);
            for (int i = 0; i < lines.Length; i++)
            {
                AppendLine("| " + lines[i], DarkTheme.TextPrimary, false);
            }
            AppendLine(bottom, borderColor, true);
            AppendBlankLine();
        }

        private void AppendLine(string text, Color color, bool bold)
        {
            RunOnUi(delegate()
            {
                _outputBox.SelectionStart = _outputBox.TextLength;
                _outputBox.SelectionLength = 0;
                _outputBox.SelectionColor = color;
                _outputBox.SelectionFont = bold ? _monoBold : _monoRegular;
                _outputBox.AppendText(text + Environment.NewLine);
                _outputBox.SelectionStart = _outputBox.TextLength;
                _outputBox.ScrollToCaret();
            });
        }

        private void AppendBlankLine()
        {
            AppendLine(string.Empty, DarkTheme.TextPrimary, false);
        }

        private void RunOnUi(Action action)
        {
            if (_isClosing) return;
            if (InvokeRequired)
            {
                try { BeginInvoke(action); } catch { }
            }
            else
            {
                action();
            }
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
    }
}

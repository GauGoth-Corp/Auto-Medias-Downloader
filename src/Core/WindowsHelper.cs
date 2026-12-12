using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace AutoMediasDownloader
{
    internal static class WindowsHelper
    {
        private sealed class WindowHandleWrapper : IWin32Window
        {
            private readonly IntPtr _handle;

            public WindowHandleWrapper(IntPtr handle)
            {
                _handle = handle;
            }

            public IntPtr Handle
            {
                get { return _handle; }
            }
        }

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetConsoleWindow();

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private static readonly object ConsoleLock = new object();

        public static void WriteColored(string text, ConsoleColor color)
        {
            lock (ConsoleLock)
            {
                ConsoleColor previous = Console.ForegroundColor;
                Console.ForegroundColor = color;
                Console.Write(text);
                Console.ForegroundColor = previous;
            }
        }

        public static void WriteLineColored(string text, ConsoleColor color)
        {
            lock (ConsoleLock)
            {
                ConsoleColor previous = Console.ForegroundColor;
                Console.ForegroundColor = color;
                Console.WriteLine(text);
                Console.ForegroundColor = previous;
            }
        }

        public static void EnableDarkTitleBar(IntPtr windowHandle)
        {
            if (windowHandle == IntPtr.Zero)
            {
                return;
            }

            try
            {
                int enabled = 1;
                // Windows 11 & Windows 10 20H1+ (attr = 20), sinon Windows 10 1809/1909 (attr = 19)
                if (DwmSetWindowAttribute(windowHandle, 20, ref enabled, sizeof(int)) != 0)
                {
                    DwmSetWindowAttribute(windowHandle, 19, ref enabled, sizeof(int));
                }
            }
            catch
            {
                // Ignore sur d'anciennes builds Windows
            }
        }

        public static string PickFolder(string title, string initialPath)
        {
            return PickFolder(title, initialPath, IntPtr.Zero);
        }

        public static string PickFolder(string title, string initialPath, IntPtr ownerHandle)
        {
            IntPtr effectiveOwner = (ownerHandle != IntPtr.Zero) ? ownerHandle : GetConsoleWindow();
            string selectedPath = null;

            RunOnStaThread(delegate()
            {
                string modernResult;
                if (TryPickFolderModern(title, initialPath, effectiveOwner, out modernResult))
                {
                    selectedPath = modernResult;
                    return;
                }

                // Fallback si une build Windows atypique refuse la réflexion Vista
                using (FolderBrowserDialog fallback = new FolderBrowserDialog())
                {
                    fallback.Description = title;
                    fallback.ShowNewFolderButton = true;
                    if (!string.IsNullOrEmpty(initialPath) && Directory.Exists(initialPath))
                    {
                        fallback.SelectedPath = initialPath;
                    }

                    DialogResult res = (effectiveOwner != IntPtr.Zero)
                        ? fallback.ShowDialog(new WindowHandleWrapper(effectiveOwner))
                        : fallback.ShowDialog();

                    if (res == DialogResult.OK && !string.IsNullOrWhiteSpace(fallback.SelectedPath))
                    {
                        selectedPath = fallback.SelectedPath;
                    }
                }
            });

            return selectedPath;
        }

        public static string PickTextFile(string title, IntPtr ownerHandle)
        {
            IntPtr effectiveOwner = (ownerHandle != IntPtr.Zero) ? ownerHandle : GetConsoleWindow();
            string selectedFile = null;

            RunOnStaThread(delegate()
            {
                using (OpenFileDialog ofd = new OpenFileDialog())
                {
                    ofd.Title = title;
                    ofd.Filter = "Text files (*.txt)|*.txt|All files (*.*)|*.*";
                    ofd.CheckFileExists = true;
                    ofd.Multiselect = false;

                    DialogResult res = (effectiveOwner != IntPtr.Zero)
                        ? ofd.ShowDialog(new WindowHandleWrapper(effectiveOwner))
                        : ofd.ShowDialog();

                    if (res == DialogResult.OK && !string.IsNullOrWhiteSpace(ofd.FileName))
                    {
                        selectedFile = ofd.FileName;
                    }
                }
            });

            return selectedFile;
        }

        private static bool TryPickFolderModern(string title, string initialPath, IntPtr ownerHandle, out string selectedPath)
        {
            selectedPath = null;

            try
            {
                using (OpenFileDialog dialogHelper = new OpenFileDialog())
                {
                    dialogHelper.Title = string.IsNullOrEmpty(title) ? "Select a folder" : title;
                    dialogHelper.Filter = "Folders|\n";
                    dialogHelper.AddExtension = false;
                    dialogHelper.CheckFileExists = false;
                    dialogHelper.DereferenceLinks = true;
                    dialogHelper.Multiselect = false;

                    if (!string.IsNullOrEmpty(initialPath) && Directory.Exists(initialPath))
                    {
                        dialogHelper.InitialDirectory = initialPath;
                    }

                    Assembly winFormsAsm = typeof(OpenFileDialog).Assembly;
                    Type iFileDialogType = winFormsAsm.GetType("System.Windows.Forms.FileDialogNative+IFileDialog");
                    Type fosEnumType = winFormsAsm.GetType("System.Windows.Forms.FileDialogNative+FOS");
                    Type vistaEventsType = winFormsAsm.GetType("System.Windows.Forms.FileDialog+VistaDialogEvents");

                    if (iFileDialogType == null || fosEnumType == null || vistaEventsType == null)
                    {
                        return false;
                    }

                    BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                    object vistaDialog = typeof(OpenFileDialog).GetMethod("CreateVistaDialog", flags).Invoke(dialogHelper, null);
                    typeof(OpenFileDialog).GetMethod("OnBeforeVistaDialog", flags).Invoke(dialogHelper, new object[] { vistaDialog });

                    uint currentOptions = Convert.ToUInt32(typeof(FileDialog).GetMethod("GetOptions", flags).Invoke(dialogHelper, null));
                    uint pickFoldersFlag = Convert.ToUInt32(Enum.Parse(fosEnumType, "FOS_PICKFOLDERS"));
                    iFileDialogType.GetMethod("SetOptions", flags).Invoke(vistaDialog, new object[] { currentOptions | pickFoldersFlag });

                    ConstructorInfo eventsCtor = vistaEventsType.GetConstructor(flags, null, new Type[] { typeof(FileDialog) }, null);
                    object eventsSink = eventsCtor.Invoke(new object[] { dialogHelper });

                    object[] adviseParams = new object[] { eventsSink, (uint)0 };
                    iFileDialogType.GetMethod("Advise", flags).Invoke(vistaDialog, adviseParams);
                    uint cookie = Convert.ToUInt32(adviseParams[1]);

                    try
                    {
                        int hr = Convert.ToInt32(iFileDialogType.GetMethod("Show", flags).Invoke(vistaDialog, new object[] { ownerHandle }));
                        if (hr == 0 && !string.IsNullOrWhiteSpace(dialogHelper.FileName))
                        {
                            selectedPath = dialogHelper.FileName;
                        }
                        return true;
                    }
                    finally
                    {
                        iFileDialogType.GetMethod("Unadvise", flags).Invoke(vistaDialog, new object[] { cookie });
                        GC.KeepAlive(eventsSink);
                    }
                }
            }
            catch
            {
                return false;
            }
        }

        private static void RunOnStaThread(Action action)
        {
            if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
            {
                action();
                return;
            }

            Thread sta = new Thread(delegate() { action(); });
            sta.SetApartmentState(ApartmentState.STA);
            sta.Start();
            sta.Join();
        }

        public static bool OpenFolderInExplorer(string folderPath)
        {
            if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
            {
                return false;
            }

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = "explorer.exe";
                psi.Arguments = QuoteArgument(folderPath);
                psi.UseShellExecute = true;
                Process.Start(psi);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool OpenWebUrl(string url)
        {
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri))
            {
                return false;
            }
            if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            {
                return false;
            }

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = uri.AbsoluteUri;
                psi.UseShellExecute = true;
                Process.Start(psi);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool IsDirectoryInUserPath(string directory)
        {
            string normalizedTarget = NormalizeDir(directory);
            string userPath = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.User) ?? string.Empty;
            string[] parts = userPath.Split(';');
            for (int i = 0; i < parts.Length; i++)
            {
                if (string.Equals(NormalizeDir(parts[i]), normalizedTarget, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Ajoute le dossier au PATH utilisateur (HKCU\Environment) sans droits administrateur.
        /// </summary>
        public static bool AddDirectoryToUserPath(string directory)
        {
            try
            {
                if (IsDirectoryInUserPath(directory))
                {
                    return true;
                }

                string userPath = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.User) ?? string.Empty;
                string cleanedTarget = directory.Trim().TrimEnd('\\');
                string newPath = string.IsNullOrWhiteSpace(userPath)
                    ? cleanedTarget
                    : userPath.TrimEnd(';') + ";" + cleanedTarget;

                Environment.SetEnvironmentVariable("Path", newPath, EnvironmentVariableTarget.User);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool RemoveDirectoryFromUserPath(string directory)
        {
            try
            {
                string normalizedTarget = NormalizeDir(directory);
                string userPath = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.User) ?? string.Empty;
                if (string.IsNullOrWhiteSpace(userPath))
                {
                    return false;
                }

                string[] parts = userPath.Split(';');
                List<string> kept = new List<string>();
                bool removed = false;

                for (int i = 0; i < parts.Length; i++)
                {
                    string item = parts[i].Trim();
                    if (string.IsNullOrEmpty(item))
                    {
                        continue;
                    }
                    if (string.Equals(NormalizeDir(item), normalizedTarget, StringComparison.OrdinalIgnoreCase))
                    {
                        removed = true;
                        continue;
                    }
                    kept.Add(item);
                }

                if (removed)
                {
                    Environment.SetEnvironmentVariable("Path", string.Join(";", kept.ToArray()), EnvironmentVariableTarget.User);
                }
                return removed;
            }
            catch
            {
                return false;
            }
        }

        private static string NormalizeDir(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return string.Empty;
            try
            {
                return Path.GetFullPath(path.Trim().Trim('"')).TrimEnd('\\', '/');
            }
            catch
            {
                return path.Trim().Trim('"').TrimEnd('\\', '/');
            }
        }

        public static string GetDesktopShortcutPath()
        {
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            return Path.Combine(desktop, "Auto Medias Downloader.lnk");
        }

        public static bool CreateDesktopShortcut(string exePath, string workingDirectory, string iconPath)
        {
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null)
            {
                return false;
            }

            object shell = null;
            object shortcut = null;

            try
            {
                string shortcutPath = GetDesktopShortcutPath();
                shell = Activator.CreateInstance(shellType);
                shortcut = shellType.InvokeMember(
                    "CreateShortcut",
                    BindingFlags.InvokeMethod,
                    null,
                    shell,
                    new object[] { shortcutPath });

                Type scType = shortcut.GetType();
                scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { exePath });
                scType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { workingDirectory });
                scType.InvokeMember("WindowStyle", BindingFlags.SetProperty, null, shortcut, new object[] { 1 });

                if (!string.IsNullOrEmpty(iconPath) && File.Exists(iconPath))
                {
                    scType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { iconPath });
                }

                scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (shortcut != null && Marshal.IsComObject(shortcut)) Marshal.ReleaseComObject(shortcut);
                if (shell != null && Marshal.IsComObject(shell)) Marshal.ReleaseComObject(shell);
            }
        }

        public static bool RemoveDesktopShortcut()
        {
            string shortcutPath = GetDesktopShortcutPath();
            if (!File.Exists(shortcutPath))
            {
                return false;
            }

            try
            {
                File.Delete(shortcutPath);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static string QuoteArgument(string argument)
        {
            if (string.IsNullOrEmpty(argument))
            {
                return "\"\"";
            }

            bool needsQuotes = false;
            for (int i = 0; i < argument.Length; i++)
            {
                char c = argument[i];
                if (char.IsWhiteSpace(c) || c == '"')
                {
                    needsQuotes = true;
                    break;
                }
            }

            if (!needsQuotes)
            {
                return argument;
            }

            StringBuilder sb = new StringBuilder();
            sb.Append('"');

            int backslashCount = 0;
            for (int i = 0; i < argument.Length; i++)
            {
                char c = argument[i];
                if (c == '\\')
                {
                    backslashCount++;
                }
                else if (c == '"')
                {
                    sb.Append('\\', backslashCount * 2 + 1);
                    sb.Append('"');
                    backslashCount = 0;
                }
                else
                {
                    if (backslashCount > 0)
                    {
                        sb.Append('\\', backslashCount);
                        backslashCount = 0;
                    }
                    sb.Append(c);
                }
            }

            if (backslashCount > 0)
            {
                sb.Append('\\', backslashCount * 2);
            }

            sb.Append('"');
            return sb.ToString();
        }

        public static string JoinArguments(IList<string> args)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < args.Count; i++)
            {
                if (i > 0) sb.Append(' ');
                sb.Append(QuoteArgument(args[i]));
            }
            return sb.ToString();
        }
    }
}
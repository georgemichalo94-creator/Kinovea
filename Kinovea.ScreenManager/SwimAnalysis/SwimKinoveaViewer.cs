#region License
/*
Copyright © Kinovea contributors. Swim race analysis module.
This file is part of Kinovea and is distributed under the terms of the GNU General Public License v2.
*/
#endregion
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Kinovea.Services;

namespace Kinovea.ScreenManager
{
    /// <summary>
    /// (2.55.0) The videos of the recordings («όλα μαζί», the unified video of the cameras) in Kinovea, not in the player of Windows: in
    /// a second window of Kinovea, «Προβολή Swim», the screens of the cameras staying as they are in theirs. The first video starts that
    /// window (this program with -swimViewer: never saved, it never becomes the window of the next start); the next ones go to it while
    /// it is open (a message of Windows between the two windows). The player of Windows only when Kinovea cannot be started.
    /// </summary>
    public static class SwimKinoveaViewer
    {
        private const string CommandStart = "Open_";
        private const int WM_COPYDATA = 0x004A;
        private const int SW_RESTORE = 9;
        private const uint SMTO_ABORTIFHUNG = 0x0002;
        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);
        private static readonly object locker = new object();
        private static Process starting;
        private static DateTime startedAt = DateTime.MinValue;
        private static string first;
        private static string waiting;
        private static System.Threading.Timer poll;

        [StructLayout(LayoutKind.Sequential)]
        private struct CopyData
        {
            public IntPtr dwData;
            public int cbData;
            public IntPtr lpData;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SendMessageTimeout(IntPtr hWnd, int msg, IntPtr wParam, ref CopyData lParam, uint flags, uint timeout, out IntPtr result);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AllowSetForegroundWindow(uint processId);

        /// <summary>The title of the window of the videos.</summary>
        public static string Title
        {
            get { return "Kinovea [" + WindowManager.SwimViewerName + "]"; }
        }

        /// <summary>The command of a video: "Swim.Open_" and its path in base 64 (the dots of a path would split the command).</summary>
        public static string Command(string path)
        {
            return "Swim." + CommandStart + Convert.ToBase64String(Encoding.UTF8.GetBytes(path ?? ""));
        }

        /// <summary>The path of the second part of a command ("Open_…"), null when it is not one.</summary>
        public static string PathOf(string part)
        {
            if (string.IsNullOrEmpty(part) || !part.StartsWith(CommandStart, StringComparison.Ordinal))
                return null;

            try
            {
                return Encoding.UTF8.GetString(Convert.FromBase64String(part.Substring(CommandStart.Length)));
            }
            catch (FormatException)
            {
                return null;
            }
        }

        /// <summary>The arguments that start the window of the videos on a video.</summary>
        public static string Arguments(string path)
        {
            return "-video \"" + path + "\" -stretch -hideExplorer -swimViewer";
        }

        /// <summary>A video of the recordings in the window of the videos (started when it is not open).</summary>
        public static void Open(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                return;

            try
            {
                IntPtr window = FindWindow(null, Title);
                if (window != IntPtr.Zero)
                {
                    Send(window, path);
                    return;
                }

                lock (locker)
                {
                    // Started a moment ago and not shown yet: the video goes to it as soon as it is.
                    if (starting != null && !starting.HasExited && DateTime.Now - startedAt < TimeSpan.FromSeconds(60))
                    {
                        waiting = path;
                        return;
                    }

                    string exe = Application.ExecutablePath;
                    starting = Process.Start(new ProcessStartInfo(exe, Arguments(path)) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe) });
                    startedAt = DateTime.Now;
                    first = path;
                    waiting = null;
                    if (poll == null)
                        poll = new System.Threading.Timer(Poll, null, 1000, 1000);
                }

                log.Debug("The window of the videos of the recordings started on a video.");
            }
            catch (Exception e)
            {
                log.Error("A video of the recordings did not open in Kinovea: in the player of Windows.", e);
                try
                {
                    Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
                }
                catch (Exception e2)
                {
                    log.Error("Nor in the player of Windows.", e2);
                }
            }
        }

        /// <summary>
        /// The window started: the video asked meanwhile goes to it as soon as it is shown (it shows its first video first). A window
        /// that does not show within 60 s is stopped (it never showed: nothing of the user in it) and the video goes to the player of
        /// Windows.
        /// </summary>
        private static void Poll(object state)
        {
            string path;
            string firstPath;
            Process process;
            lock (locker)
            {
                path = waiting;
                firstPath = first;
                process = starting;
            }

            try
            {
                IntPtr window = FindWindow(null, Title);
                bool exited = process == null || process.HasExited;
                bool late = DateTime.Now - startedAt > TimeSpan.FromSeconds(60);
                if (window == IntPtr.Zero && !exited && !late)
                    return;

                lock (locker)
                {
                    waiting = null;
                    first = null;
                    if (poll != null)
                    {
                        poll.Dispose();
                        poll = null;
                    }
                }

                if (window != IntPtr.Zero)
                {
                    log.DebugFormat("The window of the videos of the recordings shown after {0:0} s.", (DateTime.Now - startedAt).TotalSeconds);
                    if (path != null)
                        Send(window, path);

                    return;
                }

                if (!exited)
                {
                    log.Error("The window of the videos of the recordings did not show in 60 s: stopped, the video in the player of Windows.");
                    try
                    {
                        process.Kill();
                    }
                    catch (Exception e)
                    {
                        log.Error("Could not stop the window of the videos.", e);
                    }
                }
                else
                {
                    log.Error("The window of the videos of the recordings closed before it showed: the video in the player of Windows.");
                }

                string video = path ?? firstPath;
                if (!string.IsNullOrEmpty(video) && File.Exists(video))
                    Process.Start(new ProcessStartInfo(video) { UseShellExecute = true });
            }
            catch (Exception e)
            {
                log.Error("Error while waiting for the window of the videos of the recordings.", e);
            }
        }

        /// <summary>The video to the window of the videos, that window in front.</summary>
        private static void Send(IntPtr window, string path)
        {
            uint processId;
            GetWindowThreadProcessId(window, out processId);
            if (processId != 0)
                AllowSetForegroundWindow(processId);

            string message = "Kinovea:" + Command(path);
            IntPtr data = Marshal.StringToHGlobalUni(message);
            try
            {
                CopyData copy = new CopyData { dwData = IntPtr.Zero, cbData = (message.Length + 1) * 2, lpData = data };
                IntPtr result;
                SendMessageTimeout(window, WM_COPYDATA, IntPtr.Zero, ref copy, SMTO_ABORTIFHUNG, 10000, out result);
            }
            finally
            {
                Marshal.FreeHGlobal(data);
            }

            if (IsIconic(window))
                ShowWindow(window, SW_RESTORE);

            SetForegroundWindow(window);
            log.Debug("A video of the recordings sent to the window of the videos.");
        }
    }
}

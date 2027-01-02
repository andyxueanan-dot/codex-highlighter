using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Management;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

[assembly: AssemblyTitle("Codex Highlighter")]
[assembly: AssemblyDescription("Persistent five-color text highlighting for the Codex desktop transcript")]
[assembly: AssemblyProduct("Codex Highlighter")]
[assembly: AssemblyVersion("1.6.0.0")]
[assembly: AssemblyFileVersion("1.6.0.0")]

namespace CodexHighlighter
{
    internal static class Program
    {
        private const string MutexName = "Local\\CodexHighlighter-7E6D1E2B-61EE-4F85-90DD-6B6791A5A61D";

        [STAThread]
        private static int Main(string[] args)
        {
            if (HasArgument(args, "--self-test"))
            {
                return SelfTest.Run(
                    GetArgumentValue(args, "--self-test-output"),
                    HasArgument(args, "--skip-codex-check"));
            }

            bool created;
            using (LaunchRequestSignal launchRequest = new LaunchRequestSignal(LaunchRequestSignal.Name))
            using (Mutex mutex = new Mutex(true, MutexName, out created))
            {
                if (!created)
                {
                    if (!HasArgument(args, "--startup"))
                    {
                        // This short-lived process was launched by the user's click.
                        // Use/transfer its foreground permission before returning to
                        // the background tray process (which may not have permission).
                        CodexProcessManager.FocusFromShortcut();
                        launchRequest.Request();
                    }
                    return 0;
                }

                try
                {
                    Log.Write("Application started (background=" +
                        HasArgument(args, "--startup") + ", pid=" +
                        Process.GetCurrentProcess().Id + ")");
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    Application.Run(new HighlighterApplicationContext(
                        HasArgument(args, "--startup"), launchRequest));
                    Log.Write("Application exited normally");
                    return 0;
                }
                catch (Exception exception)
                {
                    Log.Write("Fatal error", exception);
                    MessageBox.Show(
                        Ui.T("Codex Highlighter 无法启动。\r\n\r\n", "Codex Highlighter could not start.\r\n\r\n") + exception.Message +
                        Ui.T("\r\n\r\n日志：", "\r\n\r\nLog: ") + AppPaths.LogFile,
                        "Codex Highlighter",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                    return 1;
                }
            }
        }

        private static bool HasArgument(string[] args, string name)
        {
            foreach (string value in args)
            {
                if (string.Equals(value, name, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static string GetArgumentValue(string[] args, string name)
        {
            for (int index = 0; index + 1 < args.Length; index++)
            {
                if (string.Equals(args[index], name, StringComparison.OrdinalIgnoreCase))
                {
                    return args[index + 1];
                }
            }
            return null;
        }
    }

    // Chinese UI when Windows is set to Chinese, English for every other language.
    // CODEX_HIGHLIGHTER_LANG=zh or en overrides the Windows setting.
    internal static class Ui
    {
        internal static bool Chinese = Detect();

        internal static string Language { get { return Chinese ? "zh" : "en"; } }

        internal static string T(string chinese, string english)
        {
            return Chinese ? chinese : english;
        }

        private static bool Detect()
        {
            try
            {
                string forced = Environment.GetEnvironmentVariable("CODEX_HIGHLIGHTER_LANG");
                if (!string.IsNullOrEmpty(forced))
                    return forced.Trim().StartsWith("zh", StringComparison.OrdinalIgnoreCase);
                return string.Equals(System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName,
                    "zh", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }
    }

    internal static class AppPaths
    {
        // Tests set CODEX_HIGHLIGHTER_HOME to an absolute temporary directory so
        // they never read or write the user's real data and log.
        internal const string HomeOverrideVariable = "CODEX_HIGHLIGHTER_HOME";
        internal static readonly string Root = ResolveRoot();
        internal static readonly string DataFile = Path.Combine(Root, "highlights.json");
        internal static readonly string PortFile = Path.Combine(Root, "cdp-port.txt");
        internal static readonly string LogFile = Path.Combine(Root, "CodexHighlighter.log");

        internal static void Ensure()
        {
            Directory.CreateDirectory(Root);
        }

        private static string ResolveRoot()
        {
            string overridden = Environment.GetEnvironmentVariable(HomeOverrideVariable);
            if (!string.IsNullOrWhiteSpace(overridden) && Path.IsPathRooted(overridden))
            {
                return Path.GetFullPath(overridden);
            }
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "CodexHighlighter");
        }
    }

    internal static class Log
    {
        private static readonly object Gate = new object();

        internal static void Write(string message)
        {
            Write(message, null);
        }

        internal static void Write(string message, Exception exception)
        {
            try
            {
                AppPaths.Ensure();
                string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " " + message;
                if (exception != null) line += "\r\n" + exception;
                lock (Gate)
                {
                    if (File.Exists(AppPaths.LogFile) &&
                        new FileInfo(AppPaths.LogFile).Length > 2 * 1024 * 1024)
                    {
                        string previous = AppPaths.LogFile + ".1";
                        if (File.Exists(previous)) File.Delete(previous);
                        File.Move(AppPaths.LogFile, previous);
                    }
                    File.AppendAllText(AppPaths.LogFile, line + "\r\n", Encoding.UTF8);
                }
            }
            catch
            {
            }
        }
    }

    internal sealed class HighlighterApplicationContext : ApplicationContext
    {
        private readonly NotifyIcon trayIcon;
        private readonly ToolStripMenuItem statusItem;
        private readonly ToolStripMenuItem reconnectItem;
        private readonly ToolStripMenuItem reinjectItem;
        private readonly System.Windows.Forms.Timer startupTimer;
        private readonly System.Windows.Forms.Timer uiTimer;
        private readonly HighlighterHost host;
        private readonly bool startupMode;
        private readonly LaunchRequestSignal launchRequest;
        private readonly Icon activeIcon;
        private readonly Icon inactiveIcon;
        private HighlightManagerForm managerForm;
        private bool connecting;

        internal HighlighterApplicationContext(bool startInBackground, LaunchRequestSignal request)
        {
            AppPaths.Ensure();
            startupMode = startInBackground;
            launchRequest = request;
            host = new HighlighterHost();

            ContextMenuStrip menu = new ContextMenuStrip();
            statusItem = new ToolStripMenuItem(Ui.T("状态：正在启动", "Status: starting"));
            statusItem.Enabled = false;
            reconnectItem = new ToolStripMenuItem(Ui.T("连接或重启 Codex（需确认）", "Connect or restart Codex (asks first)"), null, OnReconnect);
            reinjectItem = new ToolStripMenuItem(Ui.T("重新加载高亮功能", "Reload highlighting"), null, OnReinject);
            ToolStripMenuItem manageData = new ToolStripMenuItem(Ui.T("管理高亮数据", "Manage highlights"), null, OnManageData);
            ToolStripMenuItem openFolder = new ToolStripMenuItem(Ui.T("打开高亮数据目录", "Open data folder"), null, OnOpenFolder);
            ToolStripMenuItem starItem = new ToolStripMenuItem(Ui.T("觉得好用？去项目主页点个标星", "Like it? Star the project on GitHub"), null, OnStarOnGitHub);
            ToolStripMenuItem exit = new ToolStripMenuItem(Ui.T("退出高亮器", "Exit highlighter"), null, OnExit);
            menu.Items.Add(statusItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem(Ui.T("打开 Codex（带高亮）", "Open Codex (with highlights)"), null,
                delegate { OpenCodex(); }));
            menu.Items.Add(reconnectItem);
            menu.Items.Add(reinjectItem);
            ToolStripMenuItem autoRestart = new ToolStripMenuItem(Ui.T("从任意入口打开 Codex 都自动启用高亮", "Enable highlights however Codex is opened"));
            autoRestart.CheckOnClick = true;
            autoRestart.Checked = CodexAutoRestart.Enabled;
            autoRestart.CheckedChanged += delegate
            {
                try
                {
                    CodexAutoRestart.Enabled = autoRestart.Checked;
                    Log.Write("Automatic enable on normal launch: " + (autoRestart.Checked ? "on" : "off"));
                }
                catch (Exception exception)
                {
                    Log.Write("Could not change automatic enable setting", exception);
                    autoRestart.Checked = CodexAutoRestart.Enabled;
                }
            };
            menu.Items.Add(autoRestart);
            menu.Items.Add(manageData);
            menu.Items.Add(openFolder);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(starItem);
            menu.Items.Add(exit);

            activeIcon = CreateTrayIcon(Color.FromArgb(255, 235, 59), Color.FromArgb(90, 75, 0));
            inactiveIcon = CreateTrayIcon(Color.FromArgb(200, 200, 200), Color.FromArgb(95, 95, 95));
            trayIcon = new NotifyIcon();
            trayIcon.Icon = inactiveIcon;
            trayIcon.Text = Ui.T("Codex Highlighter - 正在启动", "Codex Highlighter - starting");
            trayIcon.ContextMenuStrip = menu;
            trayIcon.Visible = true;
            trayIcon.DoubleClick += OnShowStatus;

            startupTimer = new System.Windows.Forms.Timer();
            startupTimer.Interval = 250;
            startupTimer.Tick += OnStartup;
            startupTimer.Start();

            uiTimer = new System.Windows.Forms.Timer();
            uiTimer.Interval = 500;
            uiTimer.Tick += OnUiTick;
            uiTimer.Start();
        }

        private static Icon CreateTrayIcon(Color fill, Color outline)
        {
            Bitmap bitmap = new Bitmap(32, 32);
            using (Graphics graphics = Graphics.FromImage(bitmap))
            {
                graphics.Clear(Color.Transparent);
                graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (Brush shadow = new SolidBrush(Color.FromArgb(70, 0, 0, 0)))
                {
                    graphics.FillEllipse(shadow, 4, 5, 25, 25);
                }
                using (Brush body = new SolidBrush(fill))
                using (Pen border = new Pen(outline, 2))
                {
                    graphics.FillEllipse(body, 3, 3, 25, 25);
                    graphics.DrawEllipse(border, 3, 3, 25, 25);
                }
                using (Pen marker = new Pen(Color.FromArgb(55, 55, 55), 3))
                {
                    marker.StartCap = System.Drawing.Drawing2D.LineCap.Round;
                    marker.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                    graphics.DrawLine(marker, 10, 21, 22, 9);
                }
            }
            IntPtr handle = bitmap.GetHicon();
            Icon icon = Icon.FromHandle(handle).Clone() as Icon;
            bitmap.Dispose();
            return icon;
        }

        private void OnStartup(object sender, EventArgs eventArgs)
        {
            startupTimer.Stop();
            if (startupMode) host.StartWatching();
            else OpenCodex();
        }

        private async void OpenCodex()
        {
            if (connecting) return;
            connecting = true;
            reconnectItem.Enabled = false;
            try
            {
                CodexOpenResult result = await Task.Run(() => host.OpenCodex());
                Log.Write("Open Codex request completed: " + result);
                if (result == CodexOpenResult.WaitingForNextLaunch)
                {
                    host.MarkAttentionNoticeShown();
                    trayIcon.ShowBalloonTip(6000, Ui.T("检测到 Codex 正在运行", "Codex is already running"),
                        Ui.T("当前窗口尚未启用高亮。完全退出 Codex 后重新打开，即可自动启用。", "Highlights are not on in this window yet. Quit Codex completely and open it again to turn them on."),
                        ToolTipIcon.Info);
                }
                else if (result == CodexOpenResult.Started)
                {
                    // Accepting a launch request is not proof that a window or
                    // highlighter exists. Keep the UI responsive while verifying.
                    Stopwatch startup = Stopwatch.StartNew();
                    while (!host.IsActive && startup.Elapsed < TimeSpan.FromSeconds(45))
                        await Task.Delay(500);
                    if (!host.IsActive)
                        throw new InvalidOperationException(
                            Ui.T("Windows 已接受启动请求，但 45 秒内未能确认高亮已启用。\r\n", "Windows accepted the launch request, but highlights could not be confirmed within 45 seconds.\r\n") +
                            Ui.T("请查看托盘状态和日志；不要反复重启或切换账号。\r\n", "Check the tray status and the log. Avoid restarting repeatedly or switching accounts.\r\n") + AppPaths.LogFile);
                }
            }
            catch (Exception exception)
            {
                Log.Write("Open Codex failed", exception);
                MessageBox.Show(Ui.T("无法完成启动：\r\n\r\n", "Could not finish starting:\r\n\r\n") + exception.Message +
                    Ui.T("\r\n\r\n不会自动关闭或重启现有 Codex。", "\r\n\r\nThe running Codex will not be closed or restarted automatically."), "Codex Highlighter",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                connecting = false;
                reconnectItem.Enabled = true;
            }
        }

        private void ConnectInteractive()
        {
            if (connecting) return;
            connecting = true;
            reconnectItem.Enabled = false;
            statusItem.Text = Ui.T("状态：正在连接", "Status: connecting");
            try
            {
                host.EnsureConnected(true);
            }
            catch (Exception exception)
            {
                Log.Write("Connection failed", exception);
                MessageBox.Show(
                    Ui.T("连接 Codex 失败。\r\n\r\n", "Could not connect to Codex.\r\n\r\n") + exception.Message +
                    Ui.T("\r\n\r\n可以从托盘菜单再次连接。", "\r\n\r\nYou can connect again from the tray menu."),
                    "Codex Highlighter",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
            finally
            {
                connecting = false;
                reconnectItem.Enabled = true;
            }
        }

        private void OnReconnect(object sender, EventArgs eventArgs)
        {
            ConnectInteractive();
        }

        private void OnReinject(object sender, EventArgs eventArgs)
        {
            try
            {
                host.ForceReinject();
            }
            catch (Exception exception)
            {
                Log.Write("Manual reinjection failed", exception);
                MessageBox.Show(
                    Ui.T("重新加载失败：", "Reload failed: ") + exception.Message,
                    "Codex Highlighter",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }

        private void OnOpenFolder(object sender, EventArgs eventArgs)
        {
            AppPaths.Ensure();
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + AppPaths.Root + "\"")
            {
                UseShellExecute = true
            });
        }

        private const string RepositoryUrl = "https://github.com/andyxueanan-dot/codex-highlighter";

        private void OnStarOnGitHub(object sender, EventArgs eventArgs)
        {
            try
            {
                Process.Start(new ProcessStartInfo(RepositoryUrl)
                {
                    UseShellExecute = true
                });
            }
            catch (Exception exception)
            {
                Log.Write("Could not open the repository page", exception);
                MessageBox.Show(
                    Ui.T("无法打开浏览器，请手动访问：", "Could not open the browser. Please visit: ") + RepositoryUrl,
                    "Codex Highlighter",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
        }

        private void OnManageData(object sender, EventArgs eventArgs)
        {
            if (managerForm == null || managerForm.IsDisposed)
            {
                managerForm = new HighlightManagerForm(host);
            }
            managerForm.Show();
            if (managerForm.WindowState == FormWindowState.Minimized)
            {
                managerForm.WindowState = FormWindowState.Normal;
            }
            managerForm.BringToFront();
            managerForm.Activate();
            managerForm.RefreshData();
        }

        private void OnShowStatus(object sender, EventArgs eventArgs)
        {
            MessageBox.Show(
                host.Status + Ui.T("\r\n\r\n高亮数据：", "\r\n\r\nHighlight data: ") + AppPaths.DataFile,
                "Codex Highlighter",
                MessageBoxButtons.OK,
                host.IsActive ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }

        private void OnUiTick(object sender, EventArgs eventArgs)
        {
            if (!connecting && launchRequest.Take()) OpenCodex();
            string status = host.Status;
            statusItem.Text = Ui.T("状态：", "Status: ") + status;
            reinjectItem.Enabled = host.IsConnected;
            // Grey icon whenever highlighting is not actually active in Codex.
            Icon icon = host.IsActive ? activeIcon : inactiveIcon;
            if (!ReferenceEquals(trayIcon.Icon, icon)) trayIcon.Icon = icon;
            string tooltip = host.NeedsAttention
                ? Ui.T("Codex Highlighter - 高亮未生效（双击查看原因）", "Codex Highlighter - highlights off (double-click for why)")
                : "Codex Highlighter - " + status;
            trayIcon.Text = tooltip.Length <= 63 ? tooltip : tooltip.Substring(0, 63);
            if (host.TakeAttentionNotice())
            {
                Log.Write("Notified user: Codex is running without a highlighting connection");
                trayIcon.ShowBalloonTip(10000, Ui.T("Codex 高亮未生效", "Codex highlights are off"),
                    CodexAutoRestart.Enabled
                        ? Ui.T("这个 Codex 窗口打开时还没有启用高亮。完全退出 Codex 后重新打开，即可自动启用。", "This Codex window was opened before highlights were on. Quit Codex completely and open it again to turn them on.")
                        : Ui.T("Codex 正在运行，但没有开启高亮连接。请退出 Codex，再从开始菜单的“Codex（带高亮）”打开。", "Codex is running without the highlight connection. Quit Codex, then open \"Codex (with highlights)\" from the Start menu."),
                    ToolTipIcon.Warning);
            }
        }

        private void OnExit(object sender, EventArgs eventArgs)
        {
            ExitThread();
        }

        protected override void ExitThreadCore()
        {
            startupTimer.Stop();
            uiTimer.Stop();
            if (managerForm != null && !managerForm.IsDisposed) managerForm.Close();
            host.Dispose();
            trayIcon.Visible = false;
            trayIcon.Dispose();
            activeIcon.Dispose();
            inactiveIcon.Dispose();
            base.ExitThreadCore();
        }
    }

    internal sealed class HighlighterHost : IDisposable
    {
        private const string Version = "1.6.0";
        private const int DefaultPort = 9460;
        private const int HealthyMonitorInterval = 15000;
        private const int DisconnectedMonitorInterval = 5000;
        // A launch with highlighting normally exposes its endpoint within seconds.
        // Only warn after a sustained outage so startup races stay silent.
        private static readonly TimeSpan AttentionDelay = TimeSpan.FromSeconds(60);
        private const int HourlyFailureSummary = 3600000 / DisconnectedMonitorInterval;
        private readonly object statusGate = new object();
        private readonly object connectionGate = new object();
        private readonly CdpClient cdp = new CdpClient();
        private readonly HighlightDataStore store = new HighlightDataStore();
        private readonly HashSet<string> initializedTargets = new HashSet<string>(StringComparer.Ordinal);
        private readonly string injectorScript;
        private System.Threading.Timer monitorTimer;
        private int monitorBusy;
        private int immediateMonitorRequested;
        private int monitorAttempts;
        private int consecutiveFailures;
        private int port;
        private bool disposed;
        private string status = Ui.T("等待连接", "Waiting to connect");
        private bool active;
        private bool connected;
        private DateTime disconnectedSince = DateTime.MinValue;
        private bool attentionNoticeShown;
        private DateTime lastAutoRestartUtc = DateTime.MinValue;
        private System.Threading.Timer processWatchTimer;
        private HashSet<int> seenCodexProcesses = new HashSet<int>();

        internal HighlighterHost()
        {
            injectorScript = "window.__CODEX_HIGHLIGHTER_LANG__ = \"" + Ui.Language + "\";\n" +
                ResourceLoader.ReadText("CodexHighlighter.highlighter.js") +
                "\n//# sourceURL=codex-highlighter.js";
        }

        internal string Status
        {
            get { lock (statusGate) return status; }
        }

        internal bool IsActive
        {
            get { lock (statusGate) return active; }
        }

        internal bool IsConnected
        {
            get { lock (statusGate) return connected; }
        }

        // True while Codex runs without a usable highlighting connection for a
        // sustained period: the user is reading a transcript with no highlights.
        internal bool NeedsAttention
        {
            get
            {
                lock (statusGate)
                {
                    return !active && disconnectedSince != DateTime.MinValue &&
                        DateTime.UtcNow - disconnectedSince >= AttentionDelay;
                }
            }
        }

        // Returns true once per outage so the tray can notify without repeating.
        internal bool TakeAttentionNotice()
        {
            lock (statusGate)
            {
                if (attentionNoticeShown || active || disconnectedSince == DateTime.MinValue ||
                    DateTime.UtcNow - disconnectedSince < AttentionDelay) return false;
                attentionNoticeShown = true;
                return true;
            }
        }

        internal void MarkAttentionNoticeShown()
        {
            lock (statusGate) attentionNoticeShown = true;
        }

        private void SetStatus(string value, bool isConnected, bool isActive)
        {
            lock (statusGate)
            {
                status = value;
                connected = isConnected;
                active = isActive;
            }
        }

        private void ResetOutage()
        {
            lock (statusGate)
            {
                disconnectedSince = DateTime.MinValue;
                attentionNoticeShown = false;
            }
        }

        private void BeginOutage()
        {
            lock (statusGate)
            {
                if (disconnectedSince == DateTime.MinValue) disconnectedSince = DateTime.UtcNow;
            }
        }

        internal static bool ShouldLogFailureSummary(int failures)
        {
            return failures == 10 || failures == 100 ||
                failures > 0 && failures % HourlyFailureSummary == 0;
        }

        internal static string DescribeFailure(Exception exception)
        {
            Exception root = exception;
            while (root.InnerException != null) root = root.InnerException;
            string message = (root.Message ?? string.Empty).Replace("\r", " ").Replace("\n", " ").Trim();
            if (message.Length > 200) message = message.Substring(0, 200);
            return root.GetType().Name + ": " + message;
        }

        internal void EnsureConnected(bool interactive)
        {
            lock (connectionGate) EnsureConnectedCore(interactive);
        }

        private void EnsureConnectedCore(bool interactive)
        {
            ThrowIfDisposed();
            int existingPort = FindExistingPort();
            if (existingPort > 0)
            {
                port = existingPort;
                SavePort(port);
                StartMonitor();
                MonitorNow();
                return;
            }

            string executable = CodexInstallLocator.Find();
            bool running = CodexProcessManager.IsRunning(executable);
            if (running)
            {
                if (!interactive)
                {
                    SetStatus(Ui.T("Codex 需要重启后连接", "Codex needs a restart to connect"), false, false);
                    return;
                }
                DialogResult result = MessageBox.Show(
                    Ui.T("启用真实文本高亮需要让 Codex 以本机调试端口重新启动。\r\n\r\n", "To highlight text, Codex has to restart with a local debugging port.\r\n\r\n") +
                    Ui.T("重启只会关闭并重新打开 Codex，不会修改官方安装文件或删除任务。现在重启吗？", "Restarting only closes and reopens Codex. It does not change the official install or delete any tasks. Restart now?"),
                    "Codex Highlighter",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button1);
                if (result != DialogResult.Yes)
                {
                    SetStatus(Ui.T("等待用户重启 Codex", "Waiting for you to restart Codex"), false, false);
                    return;
                }
                SetStatus(Ui.T("正在关闭 Codex", "Closing Codex"), false, false);
                if (!CodexProcessManager.Close(executable))
                {
                    // Codex usually hides to the notification area instead of
                    // quitting, so a polite close request often has no effect.
                    DialogResult force = MessageBox.Show(
                        Ui.T("Codex 没有退出（它可能只是缩到了系统托盘）。\r\n\r\n", "Codex did not quit (it may have only minimized to the system tray).\r\n\r\n") +
                        Ui.T("要强制结束 Codex 并带高亮重新打开吗？\r\n", "Force-close Codex and reopen it with highlights?\r\n") +
                        Ui.T("Codex 里正在运行的任务会被中断。", "Tasks running in Codex will be interrupted."),
                        "Codex Highlighter",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Warning,
                        MessageBoxDefaultButton.Button2);
                    if (force != DialogResult.Yes)
                    {
                        Log.Write("Reconnect canceled: Codex did not exit and force close was declined");
                        SetStatus(Ui.T("等待用户重启 Codex", "Waiting for you to restart Codex"), false, false);
                        return;
                    }
                    Log.Write("User confirmed force-closing Codex to reconnect");
                    if (!CodexProcessManager.ForceClose(executable))
                    {
                        SetStatus(Ui.T("Codex 未能结束", "Codex could not be closed"), false, false);
                        throw new InvalidOperationException(Ui.T("无法结束 Codex 进程。请在任务管理器中结束 Codex 后重试。", "Could not end the Codex process. End Codex in Task Manager and try again."));
                    }
                }
            }

            port = SelectFreePort(DefaultPort);
            SetStatus(Ui.T("正在启动 Codex", "Starting Codex"), false, false);
            Log.Write("Launching Codex with loopback CDP port " + port);
            CodexProcessManager.Launch(executable, port);
            DateTime deadline = DateTime.UtcNow.AddSeconds(45);
            while (DateTime.UtcNow < deadline)
            {
                Thread.Sleep(350);
                if (cdp.EndpointReady(port)) break;
                Application.DoEvents();
            }
            if (!cdp.EndpointReady(port))
            {
                SetStatus(Ui.T("连接超时", "Connection timed out"), false, false);
                throw new InvalidOperationException(Ui.T("Codex 没有在 45 秒内开放本机调试端口。", "Codex did not open its local debugging port within 45 seconds."));
            }
            Log.Write("Codex CDP endpoint is ready on port " + port);
            SavePort(port);
            StartMonitor();
            MonitorNow();
        }

        internal void StartWatching()
        {
            ThrowIfDisposed();
            int existingPort = FindExistingPort();
            port = existingPort > 0
                ? existingPort
                : ReadPort(AppPaths.PortFile);
            if (port <= 0) port = DefaultPort;
            if (existingPort > 0)
            {
                SavePort(port);
                SetStatus(Ui.T("正在连接 Codex", "Connecting to Codex"), true, false);
            }
            else
            {
                SetStatus(Ui.T("等待 Codex 启动", "Waiting for Codex to start"), false, false);
            }
            StartMonitor();
        }

        internal CodexOpenResult OpenCodex()
        {
            lock (connectionGate)
            {
                ThrowIfDisposed();
                return CodexLauncher.Open(new LaunchTarget(this, CodexInstallLocator.Find()));
            }
        }

        private sealed class LaunchTarget : ICodexLaunchTarget
        {
            private readonly HighlighterHost host;
            private readonly string executable;
            internal LaunchTarget(HighlighterHost host, string executable)
            {
                this.host = host;
                this.executable = executable;
            }
            public int FindPort() { return host.FindExistingPort(); }
            public bool IsRunning() { return CodexProcessManager.IsRunning(executable); }
            public void Focus() { CodexProcessManager.Focus(executable); }
            public void Attach(int value)
            {
                host.port = value;
                SavePort(value);
                host.SetStatus(Ui.T("正在连接 Codex", "Connecting to Codex"), true, false);
                host.StartMonitor();
            }
            public void LaunchAndWatch()
            {
                host.port = SelectFreePort(DefaultPort);
                SavePort(host.port);
                Log.Write("Opening Codex with highlighting on port " + host.port);
                CodexProcessManager.Launch(executable, host.port);
                host.SetStatus(Ui.T("正在等待 Codex 窗口", "Waiting for the Codex window"), false, false);
                host.StartMonitor();
            }
            public void WaitForNextLaunch()
            {
                host.port = ReadPort(AppPaths.PortFile);
                if (host.port <= 0) host.port = DefaultPort;
                host.SetStatus(Ui.T("当前 Codex 未启用高亮；下次请用桌面“Codex（带高亮）”", "Highlights are off in this Codex; next time use \"Codex (with highlights)\""), false, false);
                host.StartMonitor();
            }
        }

        private int FindExistingPort()
        {
            List<int> candidates = new List<int>();
            AddPort(candidates, ReadPort(AppPaths.PortFile));
            string codeFaceState = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "CodeFace",
                "state.json");
            AddPort(candidates, ReadPortFromJson(codeFaceState));
            AddPort(candidates, 9341);
            AddPort(candidates, DefaultPort);
            foreach (int candidate in candidates)
            {
                if (cdp.EndpointReady(candidate)) return candidate;
            }
            return 0;
        }

        private static void AddPort(List<int> ports, int value)
        {
            if (value > 0 && value <= 65535 && !ports.Contains(value)) ports.Add(value);
        }

        private static int ReadPort(string path)
        {
            try
            {
                int value;
                if (File.Exists(path) && int.TryParse(File.ReadAllText(path).Trim(), out value))
                {
                    return value;
                }
            }
            catch
            {
            }
            return 0;
        }

        private static int ReadPortFromJson(string path)
        {
            try
            {
                if (!File.Exists(path)) return 0;
                JavaScriptSerializer serializer = Json.CreateSerializer();
                Dictionary<string, object> value = serializer.DeserializeObject(File.ReadAllText(path))
                    as Dictionary<string, object>;
                if (value == null || !value.ContainsKey("port")) return 0;
                return Convert.ToInt32(value["port"]);
            }
            catch
            {
                return 0;
            }
        }

        private static void SavePort(int value)
        {
            AppPaths.Ensure();
            File.WriteAllText(AppPaths.PortFile, value.ToString(), Encoding.ASCII);
        }

        private static int SelectFreePort(int preferred)
        {
            for (int candidate = preferred; candidate <= preferred + 100; candidate++)
            {
                TcpListener listener = null;
                try
                {
                    listener = new TcpListener(IPAddress.Loopback, candidate);
                    listener.Start();
                    return candidate;
                }
                catch (SocketException)
                {
                }
                finally
                {
                    if (listener != null) listener.Stop();
                }
            }
            throw new InvalidOperationException(Ui.T("找不到可用的本机调试端口。", "No local debugging port is available."));
        }

        // Opening Codex normally starts it without the debugging port. Close that
        // fresh, still-unused instance once and reopen it with the port.
        private bool RestartFreshUnportedLaunch(string executable)
        {
            if (!CodexAutoRestart.Enabled) return false;
            DateTime now = DateTime.UtcNow;
            CodexRootInfo candidate;
            try
            {
                candidate = CodexAutoRestart.ChooseRestartCandidate(
                    CodexProcessManager.InspectRoots(executable), now);
            }
            catch (Exception exception)
            {
                Log.Write("Could not inspect Codex processes", exception);
                return false;
            }
            if (candidate == null) return false;
            if (!CodexAutoRestart.CooldownElapsed(lastAutoRestartUtc, now))
            {
                // The previous reopen did not produce a highlighting connection;
                // do not loop. The tray notification explains the manual path.
                return false;
            }
            lastAutoRestartUtc = now;
            Log.Write("Codex was opened without highlighting (pid " + candidate.ProcessId + ", " +
                (int)(now - candidate.CreatedUtc).TotalMilliseconds + " ms old); reopening it once with the port");
            SetStatus(Ui.T("正在为刚打开的 Codex 启用高亮", "Turning on highlights for the Codex just opened"), false, false);
            if (!CodexProcessManager.TerminateFreshLaunch(executable, candidate)) return false;
            port = SelectFreePort(DefaultPort);
            SavePort(port);
            initializedTargets.Clear();
            CodexProcessManager.Launch(executable, port);
            Log.Write("Reopened Codex with highlighting on port " + port);
            SetStatus(Ui.T("正在等待 Codex 窗口", "Waiting for the Codex window"), false, false);
            return true;
        }

        // Polls cheaply for newly started Codex processes so a normal launch is
        // noticed within about a second instead of at the next monitor tick.
        private void ProcessWatchTick(object state)
        {
            if (disposed || !CodexAutoRestart.Enabled) return;
            bool fresh = false;
            HashSet<int> current = new HashSet<int>();
            Process[] processes = Process.GetProcessesByName("ChatGPT");
            try
            {
                foreach (Process process in processes)
                {
                    current.Add(process.Id);
                    if (seenCodexProcesses.Contains(process.Id)) continue;
                    try
                    {
                        if (DateTime.Now - process.StartTime < CodexAutoRestart.MaxAge) fresh = true;
                    }
                    catch
                    {
                    }
                }
            }
            finally
            {
                foreach (Process process in processes) process.Dispose();
            }
            seenCodexProcesses = current;
            if (fresh) MonitorNow();
        }

        private void StartMonitor()
        {
            if (processWatchTimer == null)
            {
                processWatchTimer = new System.Threading.Timer(ProcessWatchTick, null, 1000, 1000);
            }
            Log.Write("Starting renderer monitor on CDP port " + port);
            if (monitorTimer == null)
            {
                monitorTimer = new System.Threading.Timer(
                    MonitorTick, null, 0, Timeout.Infinite);
            }
            else
            {
                monitorTimer.Change(0, Timeout.Infinite);
            }
        }

        internal void MonitorNow()
        {
            if (disposed || monitorTimer == null) return;
            Interlocked.Exchange(ref immediateMonitorRequested, 1);
            if (Interlocked.CompareExchange(ref monitorBusy, 0, 0) == 0)
            {
                monitorTimer.Change(0, Timeout.Infinite);
            }
        }

        private void ScheduleNextMonitor()
        {
            if (disposed || monitorTimer == null) return;
            int delay = Interlocked.Exchange(ref immediateMonitorRequested, 0) != 0
                ? 0
                : IsConnected
                    ? HealthyMonitorInterval
                    : DisconnectedMonitorInterval;
            try
            {
                monitorTimer.Change(delay, Timeout.Infinite);
            }
            catch (ObjectDisposedException)
            {
            }
        }

        private void MonitorTick(object state)
        {
            if (disposed || Interlocked.Exchange(ref monitorBusy, 1) != 0) return;
            if (!Monitor.TryEnter(connectionGate))
            {
                Interlocked.Exchange(ref monitorBusy, 0);
                ScheduleNextMonitor();
                return;
            }
            int attempt = Interlocked.Increment(ref monitorAttempts);
            try
            {
                if (!IsConnected)
                {
                    string executable = CodexInstallLocator.Find();
                    if (!CodexProcessManager.IsRunning(executable))
                    {
                        consecutiveFailures = 0;
                        ResetOutage();
                        SetStatus(Ui.T("等待 Codex 启动", "Waiting for Codex to start"), false, false);
                        return;
                    }
                    if (RestartFreshUnportedLaunch(executable)) return;
                }
                if (attempt <= 3) Log.Write("Monitor attempt " + attempt + " started");
                List<CdpTarget> targets = cdp.GetTargets(port);
                targets.RemoveAll(delegate(CdpTarget target)
                {
                    return !IsMainRendererTarget(target);
                });
                if (targets.Count == 0)
                {
                    SetStatus(Ui.T("等待 Codex 窗口", "Waiting for the Codex window"), false, false);
                    return;
                }
                if (attempt <= 3) Log.Write("Monitor found " + targets.Count + " Codex renderer target(s)");

                string bestData = store.Load();
                DataStamp bestStamp = HighlightDataStore.Stamp(bestData);
                HashSet<string> liveTargetIds = new HashSet<string>(StringComparer.Ordinal);
                foreach (CdpTarget target in targets)
                {
                    liveTargetIds.Add(target.Id);
                    bool isNewTarget = !initializedTargets.Contains(target.Id);
                    if (attempt <= 3 || isNewTarget)
                    {
                        Log.Write("Checking renderer " + target.Id + " " + target.Url);
                    }

                    RendererSyncState renderer = ReadRendererSyncState(target);
                    if (renderer == null || !string.Equals(renderer.Version, Version, StringComparison.Ordinal))
                    {
                        Log.Write("Injecting highlighter into renderer " + target.Id);
                        cdp.Evaluate(target, injectorScript);
                        renderer = ReadRendererSyncState(target);
                    }
                    if (renderer == null)
                    {
                        throw new InvalidOperationException(
                            "Highlighter renderer state was unavailable after injection.");
                    }

                    if (!string.IsNullOrEmpty(renderer.RetentionBackupId))
                    {
                        string backup = cdp.ReadDocument(target, "retention");
                        string id = store.SaveRetentionBackup(backup);
                        // Acknowledge only the exact batch successfully saved to disk.
                        cdp.Evaluate(target, "window.__CODEX_HIGHLIGHTER__?.acknowledgeRetentionBackup?.(" +
                            Json.CreateSerializer().Serialize(id) + ")");
                        renderer = ReadRendererSyncState(target) ?? renderer;
                    }

                    if (bestStamp.Valid && IsFileNewer(bestStamp, renderer))
                    {
                        cdp.WriteDocument(target, bestData);
                        renderer = ReadRendererSyncState(target) ?? renderer;
                    }
                    else if (!bestStamp.Valid || IsRendererNewer(renderer, bestStamp))
                    {
                        string exported = cdp.ReadDocument(target, "data");
                        string newer = store.Newer(bestData, exported);
                        if (!string.Equals(newer, bestData, StringComparison.Ordinal))
                        {
                            bestData = newer;
                            bestStamp = HighlightDataStore.Stamp(bestData);
                        }
                    }
                    initializedTargets.Add(target.Id);
                }
                initializedTargets.IntersectWith(liveTargetIds);

                if (!string.IsNullOrEmpty(bestData)) store.SaveIfNewer(bestData);
                int count = store.Count(bestData);
                if (consecutiveFailures > 0)
                {
                    Log.Write("Monitor reconnected after " + consecutiveFailures + " consecutive failure(s)");
                }
                consecutiveFailures = 0;
                lastAutoRestartUtc = DateTime.MinValue;
                ResetOutage();
                if (attempt <= 3) Log.Write("Monitor attempt " + attempt + " completed");
                SetStatus(Ui.T("已启用（", "Active (") + count + Ui.T(" 处高亮）", " highlights)"), true, true);
            }
            catch (Exception exception)
            {
                HandleMonitorFailure(exception);
            }
            finally
            {
                Monitor.Exit(connectionGate);
                Interlocked.Exchange(ref monitorBusy, 0);
                ScheduleNextMonitor();
            }
        }

        internal static bool IsMainRendererTarget(CdpTarget target)
        {
            if (target == null || string.IsNullOrEmpty(target.Url)) return false;
            Uri url;
            if (!Uri.TryCreate(target.Url, UriKind.Absolute, out url) ||
                url.Scheme != "app" || url.Host != "-" || url.AbsolutePath != "/index.html") return false;
            return target.Url.IndexOf("initialRoute=%2Favatar-overlay",
                StringComparison.OrdinalIgnoreCase) < 0 &&
                target.Url.IndexOf("initialRoute=/avatar-overlay",
                StringComparison.OrdinalIgnoreCase) < 0;
        }

        private RendererSyncState ReadRendererSyncState(CdpTarget target)
        {
            object raw = cdp.Evaluate(target,
                "window.__CODEX_HIGHLIGHTER__?.syncState?.() || null");
            Dictionary<string, object> value = raw as Dictionary<string, object>;
            if (value == null) return null;
            try
            {
                RendererSyncState state = new RendererSyncState();
                state.Version = value.ContainsKey("version")
                    ? Convert.ToString(value["version"])
                    : string.Empty;
                state.Revision = value.ContainsKey("revision")
                    ? Convert.ToInt64(value["revision"])
                    : 0;
                state.UpdatedAt = value.ContainsKey("updatedAt")
                    ? Convert.ToInt64(value["updatedAt"])
                    : 0;
                state.Count = value.ContainsKey("count")
                    ? Convert.ToInt32(value["count"])
                    : 0;
                state.RetentionBackupId = value.ContainsKey("retentionBackupId")
                    ? Convert.ToString(value["retentionBackupId"]) : string.Empty;
                return state;
            }
            catch
            {
                return null;
            }
        }

        private static bool IsFileNewer(DataStamp file, RendererSyncState renderer)
        {
            return file.UpdatedAt > renderer.UpdatedAt ||
                file.UpdatedAt == renderer.UpdatedAt && file.Revision > renderer.Revision;
        }

        private static bool IsRendererNewer(RendererSyncState renderer, DataStamp file)
        {
            return renderer.UpdatedAt > file.UpdatedAt ||
                renderer.UpdatedAt == file.UpdatedAt && renderer.Revision > file.Revision;
        }

        private void HandleMonitorFailure(Exception exception)
        {
            int failures = Interlocked.Increment(ref consecutiveFailures);
            BeginOutage();
            // Re-check at once: Codex may just have been reopened without the port.
            if (failures == 1) Interlocked.Exchange(ref immediateMonitorRequested, 1);
            // One full stack trace per outage; afterwards a single summary line
            // at 10, 100 and then hourly, so a long outage cannot flush the log.
            if (failures == 1)
            {
                Log.Write("Monitor connection failed", exception);
            }
            else if (ShouldLogFailureSummary(failures))
            {
                Log.Write("Monitor still disconnected: " + failures +
                    " consecutive failures (" + DescribeFailure(exception) + ")");
            }
            SetStatus(
                Ui.T("高亮未连接；不会自动重启正在使用的 Codex。完全退出 Codex 后重新打开即可", "Highlights not connected. Codex in use is never restarted automatically; quit Codex completely and open it again"),
                false,
                false);
            // Rediscover after a port change without relaunching either application.
            if (failures == 1 || failures % 6 == 0)
            {
                int discovered = FindExistingPort();
                if (discovered > 0 && discovered != port)
                {
                    port = discovered;
                    SavePort(port);
                    initializedTargets.Clear();
                    consecutiveFailures = 0;
                    Interlocked.Exchange(ref immediateMonitorRequested, 1);
                }
            }
        }

        internal void ForceReinject()
        {
            ThrowIfDisposed();
            if (port <= 0 || !cdp.EndpointReady(port))
            {
                throw new InvalidOperationException(Ui.T("Codex 当前没有可用的本机调试连接。", "Codex has no local debugging connection right now."));
            }
            foreach (CdpTarget target in cdp.GetTargets(port))
            {
                if (!IsMainRendererTarget(target)) continue;
                try
                {
                    cdp.Evaluate(target,
                        "window.__CODEX_HIGHLIGHTER__ && window.__CODEX_HIGHLIGHTER__.cleanup()");
                }
                catch
                {
                }
                cdp.Evaluate(target, injectorScript);
                initializedTargets.Add(target.Id);
            }
            MonitorNow();
        }

        internal string ReadHighlightData()
        {
            return store.Load();
        }

        // Scrolls the live Codex transcript to a highlight and flashes it.
        // Only works for highlights in the conversation currently on screen.
        internal RevealResult RevealHighlight(string id)
        {
            ThrowIfDisposed();
            if (port <= 0 || !cdp.EndpointReady(port)) return RevealResult.NotConnected;
            string expression = "window.__CODEX_HIGHLIGHTER__?.reveal?.(" +
                Json.CreateSerializer().Serialize(id ?? string.Empty) + ") || null";
            bool exists = false;
            foreach (CdpTarget target in cdp.GetTargets(port))
            {
                if (!IsMainRendererTarget(target)) continue;
                Dictionary<string, object> result = cdp.Evaluate(target, expression)
                    as Dictionary<string, object>;
                if (result == null) continue;
                if (result.ContainsKey("found") && Convert.ToBoolean(result["found"]))
                {
                    try
                    {
                        string executable = CodexInstallLocator.FindFromRunningProcess();
                        if (executable != null) CodexProcessManager.Focus(executable);
                    }
                    catch (Exception exception)
                    {
                        Log.Write("Could not focus Codex after revealing a highlight", exception);
                    }
                    return RevealResult.Revealed;
                }
                if (result.ContainsKey("exists") && Convert.ToBoolean(result["exists"])) exists = true;
            }
            return exists ? RevealResult.NotInView : RevealResult.Missing;
        }

        internal void ReplaceHighlightData(string value)
        {
            ThrowIfDisposed();
            store.SaveReplacement(value);
            MonitorNow();
        }

        private void ThrowIfDisposed()
        {
            if (disposed) throw new ObjectDisposedException("HighlighterHost");
        }

        public void Dispose()
        {
            disposed = true;
            if (processWatchTimer != null)
            {
                processWatchTimer.Dispose();
                processWatchTimer = null;
            }
            if (monitorTimer != null)
            {
                monitorTimer.Dispose();
                monitorTimer = null;
            }
            DateTime deadline = DateTime.UtcNow.AddSeconds(2);
            while (Interlocked.CompareExchange(ref monitorBusy, 0, 0) != 0 &&
                DateTime.UtcNow < deadline)
            {
                Thread.Sleep(40);
            }
            try
            {
                if (port > 0 && cdp.EndpointReady(port))
                {
                    foreach (CdpTarget target in cdp.GetTargets(port))
                    {
                        if (!IsMainRendererTarget(target))
                        {
                            continue;
                        }
                        cdp.Evaluate(target,
                            "window.__CODEX_HIGHLIGHTER__ && " +
                            "window.__CODEX_HIGHLIGHTER__.cleanup()");
                    }
                }
            }
            catch (Exception exception)
            {
                Log.Write("Could not clean up injected highlighter during exit", exception);
            }
            SetStatus(Ui.T("已退出", "Exited"), false, false);
        }
    }

    internal enum RevealResult
    {
        Revealed,
        NotInView,
        Missing,
        NotConnected
    }

    internal static class CodexInstallLocator
    {
        internal static string Find()
        {
            string running = FindFromRunningProcess();
            if (!string.IsNullOrEmpty(running)) return running;

            string installRoot = FindAppxInstallRoot();
            if (!string.IsNullOrEmpty(installRoot))
            {
                string appxExecutable = Path.Combine(installRoot, "app", "ChatGPT.exe");
                if (File.Exists(appxExecutable)) return Path.GetFullPath(appxExecutable);
            }

            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string[] candidates = new string[]
            {
                Path.Combine(local, "Programs", "Codex", "Codex.exe"),
                Path.Combine(local, "Programs", "Codex", "ChatGPT.exe"),
                Path.Combine(local, "OpenAI", "Codex", "Codex.exe")
            };
            foreach (string candidate in candidates)
            {
                if (File.Exists(candidate)) return Path.GetFullPath(candidate);
            }
            throw new FileNotFoundException(Ui.T("没有找到 Codex 桌面应用。请先从官方渠道安装 Codex。", "Codex desktop app not found. Install Codex from the official source first."));
        }

        internal static string FindFromRunningProcess()
        {
            foreach (Process process in Process.GetProcessesByName("ChatGPT"))
            {
                try
                {
                    string path = process.MainModule.FileName;
                    if (path.IndexOf("OpenAI.Codex_", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return Path.GetFullPath(path);
                    }
                }
                catch
                {
                }
                finally
                {
                    process.Dispose();
                }
            }
            return null;
        }

        private static string FindAppxInstallRoot()
        {
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string powershell = Path.Combine(
                windows,
                "System32",
                "WindowsPowerShell",
                "v1.0",
                "powershell.exe");
            ProcessStartInfo info = new ProcessStartInfo();
            info.FileName = powershell;
            info.Arguments = "-NoProfile -NonInteractive -Command \"" +
                "(Get-AppxPackage -Name 'OpenAI.Codex' -ErrorAction SilentlyContinue).InstallLocation\"";
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.RedirectStandardOutput = true;
            info.RedirectStandardError = true;
            using (Process process = Process.Start(info))
            {
                Task<string> outputTask = process.StandardOutput.ReadToEndAsync();
                Task<string> errorTask = process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit(7000))
                {
                    process.Kill();
                    return null;
                }
                string output = outputTask.Result.Trim();
                errorTask.Wait();
                return Directory.Exists(output) ? output : null;
            }
        }
    }

    internal static class CodexProcessManager
    {
        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")]
        private static extern bool ShowWindowAsync(IntPtr window, int command);
        [DllImport("user32.dll")]
        private static extern bool AllowSetForegroundWindow(int processId);
        [DllImport("user32.dll")]
        private static extern bool EnumWindows(WindowCallback callback, IntPtr parameter);
        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
        private const uint WmClose = 0x0010;
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);
        private delegate bool WindowCallback(IntPtr window, IntPtr parameter);

        internal static void FocusFromShortcut()
        {
            try
            {
                string executable = CodexInstallLocator.FindFromRunningProcess();
                if (executable != null) Focus(executable);
                string self = Process.GetCurrentProcess().MainModule.FileName;
                foreach (Process process in MatchingProcesses(self))
                {
                    using (process)
                    {
                        if (process.Id != Process.GetCurrentProcess().Id)
                            AllowSetForegroundWindow(process.Id);
                    }
                }
            }
            catch (Exception exception) { Log.Write("Shortcut foreground handoff failed", exception); }
        }

        internal static bool IsRunning(string executable)
        {
            List<Process> roots = MatchingProcesses(executable);
            bool running = roots.Count > 0;
            DisposeProcesses(roots);
            return running;
        }

        private static List<Process> MatchingProcesses(string executable)
        {
            List<Process> result = new List<Process>();
            string expected = Path.GetFullPath(executable);
            foreach (Process process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(expected)))
            {
                try
                {
                    string actual = Path.GetFullPath(process.MainModule.FileName);
                    if (string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                    {
                        result.Add(process);
                        continue;
                    }
                }
                catch
                {
                }
                process.Dispose();
            }
            return result;
        }

        private static void DisposeProcesses(List<Process> processes)
        {
            foreach (Process process in processes) process.Dispose();
        }

        internal static void Focus(string executable)
        {
            List<Process> roots = MatchingProcesses(executable);
            try
            {
                HashSet<int> ids = new HashSet<int>();
                foreach (Process process in roots) ids.Add(process.Id);
                bool found = false;
                bool focused = false;
                // Owl/Chromium can own multiple top-level windows. MainWindowHandle
                // may refer to a hidden utility window instead of the visible app.
                EnumWindows(delegate(IntPtr window, IntPtr parameter)
                {
                    int pid;
                    GetWindowThreadProcessId(window, out pid);
                    if (!ids.Contains(pid) || !IsWindowVisible(window)) return true;
                    found = true;
                    if (IsIconic(window)) ShowWindowAsync(window, 9);
                    AllowSetForegroundWindow(pid);
                    focused = SetForegroundWindow(window);
                    return !focused;
                }, IntPtr.Zero);
                if (roots.Count > 0)
                {
                    Log.Write("Focus Codex: visible=" + found + ", foreground=" + focused);
                    if (!focused)
                    {
                        try { PackagedCodexActivation.TryActivate(executable, ""); }
                        catch (Exception exception) { Log.Write("Windows window activation failed", exception); }
                    }
                }
            }
            finally { DisposeProcesses(roots); }
        }

        // Asks every visible Codex window to close and waits. Returns false when
        // Codex is still running (it normally hides to the notification area).
        internal static bool Close(string executable)
        {
            List<int> ids = new List<int>();
            foreach (ProcessRecord record in CodexProcesses(executable)) ids.Add(record.ProcessId);
            if (ids.Count == 0) return true;
            HashSet<int> owners = new HashSet<int>(ids);
            int requested = 0;
            EnumWindows(delegate(IntPtr window, IntPtr parameter)
            {
                int pid;
                GetWindowThreadProcessId(window, out pid);
                if (owners.Contains(pid) && IsWindowVisible(window) && PostMessage(window, WmClose, IntPtr.Zero, IntPtr.Zero))
                    requested++;
                return true;
            }, IntPtr.Zero);
            Log.Write("Asked " + requested + " Codex window(s) to close");

            DateTime deadline = DateTime.UtcNow.AddSeconds(requested > 0 ? 10 : 1);
            while (DateTime.UtcNow < deadline)
            {
                Thread.Sleep(200);
                if (AllExited(ids)) return true;
            }
            Log.Write("Codex is still running after the close request");
            return false;
        }

        // Ends every Codex process. Only called after the user confirmed it in a dialog.
        internal static bool ForceClose(string executable)
        {
            int ended = 0;
            DateTime deadline = DateTime.UtcNow.AddSeconds(10);
            // Re-check after each round: a dying instance can briefly start
            // helper processes, and a leftover would swallow the relaunch.
            for (int round = 0; round < 3 && DateTime.UtcNow < deadline; round++)
            {
                List<ProcessRecord> records = CodexProcesses(executable);
                if (records.Count == 0)
                {
                    Log.Write("Force-closed " + ended + " Codex process(es)");
                    return true;
                }
                // Main processes first, so helpers are not respawned.
                records.Sort(delegate(ProcessRecord left, ProcessRecord right)
                {
                    bool leftRoot = left.CommandLine.IndexOf("--type=", StringComparison.OrdinalIgnoreCase) < 0;
                    bool rightRoot = right.CommandLine.IndexOf("--type=", StringComparison.OrdinalIgnoreCase) < 0;
                    return leftRoot == rightRoot ? 0 : (leftRoot ? -1 : 1);
                });
                List<int> ids = new List<int>();
                foreach (ProcessRecord record in records)
                {
                    ids.Add(record.ProcessId);
                    try
                    {
                        using (Process process = Process.GetProcessById(record.ProcessId))
                        {
                            if (process.StartTime.ToUniversalTime() > record.CreatedUtc.AddSeconds(1)) continue;
                            if (!process.HasExited)
                            {
                                process.Kill();
                                ended++;
                            }
                        }
                    }
                    catch (ArgumentException)
                    {
                    }
                    catch (InvalidOperationException)
                    {
                    }
                    catch (System.ComponentModel.Win32Exception exception)
                    {
                        Log.Write("Could not end Codex process " + record.ProcessId, exception);
                    }
                }
                while (DateTime.UtcNow < deadline && !AllExited(ids)) Thread.Sleep(200);
                Thread.Sleep(500);
            }
            bool gone = CodexProcesses(executable).Count == 0;
            Log.Write(gone
                ? "Force-closed " + ended + " Codex process(es)"
                : "Codex processes are still running after force close");
            return gone;
        }

        private static List<ProcessRecord> CodexProcesses(string executable)
        {
            string expected = Path.GetFullPath(executable);
            return QueryProcesses(Path.GetFileName(expected)).FindAll(delegate(ProcessRecord record)
            {
                return string.Equals(record.ExecutablePath, expected, StringComparison.OrdinalIgnoreCase);
            });
        }

        private static bool AllExited(List<int> processIds)
        {
            foreach (int processId in processIds)
            {
                Process process = null;
                try
                {
                    process = Process.GetProcessById(processId);
                    if (!process.HasExited) return false;
                }
                catch (ArgumentException)
                {
                    // PID is gone.
                }
                catch (InvalidOperationException)
                {
                    // Process exited while it was being inspected.
                }
                finally
                {
                    if (process != null) process.Dispose();
                }
            }
            return true;
        }

        private sealed class ProcessRecord
        {
            internal int ProcessId;
            internal int ParentProcessId;
            internal DateTime CreatedUtc;
            internal string CommandLine;
            internal string ExecutablePath;
        }

        private static List<ProcessRecord> QueryProcesses(string imageName)
        {
            List<ProcessRecord> records = new List<ProcessRecord>();
            string query = "SELECT ProcessId, ParentProcessId, CreationDate, CommandLine, ExecutablePath " +
                "FROM Win32_Process" + (imageName == null ? string.Empty : " WHERE Name = '" + imageName + "'");
            using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(query))
            using (ManagementObjectCollection results = searcher.Get())
            {
                foreach (ManagementBaseObject item in results)
                {
                    using (item)
                    {
                        try
                        {
                            ProcessRecord record = new ProcessRecord();
                            record.ProcessId = Convert.ToInt32(item["ProcessId"]);
                            record.ParentProcessId = Convert.ToInt32(item["ParentProcessId"]);
                            string created = item["CreationDate"] as string;
                            record.CreatedUtc = string.IsNullOrEmpty(created)
                                ? DateTime.MinValue
                                : ManagementDateTimeConverter.ToDateTime(created).ToUniversalTime();
                            record.CommandLine = item["CommandLine"] as string ?? string.Empty;
                            record.ExecutablePath = item["ExecutablePath"] as string ?? string.Empty;
                            records.Add(record);
                        }
                        catch
                        {
                        }
                    }
                }
            }
            return records;
        }

        // Main (browser) processes of this Codex installation. Chromium child
        // processes always carry a --type= switch.
        internal static List<CodexRootInfo> InspectRoots(string executable)
        {
            string expected = Path.GetFullPath(executable);
            List<CodexRootInfo> roots = new List<CodexRootInfo>();
            foreach (ProcessRecord record in QueryProcesses(Path.GetFileName(expected)))
            {
                if (record.CreatedUtc == DateTime.MinValue ||
                    !string.Equals(record.ExecutablePath, expected, StringComparison.OrdinalIgnoreCase) ||
                    record.CommandLine.IndexOf("--type=", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                CodexRootInfo root = new CodexRootInfo();
                root.ProcessId = record.ProcessId;
                root.CreatedUtc = record.CreatedUtc;
                root.CommandLine = record.CommandLine;
                roots.Add(root);
            }
            return roots;
        }

        // The only place that may end Codex without its consent: a main process
        // started moments ago without the debugging port, re-verified here, and
        // only together with its own descendants.
        internal static bool TerminateFreshLaunch(string executable, CodexRootInfo candidate)
        {
            List<ProcessRecord> all = QueryProcesses(null);
            ProcessRecord root = all.Find(delegate(ProcessRecord record)
            {
                return record.ProcessId == candidate.ProcessId;
            });
            if (root == null) return true;
            if (root.CreatedUtc != candidate.CreatedUtc ||
                !string.Equals(root.ExecutablePath, Path.GetFullPath(executable), StringComparison.OrdinalIgnoreCase) ||
                CodexAutoRestart.HasDebugPortArgument(root.CommandLine) ||
                !CodexAutoRestart.IsFresh(root.CreatedUtc, DateTime.UtcNow))
            {
                Log.Write("Fresh-launch restart canceled: process " + candidate.ProcessId + " no longer qualifies");
                return false;
            }

            // Descendants created after the root (guards against reused process IDs).
            List<ProcessRecord> tree = new List<ProcessRecord>();
            tree.Add(root);
            for (int index = 0; index < tree.Count; index++)
            {
                ProcessRecord parent = tree[index];
                foreach (ProcessRecord record in all)
                {
                    if (record.ParentProcessId == parent.ProcessId && record.CreatedUtc >= root.CreatedUtc &&
                        !tree.Contains(record)) tree.Add(record);
                }
            }

            List<int> ids = new List<int>();
            for (int index = tree.Count - 1; index >= 0; index--)
            {
                ids.Add(tree[index].ProcessId);
                try
                {
                    using (Process process = Process.GetProcessById(tree[index].ProcessId))
                    {
                        if (process.StartTime.ToUniversalTime() < root.CreatedUtc.AddSeconds(-1)) continue;
                        if (!process.HasExited) process.Kill();
                    }
                }
                catch (ArgumentException)
                {
                }
                catch (InvalidOperationException)
                {
                }
                catch (System.ComponentModel.Win32Exception exception)
                {
                    Log.Write("Could not end fresh Codex process " + tree[index].ProcessId, exception);
                }
            }

            DateTime deadline = DateTime.UtcNow.AddSeconds(8);
            while (DateTime.UtcNow < deadline)
            {
                if (AllExited(ids)) return true;
                Thread.Sleep(100);
            }
            Log.Write("Fresh Codex processes did not exit in time; not relaunching");
            return false;
        }

        internal static void Launch(string executable, int port)
        {
            string arguments = "--remote-debugging-address=127.0.0.1 --remote-debugging-port=" + port;
            // Let Windows initialize the Store app's package identity and lifecycle.
            // Do not silently retry a failed activation via a second launch path.
            if (PackagedCodexActivation.TryActivate(executable, arguments)) return;
            ProcessStartInfo info = new ProcessStartInfo();
            info.FileName = executable;
            info.Arguments = arguments;
            info.WorkingDirectory = Path.GetDirectoryName(executable);
            info.UseShellExecute = false;
            info.EnvironmentVariables.Remove("ELECTRON_RUN_AS_NODE");
            using (Process process = Process.Start(info))
            {
                if (process.WaitForExit(750) && process.ExitCode != 0)
                    throw new InvalidOperationException(Ui.T("Codex 启动进程退出，退出码：", "The Codex launcher exited with code ") + process.ExitCode);
            }
        }
    }

    // A Codex main (browser) process as seen by Windows.
    internal sealed class CodexRootInfo
    {
        internal int ProcessId;
        internal DateTime CreatedUtc;
        internal string CommandLine;

        internal bool HasDebugPort
        {
            get { return CodexAutoRestart.HasDebugPortArgument(CommandLine); }
        }
    }

    // Opening Codex from its own icon, Start menu entry or login task starts it
    // without the loopback debugging port that highlighting needs, and the port
    // cannot be added later. A Codex that was started moments ago has no user
    // work yet, so it is closed and reopened once with the port.
    internal static class CodexAutoRestart
    {
        internal static readonly TimeSpan MaxAge = TimeSpan.FromSeconds(20);
        internal static readonly TimeSpan Cooldown = TimeSpan.FromMinutes(2);
        private const string DisabledMarkerName = "auto-restart-disabled";

        internal static string DisabledMarker
        {
            get { return Path.Combine(AppPaths.Root, DisabledMarkerName); }
        }

        internal static bool Enabled
        {
            get { return !File.Exists(DisabledMarker); }
            set
            {
                AppPaths.Ensure();
                if (value)
                {
                    if (File.Exists(DisabledMarker)) File.Delete(DisabledMarker);
                }
                else
                {
                    File.WriteAllText(DisabledMarker, "Remove this file to re-enable automatic highlighting.",
                        Encoding.UTF8);
                }
            }
        }

        internal static bool HasDebugPortArgument(string commandLine)
        {
            return (commandLine ?? string.Empty).IndexOf("--remote-debugging-port=",
                StringComparison.OrdinalIgnoreCase) >= 0;
        }

        internal static bool IsFresh(DateTime createdUtc, DateTime nowUtc)
        {
            TimeSpan age = nowUtc - createdUtc;
            return age >= TimeSpan.FromSeconds(-2) && age <= MaxAge;
        }

        // The oldest root is the running instance; later roots are short-lived
        // hand-off processes from another click. Restart only when that instance
        // itself is fresh and no root carries the debugging port.
        internal static CodexRootInfo ChooseRestartCandidate(IList<CodexRootInfo> roots, DateTime nowUtc)
        {
            if (roots == null || roots.Count == 0) return null;
            CodexRootInfo oldest = null;
            foreach (CodexRootInfo root in roots)
            {
                if (root.HasDebugPort) return null;
                if (oldest == null || root.CreatedUtc < oldest.CreatedUtc) oldest = root;
            }
            return IsFresh(oldest.CreatedUtc, nowUtc) ? oldest : null;
        }

        internal static bool CooldownElapsed(DateTime lastRestartUtc, DateTime nowUtc)
        {
            return lastRestartUtc == DateTime.MinValue || nowUtc - lastRestartUtc >= Cooldown;
        }
    }

    internal sealed class CdpTarget
    {
        internal string Id;
        internal string Title;
        internal string Url;
        internal string WebSocketUrl;
    }

    internal sealed class RendererSyncState
    {
        internal string RetentionBackupId;
        internal string Version;
        internal long Revision;
        internal long UpdatedAt;
        internal int Count;
    }

    internal sealed class CdpClient
    {
        private int messageId;

        internal bool EndpointReady(int port)
        {
            try
            {
                return GetTargets(port).Exists(HighlighterHost.IsMainRendererTarget);
            }
            catch
            {
                return false;
            }
        }

        internal List<CdpTarget> GetTargets(int port)
        {
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(
                "http://127.0.0.1:" + port + "/json/list");
            request.Proxy = null;
            request.Timeout = 1800;
            request.ReadWriteTimeout = 1800;
            request.KeepAlive = false;
            string json;
            using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
            using (StreamReader reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
            {
                json = reader.ReadToEnd();
            }

            object[] values = Json.CreateSerializer().DeserializeObject(json) as object[];
            List<CdpTarget> result = new List<CdpTarget>();
            if (values == null) return result;
            foreach (object raw in values)
            {
                Dictionary<string, object> value = raw as Dictionary<string, object>;
                if (value == null || !value.ContainsKey("webSocketDebuggerUrl")) continue;
                string socketUrl = Convert.ToString(value["webSocketDebuggerUrl"]);
                Uri uri;
                if (!Uri.TryCreate(socketUrl, UriKind.Absolute, out uri)) continue;
                bool loopback = string.Equals(uri.Host, "127.0.0.1", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(uri.Host, "::1", StringComparison.OrdinalIgnoreCase);
                if (!loopback || uri.Port != port || !string.Equals(uri.Scheme, "ws", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException(Ui.T("拒绝连接非本机 CDP WebSocket：", "Refusing a non-local CDP WebSocket: ") + socketUrl);
                }
                CdpTarget target = new CdpTarget();
                target.Id = Value(value, "id");
                target.Title = Value(value, "title");
                target.Url = Value(value, "url");
                target.WebSocketUrl = socketUrl;
                result.Add(target);
            }
            return result;
        }

        private static string Value(Dictionary<string, object> dictionary, string key)
        {
            return dictionary.ContainsKey(key) ? Convert.ToString(dictionary[key]) : string.Empty;
        }

        internal string ReadDocument(CdpTarget target, string kind)
        {
            var meta = Evaluate(target, "window.__CODEX_HIGHLIGHTER__.beginExport(" +
                Json.CreateSerializer().Serialize(kind) + ")") as Dictionary<string, object>;
            if (meta == null) throw new InvalidDataException("Missing export transfer");
            string id = Json.CreateSerializer().Serialize(Convert.ToString(meta["id"]));
            int length = Convert.ToInt32(meta["length"]);
            try
            {
                if (length < 0 || length > 5 * 1024 * 1024) throw new InvalidDataException("Export too large");
                var result = new StringBuilder(length);
                for (int offset = 0; offset < length; )
                {
                    string part = Evaluate(target, "window.__CODEX_HIGHLIGHTER__.readExportChunk(" + id + "," + offset + ")") as string;
                    if (string.IsNullOrEmpty(part) || part.Length > Math.Min(32768, length - offset))
                        throw new InvalidDataException("Incomplete export chunk");
                    result.Append(part);
                    offset += part.Length;
                }
                return result.ToString();
            }
            finally { try { Evaluate(target, "window.__CODEX_HIGHLIGHTER__.endExport(" + id + ")"); } catch { } }
        }

        internal void WriteDocument(CdpTarget target, string value)
        {
            if (value.Length > 5 * 1024 * 1024) throw new InvalidDataException("Import too large");
            string id = Json.CreateSerializer().Serialize(Convert.ToString(Evaluate(target,
                "window.__CODEX_HIGHLIGHTER__.beginImport()")));
            try
            {
                for (int offset = 0; offset < value.Length; )
                {
                    int count = Math.Min(32768, value.Length - offset);
                    if (offset + count < value.Length && char.IsHighSurrogate(value[offset + count - 1])) count--;
                    string part = value.Substring(offset, count);
                    Evaluate(target, "window.__CODEX_HIGHLIGHTER__.appendImportChunk(" + id + "," + offset + "," +
                        Json.CreateSerializer().Serialize(part) + ")");
                    offset += count;
                }
                Evaluate(target, "window.__CODEX_HIGHLIGHTER__.finishImport(" + id + ")");
            }
            finally { try { Evaluate(target, "window.__CODEX_HIGHLIGHTER__.abortImport(" + id + ")"); } catch { } }
        }

        internal object Evaluate(CdpTarget target, string expression)
        {
            int id = Interlocked.Increment(ref messageId);
            Dictionary<string, object> parameters = new Dictionary<string, object>();
            parameters["expression"] = expression;
            parameters["awaitPromise"] = true;
            parameters["returnByValue"] = true;
            Dictionary<string, object> request = new Dictionary<string, object>();
            request["id"] = id;
            request["method"] = "Runtime.evaluate";
            request["params"] = parameters;
            string requestJson = Json.CreateSerializer().Serialize(request);

            using (RawWebSocket socket = RawWebSocket.Connect(target.WebSocketUrl, 8000))
            {
                socket.SendText(requestJson);
                while (true)
                {
                    string text = socket.ReceiveText();
                    Dictionary<string, object> response =
                        Json.CreateSerializer().DeserializeObject(text) as Dictionary<string, object>;
                    if (response == null || !response.ContainsKey("id") ||
                        Convert.ToInt32(response["id"]) != id) continue;
                    if (response.ContainsKey("error"))
                    {
                        throw new InvalidOperationException(Ui.T("CDP 执行失败：", "CDP call failed: ") +
                            Json.CreateSerializer().Serialize(response["error"]));
                    }
                    Dictionary<string, object> result = response.ContainsKey("result")
                        ? response["result"] as Dictionary<string, object>
                        : null;
                    if (result == null) return null;
                    if (result.ContainsKey("exceptionDetails"))
                    {
                        throw new InvalidOperationException(Ui.T("注入脚本发生异常：", "The injected script threw: ") +
                            Json.CreateSerializer().Serialize(result["exceptionDetails"]));
                    }
                    Dictionary<string, object> runtimeResult = result.ContainsKey("result")
                        ? result["result"] as Dictionary<string, object>
                        : null;
                    return runtimeResult != null && runtimeResult.ContainsKey("value")
                        ? runtimeResult["value"]
                        : null;
                }
            }
        }
    }

    internal sealed class RawWebSocket : IDisposable
    {
        private const string WebSocketGuid = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";
        private readonly TcpClient client;
        private readonly NetworkStream stream;
        private readonly RandomNumberGenerator random = RandomNumberGenerator.Create();
        private bool disposed;

        private RawWebSocket(TcpClient value)
        {
            client = value;
            stream = value.GetStream();
        }

        internal static RawWebSocket Connect(string url, int timeoutMilliseconds)
        {
            Uri uri = new Uri(url);
            if (!string.Equals(uri.Scheme, "ws", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(Ui.T("仅允许未加密的本机 CDP WebSocket。", "Only an unencrypted local CDP WebSocket is allowed."));
            }
            bool loopback = string.Equals(uri.Host, "127.0.0.1", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(uri.Host, "::1", StringComparison.OrdinalIgnoreCase);
            if (!loopback) throw new InvalidOperationException(Ui.T("拒绝连接非本机 WebSocket。", "Refusing a non-local WebSocket."));

            TcpClient client = new TcpClient();
            IAsyncResult pending = client.BeginConnect(uri.Host, uri.Port, null, null);
            try
            {
                if (!pending.AsyncWaitHandle.WaitOne(timeoutMilliseconds))
                {
                    client.Close();
                    throw new TimeoutException(Ui.T("连接 CDP WebSocket 超时。", "Timed out connecting to the CDP WebSocket."));
                }
                client.EndConnect(pending);
            }
            finally
            {
                pending.AsyncWaitHandle.Close();
            }
            client.NoDelay = true;
            client.ReceiveTimeout = timeoutMilliseconds;
            client.SendTimeout = timeoutMilliseconds;
            RawWebSocket socket = new RawWebSocket(client);
            try
            {
                socket.Handshake(uri);
                return socket;
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }

        private void Handshake(Uri uri)
        {
            byte[] nonce = new byte[16];
            random.GetBytes(nonce);
            string key = Convert.ToBase64String(nonce);
            string path = string.IsNullOrEmpty(uri.PathAndQuery) ? "/" : uri.PathAndQuery;
            string request = "GET " + path + " HTTP/1.1\r\n" +
                "Host: " + uri.Host + ":" + uri.Port + "\r\n" +
                "Upgrade: websocket\r\n" +
                "Connection: Upgrade\r\n" +
                "Sec-WebSocket-Key: " + key + "\r\n" +
                "Sec-WebSocket-Version: 13\r\n\r\n";
            byte[] bytes = Encoding.ASCII.GetBytes(request);
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush();

            string headers = ReadHeaders(64 * 1024);
            string[] lines = headers.Split(new string[] { "\r\n" }, StringSplitOptions.None);
            if (lines.Length == 0 || lines[0].IndexOf(" 101 ", StringComparison.Ordinal) < 0)
            {
                throw new IOException(Ui.T("CDP WebSocket 握手失败：", "CDP WebSocket handshake failed: ") +
                    (lines.Length > 0 ? lines[0] : "empty response"));
            }
            string accept = null;
            foreach (string line in lines)
            {
                int colon = line.IndexOf(':');
                if (colon <= 0) continue;
                if (string.Equals(line.Substring(0, colon).Trim(),
                    "Sec-WebSocket-Accept", StringComparison.OrdinalIgnoreCase))
                {
                    accept = line.Substring(colon + 1).Trim();
                    break;
                }
            }
            string expected;
            using (SHA1 sha1 = SHA1.Create())
            {
                expected = Convert.ToBase64String(
                    sha1.ComputeHash(Encoding.ASCII.GetBytes(key + WebSocketGuid)));
            }
            if (!string.Equals(accept, expected, StringComparison.Ordinal))
            {
                throw new IOException(Ui.T("CDP WebSocket 握手校验失败。", "CDP WebSocket handshake check failed."));
            }
        }

        private string ReadHeaders(int maximumBytes)
        {
            List<byte> bytes = new List<byte>();
            int matched = 0;
            byte[] marker = new byte[] { 13, 10, 13, 10 };
            while (bytes.Count < maximumBytes)
            {
                int value = stream.ReadByte();
                if (value < 0) throw new EndOfStreamException(Ui.T("CDP WebSocket 握手响应提前结束。", "CDP WebSocket handshake response ended early."));
                byte current = (byte)value;
                bytes.Add(current);
                if (current == marker[matched])
                {
                    matched++;
                    if (matched == marker.Length) return Encoding.ASCII.GetString(bytes.ToArray());
                }
                else
                {
                    matched = current == marker[0] ? 1 : 0;
                }
            }
            throw new InvalidDataException(Ui.T("CDP WebSocket 握手头过大。", "CDP WebSocket handshake headers are too large."));
        }

        internal void SendText(string text)
        {
            SendFrame(0x1, Encoding.UTF8.GetBytes(text));
        }

        private void SendFrame(byte opcode, byte[] payload)
        {
            if (payload.Length > 4 * 1024 * 1024)
            {
                throw new InvalidDataException(Ui.T("WebSocket 发送内容超过 4 MiB 限制。", "WebSocket message exceeds the 4 MiB limit."));
            }
            using (MemoryStream frame = new MemoryStream())
            {
                frame.WriteByte((byte)(0x80 | opcode));
                if (payload.Length <= 125)
                {
                    frame.WriteByte((byte)(0x80 | payload.Length));
                }
                else if (payload.Length <= ushort.MaxValue)
                {
                    frame.WriteByte((byte)(0x80 | 126));
                    frame.WriteByte((byte)((payload.Length >> 8) & 0xff));
                    frame.WriteByte((byte)(payload.Length & 0xff));
                }
                else
                {
                    frame.WriteByte((byte)(0x80 | 127));
                    ulong length = (ulong)payload.Length;
                    for (int shift = 56; shift >= 0; shift -= 8)
                    {
                        frame.WriteByte((byte)((length >> shift) & 0xff));
                    }
                }
                byte[] mask = new byte[4];
                random.GetBytes(mask);
                frame.Write(mask, 0, mask.Length);
                for (int index = 0; index < payload.Length; index++)
                {
                    frame.WriteByte((byte)(payload[index] ^ mask[index % 4]));
                }
                byte[] bytes = frame.ToArray();
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush();
            }
        }

        internal string ReceiveText()
        {
            using (MemoryStream message = new MemoryStream())
            {
                bool started = false;
                while (true)
                {
                    WebSocketFrame frame = ReadFrame();
                    if (frame.Opcode == 0x8) throw new IOException(Ui.T("CDP WebSocket 已关闭。", "CDP WebSocket closed."));
                    if (frame.Opcode == 0x9)
                    {
                        SendFrame(0xA, frame.Payload);
                        continue;
                    }
                    if (frame.Opcode == 0xA) continue;
                    if (frame.Opcode == 0x1) started = true;
                    else if (frame.Opcode != 0x0 || !started) continue;
                    message.Write(frame.Payload, 0, frame.Payload.Length);
                    if (message.Length > 4 * 1024 * 1024)
                    {
                        throw new InvalidDataException(Ui.T("CDP 响应超过 4 MiB 限制。", "CDP response exceeds the 4 MiB limit."));
                    }
                    if (frame.Final) return Encoding.UTF8.GetString(message.ToArray());
                }
            }
        }

        private WebSocketFrame ReadFrame()
        {
            byte[] header = ReadExact(2);
            bool final = (header[0] & 0x80) != 0;
            byte opcode = (byte)(header[0] & 0x0f);
            bool masked = (header[1] & 0x80) != 0;
            ulong length = (ulong)(header[1] & 0x7f);
            if (length == 126)
            {
                byte[] extended = ReadExact(2);
                length = (ulong)((extended[0] << 8) | extended[1]);
            }
            else if (length == 127)
            {
                byte[] extended = ReadExact(8);
                length = 0;
                foreach (byte value in extended) length = (length << 8) | value;
            }
            if (length > 4 * 1024 * 1024)
            {
                throw new InvalidDataException(Ui.T("CDP WebSocket 帧超过 4 MiB 限制。", "CDP WebSocket frame exceeds the 4 MiB limit."));
            }
            byte[] mask = masked ? ReadExact(4) : null;
            byte[] payload = ReadExact((int)length);
            if (mask != null)
            {
                for (int index = 0; index < payload.Length; index++)
                {
                    payload[index] ^= mask[index % 4];
                }
            }
            WebSocketFrame frame = new WebSocketFrame();
            frame.Final = final;
            frame.Opcode = opcode;
            frame.Payload = payload;
            return frame;
        }

        private byte[] ReadExact(int count)
        {
            byte[] buffer = new byte[count];
            int offset = 0;
            while (offset < count)
            {
                int read = stream.Read(buffer, offset, count - offset);
                if (read <= 0) throw new EndOfStreamException(Ui.T("CDP WebSocket 数据提前结束。", "CDP WebSocket data ended early."));
                offset += read;
            }
            return buffer;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            try { client.Close(); } catch { }
            stream.Dispose();
            random.Dispose();
        }

        private sealed class WebSocketFrame
        {
            internal bool Final;
            internal byte Opcode;
            internal byte[] Payload;
        }
    }

    internal sealed class HighlightDataStore
    {
        private readonly object gate = new object();
        private readonly string retentionDirectory;

        internal HighlightDataStore() : this(Path.Combine(AppPaths.Root, "backups", "auto-prune")) { }
        internal HighlightDataStore(string retentionDirectory) { this.retentionDirectory = retentionDirectory; }

        internal string SaveRetentionBackup(string value)
        {
            DataStamp stamp = Stamp(value);
            if (!stamp.Valid || stamp.Count != 1000)
                throw new InvalidDataException(Ui.T("自动清理备份必须包含 1000 条高亮。", "An auto-cleanup backup must contain 1000 highlights."));
            var root = Json.CreateSerializer().DeserializeObject(value) as Dictionary<string, object>;
            string id = root.ContainsKey("id") ? Convert.ToString(root["id"]) : string.Empty;
            if (!System.Text.RegularExpressions.Regex.IsMatch(id, @"\Aauto-prune-[0-9]+-[a-z0-9]{1,16}\z"))
                throw new InvalidDataException(Ui.T("自动清理备份 ID 无效。", "Invalid auto-cleanup backup ID."));
            lock (gate)
            {
                Directory.CreateDirectory(retentionDirectory);
                string path = Path.Combine(retentionDirectory, id + ".json");
                if (File.Exists(path))
                {
                    if (File.ReadAllText(path, Encoding.UTF8) != value)
                        throw new InvalidDataException(Ui.T("自动清理备份 ID 冲突，保留原备份。", "Auto-cleanup backup ID already exists; the original backup is kept."));
                    return id;
                }
                string temp = path + ".tmp";
                File.WriteAllText(temp, value, new UTF8Encoding(false));
                File.Move(temp, path);
                Log.Write("Saved automatic retention backup: " + path);
                return id;
            }
        }

        internal string Load()
        {
            lock (gate)
            {
                try
                {
                    if (!File.Exists(AppPaths.DataFile)) return null;
                    string value = File.ReadAllText(AppPaths.DataFile, Encoding.UTF8);
                    return Stamp(value).Valid ? value : null;
                }
                catch (Exception exception)
                {
                    Log.Write("Could not load highlight data", exception);
                    return null;
                }
            }
        }

        internal string Newer(string left, string right)
        {
            DataStamp leftStamp = Stamp(left);
            DataStamp rightStamp = Stamp(right);
            if (!rightStamp.Valid) return leftStamp.Valid ? left : null;
            if (!leftStamp.Valid) return right;
            if (rightStamp.UpdatedAt > leftStamp.UpdatedAt) return right;
            if (rightStamp.UpdatedAt == leftStamp.UpdatedAt && rightStamp.Revision > leftStamp.Revision)
            {
                return right;
            }
            return left;
        }

        internal void SaveIfNewer(string value)
        {
            DataStamp incoming = Stamp(value);
            if (!incoming.Valid) return;
            lock (gate)
            {
                string current = null;
                try
                {
                    if (File.Exists(AppPaths.DataFile))
                    {
                        current = File.ReadAllText(AppPaths.DataFile, Encoding.UTF8);
                    }
                }
                catch
                {
                }
                if (!string.Equals(Newer(current, value), value, StringComparison.Ordinal)) return;
                AppPaths.Ensure();
                string temporary = AppPaths.DataFile + ".tmp";
                File.WriteAllText(temporary, value, new UTF8Encoding(false));
                File.Copy(temporary, AppPaths.DataFile, true);
                File.Delete(temporary);
            }
        }

        internal void SaveReplacement(string value)
        {
            DataStamp incoming = Stamp(value);
            if (!incoming.Valid)
            {
                throw new InvalidDataException(Ui.T("高亮数据格式无效、数量过多或文件超过 5 MiB。", "Highlight data is invalid, has too many entries, or is larger than 5 MiB."));
            }
            lock (gate)
            {
                AppPaths.Ensure();
                string temporary = AppPaths.DataFile + ".tmp";
                File.WriteAllText(temporary, value, new UTF8Encoding(false));
                File.Copy(temporary, AppPaths.DataFile, true);
                File.Delete(temporary);
            }
        }

        internal int Count(string value)
        {
            return Stamp(value).Count;
        }

        internal static DataStamp Stamp(string value)
        {
            DataStamp stamp = new DataStamp();
            if (string.IsNullOrEmpty(value) || value.Length > 5 * 1024 * 1024) return stamp;
            try
            {
                Dictionary<string, object> root =
                    Json.CreateSerializer().DeserializeObject(value) as Dictionary<string, object>;
                if (root == null || !root.ContainsKey("highlights")) return stamp;
                object[] highlights = root["highlights"] as object[];
                if (highlights == null || highlights.Length > 2000) return stamp;
                stamp.Valid = true;
                stamp.UpdatedAt = root.ContainsKey("updatedAt")
                    ? Convert.ToInt64(root["updatedAt"])
                    : 0;
                stamp.Revision = root.ContainsKey("revision")
                    ? Convert.ToInt64(root["revision"])
                    : 0;
                stamp.Count = highlights.Length;
                return stamp;
            }
            catch
            {
                return stamp;
            }
        }
    }

    internal struct DataStamp
    {
        internal bool Valid;
        internal long UpdatedAt;
        internal long Revision;
        internal int Count;
    }

    internal static class Json
    {
        internal static JavaScriptSerializer CreateSerializer()
        {
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = 8 * 1024 * 1024;
            serializer.RecursionLimit = 100;
            return serializer;
        }
    }

    internal static class ResourceLoader
    {
        internal static string ReadText(string name)
        {
            Assembly assembly = Assembly.GetExecutingAssembly();
            using (Stream stream = assembly.GetManifestResourceStream(name))
            {
                if (stream == null) throw new InvalidOperationException(Ui.T("缺少嵌入资源：", "Missing embedded resource: ") + name);
                using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                {
                    return reader.ReadToEnd();
                }
            }
        }
    }

    internal static class SelfTest
    {
        internal static int Run(string outputPath, bool skipCodexCheck)
        {
            List<string> lines = new List<string>();
            try
            {
                string script = ResourceLoader.ReadText("CodexHighlighter.highlighter.js");
                Require(script.Length > 10000, Ui.T("注入脚本长度异常", "Injected script has an unexpected length"));
                Require(script.Contains("CSS.highlights"), Ui.T("注入脚本缺少 CSS Highlights API", "Injected script lacks the CSS Highlights API"));
                Require(script.Contains("__CODEX_HIGHLIGHTER__"), Ui.T("注入脚本缺少状态标记", "Injected script lacks its state marker"));
                lines.Add("PASS embedded-script");

                string sample = "{\"version\":1,\"revision\":2,\"updatedAt\":3," +
                    "\"highlights\":[{\"id\":\"x\",\"exact\":\"hello\"}]}";
                DataStamp stamp = HighlightDataStore.Stamp(sample);
                Require(stamp.Valid && stamp.Count == 1 && stamp.Revision == 2,
                    Ui.T("高亮数据校验失败", "Highlight data validation failed"));
                lines.Add("PASS data-validation");

                object[] imported = HighlightManagerForm.GetHighlights(sample, true);
                Require(imported.Length == 1, Ui.T("数据管理器无法读取合法记录", "Data manager could not read a valid record"));
                string cleared = HighlightManagerForm.BuildUpdatedDocument(sample, new object[0]);
                DataStamp clearedStamp = HighlightDataStore.Stamp(cleared);
                Require(clearedStamp.Valid && clearedStamp.Count == 0 && clearedStamp.Revision == 3,
                    Ui.T("数据管理器无法生成新版文档", "Data manager could not build an updated document"));
                lines.Add("PASS data-manager-json-operations");

                using (HighlighterHost managerHost = new HighlighterHost())
                using (HighlightManagerForm managerForm = new HighlightManagerForm(managerHost))
                {
                    managerForm.CreateControl();
                    managerForm.RefreshData();
                    Require(managerForm.Controls.Count >= 3, Ui.T("数据管理窗口未正确构造", "Data manager window was not built correctly"));
                }
                lines.Add("PASS data-manager-window");

                if (skipCodexCheck)
                {
                    lines.Add("SKIP codex-integration-check");
                }
                else
                {
                    string executable = CodexInstallLocator.Find();
                    Require(File.Exists(executable), Ui.T("没有找到 Codex 可执行文件", "Codex executable not found"));
                    lines.Add("PASS codex-locator " + executable);
                    Require(CodexProcessManager.IsRunning(executable),
                        Ui.T("没有识别到当前 Codex 主窗口进程", "Could not identify the running Codex main process"));
                    lines.Add("PASS codex-root-process");
                }

                int port = TestFreePort();
                Require(port > 0, Ui.T("无法分配本机端口", "Could not allocate a local port"));
                lines.Add("PASS loopback-port " + port);
                lines.Add("SELF-TEST PASSED");
                WriteOutput(outputPath, lines);
                return 0;
            }
            catch (Exception exception)
            {
                lines.Add("SELF-TEST FAILED");
                lines.Add(exception.ToString());
                WriteOutput(outputPath, lines);
                return 1;
            }
        }

        private static int TestFreePort()
        {
            TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static void WriteOutput(string outputPath, List<string> lines)
        {
            string text = string.Join(Environment.NewLine, lines.ToArray());
            if (!string.IsNullOrEmpty(outputPath))
            {
                File.WriteAllText(outputPath, text, Encoding.UTF8);
            }
            else
            {
                MessageBox.Show(text, "Codex Highlighter Self-Test");
            }
        }
    }
}

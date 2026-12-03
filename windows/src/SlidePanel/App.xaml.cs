using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;
using SlidePanel.Windows;

namespace SlidePanel;

public partial class App : Application
{
    private FileStream? workspaceLock;
    private EventWaitHandle? wakeEvent;
    private RegisteredWaitHandle? wakeRegistration;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        string directory = WorkspaceStore.DataDirectory;
        bool background = e.Args.Any(arg =>
            string.Equals(arg, "--background", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(arg, "--tray", StringComparison.OrdinalIgnoreCase));
        try
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SLIDEPANEL_DATA_DIR")) &&
                string.IsNullOrEmpty(Environment.GetEnvironmentVariable("EDGEPANEL_DATA_DIR")) &&
                !Directory.Exists(directory) &&
                Directory.Exists(WorkspaceStore.LegacyDataDirectory))
            {
                try
                {
                    Directory.Move(WorkspaceStore.LegacyDataDirectory, directory);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    Trace.WriteLine(error);
                }
            }
            Directory.CreateDirectory(directory);
            workspaceLock = new FileStream(Path.Combine(directory, "workspace.lock"),
                FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            bool locked = (error.HResult & 0xffff) == 32;
            if (locked && !background && TrySignalRunningInstance(directory))
            {
                Shutdown(0);
                return;
            }
            string message = locked
                ? "SlidePanel 已在运行。请用托盘图标或快捷键打开面板。"
                : "无法打开工作区目录。请检查目录权限后重试。";
            MessageBox.Show(message, "SlidePanel", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown(1);
            return;
        }

        wakeEvent = new EventWaitHandle(false, EventResetMode.AutoReset, WakeEventName(directory));
        wakeRegistration = ThreadPool.RegisterWaitForSingleObject(wakeEvent, (_, timedOut) =>
        {
            if (!timedOut)
                Dispatcher.BeginInvoke(() => (MainWindow as PanelWindow)?.WakeFromSecondInstance());
        }, null, Timeout.Infinite, executeOnlyOnce: false);

        MainWindow = new PanelWindow();
        MainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        wakeRegistration?.Unregister(null);
        wakeEvent?.Dispose();
        workspaceLock?.Dispose();
        base.OnExit(e);
    }

    private static bool TrySignalRunningInstance(string directory)
    {
        string name = WakeEventName(directory);
        for (int attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                if (EventWaitHandle.TryOpenExisting(name, out var existing))
                {
                    using (existing)
                        existing.Set();
                    return true;
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or WaitHandleCannotBeOpenedException)
            {
                Trace.WriteLine(ex);
            }
            if (attempt == 0)
                Thread.Sleep(150);
        }
        return false;
    }

    private static string WakeEventName(string directory)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(directory.ToUpperInvariant()));
        return $"Local\\SlidePanel.Wake.{Convert.ToHexString(hash[..8])}";
    }
}

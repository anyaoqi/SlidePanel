using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using SlidePanel.Windows;

namespace SlidePanel;

public partial class App : Application
{
    private FileStream? workspaceLock;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            string directory = WorkspaceStore.DataDirectory;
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
            string message = (error.HResult & 0xffff) == 32
                ? "SlidePanel 已在运行。请用托盘图标或快捷键打开面板。"
                : "无法打开工作区目录。请检查目录权限后重试。";
            MessageBox.Show(message, "SlidePanel", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown(1);
            return;
        }

        MainWindow = new PanelWindow();
        MainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        workspaceLock?.Dispose();
        base.OnExit(e);
    }
}

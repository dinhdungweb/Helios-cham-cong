using Helios.Attendance.Core;
using Helios.Attendance.Core.Data;
using Helios.Attendance.Core.Devices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Helios.Attendance.App;

static class Program
{
    [STAThread]
    // Keep Main synchronous: with async Main the compiler-generated entry point drops [STAThread],
    // and WinForms (dialogs, COM, clipboard) needs a single-threaded apartment.
    static void Main(string[] args)
    {
        if (args.Any(arg => string.Equals(arg, "--install-service", StringComparison.OrdinalIgnoreCase)))
        {
            RunServiceInstall();
            return;
        }

        var installAppIndex = Array.FindIndex(args, arg => string.Equals(arg, "--install-app", StringComparison.OrdinalIgnoreCase));
        if (installAppIndex >= 0 && installAppIndex + 1 < args.Length)
        {
            RunAppInstall(args[installAppIndex + 1]);
            return;
        }

        if (args.Any(arg => string.Equals(arg, "--uninstall-service", StringComparison.OrdinalIgnoreCase)))
        {
            RunServiceUninstall();
            return;
        }

        if (args.Any(arg => string.Equals(arg, "--restart-service", StringComparison.OrdinalIgnoreCase)))
        {
            RunServiceRestart();
            return;
        }

        if (args.Any(arg => string.Equals(arg, "--register-app", StringComparison.OrdinalIgnoreCase)))
        {
            RunAppRegister();
            return;
        }

        if (args.Any(arg => string.Equals(arg, "--uninstall-app", StringComparison.OrdinalIgnoreCase)))
        {
            RunAppUninstall();
            return;
        }

        if (args.Any(arg => string.Equals(arg, "--service", StringComparison.OrdinalIgnoreCase)))
        {
            RunServiceAsync(args).GetAwaiter().GetResult();
            return;
        }

        RunGui();
    }

    private static void RunGui()
    {
        var instance = new Mutex(true, @"Local\HOFFICE.AttendanceSync.App", out var isFirstInstance);
        if (!isFirstInstance)
        {
            instance.Dispose();
            ApplicationConfiguration.Initialize();
            ActivateRunningInstance();
            if (!AppInstaller.IsRunningInstalled())
            {
                MessageBox.Show(
                    "HOFFICE đang mở. Đóng cửa sổ HOFFICE rồi mở lại file này để cài hoặc cập nhật.",
                    "HOFFICE", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }

            return;
        }

        using var _ = instance;

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => ReportUiError(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            WriteCrashLog(e.ExceptionObject as Exception ?? new Exception($"{e.ExceptionObject}"));
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            WriteCrashLog(e.Exception);
            e.SetObserved();
        };

        ApplicationConfiguration.Initialize();
        if (!AppInstaller.IsRunningInstalled() && AppInstaller.OfferInstall())
        {
            instance.ReleaseMutex();
            AppInstaller.LaunchInstalled();
            return;
        }

        try
        {
            AppRegistration.RegisterForCurrentUser();
            AppInstaller.EnsureShortcuts();
        }
        catch (Exception ex)
        {
            WriteCrashLog(ex);
        }

        try
        {
            Application.Run(new MainForm());
        }
        catch (Exception ex)
        {
            var logPath = WriteCrashLog(ex);
            var detail = logPath is null ? string.Empty : $"\n\nChi tiết đã lưu tại:\n{logPath}";
            MessageBox.Show(
                $"HOFFICE không khởi động được.\n\n{ex.GetType().Name}: {ex.Message}{detail}",
                "HOFFICE",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }

    private static bool _showingUiError;

    private static void ReportUiError(Exception ex)
    {
        var logPath = WriteCrashLog(ex);
        if (_showingUiError)
        {
            return;
        }

        _showingUiError = true;
        try
        {
            var detail = logPath is null ? string.Empty : $"\n\nChi tiết đã lưu tại:\n{logPath}";
            MessageBox.Show(
                $"Có lỗi xảy ra nhưng app vẫn tiếp tục chạy.\n\n{ex.Message}{detail}",
                "HOFFICE",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
        finally
        {
            _showingUiError = false;
        }
    }

    private static string? WriteCrashLog(Exception ex)
    {
        var entry = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}{Environment.NewLine}{Environment.NewLine}";
        var fileName = $"hoffice-errors-{DateTime.Now:yyyyMMdd}.log";
        // Fall back to the user's temp folder when the shared data folder is not writable.
        foreach (var directory in new[] { AppPaths.LogDirectory, Path.GetTempPath() })
        {
            try
            {
                Directory.CreateDirectory(directory);
                var path = Path.Combine(directory, fileName);
                File.AppendAllText(path, entry);
                return path;
            }
            catch
            {
                // Try the next location.
            }
        }

        return null;
    }

    private static void RunAppInstall(string installDirectory)
    {
        try
        {
            AppInstaller.InstallWithService(installDirectory);
            Environment.Exit(0);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Không cài được HOFFICE", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Environment.Exit(1);
        }
    }

    private static bool ActivateRunningInstance()
    {
        using var current = System.Diagnostics.Process.GetCurrentProcess();
        foreach (var process in System.Diagnostics.Process.GetProcessesByName(current.ProcessName))
        {
            using (process)
            {
                if (process.Id == current.Id || process.SessionId != current.SessionId || process.MainWindowHandle == IntPtr.Zero)
                {
                    continue;
                }

                ShowWindow(process.MainWindowHandle, SwRestore);
                SetForegroundWindow(process.MainWindowHandle);
                return true;
            }
        }

        return false;
    }

    private const int SwRestore = 9;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    private static async Task RunServiceAsync(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);
        builder.Services.AddWindowsService(options =>
        {
            options.ServiceName = AppPaths.ServiceName;
        });
        builder.Services.AddSingleton<AttendanceSyncStore>();
        builder.Services.AddSingleton<IAttendanceDeviceClient, DeviceTypeAttendanceDeviceClient>();
        builder.Services.AddHostedService<ServiceWorker>();

        using var host = builder.Build();
        await host.RunAsync();
    }

    private static void RunServiceInstall()
    {
        try
        {
            ServiceInstaller.InstallOrUpdateService();
            Environment.Exit(0);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Không cài được service", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Environment.Exit(1);
        }
    }

    private static void RunServiceUninstall()
    {
        try
        {
            ServiceInstaller.UninstallService();
            Environment.Exit(0);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Không gỡ được service", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Environment.Exit(1);
        }
    }

    private static void RunServiceRestart()
    {
        try
        {
            ServiceInstaller.RestartService();
            Environment.Exit(0);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Không restart được service", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Environment.Exit(1);
        }
    }

    private static void RunAppRegister()
    {
        try
        {
            AppRegistration.RegisterForCurrentUser();
            Environment.Exit(0);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Không đăng ký được app", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Environment.Exit(1);
        }
    }

    private static void RunAppUninstall()
    {
        try
        {
            AppRegistration.UninstallForCurrentUser();
            MessageBox.Show(
                "Đã gỡ HOFFICE khỏi Start Menu và Installed Apps. Nếu muốn xóa hẳn file app, hãy xóa thư mục chứa app sau khi đóng cửa sổ này.",
                "Đã gỡ HOFFICE",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            Environment.Exit(0);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Không gỡ được app", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Environment.Exit(1);
        }
    }
}

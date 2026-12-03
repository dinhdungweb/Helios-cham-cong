using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;
using System.ServiceProcess;
using Helios.Attendance.Core;

namespace Helios.Attendance.App;

public static class ServiceInstaller
{
    private const string DisplayName = "HOFFICE Attendance Sync Service";

    public static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);
        return principal.IsInRole(WindowsBuiltInRole.Administrator);
    }

    public static void InstallOrUpdateService(string? executablePath = null)
    {
        if (!IsAdministrator())
        {
            throw new InvalidOperationException("Cần quyền Administrator để cài Windows Service.");
        }

        executablePath ??= Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath))
        {
            throw new FileNotFoundException("Không xác định được file app để đăng ký service.", executablePath);
        }

        StopServiceIfExists();
        DeleteServiceIfExists();
        GrantUsersDataAccess();

        RunSc(
            "create",
            AppPaths.ServiceName,
            "binPath=",
            $"\"{executablePath}\" --service",
            "start=",
            "auto",
            "DisplayName=",
            DisplayName);

        RunSc(
            "description",
            AppPaths.ServiceName,
            "Đồng bộ dữ liệu máy chấm công HELIOS lên web.");

        // Restart automatically if the service process ever stops unexpectedly.
        RunSc(
            "failure",
            AppPaths.ServiceName,
            "reset=",
            "86400",
            "actions=",
            "restart/10000/restart/30000/restart/60000");
        RunSc("failureflag", AppPaths.ServiceName, "1");

        using var service = new ServiceController(AppPaths.ServiceName);
        service.Start();
        service.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(30));
    }

    public static void UninstallService()
    {
        if (!IsAdministrator())
        {
            throw new InvalidOperationException("Cần quyền Administrator để gỡ Windows Service.");
        }

        StopServiceIfExists();
        DeleteServiceIfExists();
    }

    public static void RestartService()
    {
        if (!IsAdministrator())
        {
            throw new InvalidOperationException("Cần quyền Administrator để restart Windows Service.");
        }

        if (!IsServiceInstalled())
        {
            throw new InvalidOperationException("Service nền chưa được cài vào Windows.");
        }

        using var service = new ServiceController(AppPaths.ServiceName);
        if (service.Status is not ServiceControllerStatus.Stopped and not ServiceControllerStatus.StopPending)
        {
            service.Stop();
            service.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(30));
        }

        service.Start();
        service.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(30));
    }

    public static void LaunchElevatedInstall()
    {
        LaunchElevated("--install-service", "cài service");
    }

    public static void LaunchElevatedAppInstall(string installDirectory)
    {
        LaunchElevated($"--install-app \"{installDirectory}\"", "Cài app");
    }

    public static void LaunchElevatedUninstall()
    {
        LaunchElevated("--uninstall-service", "gỡ service");
    }

    public static void LaunchElevatedRestart()
    {
        LaunchElevated("--restart-service", "restart service");
    }

    public static ServiceControllerStatus? GetServiceStatus()
    {
        if (!IsServiceInstalled())
        {
            return null;
        }

        using var service = new ServiceController(AppPaths.ServiceName);
        return service.Status;
    }

    private static void LaunchElevated(string arguments, string actionName)
    {
        var executablePath = Application.ExecutablePath;
        try
        {
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = executablePath,
                Arguments = arguments,
                UseShellExecute = true,
                Verb = "runas"
            });

            if (process is null)
            {
                throw new InvalidOperationException($"Không thể mở tiến trình {actionName}.");
            }

            process.WaitForExit();
            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException($"{actionName} không thành công hoặc đã bị hủy.");
            }
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            throw new OperationCanceledException("Bạn đã hủy yêu cầu cấp quyền Administrator.", ex);
        }
    }

    public static void StopServiceIfExists()
    {
        if (!IsServiceInstalled())
        {
            return;
        }

        using var service = new ServiceController(AppPaths.ServiceName);
        if (service.Status is ServiceControllerStatus.Stopped or ServiceControllerStatus.StopPending)
        {
            return;
        }

        service.Stop();
        service.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(30));
    }

    private static void DeleteServiceIfExists()
    {
        if (!IsServiceInstalled())
        {
            return;
        }

        RunSc("delete", AppPaths.ServiceName);
        Thread.Sleep(1500);
    }

    public static bool IsServiceInstalled()
    {
        var services = ServiceController.GetServices();
        try
        {
            return services.Any(service =>
                string.Equals(service.ServiceName, AppPaths.ServiceName, StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            foreach (var service in services)
            {
                service.Dispose();
            }
        }
    }

    /// <summary>
    /// The service runs as LocalSystem, so files it creates in ProgramData are read-only for normal users.
    /// Give the built-in Users group modify rights so the app can always write the shared database.
    /// </summary>
    private static void GrantUsersDataAccess()
    {
        try
        {
            AppPaths.EnsureDirectories();
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = "icacls.exe",
                ArgumentList = { AppPaths.DataDirectory, "/grant", "*S-1-5-32-545:(OI)(CI)M", "/T", "/C", "/Q" },
                UseShellExecute = false,
                CreateNoWindow = true
            });
            process?.WaitForExit(30000);
        }
        catch
        {
            // Not fatal: the service still works; only a non-admin app may lack write access.
        }
    }

    private static void RunSc(params string[] arguments)
    {
        using var process = new Process();
        process.StartInfo.FileName = "sc.exe";
        process.StartInfo.UseShellExecute = false;
        process.StartInfo.CreateNoWindow = true;
        process.StartInfo.RedirectStandardOutput = true;
        process.StartInfo.RedirectStandardError = true;

        foreach (var argument in arguments)
        {
            process.StartInfo.ArgumentList.Add(argument);
        }

        process.Start();
        var output = process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"Lệnh sc.exe lỗi ({process.ExitCode}). {output} {error}".Trim());
        }
    }
}

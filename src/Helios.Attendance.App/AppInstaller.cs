using System.Diagnostics;

namespace Helios.Attendance.App;

/// <summary>
/// Installs the app per user into %LocalAppData%\Programs\HOFFICE with Start menu and Desktop
/// shortcuts, so it is opened like any installed app instead of from the downloaded exe.
/// </summary>
internal static class AppInstaller
{
    public const string ExecutableName = "HeliosAttendanceSync.exe";
    private const string ShortcutName = "HOFFICE.lnk";
    private const string DriversFolder = "drivers";

    public static string InstallDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "HOFFICE");

    public static string InstalledExecutable => Path.Combine(InstallDirectory, ExecutableName);

    public static bool IsRunningInstalled() => string.Equals(
        Path.GetFullPath(Application.ExecutablePath),
        Path.GetFullPath(InstalledExecutable),
        StringComparison.OrdinalIgnoreCase);

    /// <summary>Offers to install or update. Returns true when the installed copy is ready to launch.</summary>
    public static bool OfferInstall()
    {
        var updating = File.Exists(InstalledExecutable);
        var answer = MessageBox.Show(
            updating
                ? "HOFFICE đã được cài trên máy này. Cập nhật lên bản bạn vừa mở?\n\n" +
                  "Sau khi cập nhật, mở app bằng biểu tượng HOFFICE trên Desktop hoặc Start menu."
                : "Cài HOFFICE vào máy này?\n\n" +
                  "App sẽ có biểu tượng trên Desktop và Start menu để mở các lần sau, " +
                  "không cần chạy lại file tải về.",
            updating ? "Cập nhật HOFFICE" : "Cài đặt HOFFICE",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);
        if (answer != DialogResult.Yes)
        {
            return false;
        }

        try
        {
            if (ServiceInstaller.IsServiceInstalled())
            {
                // The background service locks the installed exe and must point at the new location,
                // so copying and re-registering it needs Administrator rights.
                ServiceInstaller.LaunchElevatedAppInstall(InstallDirectory);
            }
            else
            {
                CopyFiles(InstallDirectory);
            }

            CreateShortcuts();
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (IOException)
        {
            MessageBox.Show(
                "Không cập nhật được vì HOFFICE đang chạy. Đóng cửa sổ HOFFICE rồi mở lại file này.",
                "Cập nhật HOFFICE", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Không cài được HOFFICE", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
    }

    /// <summary>Runs elevated: stops the service, copies the app, and points the service at the installed exe.</summary>
    public static void InstallWithService(string installDirectory)
    {
        ServiceInstaller.StopServiceIfExists();
        CopyFiles(installDirectory);
        ServiceInstaller.InstallOrUpdateService(Path.Combine(installDirectory, ExecutableName));
    }

    public static void LaunchInstalled()
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = InstalledExecutable,
            WorkingDirectory = InstallDirectory,
            UseShellExecute = true
        })?.Dispose();
    }

    /// <summary>Recreates missing shortcuts for an installed copy, e.g. after the user deleted one.</summary>
    public static void EnsureShortcuts()
    {
        if (IsRunningInstalled())
        {
            CreateShortcuts(onlyIfMissing: true);
        }
    }

    private static void CopyFiles(string installDirectory)
    {
        var sourceDirectory = Path.GetDirectoryName(Application.ExecutablePath)!;
        Directory.CreateDirectory(installDirectory);
        File.Copy(Application.ExecutablePath, Path.Combine(installDirectory, ExecutableName), overwrite: true);

        var drivers = Path.Combine(sourceDirectory, DriversFolder);
        if (Directory.Exists(drivers))
        {
            CopyDirectory(drivers, Path.Combine(installDirectory, DriversFolder));
        }
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.EnumerateFiles(source))
        {
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), overwrite: true);
        }

        foreach (var directory in Directory.EnumerateDirectories(source))
        {
            CopyDirectory(directory, Path.Combine(destination, Path.GetFileName(directory)));
        }
    }

    private static void CreateShortcuts(bool onlyIfMissing = false)
    {
        foreach (var folder in new[] { Environment.SpecialFolder.Programs, Environment.SpecialFolder.DesktopDirectory })
        {
            try
            {
                var path = Path.Combine(Environment.GetFolderPath(folder), ShortcutName);
                if (onlyIfMissing && File.Exists(path))
                {
                    continue;
                }

                var shellType = Type.GetTypeFromProgID("WScript.Shell")
                    ?? throw new InvalidOperationException("WScript.Shell is unavailable.");
                dynamic shell = Activator.CreateInstance(shellType)!;
                dynamic shortcut = shell.CreateShortcut(path);
                shortcut.TargetPath = InstalledExecutable;
                shortcut.WorkingDirectory = InstallDirectory;
                shortcut.IconLocation = $"{InstalledExecutable},0";
                shortcut.Description = "HOFFICE - Đồng bộ chấm công";
                shortcut.Save();
            }
            catch
            {
                // A missing shortcut must not block installing or opening the app.
            }
        }
    }
}

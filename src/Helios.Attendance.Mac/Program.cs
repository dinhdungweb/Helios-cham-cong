using Avalonia;

namespace Helios.Attendance.Mac;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args) =>
        AppBuilder.Configure<AttendanceApp>().UsePlatformDetect().WithInterFont()
            .StartWithClassicDesktopLifetime(args);
}

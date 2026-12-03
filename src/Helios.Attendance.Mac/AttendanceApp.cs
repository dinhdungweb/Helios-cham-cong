using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Themes.Fluent;
using Helios.Attendance.Presentation;

namespace Helios.Attendance.Mac;

public sealed class AttendanceApp : Application
{
    public override void Initialize()
    {
        Name = "HOFFICE";
        Styles.Add(new FluentTheme());
        RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Light;

        var colors = new (string Key, int Rgb)[]
        {
            ("Canvas", AttendancePalette.Canvas), ("Surface", AttendancePalette.Surface),
            ("Ink", AttendancePalette.Ink), ("Muted", AttendancePalette.Muted),
            ("Subtle", AttendancePalette.Subtle), ("Line", AttendancePalette.Border),
            ("LineStrong", AttendancePalette.BorderStrong), ("Soft", AttendancePalette.Soft),
            ("Hover", AttendancePalette.Hover), ("Accent", AttendancePalette.Accent),
            ("AccentHover", AttendancePalette.AccentHover), ("AccentTint", AttendancePalette.AccentTint),
            ("Sidebar", AttendancePalette.Sidebar), ("SidebarHover", AttendancePalette.SidebarHover),
            ("SidebarSelected", AttendancePalette.SidebarSelected), ("SidebarText", AttendancePalette.SidebarText),
            ("Success", AttendancePalette.Success), ("SuccessTint", AttendancePalette.SuccessTint),
            ("Warning", AttendancePalette.Warning), ("WarningTint", AttendancePalette.WarningTint),
            ("Danger", AttendancePalette.Danger), ("DangerTint", AttendancePalette.DangerTint),
            ("Neutral", AttendancePalette.Neutral), ("NeutralTint", AttendancePalette.NeutralTint)
        };
        foreach (var (key, rgb) in colors)
        {
            Resources[key] = new SolidColorBrush(Color.FromUInt32(0xFF000000u | (uint)rgb));
        }

        Resources["SystemAccentColor"] = Color.FromUInt32(0xFF000000u | AttendancePalette.Accent);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow();
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            desktop.MainWindow = window;
            void ShowWindow()
            {
                window.Show();
                window.Activate();
            }

            var menu = new NativeMenu();
            var show = new NativeMenuItem("Mở HOFFICE");
            show.Click += (_, _) => ShowWindow();
            menu.Items.Add(show);
            NativeDock.SetMenu(this, menu);
            if (this.TryGetFeature<IActivatableLifetime>() is { } activatable)
            {
                activatable.Activated += (_, e) =>
                {
                    if (e.Kind == ActivationKind.Reopen)
                    {
                        ShowWindow();
                    }
                };
            }

            desktop.ShutdownRequested += (_, _) => window.PrepareToQuit();
            desktop.Exit += (_, _) => window.ReleaseInstanceLock();
        }

        base.OnFrameworkInitializationCompleted();
    }
}

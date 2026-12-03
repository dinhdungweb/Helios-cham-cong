using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Helios.Attendance.Core;
using Helios.Attendance.Core.Models;

namespace Helios.Attendance.Mac;

internal sealed class EditPendingTimeWindow : Window
{
    public EditPendingTimeWindow(PendingLog log)
    {
        Title = "Sửa giờ chấm công";
        Width = 430;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        Background = Brush("Surface");
        var timeInput = new TextBox { Text = log.PunchTime, MinHeight = 36, CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 0) };
        var hint = new TextBlock
        {
            Text = "Định dạng: yyyy-MM-dd HH:mm:ss", FontSize = 11.5, Foreground = Brush("Subtle"),
            TextWrapping = Avalonia.Media.TextWrapping.Wrap
        };
        Avalonia.Automation.AutomationProperties.SetName(timeInput, "Ngày giờ chấm công");
        var save = DialogButton("Lưu giờ", primary: true);
        save.IsDefault = true;
        save.Click += (_, _) =>
        {
            if (!DateTimeText.TryParseEditedPunchTime(timeInput.Text, out var time))
            {
                hint.Text = "Ngày giờ không hợp lệ. Ví dụ: 2026-12-03 08:30:00.";
                hint.Foreground = Brush("Danger");
                timeInput.Focus();
                return;
            }

            Close(time);
        };
        var cancel = DialogButton("Hủy", primary: false);
        cancel.IsCancel = true;
        cancel.Click += (_, _) => Close();

        Content = new StackPanel
        {
            Margin = new Thickness(24, 20, 24, 20),
            Spacing = 6,
            Children =
            {
                new TextBlock { Text = "Sửa giờ chấm công", FontSize = 16, FontWeight = Avalonia.Media.FontWeight.SemiBold },
                new TextBlock
                {
                    Text = $"{log.EmployeeCode} · {log.DeviceId} · {log.StoreCode}", Foreground = Brush("Muted"),
                    Margin = new Thickness(0, 0, 0, 12)
                },
                new TextBlock { Text = "Ngày giờ chấm công", FontSize = 12, FontWeight = Avalonia.Media.FontWeight.Medium },
                timeInput,
                hint,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Margin = new Thickness(0, 14, 0, 0),
                    Children = { cancel, save }
                }
            }
        };
        Opened += (_, _) =>
        {
            timeInput.Focus();
            timeInput.SelectAll();
        };
    }

    private static Avalonia.Media.IBrush? Brush(string key) =>
        Application.Current?.TryGetResource(key, null, out var value) == true ? value as Avalonia.Media.IBrush : null;

    private static Button DialogButton(string text, bool primary)
    {
        var button = new Button
        {
            Content = text, Height = 36, MinWidth = 88, Padding = new Thickness(14, 0),
            CornerRadius = new CornerRadius(8), FontWeight = Avalonia.Media.FontWeight.Medium,
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
            BorderThickness = new Thickness(1),
            Background = Brush(primary ? "Accent" : "Surface"),
            BorderBrush = Brush(primary ? "Accent" : "LineStrong"),
            Foreground = Brush(primary ? "Surface" : "Ink")
        };
        return button;
    }
}

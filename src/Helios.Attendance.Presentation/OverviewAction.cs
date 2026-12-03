namespace Helios.Attendance.Presentation;

internal enum AttendancePage { Devices, Api, Pending, History }

internal sealed record OverviewAction(string Title, string Description, string Button, AttendancePage Page)
{
    public static OverviewAction For(int activeDevices, int pendingLogs, bool apiConfigured) =>
        (activeDevices, pendingLogs, apiConfigured) switch
        {
            (_, > 0, false) => new("Kết nối API chấm công", "Đã có log chờ. Hãy cấu hình API để có thể gửi dữ liệu.",
                "Cấu hình API", AttendancePage.Api),
            (_, > 0, true) => new("Kiểm tra log chờ", "Xem lại giờ chấm công trước khi gửi dữ liệu.",
                "Mở log chờ", AttendancePage.Pending),
            (0, _, _) => new("Kết nối máy chấm công", "Thêm hoặc kích hoạt thiết bị để lấy log từ máy.",
                "Mở thiết bị", AttendancePage.Devices),
            (_, _, false) => new("Kết nối API chấm công", "Cấu hình API để gửi log sau khi lấy từ máy.",
                "Cấu hình API", AttendancePage.Api),
            _ => new("Hàng đợi đang trống", "Mở lịch sử để kiểm tra các lần lấy và gửi log gần đây.",
                "Xem lịch sử", AttendancePage.History)
        };
}

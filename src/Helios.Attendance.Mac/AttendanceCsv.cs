using System.Globalization;
using Helios.Attendance.Core;
using Helios.Attendance.Core.Data;
using Helios.Attendance.Core.Models;
using Microsoft.VisualBasic.FileIO;

namespace Helios.Attendance.Mac;

internal static class AttendanceCsv
{
    private static readonly string[] Columns =
        ["device_id", "store_code", "employee_code", "punch_time", "verify_type"];

    private static readonly string[] DateFormats =
        [DateTimeText.StorageFormat, "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-ddTHH:mm:ss.fff"];

    public static (int Read, int Added) Import(AttendanceSyncStore store, Stream stream)
    {
        var punches = Read(stream);
        var newDevices = new List<Device>();
        foreach (var group in punches.GroupBy(punch => punch.DeviceId, StringComparer.Ordinal))
        {
            var storeCodes = group.Select(punch => punch.StoreCode).Distinct(StringComparer.Ordinal).ToArray();
            var existing = store.GetDeviceByDeviceId(group.Key);
            if (storeCodes.Length != 1 || (existing is not null && !string.Equals(existing.StoreCode, storeCodes[0], StringComparison.Ordinal)))
            {
                throw new FormatException($"Mã cửa hàng trong CSV không nhất quán cho thiết bị {group.Key}.");
            }

            if (existing is null)
            {
                newDevices.Add(new Device
                {
                    DeviceId = group.Key,
                    DeviceName = group.Key,
                    StoreCode = storeCodes[0],
                    DeviceType = AttendanceDeviceTypes.CsvExcel
                });
            }
        }

        var before = store.GetPendingLogCount();
        store.ImportPendingLogs(newDevices, punches);
        return (punches.Count, store.GetPendingLogCount() - before);
    }

    public static IReadOnlyList<AttendancePunch> Read(Stream stream)
    {
        using var parser = new TextFieldParser(stream) { HasFieldsEnclosedInQuotes = true };
        parser.SetDelimiters(",");
        var header = parser.ReadFields() ?? [];
        var indexes = Columns.Select(column => Array.FindIndex(header,
            field => string.Equals(field, column, StringComparison.OrdinalIgnoreCase))).ToArray();
        if (indexes.Any(index => index == -1) || header.Distinct(StringComparer.OrdinalIgnoreCase).Count() != header.Length)
        {
            throw new FormatException("CSV cần các cột device_id, store_code, employee_code, punch_time, verify_type.");
        }

        var punches = new List<AttendancePunch>();
        while (!parser.EndOfData)
        {
            var line = parser.LineNumber;
            var fields = parser.ReadFields() ?? [];
            if (fields.Length != header.Length)
            {
                throw new FormatException($"Dòng {line} có số cột không khớp với tiêu đề.");
            }

            var device = fields[indexes[0]];
            var store = fields[indexes[1]];
            var employee = fields[indexes[2]];
            if (string.IsNullOrWhiteSpace(device) || string.IsNullOrWhiteSpace(store) ||
                string.IsNullOrWhiteSpace(employee) ||
                !DateTime.TryParseExact(fields[indexes[3]], DateFormats, CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var time))
            {
                throw new FormatException($"Dòng {line} cần mã thiết bị, cửa hàng, nhân viên và giờ hợp lệ (yyyy-MM-dd HH:mm:ss).");
            }

            punches.Add(new AttendancePunch
            {
                DeviceId = device,
                StoreCode = store,
                EmployeeCode = employee,
                PunchTime = time,
                VerifyType = fields[indexes[4]]
            });
        }

        return punches;
    }
}

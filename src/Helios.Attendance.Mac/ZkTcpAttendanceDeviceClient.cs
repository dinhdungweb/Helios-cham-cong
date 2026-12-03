using System.Buffers.Binary;
using System.Globalization;
using System.Net.Sockets;
using System.Text;
using Helios.Attendance.Core.Devices;
using Helios.Attendance.Core.Models;

namespace Helios.Attendance.Mac;

// Standalone ZK TCP framing and attendance layout reference: pyzatt (see THIRD-PARTY-NOTICES.txt).
internal sealed class ZkTcpAttendanceDeviceClient : IAttendanceDeviceClient
{
    public async Task<DeviceConnectionResult> TestConnectionAsync(Device device, CancellationToken cancellationToken)
    {
        try
        {
            var count = await WithSessionAsync(device, (session, token) => session.GetRecordCountAsync(token), cancellationToken);
            return DeviceConnectionResult.Ok($"Kết nối và xác thực thành công với {device.IpAddress}:{device.Port}. Thiết bị báo có {count:N0} bản ghi.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return DeviceConnectionResult.Fail(ex.Message);
        }
    }

    public Task<IReadOnlyList<AttendancePunch>> ReadLogsAsync(
        Device device, DateTime fromTime, CancellationToken cancellationToken) =>
        WithSessionAsync<IReadOnlyList<AttendancePunch>>(device, async (session, token) =>
        {
            var count = await session.GetRecordCountAsync(token);
            if (count == 0)
            {
                return [];
            }

            var data = await session.DownloadAsync(token);
            return Decode(data, count, device, fromTime);
        }, cancellationToken);

    private static async Task<T> WithSessionAsync<T>(
        Device device, Func<Session, CancellationToken, Task<T>> action, CancellationToken cancellationToken)
    {
        if (device.DeviceType != AttendanceDeviceTypes.ZkRonaldJack || string.IsNullOrWhiteSpace(device.IpAddress))
        {
            throw new InvalidOperationException("Thiết bị cần dùng giao thức ZK Standalone qua TCP và có địa chỉ mạng.");
        }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromMinutes(5));
        using var client = new TcpClient { NoDelay = true };
        try
        {
            using (var connectDeadline = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token))
            {
                connectDeadline.CancelAfter(TimeSpan.FromSeconds(5));
                await client.ConnectAsync(device.IpAddress, device.Port, connectDeadline.Token);
            }

            var session = new Session(client.GetStream());
            await session.ConnectAsync(device.Password, deadline.Token);
            try
            {
                return await action(session, deadline.Token);
            }
            finally
            {
                await session.CloseAsync();
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"Hết thời gian kết nối hoặc đọc log từ {device.IpAddress}:{device.Port}.");
        }
    }

    private static List<AttendancePunch> Decode(byte[] data, int count, Device device, DateTime fromTime)
    {
        if (data.Length < 4 || BinaryPrimitives.ReadUInt32LittleEndian(data) != data.Length - 4)
        {
            throw new InvalidDataException("Kích thước log thiết bị trả về không khớp.");
        }

        var recordSize = (data.Length - 4) / count;
        if ((data.Length - 4) % count != 0 || recordSize is not (16 or 40))
        {
            throw new InvalidDataException(
                "Định dạng log của firmware này chưa được hỗ trợ hoặc thiết bị vừa ghi thêm log. Hãy thử lại hoặc nhập CSV.");
        }

        var punches = new List<AttendancePunch>();
        for (var offset = 4; offset < data.Length; offset += recordSize)
        {
            var row = data.AsSpan(offset, recordSize);
            var employee = recordSize == 40
                ? ReadEmployeeCode(row.Slice(2, 24))
                : BinaryPrimitives.ReadUInt32LittleEndian(row).ToString(CultureInfo.InvariantCulture);
            var timestamp = DecodeTime(BinaryPrimitives.ReadUInt32LittleEndian(row[(recordSize == 40 ? 27 : 4)..]));
            if (string.IsNullOrWhiteSpace(employee))
            {
                throw new InvalidDataException("Thiết bị trả về bản ghi thiếu mã nhân viên.");
            }

            if (timestamp >= fromTime)
            {
                var workCode = recordSize == 16 ? BinaryPrimitives.ReadUInt32LittleEndian(row[12..]) : 0;
                punches.Add(new AttendancePunch
                {
                    DeviceId = device.DeviceId,
                    StoreCode = device.StoreCode,
                    EmployeeCode = employee,
                    PunchTime = timestamp,
                    VerifyType = $"verify:{row[recordSize == 40 ? 26 : 8]};state:{row[recordSize == 40 ? 31 : 9]};work:{workCode}"
                });
            }
        }

        return punches;
    }

    private static string ReadEmployeeCode(ReadOnlySpan<byte> field)
    {
        var terminator = field.IndexOf((byte)0);
        return new UTF8Encoding(false, true).GetString(terminator < 0 ? field : field[..terminator]).Trim();
    }

    private static DateTime DecodeTime(uint value)
    {
        var days = value / 86400;
        var year = 2000 + (int)(days / 372);
        var month = 1 + (int)(days / 31 % 12);
        var day = 1 + (int)(days % 31);
        if (day > DateTime.DaysInMonth(year, month))
        {
            throw new InvalidDataException("Thiết bị trả về ngày chấm công không hợp lệ.");
        }

        return new DateTime(year, month, day).AddSeconds(value % 86400);
    }

    private sealed class Session(NetworkStream stream)
    {
        private const uint FrameMagic = 0x7D825050;
        private const int MaxDownloadBytes = 64 * 1024 * 1024;
        private const int ChunkBytes = 0xFFC0;
        private const ushort Connect = 1000, Exit = 1001, FreeSizes = 50, Auth = 1102;
        private const ushort Prepare = 1500, Data = 1501, Free = 1502, Request = 1503, Read = 1504;
        private const ushort Ok = 2000, AckData = 2002, Unauthorized = 2005;

        private ushort _sessionId;
        private ushort _sequence;

        public async Task ConnectAsync(int password, CancellationToken token)
        {
            var response = await ExchangeAsync(Connect, [], token);
            _sessionId = response.Session;
            if (response.Code == Unauthorized)
            {
                response = await ExchangeAsync(Auth, BuildCommKey((uint)password, _sessionId), token);
            }

            Require(response, Ok, "kết nối. Kiểm tra mật khẩu kết nối và firmware");
        }

        public async Task<int> GetRecordCountAsync(CancellationToken token)
        {
            var response = await ExchangeAsync(FreeSizes, [], token);
            if (response.Code is not (Ok or AckData) || response.Payload.Length < 36)
            {
                throw new InvalidDataException("Thiết bị không cung cấp số bản ghi theo giao thức ZK Standalone.");
            }

            var count = BinaryPrimitives.ReadInt32LittleEndian(response.Payload.AsSpan(32));
            if (count < 0)
            {
                throw new InvalidDataException("Số bản ghi trên thiết bị không hợp lệ.");
            }

            return count;
        }

        public async Task<byte[]> DownloadAsync(CancellationToken token)
        {
            var command = new byte[11];
            command[0] = 1;
            command[1] = 13; // Attendance table
            var response = await ExchangeAsync(Request, command, token);
            if (response.Code == Data)
            {
                return response.Payload;
            }

            if (response.Code == Prepare)
            {
                var size = ReadSize(response.Payload, 0);
                var result = new byte[size];
                await ReceivePreparedAsync(result, token);
                return result;
            }

            Require(response, Ok, "chuẩn bị log");
            var total = ReadSize(response.Payload, 1);
            var buffered = new byte[total];
            for (var offset = 0; offset < total; offset += ChunkBytes)
            {
                var size = Math.Min(ChunkBytes, total - offset);
                var target = buffered.AsMemory(offset, size);
                var range = new byte[8];
                BinaryPrimitives.WriteInt32LittleEndian(range, offset);
                BinaryPrimitives.WriteInt32LittleEndian(range.AsSpan(4), size);
                response = await ExchangeAsync(Read, range, token);
                if (response.Code == Data && response.Payload.Length == size)
                {
                    response.Payload.CopyTo(target);
                }
                else
                {
                    Require(response, Prepare, "đọc một phần log");
                    if (ReadSize(response.Payload, 0) != size)
                    {
                        throw new InvalidDataException("Kích thước phần log thiết bị trả về không khớp.");
                    }

                    await ReceivePreparedAsync(target, token);
                }
            }

            Require(await ExchangeAsync(Free, [], token), Ok, "giải phóng bộ đệm đọc");
            return buffered;
        }

        private async Task ReceivePreparedAsync(Memory<byte> target, CancellationToken token)
        {
            while (!target.IsEmpty)
            {
                var packet = await ReceiveAsync(token, receivingPreparedData: true);
                Require(packet, Data, "nhận log");
                if (packet.Payload.Length == 0 || packet.Payload.Length > target.Length)
                {
                    throw new InvalidDataException("Dữ liệu log ZK không đúng kích thước.");
                }

                packet.Payload.CopyTo(target);
                target = target[packet.Payload.Length..];
            }

            Require(await ReceiveAsync(token), Ok, "xác nhận cuối lô");
        }

        public async Task CloseAsync()
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(1));
            try
            {
                await ExchangeAsync(Exit, [], deadline.Token);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or SocketException or OperationCanceledException)
            {
                // Disposing the TCP connection also ends the session when the device is offline.
            }
        }

        private async Task<Packet> ExchangeAsync(ushort code, byte[] payload, CancellationToken token)
        {
            var packet = new byte[16 + payload.Length];
            BinaryPrimitives.WriteUInt32LittleEndian(packet, FrameMagic);
            BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(4), 8 + payload.Length);
            BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(8), code);
            BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(12), _sessionId);
            BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(14), _sequence);
            payload.CopyTo(packet.AsSpan(16));
            BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(10), Checksum(packet.AsSpan(8)));
            await stream.WriteAsync(packet, token);
            var response = await ReceiveAsync(token);
            _sequence = (ushort)((_sequence + 1) % ushort.MaxValue);
            return response;
        }

        private async Task<Packet> ReceiveAsync(CancellationToken token, bool receivingPreparedData = false)
        {
            using var packetDeadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            packetDeadline.CancelAfter(TimeSpan.FromSeconds(20));
            token = packetDeadline.Token;
            var header = new byte[8];
            await stream.ReadExactlyAsync(header, token);
            var size = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(4));
            if (BinaryPrimitives.ReadUInt32LittleEndian(header) != FrameMagic || size is < 8 or > MaxDownloadBytes)
            {
                throw new InvalidDataException("Thiết bị không trả về gói ZK TCP hợp lệ.");
            }

            var body = new byte[size];
            await stream.ReadExactlyAsync(body, token);
            var code = BinaryPrimitives.ReadUInt16LittleEndian(body);
            var session = BinaryPrimitives.ReadUInt16LittleEndian(body.AsSpan(4));
            if (Checksum(body) != 0)
            {
                throw new InvalidDataException($"Phản hồi ZK có checksum không hợp lệ (mã gói {code}).");
            }

            // Some terminals use zero in the session field only for prepared data chunks.
            var isUnstampedChunk = receivingPreparedData && code == Data && session == 0;
            if (_sessionId != 0 && session != _sessionId && !isUnstampedChunk)
            {
                throw new InvalidDataException($"Phản hồi ZK có mã phiên không khớp (mã gói {code}).");
            }

            return new Packet(code, session, body[8..]);
        }

        private static ushort Checksum(ReadOnlySpan<byte> bytes)
        {
            uint sum = 0;
            for (var offset = 0; offset + 1 < bytes.Length; offset += 2)
            {
                sum += BinaryPrimitives.ReadUInt16LittleEndian(bytes[offset..]);
                sum = (sum & 0xFFFF) + (sum >> 16);
            }

            if (bytes.Length % 2 != 0)
            {
                sum += bytes[^1];
            }

            return (ushort)~((sum & 0xFFFF) + (sum >> 16));
        }

        private static byte[] BuildCommKey(uint password, ushort session)
        {
            uint reversed = 0;
            for (var bit = 0; bit < 32; bit++)
            {
                reversed = (reversed << 1) | ((password >> bit) & 1);
            }

            var key = unchecked(reversed + session);
            const byte marker = 50;
            return
            [
                (byte)((key >> 16) ^ 'S' ^ marker),
                (byte)((key >> 24) ^ 'O' ^ marker),
                marker,
                (byte)((key >> 8) ^ 'K' ^ marker)
            ];
        }

        private static int ReadSize(byte[] payload, int offset)
        {
            if (payload.Length >= offset + 4 &&
                BinaryPrimitives.ReadInt32LittleEndian(payload.AsSpan(offset)) is >= 0 and <= MaxDownloadBytes and var size)
            {
                return size;
            }

            throw new InvalidDataException("Thiết bị trả về kích thước log ngoài phạm vi cho phép.");
        }

        private static void Require(Packet packet, ushort code, string action)
        {
            if (packet.Code != code)
            {
                throw new InvalidDataException($"Máy chấm công từ chối {action} (mã {packet.Code}).");
            }
        }

        private sealed record Packet(ushort Code, ushort Session, byte[] Payload);
    }
}

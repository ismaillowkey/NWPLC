using System;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using NWPLC.PlcLib.Schneider;
using NWPLC.PlcLibServer.Modbus;

namespace NWPLC
{
    /// <summary>Virtual M221 with separate input, output and internal memory areas.</summary>
    public sealed class NWSchneiderM221ServerTcp : IDisposable
    {
        private const byte InputArea = 0x81;
        private const byte OutputArea = 0x82;
        private const int ChannelsPerModule = 256;
        private const int MaxObjects = 48;
        private readonly bool[] _inputs = new bool[256 * ChannelsPerModule];
        private readonly bool[] _outputs = new bool[256 * ChannelsPerModule];
        private readonly object _ioLock = new object();
        private readonly NWModbusTCPServer _server;
        private readonly ModbusSlaveDataStore _memory;
        private readonly object _sync = new object();

        public NWSchneiderM221ServerTcp(string ipAddress = "0.0.0.0", int port = 502)
        {
            _server = new NWModbusTCPServer(ipAddress, port);
            _server.ZeroBasedAddressing = true;
            _server.InnerServer.SchneiderIoRead = ReadIoRequest;
            _memory = _server.GetSlave(1)!;
            _server.PointChanged += MirrorPoint;
        }

        public string IpAddress => _server.IpAddress;
        public int Port => _server.Port;
        public bool IsRunning => _server.IsRunning;
        public bool IsConnected => _server.IsConnected;
        public DateTime? StartTime => _server.StartTime;

        public event Action<bool>? ServerStateChanged
        {
            add { _server.ServerStateChanged += value; }
            remove { _server.ServerStateChanged -= value; }
        }

        public event EventHandler<ModbusTcpClientInfo>? ClientConnected
        {
            add { _server.ClientConnected += value; }
            remove { _server.ClientConnected -= value; }
        }

        public event EventHandler<ModbusTcpClientInfo>? ClientDisconnected
        {
            add { _server.ClientDisconnected += value; }
            remove { _server.ClientDisconnected -= value; }
        }

        public event EventHandler<ModbusTcpServerRequest>? RequestReceived
        {
            add { _server.RequestReceived += value; }
            remove { _server.RequestReceived -= value; }
        }

        public PlcResult Start() => _server.Start();
        public Task<PlcResult> StartAsync() => _server.StartAsync();
        public void Stop() => _server.Stop();
        public Task StopAsync() => _server.StopAsync();
        public void Dispose() => _server.Dispose();

        // M221 serves the same %M and %MW values through FC01/02 and FC03/04.
        // Both local and TCP writes raise PointChanged. Read back the latest value
        // under the lock so a delayed notification cannot undo a newer write.
        private void MirrorPoint(byte unitId, ModbusPointType area, ushort address, ushort value)
        {
            lock (_sync)
            {
                if (area == ModbusPointType.Coil && _memory.TryReadCoils(address, 1, out var bits))
                {
                    _memory.TryWriteDiscreteInputs(address, bits);
                }
                else if (area == ModbusPointType.HoldingRegister &&
                         _memory.TryReadHoldingRegisters(address, 1, out var words))
                {
                    _memory.TryWriteInputRegisters(address, words);
                }
            }
        }

        private static string Resolve(string address, bool bitAccess)
        {
            var parsed = SchneiderAddress.Parse(address, SchneiderPlcModel.M221);
            if (parsed.StationOverride.HasValue && parsed.StationOverride.Value != 1)
            {
                throw new FormatException("The M221 server uses Unit ID 1.");
            }

            int index = parsed.AddressNumber;
            if (parsed.DeviceType == SchneiderDeviceType.MemoryDouble)
            {
                index = checked(index * 2);
            }
            if (index < 0 || index > ushort.MaxValue)
            {
                throw new FormatException("Address is outside the Modbus range.");
            }

            if (bitAccess)
            {
                if (parsed.DeviceType == SchneiderDeviceType.MemoryBit ||
                    parsed.DeviceType == SchneiderDeviceType.ModbusCoil)
                {
                    return "0x" + index;
                }
                if (parsed.DeviceType == SchneiderDeviceType.MemoryWordBit)
                {
                    return "4x" + index + "." + parsed.BitIndex;
                }
                throw new FormatException("Expected an M221 memory bit such as %M0 or %MW0.0.");
            }

            if (parsed.DeviceType == SchneiderDeviceType.MemoryWord ||
                parsed.DeviceType == SchneiderDeviceType.MemoryDouble ||
                parsed.DeviceType == SchneiderDeviceType.ModbusHoldingRegister)
            {
                return "4x" + index;
            }
            throw new FormatException("Expected an M221 memory register such as %MW0.");
        }

        // The physical I/O format uses module.channel or two decimal groups (DDDddd).
        private bool TryResolveIo(string address, int quantity, out bool[] area, out int start)
        {
            area = Array.Empty<bool>();
            start = 0;
            if (string.IsNullOrWhiteSpace(address))
            {
                return false;
            }
            var match = Regex.Match(address.Trim(),
                @"^(?:(?:s=(\d{1,3});|(\d{1,3})#)\s*)?%?([IQ])(\d+)(?:\.(\d+))?$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!match.Success)
            {
                return false;
            }

            string station = match.Groups[1].Value + match.Groups[2].Value;
            if (station.Length > 0 && int.Parse(station) != 1)
            {
                throw new FormatException("The M221 server uses Unit ID 1.");
            }
            int module = int.Parse(match.Groups[4].Value);
            int channel;
            if (match.Groups[5].Success)
            {
                channel = int.Parse(match.Groups[5].Value);
            }
            else
            {
                channel = module % 1000;
                module /= 1000;
            }
            if (module > 255 || channel > 255 || quantity > ChannelsPerModule - channel)
            {
                throw new FormatException("The I/O range must fit within one M221 module (channels 0 to 255).");
            }

            area = _outputs;
            if (match.Groups[3].Value.Equals("I", StringComparison.OrdinalIgnoreCase))
            {
                area = _inputs;
            }
            start = module * ChannelsPerModule + channel;
            return true;
        }

        // Schneider 5A/74 reads carry one five-byte descriptor per point.
        private byte ReadIoRequest(byte[] pdu, out ushort start, out ushort count, out byte[] reply)
        {
            start = 0;
            count = 0;
            reply = Array.Empty<byte>();
            if (pdu.Length < 3 || pdu[1] != 0 || pdu[2] != 0x74)
            {
                return 0x01;
            }
            if (pdu.Length < 4 || pdu[3] == 0 || pdu[3] > MaxObjects || pdu.Length != 4 + pdu[3] * 5)
            {
                return 0x03;
            }

            count = pdu[3];
            start = (ushort)((pdu[6] << 8) | pdu[7]);
            reply = new byte[4 + count * 2];
            reply[0] = 0x5A;
            reply[2] = 0xFE;
            reply[3] = (byte)count;
            lock (_ioLock)
            {
                for (int i = 0; i < count; i++)
                {
                    int pos = 4 + i * 5;
                    if (pdu[pos + 1] != 0 || pdu[pos + 4] != 1)
                    {
                        return 0x03;
                    }
                    bool[] area;
                    switch (pdu[pos])
                    {
                        case InputArea:
                            area = _inputs;
                            break;
                        case OutputArea:
                            area = _outputs;
                            break;
                        default:
                            return 0x02;
                    }
                    int index = pdu[pos + 2] * ChannelsPerModule + pdu[pos + 3];
                    if (area[index])
                    {
                        reply[5 + i * 2] = 1;
                    }
                }
            }
            return 0;
        }

        public PlcResult<bool> ReadBool(string address)
        {
            var result = ReadBool(address, 1);
            if (!result.IsSuccess)
            {
                return PlcResult.Fail<bool>(result.ErrorMessage, result.ErrorCode);
            }
            return PlcResult.Ok(result.Data![0]);
        }

        public PlcResult<bool[]> ReadBool(string address, ushort quantity)
        {
            try
            {
                if (quantity == 0)
                {
                    return PlcResult.Fail<bool[]>("Expected a positive bit count.", PlcErrorCode.InvalidQuantity);
                }
                if (TryResolveIo(address, quantity, out var area, out int start))
                {
                    var bits = new bool[quantity];
                    lock (_ioLock)
                    {
                        Array.Copy(area, start, bits, 0, quantity);
                    }
                    return PlcResult.Ok(bits);
                }
                return _server.InnerServer.ReadBool(Resolve(address, true), quantity);
            }
            catch (Exception ex) when (ex is FormatException || ex is ArgumentException || ex is OverflowException)
            {
                return PlcResult.Fail<bool[]>(ex.Message, PlcErrorCode.InvalidAddress);
            }
        }

        public PlcResult WriteBool(string address, bool value)
        {
            return WriteBool(address, new[] { value });
        }

        public PlcResult WriteBool(string address, bool[] values)
        {
            try
            {
                if (values == null || values.Length == 0)
                {
                    return PlcResult.Fail("Expected at least one bit.", PlcErrorCode.InvalidQuantity);
                }
                if (TryResolveIo(address, values.Length, out var area, out int start))
                {
                    lock (_ioLock)
                    {
                        Array.Copy(values, 0, area, start, values.Length);
                    }
                    return PlcResult.Ok();
                }
                return _server.InnerServer.WriteBool(Resolve(address, true), values);
            }
            catch (Exception ex) when (ex is FormatException || ex is ArgumentException || ex is OverflowException)
            {
                return PlcResult.Fail(ex.Message, PlcErrorCode.InvalidAddress);
            }
        }

        public PlcResult<ushort[]> ReadWords(string address, ushort quantity)
        {
            try
            {
                return _server.InnerServer.ReadWords(Resolve(address, false), quantity);
            }
            catch (Exception ex) when (ex is FormatException || ex is ArgumentException || ex is OverflowException)
            {
                return PlcResult.Fail<ushort[]>(ex.Message, PlcErrorCode.InvalidAddress);
            }
        }

        public PlcResult WriteWords(string address, ushort[] values)
        {
            try
            {
                return _server.InnerServer.WriteWords(Resolve(address, false), values);
            }
            catch (Exception ex) when (ex is FormatException || ex is ArgumentException || ex is OverflowException)
            {
                return PlcResult.Fail(ex.Message, PlcErrorCode.InvalidAddress);
            }
        }
    }
}

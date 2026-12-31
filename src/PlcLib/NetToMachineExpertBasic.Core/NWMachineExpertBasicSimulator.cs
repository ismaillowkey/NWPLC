using System;
using System.Threading.Tasks;
using NetToMachineExpertBasic.Core;
using MemoryArea = NetToMachineExpertBasic.Core.MachineExpertSimulatorEngine.MemoryArea;
using SimulatorAddress = NetToMachineExpertBasic.Core.PlcAddress;

namespace NWPLC
{
    /// <summary>Local Machine Expert Basic simulator session for the M221.</summary>
    public sealed class NWMachineExpertBasicSimulator : PlcClientBase
    {
        private readonly MachineExpertSimulatorEngine _engine = new MachineExpertSimulatorEngine();
        private readonly object _gate = new object();

        public NWMachineExpertBasicSimulator()
        {
            AutoReconnect = false;
            ByteOrder = EndianFormat.CDAB;
        }

        public override bool IsConnected => _engine.IsConnected;
        public int ProcessId => _engine.ProcessId;

        public override PlcResult Connect()
        {
            lock (_gate)
            {
                if (Environment.OSVersion.Platform != PlatformID.Win32NT)
                {
                    return PlcResult.Fail("Machine Expert Basic simulator requires Windows.", PlcErrorCode.NotSupported);
                }
                if (!_engine.Attach())
                {
                    return PlcResult.Fail(_engine.LastError, PlcErrorCode.ConnectionFailed);
                }
                return PlcResult.Ok();
            }
        }

        public override Task<PlcResult> ConnectAsync() => Task.Run(Connect);

        public override void Disconnect()
        {
            lock (_gate)
            {
                _engine.Detach();
            }
        }

        private PlcResult<T> Execute<T>(Func<PlcResult<T>> operation)
        {
            lock (_gate)
            {
                if (!IsConnected)
                {
                    if (!AutoReconnect)
                    {
                        return PlcResult.Fail<T>("Connect to the M221 simulator first.", PlcErrorCode.NotConnected);
                    }
                    var connected = Connect();
                    if (!connected.IsSuccess)
                    {
                        return PlcResult.Fail<T>(connected.ErrorMessage, connected.ErrorCode);
                    }
                    return operation();
                }

                var result = operation();
                if (result.IsSuccess || !AutoReconnect || IsConnected)
                {
                    return result;
                }

                var retry = Connect();
                if (!retry.IsSuccess)
                {
                    return PlcResult.Fail<T>(retry.ErrorMessage, retry.ErrorCode);
                }
                return operation();
            }
        }

        private PlcResult<bool> WriteResult(bool success)
        {
            if (!success)
            {
                return PlcResult.Fail<bool>(_engine.LastError, PlcErrorCode.CommunicationError);
            }
            return PlcResult.Ok(true);
        }

        public override PlcResult<bool[]> ReadBool(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<bool[]>("Expected at least one bit.", PlcErrorCode.InvalidQuantity);
            }
            if (!SimulatorAddress.TryParse(address, out var point) || !point.IsBit)
            {
                return PlcResult.Fail<bool[]>("Invalid M221 bit address: " + address, PlcErrorCode.InvalidAddress);
            }
            return Execute(() =>
            {
                if (point.Area == MemoryArea.M)
                {
                    var bits = _engine.ReadBits(point.Index, quantity);
                    if (bits == null)
                    {
                        return PlcResult.Fail<bool[]>(_engine.LastError, PlcErrorCode.CommunicationError);
                    }
                    return PlcResult.Ok(bits);
                }

                int start = point.Index;
                if (point.Area == MemoryArea.MW)
                {
                    start = point.Index * 16 + point.Bit;
                }
                var values = new bool[quantity];
                for (int i = 0; i < values.Length; i++)
                {
                    int offset = start + i;
                    bool? bit = _engine.ReadBit(point.Area, offset / 16, offset % 16);
                    if (!bit.HasValue)
                    {
                        return PlcResult.Fail<bool[]>(_engine.LastError, PlcErrorCode.CommunicationError);
                    }
                    values[i] = bit.Value;
                }
                return PlcResult.Ok(values);
            });
        }

        public override PlcResult WriteBool(string address, bool value, byte? slaveId = null)
        {
            if (!SimulatorAddress.TryParse(address, out var point) || !point.IsBit)
            {
                return PlcResult.Fail("Invalid M221 bit address: " + address, PlcErrorCode.InvalidAddress);
            }
            return Execute(() => WriteResult(_engine.WriteBit(address, value)));
        }

        public override PlcResult WriteBool(string address, bool[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Expected at least one bit.", PlcErrorCode.InvalidQuantity);
            }
            if (values.Length == 1)
            {
                return WriteBool(address, values[0], slaveId);
            }
            if (!SimulatorAddress.TryParse(address, out var point) || point.Area != MemoryArea.M)
            {
                return PlcResult.Fail("Multiple bit writes require an M address.", PlcErrorCode.InvalidAddress);
            }
            return Execute(() => WriteResult(_engine.WriteBits(point.Index, values)));
        }

        public override PlcResult<ushort[]> ReadWords(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<ushort[]>("Expected at least one word.", PlcErrorCode.InvalidQuantity);
            }
            if (!SimulatorAddress.TryParse(address, out var point) || point.IsBit)
            {
                return PlcResult.Fail<ushort[]>("Expected a memory word such as %MW0.", PlcErrorCode.InvalidAddress);
            }
            return Execute(() =>
            {
                var bytes = _engine.ReadBytes(MemoryArea.MW, point.Index, quantity * 2);
                if (bytes == null)
                {
                    return PlcResult.Fail<ushort[]>(_engine.LastError, PlcErrorCode.CommunicationError);
                }
                var words = new ushort[quantity];
                Buffer.BlockCopy(bytes, 0, words, 0, bytes.Length);
                return PlcResult.Ok(words);
            });
        }

        public override PlcResult WriteWords(string address, ushort[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0 || values.Length > 65536)
            {
                return PlcResult.Fail("Invalid word count.", PlcErrorCode.InvalidQuantity);
            }
            if (!SimulatorAddress.TryParse(address, out var point) || point.IsBit)
            {
                return PlcResult.Fail("Expected a memory word such as %MW0.", PlcErrorCode.InvalidAddress);
            }
            var bytes = new byte[values.Length * 2];
            Buffer.BlockCopy(values, 0, bytes, 0, bytes.Length);
            return Execute(() => WriteResult(_engine.WriteBytes(MemoryArea.MW, point.Index, bytes)));
        }

        public override Task<PlcResult<bool[]>> ReadBoolAsync(string address, ushort quantity, byte? slaveId = null)
        {
            return Task.Run(() => ReadBool(address, quantity, slaveId));
        }

        public override Task<PlcResult> WriteBoolAsync(string address, bool value, byte? slaveId = null)
        {
            return Task.Run(() => WriteBool(address, value, slaveId));
        }

        public override Task<PlcResult> WriteBoolAsync(string address, bool[] values, byte? slaveId = null)
        {
            return Task.Run(() => WriteBool(address, values, slaveId));
        }

        public override Task<PlcResult<ushort[]>> ReadWordsAsync(string address, ushort quantity, byte? slaveId = null)
        {
            return Task.Run(() => ReadWords(address, quantity, slaveId));
        }

        public override Task<PlcResult> WriteWordsAsync(string address, ushort[] values, byte? slaveId = null)
        {
            return Task.Run(() => WriteWords(address, values, slaveId));
        }
    }
}

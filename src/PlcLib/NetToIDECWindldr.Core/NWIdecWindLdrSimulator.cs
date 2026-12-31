using System;
using System.Threading.Tasks;
using NetToIDECWindldr.Core;
using MemoryArea = NetToIDECWindldr.Core.WindLdrSimulatorEngine.MemoryArea;

namespace NWPLC
{
    /// <summary>Local IDEC simulator client using the WindLDR Core engine.</summary>
    public sealed class NWIdecWindLdrSimulator : PlcClientBase
    {
        private readonly WindLdrSimulatorEngine _engine = new WindLdrSimulatorEngine();
        private readonly object _gate = new object();

        public NWIdecWindLdrSimulator()
        {
            AutoReconnect = false;
            ByteOrder = EndianFormat.CDAB;
        }

        public override bool IsConnected => _engine.IsConnected;
        public int ProcessId => _engine.ProcessId;
        public string DetectedCpuType => _engine.DetectedCpuType;

        public override PlcResult Connect()
        {
            lock (_gate)
            {
                if (Environment.OSVersion.Platform != PlatformID.Win32NT)
                {
                    return PlcResult.Fail("WindLDR simulation requires Windows.", PlcErrorCode.NotSupported);
                }

                if (_engine.Attach())
                {
                    return PlcResult.Ok();
                }
                string message = _engine.DetectedCpuType;
                if (_engine.ProcessId == 0)
                {
                    message = "Start the WindLDR simulator before connecting.";
                }
                _engine.Detach();
                return PlcResult.Fail(message, PlcErrorCode.ConnectionFailed);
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
                if (IsConnected)
                {
                    var result = operation();
                    if (result.IsSuccess || !AutoReconnect)
                    {
                        return result;
                    }
                }
                else if (!AutoReconnect)
                {
                    return PlcResult.Fail<T>("Connect to WindLDR first.", PlcErrorCode.NotConnected);
                }

                // Attach also checks whether an existing simulator session is still live.
                var connection = Connect();
                if (!connection.IsSuccess)
                {
                    return PlcResult.Fail<T>(connection.ErrorMessage, connection.ErrorCode);
                }
                return operation();
            }
        }

        private static bool TryWordRange(string address, int count, out MemoryArea area, out int index)
        {
            if (!WindLdrSimulatorEngine.TryParseAddress(address, out area, out index, out int bit) ||
                WindLdrSimulatorEngine.IsBitArea(area) || bit >= 0)
            {
                return false;
            }
            // The Core uses signed 32-bit byte offsets for 16-bit register transfers.
            return count <= int.MaxValue / 2 - index;
        }

        private static bool TryBitRange(string address, int count, out MemoryArea area, out int index, out int bit)
        {
            if (!WindLdrSimulatorEngine.TryParseAddress(address, out area, out index, out bit))
            {
                return false;
            }
            if (WindLdrSimulatorEngine.IsBitArea(area))
            {
                return bit == -1 && count - 1 <= int.MaxValue - index;
            }
            if (bit < 0)
            {
                return false;
            }
            int words = (bit + count + 15) / 16;
            return words <= int.MaxValue / 2 - index;
        }

        public override PlcResult<bool[]> ReadBool(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<bool[]>("Expected at least one bit.", PlcErrorCode.InvalidQuantity);
            }
            if (!TryBitRange(address, quantity, out var area, out int index, out int bit))
            {
                return PlcResult.Fail<bool[]>("Invalid WindLDR bit address: " + address, PlcErrorCode.InvalidAddress);
            }
            return Execute(() =>
            {
                if (bit < 0)
                {
                    var bits = _engine.ReadBits(area, index, quantity);
                    if (bits == null)
                    {
                        return PlcResult.Fail<bool[]>("Cannot read bits at " + address, PlcErrorCode.CommunicationError);
                    }
                    return PlcResult.Ok(bits);
                }

                // D100.15 followed by D101.0 spans two registers.
                int wordCount = (bit + quantity + 15) / 16;
                var words = _engine.ReadWords(area, index, wordCount);
                if (words == null)
                {
                    return PlcResult.Fail<bool[]>("Cannot read register bits at " + address, PlcErrorCode.CommunicationError);
                }
                var result = new bool[quantity];
                for (int i = 0; i < quantity; i++)
                {
                    int offset = bit + i;
                    result[i] = (words[offset / 16] & (1 << (offset % 16))) != 0;
                }
                return PlcResult.Ok(result);
            });
        }

        public override PlcResult WriteBool(string address, bool value, byte? slaveId = null)
        {
            if (!TryBitRange(address, 1, out var area, out int index, out int bit))
            {
                return PlcResult.Fail("Invalid WindLDR bit address: " + address, PlcErrorCode.InvalidAddress);
            }
            return Execute(() =>
            {
                if (!_engine.WriteBit(area, index, value, bit))
                {
                    return PlcResult.Fail<bool>("Cannot write bit at " + address, PlcErrorCode.CommunicationError);
                }
                return PlcResult.Ok(true);
            });
        }

        public override PlcResult<ushort[]> ReadWords(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<ushort[]>("Expected at least one word.", PlcErrorCode.InvalidQuantity);
            }
            if (!TryWordRange(address, quantity, out var area, out int index))
            {
                return PlcResult.Fail<ushort[]>("Invalid WindLDR word address: " + address, PlcErrorCode.InvalidAddress);
            }
            return Execute(() =>
            {
                var words = _engine.ReadWords(area, index, quantity);
                if (words == null)
                {
                    return PlcResult.Fail<ushort[]>("Cannot read words at " + address, PlcErrorCode.CommunicationError);
                }
                return PlcResult.Ok(words);
            });
        }

        public override PlcResult WriteWords(string address, ushort[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Expected at least one word.", PlcErrorCode.InvalidQuantity);
            }
            if (!TryWordRange(address, values.Length, out var area, out int index))
            {
                return PlcResult.Fail("Invalid WindLDR word address: " + address, PlcErrorCode.InvalidAddress);
            }
            return Execute(() =>
            {
                if (!_engine.WriteWords(area, index, values))
                {
                    return PlcResult.Fail<bool>("Cannot write words at " + address, PlcErrorCode.CommunicationError);
                }
                return PlcResult.Ok(true);
            });
        }

        public override Task<PlcResult<bool[]>> ReadBoolAsync(string address, ushort quantity, byte? slaveId = null)
        {
            return Task.Run(() => ReadBool(address, quantity, slaveId));
        }

        public override Task<PlcResult> WriteBoolAsync(string address, bool value, byte? slaveId = null)
        {
            return Task.Run(() => WriteBool(address, value, slaveId));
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

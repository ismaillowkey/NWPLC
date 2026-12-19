using System;
using System.Threading.Tasks;
using NWPLC;

namespace NetToHaiwellHappy.Core
{
    public partial class HaiwellSimulatorEngine
    {
        public HaiwellSimulatorEngine()
        {
            ByteOrder = EndianFormat.ABCD;
            AutoReconnect = false;
            SlaveId = 0;
        }

        public override PlcResult Connect()
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT)
            {
                return PlcResult.Fail("HaiwellHappy simulator memory access requires Windows.", PlcErrorCode.NotSupported);
            }

            if (Attach())
            {
                return PlcResult.Ok();
            }

            return PlcResult.Fail("Could not attach to HaiwellHappy.exe.", PlcErrorCode.ConnectionFailed);
        }

        public override Task<PlcResult> ConnectAsync()
        {
            return Task.Run(() => Connect());
        }

        public override void Disconnect()
        {
            Detach();
        }

        public override PlcResult<bool[]> ReadBool(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<bool[]>("Quantity must be greater than zero.", PlcErrorCode.InvalidQuantity);
            }

            MemoryArea area;
            int index;
            int bitInWord;
            if (!TryParseAddress(address, out area, out index, out bitInWord))
            {
                return PlcResult.Fail<bool[]>("Invalid address: " + address, PlcErrorCode.InvalidAddress);
            }

            long wordsNeeded = quantity;
            if (bitInWord >= 0 && !IsBitArea(area))
            {
                wordsNeeded = (bitInWord + quantity + 15) / 16;
            }
            return RunRead(() =>
            {
                if (!IsValidSpan(area, index, wordsNeeded))
                {
                    return PlcResult.Fail<bool[]>("Address range is invalid: " + address, PlcErrorCode.InvalidAddress);
                }

                bool[] values = new bool[quantity];
                for (int i = 0; i < values.Length; i++)
                {
                    int currentIndex = index + i;
                    int currentBit = bitInWord;
                    if (bitInWord >= 0 && !IsBitArea(area))
                    {
                        currentIndex = index + (bitInWord + i) / 16;
                        currentBit = (bitInWord + i) % 16;
                    }

                    bool? value = ReadBit(area, currentIndex, currentBit);
                    if (!value.HasValue)
                    {
                        return PlcResult.Fail<bool[]>("Failed to read bit at " + address + ".", PlcErrorCode.CommunicationError);
                    }
                    values[i] = value.Value;
                }
                return PlcResult.Ok(values);
            });
        }

        public override Task<PlcResult<bool[]>> ReadBoolAsync(string address, ushort quantity, byte? slaveId = null)
        {
            return Task.Run(() => ReadBool(address, quantity, slaveId));
        }

        public override PlcResult WriteBool(string address, bool value, byte? slaveId = null)
        {
            return WriteBool(address, new[] { value }, slaveId);
        }

        public override Task<PlcResult> WriteBoolAsync(string address, bool value, byte? slaveId = null)
        {
            return Task.Run(() => WriteBool(address, value, slaveId));
        }

        public override PlcResult WriteBool(string address, bool[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values cannot be null or empty.", PlcErrorCode.InvalidValue);
            }

            MemoryArea area;
            int index;
            int bitInWord;
            if (!TryParseAddress(address, out area, out index, out bitInWord))
            {
                return PlcResult.Fail("Invalid address: " + address, PlcErrorCode.InvalidAddress);
            }

            long wordsNeeded = values.Length;
            if (bitInWord >= 0 && !IsBitArea(area))
            {
                wordsNeeded = ((long)bitInWord + values.Length + 15) / 16;
            }
            return RunWrite(() =>
            {
                if (!IsValidSpan(area, index, wordsNeeded))
                {
                    return PlcResult.Fail("Address range is invalid: " + address, PlcErrorCode.InvalidAddress);
                }

                for (int i = 0; i < values.Length; i++)
                {
                    int currentIndex = index + i;
                    int currentBit = bitInWord;
                    if (bitInWord >= 0 && !IsBitArea(area))
                    {
                        currentIndex = index + (bitInWord + i) / 16;
                        currentBit = (bitInWord + i) % 16;
                    }

                    if (!WriteBit(area, currentIndex, values[i], currentBit))
                    {
                        return PlcResult.Fail("Failed to write bit at " + address + ".", PlcErrorCode.CommunicationError);
                    }
                }
                return PlcResult.Ok();
            });
        }

        public override Task<PlcResult> WriteBoolAsync(string address, bool[] values, byte? slaveId = null)
        {
            return Task.Run(() => WriteBool(address, values, slaveId));
        }

        public override PlcResult<ushort[]> ReadWords(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<ushort[]>("Quantity must be greater than zero.", PlcErrorCode.InvalidQuantity);
            }

            MemoryArea area;
            int index;
            int bitInWord;
            if (!TryParseAddress(address, out area, out index, out bitInWord) || bitInWord >= 0)
            {
                return PlcResult.Fail<ushort[]>("Invalid word address: " + address, PlcErrorCode.InvalidAddress);
            }
            return RunRead(() =>
            {
                if (!IsValidSpan(area, index, quantity))
                {
                    return PlcResult.Fail<ushort[]>("Address range is invalid: " + address, PlcErrorCode.InvalidAddress);
                }

                int rawAddress = ResolveHaiwellAddress(area, index);
                ushort[]? values = ReadRawWords(rawAddress, quantity);
                if (values == null)
                {
                    return PlcResult.Fail<ushort[]>("Failed to read words at " + address + ".", PlcErrorCode.CommunicationError);
                }
                return PlcResult.Ok(values);
            });
        }

        public override Task<PlcResult<ushort[]>> ReadWordsAsync(string address, ushort quantity, byte? slaveId = null)
        {
            return Task.Run(() => ReadWords(address, quantity, slaveId));
        }

        public override PlcResult WriteWords(string address, ushort[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values cannot be null or empty.", PlcErrorCode.InvalidValue);
            }

            MemoryArea area;
            int index;
            int bitInWord;
            if (!TryParseAddress(address, out area, out index, out bitInWord) || bitInWord >= 0)
            {
                return PlcResult.Fail("Invalid word address: " + address, PlcErrorCode.InvalidAddress);
            }
            return RunWrite(() =>
            {
                if (!IsValidSpan(area, index, values.Length))
                {
                    return PlcResult.Fail("Address range is invalid: " + address, PlcErrorCode.InvalidAddress);
                }

                int rawAddress = ResolveHaiwellAddress(area, index);
                if (!WriteRawWords(rawAddress, values))
                {
                    return PlcResult.Fail("Failed to write words at " + address + ".", PlcErrorCode.CommunicationError);
                }
                return PlcResult.Ok();
            });
        }

        public override Task<PlcResult> WriteWordsAsync(string address, ushort[] values, byte? slaveId = null)
        {
            return Task.Run(() => WriteWords(address, values, slaveId));
        }

        private bool IsValidSpan(MemoryArea area, int index, long count)
        {
            if (count <= 0)
            {
                return false;
            }

            int start = ResolveHaiwellAddress(area, index);
            if (start < 0)
            {
                return false;
            }

            long last = (long)start + count - 1;
            if (last > 65535)
            {
                return false;
            }
            if (IsConnected && (last > _maxAddressLimit || (last + 1) * 2 > _memBufferLength))
            {
                return false;
            }
            return true;
        }

        private PlcResult<T> RunRead<T>(Func<PlcResult<T>> operation)
        {
            lock (_ioLock)
            {
                if (!PrepareRequest(out bool reconnected, out PlcResult failure))
                {
                    return PlcResult.Fail<T>(failure.ErrorMessage ?? "Not connected.", failure.ErrorCode);
                }

                PlcResult<T> result = operation();
                if (!result.IsSuccess && AutoReconnect && !reconnected && IsTransportFailure(result.ErrorCode))
                {
                    if (Attach())
                    {
                        result = operation();
                    }
                }
                return result;
            }
        }

        private PlcResult RunWrite(Func<PlcResult> operation)
        {
            lock (_ioLock)
            {
                if (!PrepareRequest(out bool reconnected, out PlcResult failure))
                {
                    return failure;
                }

                PlcResult result = operation();
                if (!result.IsSuccess && AutoReconnect && !reconnected && IsTransportFailure(result.ErrorCode))
                {
                    if (Attach())
                    {
                        result = operation();
                    }
                }
                return result;
            }
        }

        private bool PrepareRequest(out bool reconnected, out PlcResult failure)
        {
            reconnected = false;
            failure = PlcResult.Ok();
            if (Environment.OSVersion.Platform != PlatformID.Win32NT)
            {
                failure = PlcResult.Fail("HaiwellHappy simulator memory access requires Windows.", PlcErrorCode.NotSupported);
                return false;
            }
            if (IsConnected)
            {
                return true;
            }

            if (AutoReconnect && Attach())
            {
                reconnected = true;
                return true;
            }

            failure = PlcResult.Fail("Not connected to HaiwellHappy.exe. Call Connect() first.", PlcErrorCode.NotConnected);
            return false;
        }

        private static bool IsTransportFailure(int code)
        {
            return code == PlcErrorCode.ConnectionFailed || code == PlcErrorCode.ConnectionTimeout
                || code == PlcErrorCode.NotConnected || code == PlcErrorCode.SendFailed
                || code == PlcErrorCode.ReceiveTimeout || code == PlcErrorCode.ConnectionLost
                || code == PlcErrorCode.CommunicationError;
        }
    }
}

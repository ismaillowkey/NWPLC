using System;
using System.Text.RegularExpressions;

namespace NWPLC.PlcLib.Schneider
{
    /// <summary>Bit reads for the two Schneider I/O address formats used by the M221 driver.</summary>
    internal sealed class M221IoAddress
    {
        private const int MaxObjects = 48;
        private readonly byte _area;
        private readonly int _module;
        private readonly int _channel;

        private M221IoAddress(byte area, int module, int channel)
        {
            _area = area;
            _module = module;
            _channel = channel;
        }

        public int MaxBatch
        {
            get
            {
                if (_area == 1 || _area == 2)
                {
                    return 2000;
                }
                return MaxObjects;
            }
        }

        public static PlcResult<M221IoAddress> Parse(string address, ushort quantity, ref byte unit, bool explicitUnit)
        {
            var match = Regex.Match(address.Trim(),
                @"^(?:(?:s=(\d{1,3});|(\d{1,3})#)\s*)?%?([IQ])(X?)(\d+)(?:\.(\d+))?$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!match.Success || !int.TryParse(match.Groups[5].Value, out int number))
            {
                return Invalid("Invalid M221 I/O address.");
            }

            string station = match.Groups[1].Value + match.Groups[2].Value;
            if (station.Length > 0)
            {
                if (!byte.TryParse(station, out byte stationId))
                {
                    return Invalid("Invalid station number.");
                }
                if (!explicitUnit)
                {
                    unit = stationId;
                }
            }

            bool input = match.Groups[3].Value.Equals("I", StringComparison.OrdinalIgnoreCase);
            bool packed = match.Groups[4].Length != 0;
            int module = number;
            int bit = 0;
            if (match.Groups[6].Success)
            {
                if (!int.TryParse(match.Groups[6].Value, out bit))
                {
                    return Invalid("Invalid I/O bit.");
                }
            }
            else if (packed)
            {
                module = number / 10;
                bit = number % 10;
            }
            else
            {
                module = number / 1000;
                bit = number % 1000;
            }

            if (packed)
            {
                if (module > 8191 || bit > 7 || module * 8 + bit + quantity > 65536)
                {
                    return Invalid("Expected an IX or QX byte and a bit from 0 to 7.");
                }
                byte function = 1;
                if (input)
                {
                    function = 2;
                }
                return PlcResult.Ok(new M221IoAddress(function, module, bit));
            }

            if (module > 255 || bit > 255 || bit + quantity > 256)
            {
                return Invalid("The module and channel must each be in the range 0 to 255.");
            }
            byte area = 0x82;
            if (input)
            {
                area = 0x81;
            }
            return PlcResult.Ok(new M221IoAddress(area, module, bit));
        }

        private static PlcResult<M221IoAddress> Invalid(string message)
        {
            return PlcResult.Fail<M221IoAddress>(message, PlcErrorCode.InvalidAddress);
        }

        public byte[] BuildRead(byte unit, int offset, int count)
        {
            ushort transaction = SchneiderModbusProtocol.NextTransactionId();
            if (_area == 1 || _area == 2)
            {
                ushort start = (ushort)(_module * 8 + _channel + offset);
                return SchneiderModbusProtocol.BuildModbusReadFrame(transaction, unit, _area, start, (ushort)count);
            }

            // Each physical point has a separate object descriptor in the Schneider read.
            var frame = new byte[11 + 5 * count];
            frame[0] = (byte)(transaction >> 8);
            frame[1] = (byte)transaction;
            frame[5] = (byte)(frame.Length - 6);
            frame[6] = unit;
            frame[7] = 0x5A;
            frame[9] = 0x74;
            frame[10] = (byte)count;
            for (int i = 0; i < count; i++)
            {
                int position = 11 + 5 * i;
                frame[position] = _area;
                frame[position + 2] = (byte)_module;
                frame[position + 3] = (byte)(_channel + offset + i);
                frame[position + 4] = 1;
            }
            return frame;
        }

        public bool Decode(byte[] request, byte[] reply, bool[] result, int offset, int count)
        {
            if (reply == null || reply.Length < 9 || reply[0] != request[0] || reply[1] != request[1] ||
                reply[2] != 0 || reply[3] != 0 || (reply[4] << 8 | reply[5]) != reply.Length - 6 ||
                reply[6] != request[6] || reply[7] != request[7])
            {
                return false;
            }

            if (_area == 1 || _area == 2)
            {
                int bytes = (count + 7) / 8;
                if (reply[8] != bytes || reply.Length != 9 + bytes)
                {
                    return false;
                }
                for (int i = 0; i < count; i++)
                {
                    result[offset + i] = (reply[9 + i / 8] & (1 << (i % 8))) != 0;
                }
                return true;
            }

            if (reply.Length != 11 + count * 2 || reply[8] != 0 || reply[9] != 0xFE || reply[10] != count)
            {
                return false;
            }
            for (int i = 0; i < count; i++)
            {
                result[offset + i] = reply[12 + i * 2] != 0;
            }
            return true;
        }
    }
}

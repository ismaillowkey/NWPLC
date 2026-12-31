using System;

namespace NWPLC.PlcLib.Schneider
{
    /// <summary>
    /// Builder and parser for Modbus TCP frames and Schneider Modicon M221/M241/M251 address mapping.
    /// Follows official Schneider Modicon specifications and Weintek EBPro SCHNEIDER_MODBUS_TCPIP driver.
    /// </summary>
    public static class SchneiderModbusProtocol
    {
        private static int _transactionCounter = 0;

        /// <summary>
        /// Generates a new thread-safe Modbus TCP transaction ID.
        /// </summary>
        public static ushort NextTransactionId()
        {
            int next = System.Threading.Interlocked.Increment(ref _transactionCounter);
            return (ushort)(next & 0x7FFF);
        }

        /// <summary>
        /// Maps a Schneider Modicon memory address to its corresponding Modbus Function Code and register offset.
        /// </summary>
        public static void MapAddressToModbus(SchneiderAddress addr, out byte functionCode, out ushort modbusStartAddr)
        {
            switch (addr.DeviceType)
            {
                case SchneiderDeviceType.MemoryWord:
                    functionCode = 0x03;
                    modbusStartAddr = (ushort)addr.AddressNumber;
                    break;

                case SchneiderDeviceType.MemoryDouble:
                    functionCode = 0x03;
                    modbusStartAddr = (ushort)(addr.AddressNumber * 2);
                    break;

                case SchneiderDeviceType.MemoryBit:
                    functionCode = 0x01;
                    modbusStartAddr = (ushort)addr.AddressNumber;
                    break;

                case SchneiderDeviceType.DiscreteInput:
                    functionCode = 0x02;
                    modbusStartAddr = (ushort)addr.AddressNumber;
                    break;

                case SchneiderDeviceType.DiscreteOutput:
                    functionCode = 0x01;
                    modbusStartAddr = (ushort)addr.AddressNumber;
                    break;

                case SchneiderDeviceType.SystemBit:
                    functionCode = 0x01;
                    modbusStartAddr = (ushort)addr.AddressNumber;
                    break;

                case SchneiderDeviceType.GrafcetStep:
                    functionCode = 0x01;
                    modbusStartAddr = (ushort)addr.AddressNumber;
                    break;

                case SchneiderDeviceType.SystemWord:
                    functionCode = 0x03;
                    modbusStartAddr = (ushort)addr.AddressNumber;
                    break;

                case SchneiderDeviceType.ConstantWord:
                    functionCode = 0x03;
                    modbusStartAddr = (ushort)addr.AddressNumber;
                    break;

                case SchneiderDeviceType.InputWord:
                    functionCode = 0x04;
                    modbusStartAddr = (ushort)addr.AddressNumber;
                    break;

                case SchneiderDeviceType.OutputWord:
                    functionCode = 0x03;
                    modbusStartAddr = (ushort)addr.AddressNumber;
                    break;

                case SchneiderDeviceType.TimerCurrent:
                    functionCode = 0x03;
                    modbusStartAddr = (ushort)addr.AddressNumber;
                    break;

                case SchneiderDeviceType.TimerPreset:
                    functionCode = 0x03;
                    modbusStartAddr = (ushort)addr.AddressNumber;
                    break;

                case SchneiderDeviceType.TimerOutput:
                    functionCode = 0x01;
                    modbusStartAddr = (ushort)addr.AddressNumber;
                    break;

                case SchneiderDeviceType.ModbusCoil:
                    functionCode = 0x01;
                    modbusStartAddr = (ushort)addr.AddressNumber;
                    break;

                case SchneiderDeviceType.ModbusDiscreteInput:
                    functionCode = 0x02;
                    modbusStartAddr = (ushort)addr.AddressNumber;
                    break;

                case SchneiderDeviceType.ModbusInputRegister:
                    functionCode = 0x04;
                    modbusStartAddr = (ushort)addr.AddressNumber;
                    break;

                case SchneiderDeviceType.ModbusHoldingRegister:
                default:
                    functionCode = 0x03;
                    modbusStartAddr = (ushort)addr.AddressNumber;
                    break;
            }
        }

        /// <summary>
        /// Builds a Modbus TCP Read frame (FC 01, FC 02, FC 03, or FC 04).
        /// </summary>
        public static byte[] BuildModbusReadFrame(ushort transactionId, byte unitId, byte functionCode, ushort startAddress, ushort count)
        {
            byte[] frame = new byte[12];
            frame[0] = (byte)(transactionId >> 8);
            frame[1] = (byte)(transactionId & 0xFF);
            frame[2] = 0x00;
            frame[3] = 0x00;
            frame[4] = 0x00;
            frame[5] = 0x06;
            frame[6] = unitId;

            frame[7] = functionCode;
            frame[8] = (byte)(startAddress >> 8);
            frame[9] = (byte)(startAddress & 0xFF);
            frame[10] = (byte)(count >> 8);
            frame[11] = (byte)(count & 0xFF);

            return frame;
        }

        /// <summary>
        /// Maximum number of 16-bit registers allowed in a single Modbus FC 16 (Write Multiple Registers) request.
        /// </summary>
        public const int MaxWriteRegistersPerRequest = 123;

        /// <summary>
        /// Builds a Modbus TCP Write Registers frame: FC 06 (Single) or FC 16 (Multiple).
        /// </summary>
        public static byte[] BuildModbusWriteRegistersFrame(ushort transactionId, byte unitId, ushort startAddress, ushort[] values)
        {
            if (values == null || values.Length == 0)
            {
                throw new ArgumentException("Values array to write cannot be empty.", nameof(values));
            }
            if (values.Length > MaxWriteRegistersPerRequest)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(values),
                    values.Length,
                    "Modbus FC 16 supports at most " + MaxWriteRegistersPerRequest + " registers per request.");
            }

            if (values.Length == 1)
            {
                byte[] frame = new byte[12];
                frame[0] = (byte)(transactionId >> 8);
                frame[1] = (byte)(transactionId & 0xFF);
                frame[2] = 0x00;
                frame[3] = 0x00;
                frame[4] = 0x00;
                frame[5] = 0x06;
                frame[6] = unitId;

                frame[7] = 0x06;
                frame[8] = (byte)(startAddress >> 8);
                frame[9] = (byte)(startAddress & 0xFF);
                frame[10] = (byte)(values[0] >> 8);
                frame[11] = (byte)(values[0] & 0xFF);
                return frame;
            }
            else
            {
                ushort count = (ushort)values.Length;
                byte byteCount = (byte)(count * 2);
                ushort pduLength = (ushort)(7 + byteCount);

                byte[] frame = new byte[6 + pduLength];
                frame[0] = (byte)(transactionId >> 8);
                frame[1] = (byte)(transactionId & 0xFF);
                frame[2] = 0x00;
                frame[3] = 0x00;
                frame[4] = (byte)(pduLength >> 8);
                frame[5] = (byte)(pduLength & 0xFF);
                frame[6] = unitId;

                frame[7] = 0x10;
                frame[8] = (byte)(startAddress >> 8);
                frame[9] = (byte)(startAddress & 0xFF);
                frame[10] = (byte)(count >> 8);
                frame[11] = (byte)(count & 0xFF);
                frame[12] = byteCount;

                for (int i = 0; i < count; i++)
                {
                    int offset = 13 + (i * 2);
                    frame[offset] = (byte)(values[i] >> 8);
                    frame[offset + 1] = (byte)(values[i] & 0xFF);
                }
                return frame;
            }
        }

        /// <summary>
        /// Builds a Modbus TCP Write Single Coil frame (FC 05).
        /// </summary>
        public static byte[] BuildModbusWriteSingleCoilFrame(ushort transactionId, byte unitId, ushort coilAddress, bool value)
        {
            byte[] frame = new byte[12];
            frame[0] = (byte)(transactionId >> 8);
            frame[1] = (byte)(transactionId & 0xFF);
            frame[2] = 0x00;
            frame[3] = 0x00;
            frame[4] = 0x00;
            frame[5] = 0x06;
            frame[6] = unitId;

            frame[7] = 0x05;
            frame[8] = (byte)(coilAddress >> 8);
            frame[9] = (byte)(coilAddress & 0xFF);
            if (value)
            {
                frame[10] = 0xFF;
                frame[11] = 0x00;
            }
            else
            {
                frame[10] = 0x00;
                frame[11] = 0x00;
            }
            return frame;
        }

        /// <summary>
        /// Builds a Modbus TCP Write Multiple Coils frame (FC 15).
        /// </summary>
        public static byte[] BuildModbusWriteMultipleCoilsFrame(ushort transactionId, byte unitId, ushort coilAddress, bool[] values)
        {
            if (values == null || values.Length == 0)
            {
                throw new ArgumentException("Boolean values array cannot be empty.", nameof(values));
            }

            ushort count = (ushort)values.Length;
            byte byteCount = (byte)((count + 7) / 8);
            ushort pduLength = (ushort)(7 + byteCount);

            byte[] frame = new byte[6 + pduLength];
            frame[0] = (byte)(transactionId >> 8);
            frame[1] = (byte)(transactionId & 0xFF);
            frame[2] = 0x00;
            frame[3] = 0x00;
            frame[4] = (byte)(pduLength >> 8);
            frame[5] = (byte)(pduLength & 0xFF);
            frame[6] = unitId;

            frame[7] = 0x0F;
            frame[8] = (byte)(coilAddress >> 8);
            frame[9] = (byte)(coilAddress & 0xFF);
            frame[10] = (byte)(count >> 8);
            frame[11] = (byte)(count & 0xFF);
            frame[12] = byteCount;

            for (int i = 0; i < count; i++)
            {
                if (values[i])
                {
                    int byteIdx = 13 + (i / 8);
                    int bitIdx = i % 8;
                    frame[byteIdx] = (byte)(frame[byteIdx] | (1 << bitIdx));
                }
            }

            return frame;
        }
    }
}

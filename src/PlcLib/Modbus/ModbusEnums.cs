using System;

namespace NWPLC.PlcLib.Modbus
{
    /// <summary>
    /// Jenis memori / register perangkat Modbus sesuai spesifikasi industri Modbus TCP/RTU.
    /// </summary>
    public enum ModbusDeviceType
    {
        /// <summary>
        /// 0x (Coil) - 1-bit read/write relay (FC 01 / FC 05 / FC 15).
        /// </summary>
        Coil = 0,

        /// <summary>
        /// 1x (Discrete Input) - 1-bit read-only physical input (FC 02).
        /// </summary>
        DiscreteInput = 1,

        /// <summary>
        /// 3x (Input Register) - 16-bit read-only input register (FC 04).
        /// </summary>
        InputRegister = 2,

        /// <summary>
        /// 4x (Holding Register) - 16-bit read/write register (FC 03 / FC 06 / FC 16).
        /// </summary>
        HoldingRegister = 3,

        /// <summary>
        /// 6x (Extended Holding Register) - 16-bit read/write extended register (FC 03 / FC 16).
        /// </summary>
        ExtendedRegister = 4,

        /// <summary>
        /// 3x_Bit - Bit individual di dalam Input Register (FC 04).
        /// </summary>
        InputRegisterBit = 5,

        /// <summary>
        /// 4x_Bit - Bit individual di dalam Holding Register (FC 03 dan FC 06/16 Read-Modify-Write).
        /// </summary>
        HoldingRegisterBit = 6,

        /// <summary>
        /// 6x_Bit - Bit individual di dalam Extended Register.
        /// </summary>
        ExtendedRegisterBit = 7
    }

    /// <summary>
    /// Kode fungsi (Function Code) standar protokol Modbus.
    /// </summary>
    public enum ModbusFunctionCode : byte
    {
        /// <summary>
        /// Function Code 01: Read Coils (0x).
        /// </summary>
        ReadCoils = 0x01,

        /// <summary>
        /// Function Code 02: Read Discrete Inputs (1x).
        /// </summary>
        ReadDiscreteInputs = 0x02,

        /// <summary>
        /// Function Code 03: Read Holding Registers (4x).
        /// </summary>
        ReadHoldingRegisters = 0x03,

        /// <summary>
        /// Function Code 04: Read Input Registers (3x).
        /// </summary>
        ReadInputRegisters = 0x04,

        /// <summary>
        /// Function Code 05: Write Single Coil (0x).
        /// </summary>
        WriteSingleCoil = 0x05,

        /// <summary>
        /// Function Code 06: Write Single Register (4x).
        /// </summary>
        WriteSingleRegister = 0x06,

        /// <summary>
        /// Function Code 15 (0x0F): Write Multiple Coils (0x).
        /// </summary>
        WriteMultipleCoils = 0x0F,

        /// <summary>
        /// Function Code 16 (0x10): Write Multiple Registers (4x).
        /// </summary>
        WriteMultipleRegisters = 0x10,

        /// <summary>
        /// Function Code 43 / 14 (0x2B / 0x0E): Read Device Identification.
        /// </summary>
        ReadDeviceIdentification = 0x2B
    }
}

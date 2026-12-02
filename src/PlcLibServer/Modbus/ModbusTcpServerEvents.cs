using System;

namespace NWPLC.PlcLibServer.Modbus
{
    /// <summary>
    /// Standard Modbus register/coil point area.
    /// </summary>
    public enum ModbusPointType
    {
        /// <summary>Holding Registers (4x, FC03 / FC06 / FC16).</summary>
        HoldingRegister,
        /// <summary>Input Registers (3x, FC04).</summary>
        InputRegister,
        /// <summary>Coils (0x, FC01 / FC05 / FC15).</summary>
        Coil,
        /// <summary>Discrete Inputs (1x, FC02).</summary>
        DiscreteInput
    }

    /// <summary>
    /// Describes one Modbus TCP request processed by <see cref="NWPLC.ModbusTCPServer"/>.
    /// </summary>
    public sealed class ModbusTcpServerRequest
    {
        public DateTime Timestamp { get; }
        public string RemoteEndPoint { get; }
        public ushort TransactionId { get; }
        public byte SlaveId { get; }
        public byte FunctionCode { get; }
        public ushort StartAddress { get; }
        public ushort Quantity { get; }
        public byte ExceptionCode { get; }
        public bool IsAccepted
        {
            get { return ExceptionCode == 0; }
        }

        public ModbusTcpServerRequest(
            DateTime timestamp,
            string remoteEndPoint,
            ushort transactionId,
            byte slaveId,
            byte functionCode,
            ushort startAddress,
            ushort quantity,
            byte exceptionCode)
        {
            Timestamp = timestamp;
            RemoteEndPoint = remoteEndPoint;
            TransactionId = transactionId;
            SlaveId = slaveId;
            FunctionCode = functionCode;
            StartAddress = startAddress;
            Quantity = quantity;
            ExceptionCode = exceptionCode;
        }
    }

    /// <summary>
    /// Describes a TCP master client connected to <see cref="NWPLC.ModbusTCPServer"/>.
    /// </summary>
    public sealed class ModbusTcpClientInfo
    {
        public string ClientId { get; }
        public string IpAddress { get; }
        public int Port { get; }
        public DateTime ConnectedAt { get; }
        public DateTime? DisconnectedAt { get; internal set; }
        public bool IsConnected { get; internal set; }

        public ModbusTcpClientInfo(string ipAddress, int port, DateTime connectedAt)
        {
            IpAddress = ipAddress;
            Port = port;
            ClientId = ipAddress + ":" + port;
            ConnectedAt = connectedAt;
            IsConnected = true;
        }
    }
}

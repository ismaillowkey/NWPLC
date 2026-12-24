using System;
using System.IO.Ports;
using System.Threading;
using System.Threading.Tasks;
using NWPLC.PlcLib.Modbus;

namespace NWPLC
{
    /// <summary>
    /// Serial RS-232 / RS-485 Modbus RTU client (slave id + PDU + CRC-16).
    /// Supports FC 01/02/03/04/05/06/0F/10 with the same addressing grammar as <see cref="NWModbusTcp"/>.
    /// </summary>
    public class NWModbusRTU : PlcClientBase
    {
        private readonly object _syncLock = new object();
        private SerialPort? _serialPort;
        private bool _disposed;

        /// <summary>
        /// Serial COM port name (e.g., "COM1", "COM3").
        /// </summary>
        public string PortName { get; set; }

        /// <summary>
        /// Serial baud rate (Default: 9600).
        /// </summary>
        public int BaudRate { get; set; }

        /// <summary>
        /// Serial parity scheme (Default: Parity.None).
        /// </summary>
        public Parity Parity { get; set; }

        /// <summary>
        /// Number of data bits (Default: 8).
        /// </summary>
        public int DataBits { get; set; }

        /// <summary>
        /// Number of stop bits (Default: StopBits.One).
        /// </summary>
        public StopBits StopBits { get; set; }

        /// <summary>
        /// Determines whether addressing is 0-based (Default: false / 1-based, where address 1 = offset 0).
        /// </summary>
        public bool ZeroBasedAddressing { get; set; }

        /// <inheritdoc/>
        public override bool IsConnected
        {
            get
            {
                if (_serialPort == null)
                {
                    return false;
                }
                return _serialPort.IsOpen;
            }
        }

        /// <summary>
        /// Initializes a new instance of <see cref="NWModbusRTU"/>.
        /// </summary>
        public NWModbusRTU(
            string portName = "COM1",
            int baudRate = 9600,
            byte slaveId = 1,
            Parity parity = Parity.None,
            int dataBits = 8,
            StopBits stopBits = StopBits.One,
            bool zeroBasedAddressing = false,
            bool autoReconnect = true)
        {
            PortName = portName;
            BaudRate = baudRate;
            SlaveId = slaveId;
            Parity = parity;
            DataBits = dataBits;
            StopBits = stopBits;
            ZeroBasedAddressing = zeroBasedAddressing;
            AutoReconnect = autoReconnect;
            ByteOrder = EndianFormat.CDAB;
        }

        #region Connection Management

        /// <inheritdoc/>
        public override PlcResult Connect()
        {
            lock (_syncLock)
            {
                return ConnectCore();
            }
        }

        /// <inheritdoc/>
        public override Task<PlcResult> ConnectAsync()
        {
            return Task.Run(new Func<PlcResult>(ConnectCore));
        }

        private PlcResult ConnectCore()
        {
            if (_disposed)
            {
                return PlcResult.Fail("Client has already been disposed.", PlcErrorCode.Unknown);
            }

            try
            {
                DisconnectCore();

                SerialPort port = new SerialPort(PortName, BaudRate, Parity, DataBits, StopBits);
                port.ReadTimeout = ReceiveTimeout;
                port.WriteTimeout = ReceiveTimeout;
                port.Open();
                port.DiscardInBuffer();
                port.DiscardOutBuffer();

                _serialPort = port;
                return PlcResult.Ok();
            }
            catch (Exception ex)
            {
                DisconnectCore();
                return PlcResult.Fail(
                    "Failed to open serial port " + PortName + ": " + ex.Message,
                    PlcErrorCode.ConnectionFailed);
            }
        }

        /// <inheritdoc/>
        public override void Disconnect()
        {
            lock (_syncLock)
            {
                DisconnectCore();
            }
        }

        private PlcResult DisconnectCore()
        {
            if (_serialPort != null)
            {
                try
                {
                    if (_serialPort.IsOpen)
                    {
                        _serialPort.Close();
                    }
                    _serialPort.Dispose();
                }
                catch
                {
                }
                _serialPort = null;
            }

            return PlcResult.Ok();
        }

        /// <inheritdoc/>
        public override void Dispose()
        {
            lock (_syncLock)
            {
                DisconnectCore();
                _disposed = true;
            }
        }

        #endregion

        #region Transport

        private PlcResult<byte[]> ExecuteRtu(byte[] requestFrame, byte expectedFunctionCode, byte targetSlaveId)
        {
            lock (_syncLock)
            {
                if (!IsConnected && AutoReconnect)
                {
                    PlcResult reconnect = ConnectCore();
                    if (!reconnect.IsSuccess)
                    {
                        return PlcResult.Fail<byte[]>(
                            "Auto-reconnect failed: " + reconnect.ErrorMessage,
                            reconnect.ErrorCode);
                    }
                }

                PlcResult<byte[]> firstResult = Transmit(requestFrame, expectedFunctionCode, targetSlaveId);
                if (firstResult.IsSuccess)
                {
                    return firstResult;
                }
                if (!AutoReconnect || IsConnected)
                {
                    return firstResult;
                }

                PlcResult reconnectResult = ConnectCore();
                if (!reconnectResult.IsSuccess)
                {
                    return PlcResult.Fail<byte[]>(
                        "Connection lost and failed to reconnect: " + reconnectResult.ErrorMessage,
                        reconnectResult.ErrorCode);
                }

                return Transmit(requestFrame, expectedFunctionCode, targetSlaveId);
            }
        }

        private Task<PlcResult<byte[]>> ExecuteRtuAsync(byte[] requestFrame, byte expectedFunctionCode, byte targetSlaveId)
        {
            return Task.Run(() => ExecuteRtu(requestFrame, expectedFunctionCode, targetSlaveId));
        }

        private PlcResult<byte[]> Transmit(byte[] requestFrame, byte expectedFunctionCode, byte targetSlaveId)
        {
            SerialPort? port = _serialPort;
            if (port == null || !port.IsOpen)
            {
                return PlcResult.Fail<byte[]>("Serial port " + PortName + " is not open.", PlcErrorCode.NotConnected);
            }

            try
            {
                port.DiscardInBuffer();
                port.DiscardOutBuffer();
                port.Write(requestFrame, 0, requestFrame.Length);

                byte[] header = new byte[2];
                ReadExact(port, header, 0, 2);
                byte responseSlaveId = header[0];
                byte responseFunction = header[1];

                byte[] fullFrame;

                if (responseFunction == (byte)(expectedFunctionCode | 0x80))
                {
                    byte[] rest = new byte[3];
                    ReadExact(port, rest, 0, 3);
                    fullFrame = new byte[5];
                    fullFrame[0] = responseSlaveId;
                    fullFrame[1] = responseFunction;
                    Array.Copy(rest, 0, fullFrame, 2, 3);
                }
                else if (expectedFunctionCode <= 0x04)
                {
                    int byteCount = port.ReadByte();
                    if (byteCount <= 0)
                    {
                        return PlcResult.Fail<byte[]>(
                            "Invalid Modbus RTU byte count in read response.",
                            PlcErrorCode.InvalidResponse);
                    }

                    int remaining = byteCount + 2;
                    byte[] dataAndCrc = new byte[remaining];
                    ReadExact(port, dataAndCrc, 0, remaining);

                    fullFrame = new byte[3 + remaining];
                    fullFrame[0] = responseSlaveId;
                    fullFrame[1] = responseFunction;
                    fullFrame[2] = (byte)byteCount;
                    Array.Copy(dataAndCrc, 0, fullFrame, 3, remaining);
                }
                else
                {
                    byte[] rest = new byte[6];
                    ReadExact(port, rest, 0, 6);
                    fullFrame = new byte[8];
                    fullFrame[0] = responseSlaveId;
                    fullFrame[1] = responseFunction;
                    Array.Copy(rest, 0, fullFrame, 2, 6);
                }

                return ModbusRtuProtocol.ValidateResponse(fullFrame, targetSlaveId, expectedFunctionCode);
            }
            catch (TimeoutException)
            {
                DisconnectCore();
                return PlcResult.Fail<byte[]>(
                    "Serial communication timed out after " + ReceiveTimeout + " ms.",
                    PlcErrorCode.ReceiveTimeout);
            }
            catch (Exception ex)
            {
                DisconnectCore();
                return PlcResult.Fail<byte[]>(
                    "Serial communication error: " + ex.Message,
                    PlcErrorCode.CommunicationError);
            }
        }

        private static void ReadExact(SerialPort port, byte[] buffer, int offset, int count)
        {
            int total = 0;
            while (total < count)
            {
                int read = port.Read(buffer, offset + total, count - total);
                if (read <= 0)
                {
                    throw new TimeoutException("No complete Modbus RTU response received.");
                }
                total += read;
            }
        }

        private byte ResolveTargetSlaveId(ModbusAddress address, byte? slaveId)
        {
            if (slaveId.HasValue)
            {
                return slaveId.Value;
            }
            if (address.StationNumber.HasValue)
            {
                return address.StationNumber.Value;
            }
            return SlaveId;
        }

        #endregion

        #region Protocol Helpers

        private PlcResult<bool[]> ReadCoils(ushort startAddress, ushort quantity, byte targetSlaveId)
        {
            byte functionCode = (byte)ModbusFunctionCode.ReadCoils;
            byte[] request = ModbusRtuProtocol.BuildReadRequest(
                targetSlaveId, ModbusFunctionCode.ReadCoils, startAddress, quantity);
            PlcResult<byte[]> response = ExecuteRtu(request, functionCode, targetSlaveId);
            if (!response.IsSuccess)
            {
                return PlcResult.Fail<bool[]>(response.ErrorMessage, response.ErrorCode);
            }
            return ModbusTcpProtocol.ParseCoilsPayload(response.Data, quantity);
        }

        private PlcResult<bool[]> ReadDiscreteInputs(ushort startAddress, ushort quantity, byte targetSlaveId)
        {
            byte functionCode = (byte)ModbusFunctionCode.ReadDiscreteInputs;
            byte[] request = ModbusRtuProtocol.BuildReadRequest(
                targetSlaveId, ModbusFunctionCode.ReadDiscreteInputs, startAddress, quantity);
            PlcResult<byte[]> response = ExecuteRtu(request, functionCode, targetSlaveId);
            if (!response.IsSuccess)
            {
                return PlcResult.Fail<bool[]>(response.ErrorMessage, response.ErrorCode);
            }
            return ModbusTcpProtocol.ParseCoilsPayload(response.Data, quantity);
        }

        private PlcResult<ushort[]> ReadHoldingRegisters(ushort startAddress, ushort quantity, byte targetSlaveId)
        {
            byte functionCode = (byte)ModbusFunctionCode.ReadHoldingRegisters;
            byte[] request = ModbusRtuProtocol.BuildReadRequest(
                targetSlaveId, ModbusFunctionCode.ReadHoldingRegisters, startAddress, quantity);
            PlcResult<byte[]> response = ExecuteRtu(request, functionCode, targetSlaveId);
            if (!response.IsSuccess)
            {
                return PlcResult.Fail<ushort[]>(response.ErrorMessage, response.ErrorCode);
            }
            return ModbusTcpProtocol.ParseRegistersPayload(response.Data, quantity);
        }

        private PlcResult<ushort[]> ReadInputRegisters(ushort startAddress, ushort quantity, byte targetSlaveId)
        {
            byte functionCode = (byte)ModbusFunctionCode.ReadInputRegisters;
            byte[] request = ModbusRtuProtocol.BuildReadRequest(
                targetSlaveId, ModbusFunctionCode.ReadInputRegisters, startAddress, quantity);
            PlcResult<byte[]> response = ExecuteRtu(request, functionCode, targetSlaveId);
            if (!response.IsSuccess)
            {
                return PlcResult.Fail<ushort[]>(response.ErrorMessage, response.ErrorCode);
            }
            return ModbusTcpProtocol.ParseRegistersPayload(response.Data, quantity);
        }

        private PlcResult WriteSingleCoil(ushort address, bool value, byte targetSlaveId)
        {
            byte functionCode = (byte)ModbusFunctionCode.WriteSingleCoil;
            byte[] request = ModbusRtuProtocol.BuildWriteSingleCoilRequest(targetSlaveId, address, value);
            PlcResult<byte[]> response = ExecuteRtu(request, functionCode, targetSlaveId);
            if (!response.IsSuccess)
            {
                return PlcResult.Fail(response.ErrorMessage, response.ErrorCode);
            }
            return PlcResult.Ok();
        }

        private PlcResult WriteSingleRegister(ushort address, ushort value, byte targetSlaveId)
        {
            byte functionCode = (byte)ModbusFunctionCode.WriteSingleRegister;
            byte[] request = ModbusRtuProtocol.BuildWriteSingleRegisterRequest(targetSlaveId, address, value);
            PlcResult<byte[]> response = ExecuteRtu(request, functionCode, targetSlaveId);
            if (!response.IsSuccess)
            {
                return PlcResult.Fail(response.ErrorMessage, response.ErrorCode);
            }
            return PlcResult.Ok();
        }

        private PlcResult WriteMultipleCoils(ushort startAddress, bool[] values, byte targetSlaveId)
        {
            byte functionCode = (byte)ModbusFunctionCode.WriteMultipleCoils;
            byte[] request = ModbusRtuProtocol.BuildWriteMultipleCoilsRequest(targetSlaveId, startAddress, values);
            PlcResult<byte[]> response = ExecuteRtu(request, functionCode, targetSlaveId);
            if (!response.IsSuccess)
            {
                return PlcResult.Fail(response.ErrorMessage, response.ErrorCode);
            }
            return PlcResult.Ok();
        }

        private PlcResult WriteMultipleRegisters(ushort startAddress, ushort[] values, byte targetSlaveId)
        {
            byte functionCode = (byte)ModbusFunctionCode.WriteMultipleRegisters;
            byte[] request = ModbusRtuProtocol.BuildWriteMultipleRegistersRequest(targetSlaveId, startAddress, values);
            PlcResult<byte[]> response = ExecuteRtu(request, functionCode, targetSlaveId);
            if (!response.IsSuccess)
            {
                return PlcResult.Fail(response.ErrorMessage, response.ErrorCode);
            }
            return PlcResult.Ok();
        }

        #endregion

        #region IPlcClient Overrides

        /// <inheritdoc/>
        public override PlcResult<bool> ReadBool(string address, byte? slaveId = null)
        {
            try
            {
                ModbusAddress addr = ModbusAddress.Parse(address);
                ushort protocolAddr = addr.ToProtocolAddress(ZeroBasedAddressing);
                byte targetSlaveId = ResolveTargetSlaveId(addr, slaveId);

                if (addr.DeviceType == ModbusDeviceType.Coil)
                {
                    PlcResult<bool[]> res = ReadCoils(protocolAddr, 1, targetSlaveId);
                    if (res.IsSuccess)
                    {
                        return PlcResult.Ok(res.Data[0]);
                    }
                    return PlcResult.Fail<bool>(res.ErrorMessage, res.ErrorCode);
                }
                if (addr.DeviceType == ModbusDeviceType.DiscreteInput)
                {
                    PlcResult<bool[]> res = ReadDiscreteInputs(protocolAddr, 1, targetSlaveId);
                    if (res.IsSuccess)
                    {
                        return PlcResult.Ok(res.Data[0]);
                    }
                    return PlcResult.Fail<bool>(res.ErrorMessage, res.ErrorCode);
                }

                PlcResult<ushort[]> wordRes;
                if (addr.DeviceType == ModbusDeviceType.InputRegisterBit)
                {
                    wordRes = ReadInputRegisters(protocolAddr, 1, targetSlaveId);
                }
                else
                {
                    wordRes = ReadHoldingRegisters(protocolAddr, 1, targetSlaveId);
                }

                if (!wordRes.IsSuccess)
                {
                    return PlcResult.Fail<bool>(wordRes.ErrorMessage, wordRes.ErrorCode);
                }

                bool bitValue = (wordRes.Data[0] & (1 << addr.BitIndex)) != 0;
                return PlcResult.Ok(bitValue);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<bool>("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }
        }

        /// <inheritdoc/>
        public override Task<PlcResult<bool>> ReadBoolAsync(string address, byte? slaveId = null)
        {
            return Task.Run(() => ReadBool(address, slaveId));
        }

        /// <inheritdoc/>
        public override PlcResult<bool[]> ReadBool(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<bool[]>("Quantity must be greater than 0.", PlcErrorCode.InvalidQuantity);
            }

            try
            {
                ModbusAddress addr = ModbusAddress.Parse(address);
                ushort protocolAddr = addr.ToProtocolAddress(ZeroBasedAddressing);
                byte targetSlaveId = ResolveTargetSlaveId(addr, slaveId);

                if (addr.DeviceType == ModbusDeviceType.Coil)
                {
                    return ReadCoils(protocolAddr, quantity, targetSlaveId);
                }
                if (addr.DeviceType == ModbusDeviceType.DiscreteInput)
                {
                    return ReadDiscreteInputs(protocolAddr, quantity, targetSlaveId);
                }

                int totalBits = addr.BitIndex + quantity;
                ushort wordCount = (ushort)((totalBits + 15) / 16);

                PlcResult<ushort[]> wordRes;
                if (addr.DeviceType == ModbusDeviceType.InputRegisterBit)
                {
                    wordRes = ReadInputRegisters(protocolAddr, wordCount, targetSlaveId);
                }
                else
                {
                    wordRes = ReadHoldingRegisters(protocolAddr, wordCount, targetSlaveId);
                }

                if (!wordRes.IsSuccess)
                {
                    return PlcResult.Fail<bool[]>(wordRes.ErrorMessage, wordRes.ErrorCode);
                }

                bool[] bits = new bool[quantity];
                for (int i = 0; i < quantity; i++)
                {
                    int linear = addr.BitIndex + i;
                    bits[i] = (wordRes.Data[linear / 16] & (1 << (linear % 16))) != 0;
                }
                return PlcResult.Ok(bits);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<bool[]>("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }
        }

        /// <inheritdoc/>
        public override Task<PlcResult<bool[]>> ReadBoolAsync(string address, ushort quantity, byte? slaveId = null)
        {
            return Task.Run(() => ReadBool(address, quantity, slaveId));
        }

        /// <inheritdoc/>
        public override PlcResult WriteBool(string address, bool value, byte? slaveId = null)
        {
            try
            {
                ModbusAddress addr = ModbusAddress.Parse(address);
                ushort protocolAddr = addr.ToProtocolAddress(ZeroBasedAddressing);
                byte targetSlaveId = ResolveTargetSlaveId(addr, slaveId);

                if (addr.DeviceType == ModbusDeviceType.Coil)
                {
                    return WriteSingleCoil(protocolAddr, value, targetSlaveId);
                }
                if (addr.DeviceType == ModbusDeviceType.DiscreteInput || addr.DeviceType == ModbusDeviceType.InputRegisterBit)
                {
                    return PlcResult.Fail(
                        "Cannot write boolean to read-only Discrete Input (1x) or Input Register (3x).",
                        PlcErrorCode.NotSupported);
                }

                PlcResult<ushort[]> readRes = ReadHoldingRegisters(protocolAddr, 1, targetSlaveId);
                if (!readRes.IsSuccess)
                {
                    return PlcResult.Fail(
                        "Failed to read current register value for bit modification: " + readRes.ErrorMessage,
                        readRes.ErrorCode);
                }

                ushort currentValue = readRes.Data[0];
                ushort modifiedValue;
                if (value)
                {
                    modifiedValue = (ushort)(currentValue | (1 << addr.BitIndex));
                }
                else
                {
                    modifiedValue = (ushort)(currentValue & ~(1 << addr.BitIndex));
                }

                return WriteSingleRegister(protocolAddr, modifiedValue, targetSlaveId);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }
        }

        /// <inheritdoc/>
        public override Task<PlcResult> WriteBoolAsync(string address, bool value, byte? slaveId = null)
        {
            return Task.Run(() => WriteBool(address, value, slaveId));
        }

        /// <inheritdoc/>
        public override PlcResult WriteBool(string address, bool[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array cannot be null or empty.", PlcErrorCode.InvalidValue);
            }

            try
            {
                ModbusAddress addr = ModbusAddress.Parse(address);
                ushort protocolAddr = addr.ToProtocolAddress(ZeroBasedAddressing);
                byte targetSlaveId = ResolveTargetSlaveId(addr, slaveId);

                if (addr.DeviceType == ModbusDeviceType.Coil)
                {
                    if (values.Length == 1)
                    {
                        return WriteSingleCoil(protocolAddr, values[0], targetSlaveId);
                    }
                    return WriteMultipleCoils(protocolAddr, values, targetSlaveId);
                }

                return base.WriteBool(address, values, slaveId);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }
        }

        /// <inheritdoc/>
        public override Task<PlcResult> WriteBoolAsync(string address, bool[] values, byte? slaveId = null)
        {
            return Task.Run(() => WriteBool(address, values, slaveId));
        }

        /// <inheritdoc/>
        public override PlcResult<ushort[]> ReadWords(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<ushort[]>("Quantity must be greater than 0.", PlcErrorCode.InvalidQuantity);
            }

            try
            {
                ModbusAddress addr = ModbusAddress.Parse(address);
                ushort protocolAddr = addr.ToProtocolAddress(ZeroBasedAddressing);
                byte targetSlaveId = ResolveTargetSlaveId(addr, slaveId);

                if (addr.DeviceType == ModbusDeviceType.InputRegister || addr.DeviceType == ModbusDeviceType.InputRegisterBit)
                {
                    return ReadInputRegisters(protocolAddr, quantity, targetSlaveId);
                }
                return ReadHoldingRegisters(protocolAddr, quantity, targetSlaveId);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<ushort[]>("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }
        }

        /// <inheritdoc/>
        public override Task<PlcResult<ushort[]>> ReadWordsAsync(string address, ushort quantity, byte? slaveId = null)
        {
            return Task.Run(() => ReadWords(address, quantity, slaveId));
        }

        /// <inheritdoc/>
        public override PlcResult WriteWords(string address, ushort[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array cannot be null or empty.", PlcErrorCode.InvalidValue);
            }

            try
            {
                ModbusAddress addr = ModbusAddress.Parse(address);
                if (addr.DeviceType == ModbusDeviceType.InputRegister || addr.DeviceType == ModbusDeviceType.DiscreteInput)
                {
                    return PlcResult.Fail(
                        "Cannot write words to read-only Input Register (3x) or Discrete Input (1x).",
                        PlcErrorCode.NotSupported);
                }

                ushort protocolAddr = addr.ToProtocolAddress(ZeroBasedAddressing);
                byte targetSlaveId = ResolveTargetSlaveId(addr, slaveId);

                if (values.Length == 1)
                {
                    return WriteSingleRegister(protocolAddr, values[0], targetSlaveId);
                }
                return WriteMultipleRegisters(protocolAddr, values, targetSlaveId);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }
        }

        /// <inheritdoc/>
        public override Task<PlcResult> WriteWordsAsync(string address, ushort[] values, byte? slaveId = null)
        {
            return Task.Run(() => WriteWords(address, values, slaveId));
        }

        #endregion
    }

    /// <summary>
    /// Backward-compatible alias class for <see cref="NWModbusRTU"/>.
    /// </summary>
    [Obsolete("Use NWModbusRTU instead.", false)]
    public class NWModbusSerial : NWModbusRTU
    {
        /// <summary>
        /// Initializes a new instance of <see cref="NWModbusSerial"/>.
        /// </summary>
        public NWModbusSerial(
            string portName = "COM1",
            int baudRate = 9600,
            byte slaveId = 1,
            Parity parity = Parity.None,
            int dataBits = 8,
            StopBits stopBits = StopBits.One,
            bool zeroBasedAddressing = false,
            bool autoReconnect = true)
            : base(
                portName: portName,
                baudRate: baudRate,
                slaveId: slaveId,
                parity: parity,
                dataBits: dataBits,
                stopBits: stopBits,
                zeroBasedAddressing: zeroBasedAddressing,
                autoReconnect: autoReconnect)
        {
        }
    }
}
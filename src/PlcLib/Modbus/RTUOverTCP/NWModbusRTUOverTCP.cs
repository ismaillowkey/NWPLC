using System;
using System.IO;
using System.Net.Sockets;
using System.Threading.Tasks;
using NWPLC.PlcLib.Modbus;

namespace NWPLC
{
    /// <summary>
    /// Modbus RTU frames (slave id, PDU, CRC-16) sent directly over a TCP connection.
    /// </summary>
    public class NWModbusRTUOverTCP : PlcClientBase
    {
        private readonly object _syncLock = new object();
        private TcpClient? _tcpClient;
        private NetworkStream? _networkStream;
        private bool _disposed;

        /// <summary>IP address of the target device.</summary>
        public string IpAddress { get; set; }

        /// <summary>TCP port of the target device.</summary>
        public int Port { get; set; }

        /// <summary>Whether addresses use zero-based offsets. Default is false.</summary>
        public bool ZeroBasedAddressing { get; set; }

        /// <inheritdoc/>
        public override bool IsConnected
        {
            get
            {
                return _tcpClient != null && _networkStream != null && _tcpClient.Connected;
            }
        }

        /// <summary>Creates a Modbus RTU over TCP client.</summary>
        public NWModbusRTUOverTCP(
            string ipAddress = "192.168.0.1",
            int port = 502,
            byte slaveId = 1,
            bool zeroBasedAddressing = false,
            bool autoReconnect = true)
        {
            IpAddress = ipAddress;
            Port = port;
            SlaveId = slaveId;
            ZeroBasedAddressing = zeroBasedAddressing;
            AutoReconnect = autoReconnect;
            ByteOrder = EndianFormat.CDAB;
        }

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
            return Task.Run(() => Connect());
        }

        private PlcResult ConnectCore()
        {
            if (_disposed)
            {
                return PlcResult.Fail("Client has already been disposed.", PlcErrorCode.NotConnected);
            }

            DisconnectCore();
            WaitReconnectCooldown();
            TcpClient? client = null;
            try
            {
                client = new TcpClient();
                IAsyncResult connect = client.BeginConnect(IpAddress, Port, null, null);
                bool connected = connect.AsyncWaitHandle.WaitOne(ConnectTimeout);
                if (!connected)
                {
                    client.Close();
                    return PlcResult.Fail("TCP connection timed out.", PlcErrorCode.ConnectionTimeout);
                }

                client.EndConnect(connect);
                client.SendTimeout = ReceiveTimeout;
                client.ReceiveTimeout = ReceiveTimeout;
                _tcpClient = client;
                _networkStream = client.GetStream();
                return PlcResult.Ok();
            }
            catch (Exception ex)
            {
                if (client != null)
                {
                    client.Close();
                }
                DisconnectCore();
                return PlcResult.Fail("Failed to connect to " + IpAddress + ":" + Port + ": " + ex.Message,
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

        private void DisconnectCore()
        {
            CloseTcpTransport(ref _tcpClient, ref _networkStream);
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

        private PlcResult<byte[]> ExecuteRtu(byte[] requestFrame, byte expectedFunctionCode, byte targetSlaveId)
        {
            lock (_syncLock)
            {
                if (!IsConnected && AutoReconnect)
                {
                    PlcResult connection = ConnectCore();
                    if (!connection.IsSuccess)
                    {
                        return PlcResult.Fail<byte[]>(connection.ErrorMessage, connection.ErrorCode);
                    }
                }

                PlcResult<byte[]> firstResult = Transmit(requestFrame, expectedFunctionCode, targetSlaveId);
                if (firstResult.IsSuccess || !AutoReconnect || IsConnected || !IsTransportFailure(firstResult.ErrorCode))
                {
                    return firstResult;
                }

                PlcResult reconnect = ConnectCore();
                if (!reconnect.IsSuccess)
                {
                    return PlcResult.Fail<byte[]>(reconnect.ErrorMessage, reconnect.ErrorCode);
                }

                // Repeat the same request once after a transport failure.
                return Transmit(requestFrame, expectedFunctionCode, targetSlaveId);
            }
        }

        private static bool IsTransportFailure(int errorCode)
        {
            return errorCode == PlcErrorCode.NotConnected ||
                errorCode == PlcErrorCode.SendFailed ||
                errorCode == PlcErrorCode.ReceiveTimeout ||
                errorCode == PlcErrorCode.ConnectionLost ||
                errorCode == PlcErrorCode.CommunicationError;
        }

        private PlcResult<byte[]> Transmit(byte[] requestFrame, byte expectedFunctionCode, byte targetSlaveId)
        {
            NetworkStream? stream = _networkStream;
            if (!IsConnected || stream == null)
            {
                return PlcResult.Fail<byte[]>("Modbus RTU over TCP is not connected.", PlcErrorCode.NotConnected);
            }

            try
            {
                stream.ReadTimeout = ReceiveTimeout;
                stream.WriteTimeout = ReceiveTimeout;
                DrainAvailableBytes(stream);
                stream.Write(requestFrame, 0, requestFrame.Length);
                stream.Flush();

                byte[] header = new byte[2];
                ReadExact(stream, header, 0, header.Length);
                byte responseFunction = header[1];
                byte[] frame;

                if (responseFunction == (byte)(expectedFunctionCode | 0x80))
                {
                    frame = new byte[5];
                    Array.Copy(header, frame, 2);
                    ReadExact(stream, frame, 2, 3);
                }
                else if (responseFunction != expectedFunctionCode)
                {
                    DisconnectCore();
                    return PlcResult.Fail<byte[]>("Unexpected Modbus RTU function code.", PlcErrorCode.InvalidResponse);
                }
                else if (expectedFunctionCode <= 0x04)
                {
                    if (header[0] != targetSlaveId)
                    {
                        DisconnectCore();
                        return PlcResult.Fail<byte[]>("Modbus RTU slave id mismatch.", PlcErrorCode.InvalidResponse);
                    }
                    byte[] count = new byte[1];
                    ReadExact(stream, count, 0, 1);
                    int requestedQuantity = (requestFrame[4] << 8) | requestFrame[5];
                    int expectedBytes;
                    if (expectedFunctionCode <= 0x02)
                    {
                        expectedBytes = (requestedQuantity + 7) / 8;
                    }
                    else
                    {
                        expectedBytes = requestedQuantity * 2;
                    }
                    if (count[0] != expectedBytes)
                    {
                        DisconnectCore();
                        return PlcResult.Fail<byte[]>("Modbus RTU response byte count does not match request.",
                            PlcErrorCode.InvalidResponse);
                    }

                    frame = new byte[5 + count[0]];
                    Array.Copy(header, frame, 2);
                    frame[2] = count[0];
                    ReadExact(stream, frame, 3, count[0] + 2);
                }
                else
                {
                    frame = new byte[8];
                    Array.Copy(header, frame, 2);
                    ReadExact(stream, frame, 2, 6);
                }

                PlcResult<byte[]> result = ModbusRtuProtocol.ValidateResponse(frame, targetSlaveId, expectedFunctionCode);
                if (!result.IsSuccess)
                {
                    if (result.ErrorCode == PlcErrorCode.InvalidResponse)
                    {
                        DisconnectCore();
                    }
                    return result;
                }

                if (expectedFunctionCode >= 0x05)
                {
                    // Write responses echo address and value or point count.
                    for (int i = 2; i < 6; i++)
                    {
                        if (frame[i] != requestFrame[i])
                        {
                            DisconnectCore();
                            return PlcResult.Fail<byte[]>("Modbus RTU write response does not match request.",
                                PlcErrorCode.InvalidResponse);
                        }
                    }
                }
                return result;
            }
            catch (EndOfStreamException ex)
            {
                DisconnectCore();
                return PlcResult.Fail<byte[]>(ex.Message, PlcErrorCode.ConnectionLost);
            }
            catch (IOException ex)
            {
                SocketException? socketError = ex.InnerException as SocketException;
                if (socketError != null && socketError.SocketErrorCode == SocketError.TimedOut)
                {
                    if (_tcpClient == null || !_tcpClient.Connected)
                    {
                        DisconnectCore();
                    }
                    return PlcResult.Fail<byte[]>("Modbus RTU over TCP timed out: " + ex.Message,
                        PlcErrorCode.ReceiveTimeout);
                }
                DisconnectCore();
                return PlcResult.Fail<byte[]>("Modbus RTU over TCP communication error: " + ex.Message,
                    PlcErrorCode.CommunicationError);
            }
            catch (Exception ex)
            {
                DisconnectCore();
                return PlcResult.Fail<byte[]>("Modbus RTU over TCP communication error: " + ex.Message,
                    PlcErrorCode.CommunicationError);
            }
        }

        private static void DrainAvailableBytes(NetworkStream stream)
        {
            byte[] discarded = new byte[256];
            while (stream.DataAvailable)
            {
                int read = stream.Read(discarded, 0, discarded.Length);
                if (read == 0)
                {
                    break;
                }
            }
        }

        private static void ReadExact(NetworkStream stream, byte[] buffer, int offset, int count)
        {
            int readTotal = 0;
            while (readTotal < count)
            {
                int read = stream.Read(buffer, offset + readTotal, count - readTotal);
                if (read == 0)
                {
                    throw new EndOfStreamException("Modbus RTU over TCP connection closed during response.");
                }
                readTotal += read;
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

        #region Protocol Helpers

        private PlcResult<bool[]> ReadCoils(ushort startAddress, ushort quantity, byte targetSlaveId)
        {
            byte functionCode = (byte)ModbusFunctionCode.ReadCoils;
            if (quantity == 0 || quantity > 2000)
            {
                return PlcResult.Fail<bool[]>("Coil quantity must be between 1 and 2000.", PlcErrorCode.InvalidQuantity);
            }
            byte[] request = ModbusRtuProtocol.BuildReadRequest(
                targetSlaveId, ModbusFunctionCode.ReadCoils, startAddress, quantity);
            PlcResult<byte[]> response = ExecuteRtu(request, functionCode, targetSlaveId);
            if (!response.IsSuccess)
            {
                return PlcResult.Fail<bool[]>(response.ErrorMessage, response.ErrorCode);
            }
            PlcResult<bool[]> parsed = ModbusTcpProtocol.ParseCoilsPayload(response.Data, quantity);
            if (!parsed.IsSuccess)
            {
                return PlcResult.Fail<bool[]>(parsed.ErrorMessage, PlcErrorCode.InvalidResponse);
            }
            return parsed;
        }

        private PlcResult<bool[]> ReadDiscreteInputs(ushort startAddress, ushort quantity, byte targetSlaveId)
        {
            byte functionCode = (byte)ModbusFunctionCode.ReadDiscreteInputs;
            if (quantity == 0 || quantity > 2000)
            {
                return PlcResult.Fail<bool[]>("Discrete input quantity must be between 1 and 2000.", PlcErrorCode.InvalidQuantity);
            }
            byte[] request = ModbusRtuProtocol.BuildReadRequest(
                targetSlaveId, ModbusFunctionCode.ReadDiscreteInputs, startAddress, quantity);
            PlcResult<byte[]> response = ExecuteRtu(request, functionCode, targetSlaveId);
            if (!response.IsSuccess)
            {
                return PlcResult.Fail<bool[]>(response.ErrorMessage, response.ErrorCode);
            }
            PlcResult<bool[]> parsed = ModbusTcpProtocol.ParseCoilsPayload(response.Data, quantity);
            if (!parsed.IsSuccess)
            {
                return PlcResult.Fail<bool[]>(parsed.ErrorMessage, PlcErrorCode.InvalidResponse);
            }
            return parsed;
        }

        private PlcResult<ushort[]> ReadHoldingRegisters(ushort startAddress, ushort quantity, byte targetSlaveId)
        {
            byte functionCode = (byte)ModbusFunctionCode.ReadHoldingRegisters;
            if (quantity == 0 || quantity > 125)
            {
                return PlcResult.Fail<ushort[]>("Register quantity must be between 1 and 125.", PlcErrorCode.InvalidQuantity);
            }
            byte[] request = ModbusRtuProtocol.BuildReadRequest(
                targetSlaveId, ModbusFunctionCode.ReadHoldingRegisters, startAddress, quantity);
            PlcResult<byte[]> response = ExecuteRtu(request, functionCode, targetSlaveId);
            if (!response.IsSuccess)
            {
                return PlcResult.Fail<ushort[]>(response.ErrorMessage, response.ErrorCode);
            }
            PlcResult<ushort[]> parsed = ModbusTcpProtocol.ParseRegistersPayload(response.Data, quantity);
            if (!parsed.IsSuccess)
            {
                return PlcResult.Fail<ushort[]>(parsed.ErrorMessage, PlcErrorCode.InvalidResponse);
            }
            return parsed;
        }

        private PlcResult<ushort[]> ReadInputRegisters(ushort startAddress, ushort quantity, byte targetSlaveId)
        {
            byte functionCode = (byte)ModbusFunctionCode.ReadInputRegisters;
            if (quantity == 0 || quantity > 125)
            {
                return PlcResult.Fail<ushort[]>("Register quantity must be between 1 and 125.", PlcErrorCode.InvalidQuantity);
            }
            byte[] request = ModbusRtuProtocol.BuildReadRequest(
                targetSlaveId, ModbusFunctionCode.ReadInputRegisters, startAddress, quantity);
            PlcResult<byte[]> response = ExecuteRtu(request, functionCode, targetSlaveId);
            if (!response.IsSuccess)
            {
                return PlcResult.Fail<ushort[]>(response.ErrorMessage, response.ErrorCode);
            }
            PlcResult<ushort[]> parsed = ModbusTcpProtocol.ParseRegistersPayload(response.Data, quantity);
            if (!parsed.IsSuccess)
            {
                return PlcResult.Fail<ushort[]>(parsed.ErrorMessage, PlcErrorCode.InvalidResponse);
            }
            return parsed;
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
            if (values.Length > 1968)
            {
                return PlcResult.Fail("Coil quantity must be 1968 or less.", PlcErrorCode.InvalidQuantity);
            }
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
            if (values.Length > 123)
            {
                return PlcResult.Fail("Register quantity must be 123 or less.", PlcErrorCode.InvalidQuantity);
            }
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
                if (addr.DeviceType == ModbusDeviceType.Coil || addr.DeviceType == ModbusDeviceType.DiscreteInput)
                {
                    return PlcResult.Fail<ushort[]>("Word reads require a register address (3x, 4x, or 6x).",
                        PlcErrorCode.NotSupported);
                }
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
                if (addr.DeviceType == ModbusDeviceType.Coil ||
                    addr.DeviceType == ModbusDeviceType.InputRegister ||
                    addr.DeviceType == ModbusDeviceType.DiscreteInput)
                {
                    return PlcResult.Fail(
                        "Word writes require a writable register address (4x or 6x).",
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
}

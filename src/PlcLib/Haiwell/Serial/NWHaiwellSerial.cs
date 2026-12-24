using System;
using System.IO.Ports;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using NWPLC.PlcLib.Haiwell;

namespace NWPLC
{

    /// <summary>
    /// Serial RS-232 / RS-485 communication client for Haiwell PLC using Modbus RTU (Default: 19200, 8, None, 2).
    /// </summary>
    public class NWHaiwellSerial : NWHaiwellBase
    {
        private SerialPort? _serialPort;

        /// <summary>
        /// Serial COM port name (e.g., "COM1", "COM3").
        /// </summary>
        public string PortName { get; set; }

        /// <summary>
        /// Serial baud rate (Default: 19200).
        /// </summary>
        public int BaudRate { get; set; }

        /// <summary>
        /// Parity scheme (Default: Parity.None).
        /// </summary>
        public Parity Parity { get; set; }

        /// <summary>
        /// Number of data bits (Default: 8).
        /// </summary>
        public int DataBits { get; set; }

        /// <summary>
        /// Number of stop bits (Default: StopBits.Two).
        /// </summary>
        public StopBits StopBits { get; set; }

        /// <inheritdoc/>
        public override HaiwellTransportType TransportType
        {
            get
            {
                return HaiwellTransportType.SerialRtu;
            }
        }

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
        /// Initializes a new instance of <see cref="NWHaiwellSerial"/>.
        /// </summary>
        public NWHaiwellSerial(
            string portName = "COM1",
            int baudRate = 19200,
            byte stationId = 1,
            Parity parity = Parity.None,
            int dataBits = 8,
            StopBits stopBits = StopBits.Two,
            bool autoReconnect = true)
        {
            PortName = portName;
            BaudRate = baudRate;
            SlaveId = stationId;
            Parity = parity;
            DataBits = dataBits;
            StopBits = stopBits;
            AutoReconnect = autoReconnect;
        }

        /// <inheritdoc/>
        protected override PlcResult ConnectCore()
        {
            try
            {
                DisconnectCore();

                SerialPort port = new SerialPort(PortName, BaudRate, Parity, DataBits, StopBits);
                port.ReadTimeout = ReceiveTimeout;
                port.WriteTimeout = ReceiveTimeout;
                port.Open();

                _serialPort = port;
                return PlcResult.Ok();
            }
            catch (Exception ex)
            {
                DisconnectCore();
                return PlcResult.Fail("Failed to open serial port " + PortName + ": " + ex.Message, PlcErrorCode.ConnectionFailed);
            }
        }

        /// <inheritdoc/>
        protected override Task<PlcResult> ConnectCoreAsync()
        {
            return Task.Run(() => ConnectCore());
        }

        /// <inheritdoc/>
        protected override PlcResult DisconnectCore()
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
        protected override Task<PlcResult> DisconnectCoreAsync()
        {
            return Task.FromResult(DisconnectCore());
        }

        /// <inheritdoc/>
        protected override PlcResult<byte[]> SendAndReceive(byte[] requestFrame, ushort transactionId, byte stationId, byte expectedFunctionCode)
        {
            if (_serialPort == null || !_serialPort.IsOpen)
            {
                return PlcResult.Fail<byte[]>("Serial port " + PortName + " is not open.", PlcErrorCode.NotConnected);
            }

            try
            {
                _serialPort.DiscardInBuffer();
                _serialPort.DiscardOutBuffer();

                _serialPort.Write(requestFrame, 0, requestFrame.Length);

                byte[] header = new byte[2];
                int hRead = ReadExactSerialBytes(_serialPort, header, 0, 2);
                if (hRead < 2)
                {
                    return PlcResult.Fail<byte[]>("Timeout or insufficient response header from serial port.", PlcErrorCode.ReceiveTimeout);
                }

                byte respStation = header[0];
                byte respFunction = header[1];

                byte[] fullResponse;

                if (respFunction == (byte)(expectedFunctionCode + 0x80))
                {
                    byte[] rest = new byte[3];
                    int rRead = ReadExactSerialBytes(_serialPort, rest, 0, 3);
                    if (rRead < 3)
                    {
                        return PlcResult.Fail<byte[]>("Truncated exception frame from serial port.", PlcErrorCode.ConnectionLost);
                    }

                    fullResponse = new byte[5];
                    fullResponse[0] = respStation;
                    fullResponse[1] = respFunction;
                    Array.Copy(rest, 0, fullResponse, 2, 3);
                }
                else if (expectedFunctionCode <= 0x04)
                {
                    int byteCountByte = _serialPort.ReadByte();
                    if (byteCountByte < 0)
                    {
                        return PlcResult.Fail<byte[]>("Timeout reading byte count from serial port.", PlcErrorCode.ReceiveTimeout);
                    }
                    byte byteCount = (byte)byteCountByte;

                    int remainingBytes = byteCount + 2;
                    byte[] dataAndCrc = new byte[remainingBytes];
                    int dRead = ReadExactSerialBytes(_serialPort, dataAndCrc, 0, remainingBytes);
                    if (dRead < remainingBytes)
                    {
                        return PlcResult.Fail<byte[]>("Truncated payload from serial port.", PlcErrorCode.ConnectionLost);
                    }

                    fullResponse = new byte[3 + remainingBytes];
                    fullResponse[0] = respStation;
                    fullResponse[1] = respFunction;
                    fullResponse[2] = byteCount;
                    Array.Copy(dataAndCrc, 0, fullResponse, 3, remainingBytes);
                }
                else
                {
                    byte[] rest = new byte[6];
                    int rRead = ReadExactSerialBytes(_serialPort, rest, 0, 6);
                    if (rRead < 6)
                    {
                        return PlcResult.Fail<byte[]>("Truncated write confirmation frame from serial port.", PlcErrorCode.ConnectionLost);
                    }

                    fullResponse = new byte[8];
                    fullResponse[0] = respStation;
                    fullResponse[1] = respFunction;
                    Array.Copy(rest, 0, fullResponse, 2, 6);
                }

                return HaiwellModbusProtocol.ExtractPdu(HaiwellTransportType.SerialRtu, fullResponse, fullResponse.Length, transactionId, stationId, expectedFunctionCode);
            }
            catch (TimeoutException)
            {
                return PlcResult.Fail<byte[]>("Serial communication timed out after " + ReceiveTimeout + " ms.", PlcErrorCode.ReceiveTimeout);
            }
            catch (Exception ex)
            {
                DisconnectCore();
                return PlcResult.Fail<byte[]>("Serial communication error: " + ex.Message, PlcErrorCode.CommunicationError);
            }
        }

        /// <inheritdoc/>
        protected override Task<PlcResult<byte[]>> SendAndReceiveAsync(byte[] requestFrame, ushort transactionId, byte stationId, byte expectedFunctionCode)
        {
            return Task.Run(() => SendAndReceive(requestFrame, transactionId, stationId, expectedFunctionCode));
        }

        private static int ReadExactSerialBytes(SerialPort port, byte[] buffer, int offset, int count)
        {
            int total = 0;
            while (total < count)
            {
                int read = port.Read(buffer, offset + total, count - total);
                if (read <= 0)
                {
                    break;
                }
                total += read;
            }
            return total;
        }
    }


    /// <summary>
    /// Backward-compatibility alias class for <see cref="NWHaiwellSerial"/>.
    /// </summary>
    [Obsolete("Use NWHaiwellSerial instead.", false)]
    public class HaiwellSerial : NWHaiwellSerial
    {
        /// <summary>
        /// Initializes a new instance of <see cref="HaiwellSerial"/>.
        /// </summary>
        public HaiwellSerial(
            string portName = "COM1",
            int baudRate = 19200,
            byte stationId = 1,
            Parity parity = Parity.None,
            int dataBits = 8,
            StopBits stopBits = StopBits.Two,
            bool autoReconnect = true)
            : base(portName, baudRate, stationId, parity, dataBits, stopBits, autoReconnect)
        {
        }
    }
}

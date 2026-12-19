using System;
using System.Globalization;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NWPLC.PlcLib.Idec;

namespace NWPLC
{
    /// <summary>
    /// Abstract base class for IDEC PLC client (supports Port 502 Modbus TCP and Port 2101 IDEC Maintenance ASCII).
    /// </summary>
    public abstract class NWIdecBase : PlcClientBase
    {
        private readonly object _syncLock = new object();
        private readonly SemaphoreSlim _asyncLock = new SemaphoreSlim(1, 1);
        private TcpClient? _tcpClient;
        private NetworkStream? _networkStream;

        /// <summary>
        /// IP address of the IDEC PLC.
        /// </summary>
        public string IpAddress { get; set; } = "192.168.0.1";

        /// <summary>
        /// Communication port number (Default: 502 for Modbus TCP or 2101 for IDEC Maintenance Protocol).
        /// </summary>
        public int Port { get; set; } = 502;

        /// <summary>
        /// Active IDEC PLC model (FC6A, MicroSmart, or Micro).
        /// </summary>
        public abstract IdecPlcModel Model { get; }

        /// <inheritdoc/>
        public override bool IsConnected
        {
            get
            {
                if (_tcpClient == null)
                {
                    return false;
                }
                if (_tcpClient.Client == null)
                {
                    return false;
                }
                return _tcpClient.Connected;
            }
        }

        /// <summary>
        /// Base constructor to initialize IDEC connection parameters (AutoReconnect default: false).
        /// </summary>
        protected NWIdecBase(string ipAddress = "192.168.0.1", int port = 502, byte stationId = 1, bool autoReconnect = false)
        {
            IpAddress = ipAddress;
            Port = port;
            SlaveId = stationId;
            AutoReconnect = autoReconnect;
            ByteOrder = EndianFormat.CDAB;
        }

        #region Connection Management

        /// <inheritdoc/>
        public override PlcResult Connect()
        {
            lock (_syncLock)
            {
                return ConnectCoreSync();
            }
        }

        private PlcResult ConnectCoreSync()
        {
            try
            {
                DisconnectInternal();

                TcpClient client = new TcpClient();
                IAsyncResult ar = client.BeginConnect(IpAddress, Port, null, null);
                bool success = ar.AsyncWaitHandle.WaitOne(ConnectTimeout);

                if (!success)
                {
                    client.Close();
                    return PlcResult.Fail("Koneksi ke PLC IDEC di " + IpAddress + ":" + Port + " melebihi batas waktu (timeout " + ConnectTimeout + " ms).", PlcErrorCode.ConnectionTimeout);
                }

                client.EndConnect(ar);
                client.ReceiveTimeout = ReceiveTimeout;
                client.SendTimeout = ReceiveTimeout;

                _tcpClient = client;
                _networkStream = client.GetStream();

                return PlcResult.Ok();
            }
            catch (Exception ex)
            {
                DisconnectInternal();
                return PlcResult.Fail("Gagal menghubungkan ke PLC IDEC: " + ex.Message, PlcErrorCode.ConnectionFailed);
            }
        }

        /// <inheritdoc/>
        public override async Task<PlcResult> ConnectAsync()
        {
            await _asyncLock.WaitAsync().ConfigureAwait(false);
            try
            {
                return await ConnectCoreAsync().ConfigureAwait(false);
            }
            finally
            {
                _asyncLock.Release();
            }
        }

        private async Task<PlcResult> ConnectCoreAsync()
        {
            try
            {
                DisconnectInternal();

                TcpClient client = new TcpClient();
                using (CancellationTokenSource cts = new CancellationTokenSource(ConnectTimeout))
                {
#if NET6_0_OR_GREATER
                    await client.ConnectAsync(IpAddress, Port, cts.Token).ConfigureAwait(false);
#else
                    Task connectTask = client.ConnectAsync(IpAddress, Port);
                    Task timeoutTask = Task.Delay(ConnectTimeout, cts.Token);
                    Task completedTask = await Task.WhenAny(connectTask, timeoutTask).ConfigureAwait(false);

                    if (completedTask != connectTask)
                    {
                        client.Close();
                        return PlcResult.Fail("Koneksi async ke PLC IDEC di " + IpAddress + ":" + Port + " melebihi batas waktu (timeout).", PlcErrorCode.ConnectionTimeout);
                    }
                    await connectTask.ConfigureAwait(false);
#endif
                }

                client.ReceiveTimeout = ReceiveTimeout;
                client.SendTimeout = ReceiveTimeout;

                _tcpClient = client;
                _networkStream = client.GetStream();

                return PlcResult.Ok();
            }
            catch (Exception ex)
            {
                DisconnectInternal();
                return PlcResult.Fail("Gagal menghubungkan async ke PLC IDEC: " + ex.Message, PlcErrorCode.ConnectionFailed);
            }
        }

        /// <inheritdoc/>
        public override void Disconnect()
        {
            lock (_syncLock)
            {
                DisconnectInternal();
            }
        }

        private void DisconnectInternal()
        {
            if (_networkStream != null)
            {
                try
                {
                    _networkStream.Dispose();
                }
                catch
                {
                }
                _networkStream = null;
            }

            if (_tcpClient != null)
            {
                try
                {
                    _tcpClient.Close();
                }
                catch
                {
                }
                _tcpClient = null;
            }
        }

        #endregion

        #region Socket Transmission

        private static bool IsConnectionLostError(int errorCode)
        {
            if (errorCode == -101 || errorCode == -103 || errorCode == -104 || errorCode == -105)
            {
                return true;
            }
            return false;
        }

        /// <summary>
        /// Sends a request packet and receives a response synchronously.
        /// </summary>
        protected virtual PlcResult<byte[]> SendAndReceive(byte[] request)
        {
            lock (_syncLock)
            {
                if (!IsConnected)
                {
                    if (!AutoReconnect)
                    {
                        return PlcResult.Fail<byte[]>("Tidak terhubung ke PLC IDEC di " + IpAddress + ":" + Port + ". Silakan panggil Connect() terlebih dahulu.", PlcErrorCode.NotConnected);
                    }

                    PlcResult connResult = ConnectCoreSync();
                    if (!connResult.IsSuccess)
                    {
                        return PlcResult.Fail<byte[]>(connResult.ErrorMessage, connResult.ErrorCode);
                    }
                }

                PlcResult<byte[]> firstResult = TransmitOnce(request);
                if (firstResult.IsSuccess)
                {
                    return firstResult;
                }

                if (!AutoReconnect || !IsConnectionLostError(firstResult.ErrorCode))
                {
                    return firstResult;
                }

                PlcResult reconnectResult = ConnectCoreSync();
                if (!reconnectResult.IsSuccess)
                {
                    return PlcResult.Fail<byte[]>("Koneksi ke PLC IDEC terputus dan gagal tersambung ulang: " + reconnectResult.ErrorMessage, reconnectResult.ErrorCode);
                }

                return TransmitOnce(request);
            }
        }

        private PlcResult<byte[]> TransmitOnce(byte[] request)
        {
            try
            {
                if (_networkStream == null)
                {
                    return PlcResult.Fail<byte[]>("NetworkStream belum terinisialisasi.", PlcErrorCode.NotConnected);
                }

                while (_networkStream.DataAvailable)
                {
                    _networkStream.ReadByte();
                }

                _networkStream.Write(request, 0, request.Length);
                _networkStream.Flush();

                byte[] buffer = new byte[2048];
                int bytesRead = _networkStream.Read(buffer, 0, buffer.Length);

                if (bytesRead <= 0)
                {
                    DisconnectInternal();
                    return PlcResult.Fail<byte[]>("Koneksi terputus saat membaca respon dari PLC IDEC.", PlcErrorCode.ConnectionLost);
                }

                byte[] response = new byte[bytesRead];
                Array.Copy(buffer, 0, response, 0, bytesRead);
                return PlcResult.Ok(response);
            }
            catch (Exception ex)
            {
                DisconnectInternal();
                return PlcResult.Fail<byte[]>("Terjadi kesalahan transmisi data dengan PLC IDEC: " + ex.Message, PlcErrorCode.CommunicationError);
            }
        }

        /// <summary>
        /// Sends a request packet and receives a response asynchronously.
        /// </summary>
        protected virtual async Task<PlcResult<byte[]>> SendAndReceiveAsync(byte[] request)
        {
            await _asyncLock.WaitAsync().ConfigureAwait(false);
            try
            {
                if (!IsConnected)
                {
                    if (!AutoReconnect)
                    {
                        return PlcResult.Fail<byte[]>("Tidak terhubung ke PLC IDEC di " + IpAddress + ":" + Port + ". Silakan panggil ConnectAsync() terlebih dahulu.", PlcErrorCode.NotConnected);
                    }

                    PlcResult connResult = await ConnectCoreAsync().ConfigureAwait(false);
                    if (!connResult.IsSuccess)
                    {
                        return PlcResult.Fail<byte[]>(connResult.ErrorMessage, connResult.ErrorCode);
                    }
                }

                PlcResult<byte[]> firstResult = await TransmitOnceAsync(request).ConfigureAwait(false);
                if (firstResult.IsSuccess)
                {
                    return firstResult;
                }

                if (!AutoReconnect || !IsConnectionLostError(firstResult.ErrorCode))
                {
                    return firstResult;
                }

                PlcResult reconnectResult = await ConnectCoreAsync().ConfigureAwait(false);
                if (!reconnectResult.IsSuccess)
                {
                    return PlcResult.Fail<byte[]>("Koneksi ke PLC IDEC terputus dan gagal tersambung ulang: " + reconnectResult.ErrorMessage, reconnectResult.ErrorCode);
                }

                return await TransmitOnceAsync(request).ConfigureAwait(false);
            }
            finally
            {
                _asyncLock.Release();
            }
        }

        private async Task<PlcResult<byte[]>> TransmitOnceAsync(byte[] request)
        {
            try
            {
                NetworkStream? stream = _networkStream;
                if (stream == null)
                {
                    return PlcResult.Fail<byte[]>("NetworkStream belum terinisialisasi.", PlcErrorCode.NotConnected);
                }

                using (CancellationTokenSource cts = new CancellationTokenSource(ReceiveTimeout))
                {
                    try
                    {
                        while (stream.DataAvailable)
                        {
                            stream.ReadByte();
                        }

                        await stream.WriteAsync(request, 0, request.Length, cts.Token).ConfigureAwait(false);
                        await stream.FlushAsync(cts.Token).ConfigureAwait(false);

                        byte[] buffer = new byte[2048];
                        Task<int> readTask = stream.ReadAsync(buffer, 0, buffer.Length, cts.Token);
                        Task timeoutTask = Task.Delay(ReceiveTimeout, cts.Token);
                        Task completedTask = await Task.WhenAny(readTask, timeoutTask).ConfigureAwait(false);

                        if (completedTask != readTask)
                        {
                            DisconnectInternal();
                            return PlcResult.Fail<byte[]>("Waktu tunggu respon (timeout) habis saat berkomunikasi async dengan PLC IDEC (" + ReceiveTimeout + " ms).", PlcErrorCode.ReceiveTimeout);
                        }

                        int bytesRead = await readTask.ConfigureAwait(false);
                        if (bytesRead <= 0)
                        {
                            DisconnectInternal();
                            return PlcResult.Fail<byte[]>("Koneksi terputus saat membaca respon async dari PLC IDEC.", PlcErrorCode.ConnectionLost);
                        }

                        byte[] response = new byte[bytesRead];
                        Array.Copy(buffer, 0, response, 0, bytesRead);
                        return PlcResult.Ok(response);
                    }
                    catch (OperationCanceledException)
                    {
                        DisconnectInternal();
                        return PlcResult.Fail<byte[]>("Waktu tunggu respon (timeout) habis saat berkomunikasi async dengan PLC IDEC (" + ReceiveTimeout + " ms).", PlcErrorCode.ReceiveTimeout);
                    }
                }
            }
            catch (Exception ex)
            {
                DisconnectInternal();
                return PlcResult.Fail<byte[]>("Terjadi kesalahan transmisi data async dengan PLC IDEC: " + ex.Message, PlcErrorCode.CommunicationError);
            }
        }

        #endregion

        #region IPlcClient Primitive Overrides (ReadWords, WriteWords, ReadBool, WriteBool)

        private byte ResolveEffectiveStation(IdecAddress addr, byte? explicitSlaveId)
        {
            if (explicitSlaveId.HasValue)
            {
                return explicitSlaveId.Value;
            }

            if (addr.StationIdOverride.HasValue)
            {
                return addr.StationIdOverride.Value;
            }

            return SlaveId;
        }

        /// <inheritdoc/>
        public override PlcResult<ushort[]> ReadWords(string address, ushort quantity, byte? slaveId = null)
        {
            IdecAddress addr;
            try
            {
                addr = IdecAddress.Parse(address, Model);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<ushort[]>("Alamat PLC tidak valid: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (quantity == 0)
            {
                return PlcResult.Fail<ushort[]>("Jumlah pembacaan word harus lebih besar dari 0.", PlcErrorCode.InvalidQuantity);
            }

            byte targetStation = ResolveEffectiveStation(addr, slaveId);

            if (Port == 502)
            {
                ushort txId = IdecModbusProtocol.NextTransactionId();
                byte fc;
                ushort startAddr;
                IdecModbusProtocol.MapAddressToModbus(addr, out fc, out startAddr);

                byte[] req = IdecModbusProtocol.BuildModbusReadFrame(txId, targetStation, fc, startAddr, quantity);
                PlcResult<byte[]> netRes = SendAndReceive(req);

                if (!netRes.IsSuccess || netRes.Data == null)
                {
                    return PlcResult.Fail<ushort[]>(netRes.ErrorMessage, netRes.ErrorCode);
                }

                byte[] resp = netRes.Data;
                if (resp.Length < 9)
                {
                    return PlcResult.Fail<ushort[]>("Ukuran paket respon Modbus TCP terlalu pendek.", PlcErrorCode.InvalidResponse);
                }

                if ((resp[7] & 0x80) != 0)
                {
                    byte errCode = resp[8];
                    return PlcResult.Fail<ushort[]>("PLC IDEC mengembalikan Modbus Exception Code: " + errCode, PlcErrorCode.ProtocolError);
                }

                byte byteCount = resp[8];
                int actualWords = byteCount / 2;
                ushort[] words = new ushort[actualWords];

                for (int i = 0; i < actualWords; i++)
                {
                    int offset = 9 + (i * 2);
                    words[i] = (ushort)((resp[offset] << 8) | resp[offset + 1]);
                }

                return PlcResult.Ok(words);
            }
            else
            {
                byte[] req = IdecMaintenanceProtocol.BuildReadWordFrame(targetStation, addr, quantity);
                PlcResult<byte[]> netRes = SendAndReceive(req);

                if (!netRes.IsSuccess || netRes.Data == null)
                {
                    return PlcResult.Fail<ushort[]>(netRes.ErrorMessage, netRes.ErrorCode);
                }

                return IdecMaintenanceProtocol.ParseReadWordResponse(netRes.Data, netRes.Data.Length, quantity);
            }
        }

        /// <inheritdoc/>
        public override async Task<PlcResult<ushort[]>> ReadWordsAsync(string address, ushort quantity, byte? slaveId = null)
        {
            IdecAddress addr;
            try
            {
                addr = IdecAddress.Parse(address, Model);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<ushort[]>("Alamat PLC tidak valid: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (quantity == 0)
            {
                return PlcResult.Fail<ushort[]>("Jumlah pembacaan word harus lebih besar dari 0.", PlcErrorCode.InvalidQuantity);
            }

            byte targetStation = ResolveEffectiveStation(addr, slaveId);

            if (Port == 502)
            {
                ushort txId = IdecModbusProtocol.NextTransactionId();
                byte fc;
                ushort startAddr;
                IdecModbusProtocol.MapAddressToModbus(addr, out fc, out startAddr);

                byte[] req = IdecModbusProtocol.BuildModbusReadFrame(txId, targetStation, fc, startAddr, quantity);
                PlcResult<byte[]> netRes = await SendAndReceiveAsync(req).ConfigureAwait(false);

                if (!netRes.IsSuccess || netRes.Data == null)
                {
                    return PlcResult.Fail<ushort[]>(netRes.ErrorMessage, netRes.ErrorCode);
                }

                byte[] resp = netRes.Data;
                if (resp.Length < 9)
                {
                    return PlcResult.Fail<ushort[]>("Ukuran paket respon Modbus TCP async terlalu pendek.", PlcErrorCode.InvalidResponse);
                }

                if ((resp[7] & 0x80) != 0)
                {
                    byte errCode = resp[8];
                    return PlcResult.Fail<ushort[]>("PLC IDEC mengembalikan Modbus Exception Code: " + errCode, PlcErrorCode.ProtocolError);
                }

                byte byteCount = resp[8];
                int actualWords = byteCount / 2;
                ushort[] words = new ushort[actualWords];

                for (int i = 0; i < actualWords; i++)
                {
                    int offset = 9 + (i * 2);
                    words[i] = (ushort)((resp[offset] << 8) | resp[offset + 1]);
                }

                return PlcResult.Ok(words);
            }
            else
            {
                byte[] req = IdecMaintenanceProtocol.BuildReadWordFrame(targetStation, addr, quantity);
                PlcResult<byte[]> netRes = await SendAndReceiveAsync(req).ConfigureAwait(false);

                if (!netRes.IsSuccess || netRes.Data == null)
                {
                    return PlcResult.Fail<ushort[]>(netRes.ErrorMessage, netRes.ErrorCode);
                }

                return IdecMaintenanceProtocol.ParseReadWordResponse(netRes.Data, netRes.Data.Length, quantity);
            }
        }

        /// <inheritdoc/>
        public override PlcResult WriteWords(string address, ushort[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Array data values yang akan ditulis tidak boleh kosong.", PlcErrorCode.InvalidValue);
            }

            IdecAddress addr;
            try
            {
                addr = IdecAddress.Parse(address, Model);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Alamat PLC tidak valid: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            byte targetStation = ResolveEffectiveStation(addr, slaveId);

            if (Port == 502)
            {
                ushort txId = IdecModbusProtocol.NextTransactionId();
                byte fc;
                ushort startAddr;
                IdecModbusProtocol.MapAddressToModbus(addr, out fc, out startAddr);

                byte[] req = IdecModbusProtocol.BuildModbusWriteRegistersFrame(txId, targetStation, startAddr, values);
                PlcResult<byte[]> netRes = SendAndReceive(req);

                if (!netRes.IsSuccess || netRes.Data == null)
                {
                    return PlcResult.Fail(netRes.ErrorMessage, netRes.ErrorCode);
                }

                byte[] resp = netRes.Data;
                if (resp.Length >= 9 && (resp[7] & 0x80) != 0)
                {
                    return PlcResult.Fail("PLC IDEC mengembalikan Modbus Exception saat menulis: " + resp[8], PlcErrorCode.ProtocolError);
                }

                return PlcResult.Ok();
            }
            else
            {
                byte[] req = IdecMaintenanceProtocol.BuildWriteWordFrame(targetStation, addr, values);
                PlcResult<byte[]> netRes = SendAndReceive(req);

                if (!netRes.IsSuccess || netRes.Data == null)
                {
                    return PlcResult.Fail(netRes.ErrorMessage, netRes.ErrorCode);
                }

                return PlcResult.Ok();
            }
        }

        /// <inheritdoc/>
        public override async Task<PlcResult> WriteWordsAsync(string address, ushort[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Array data values yang akan ditulis tidak boleh kosong.", PlcErrorCode.InvalidValue);
            }

            IdecAddress addr;
            try
            {
                addr = IdecAddress.Parse(address, Model);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Alamat PLC tidak valid: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            byte targetStation = ResolveEffectiveStation(addr, slaveId);

            if (Port == 502)
            {
                ushort txId = IdecModbusProtocol.NextTransactionId();
                byte fc;
                ushort startAddr;
                IdecModbusProtocol.MapAddressToModbus(addr, out fc, out startAddr);

                byte[] req = IdecModbusProtocol.BuildModbusWriteRegistersFrame(txId, targetStation, startAddr, values);
                PlcResult<byte[]> netRes = await SendAndReceiveAsync(req).ConfigureAwait(false);

                if (!netRes.IsSuccess || netRes.Data == null)
                {
                    return PlcResult.Fail(netRes.ErrorMessage, netRes.ErrorCode);
                }

                byte[] resp = netRes.Data;
                if (resp.Length >= 9 && (resp[7] & 0x80) != 0)
                {
                    return PlcResult.Fail("PLC IDEC mengembalikan Modbus Exception saat menulis async: " + resp[8], PlcErrorCode.ProtocolError);
                }

                return PlcResult.Ok();
            }
            else
            {
                byte[] req = IdecMaintenanceProtocol.BuildWriteWordFrame(targetStation, addr, values);
                PlcResult<byte[]> netRes = await SendAndReceiveAsync(req).ConfigureAwait(false);

                if (!netRes.IsSuccess || netRes.Data == null)
                {
                    return PlcResult.Fail(netRes.ErrorMessage, netRes.ErrorCode);
                }

                return PlcResult.Ok();
            }
        }

        /// <inheritdoc/>
        public override PlcResult<bool> ReadBool(string address, byte? slaveId = null)
        {
            IdecAddress addr;
            try
            {
                addr = IdecAddress.Parse(address, Model);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<bool>("Alamat bit tidak valid: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            byte targetStation = ResolveEffectiveStation(addr, slaveId);

            if (addr.DeviceType == IdecDeviceType.DataRegisterBit)
            {
                PlcResult<ushort[]> regRes = ReadWords("D" + addr.AddressNumber, 1, targetStation);
                if (!regRes.IsSuccess)
                {
                    return PlcResult.Fail<bool>(regRes.ErrorMessage, regRes.ErrorCode);
                }

                int mask = 1 << addr.BitIndex;
                bool isSet = (regRes.Data[0] & mask) != 0;
                return PlcResult.Ok(isSet);
            }

            if (Port == 502)
            {
                ushort txId = IdecModbusProtocol.NextTransactionId();
                byte fc;
                ushort startAddr;
                IdecModbusProtocol.MapAddressToModbus(addr, out fc, out startAddr);

                byte[] req = IdecModbusProtocol.BuildModbusReadFrame(txId, targetStation, fc, startAddr, 1);
                PlcResult<byte[]> netRes = SendAndReceive(req);

                if (!netRes.IsSuccess || netRes.Data == null)
                {
                    return PlcResult.Fail<bool>(netRes.ErrorMessage, netRes.ErrorCode);
                }

                byte[] resp = netRes.Data;
                if (resp.Length < 10)
                {
                    return PlcResult.Fail<bool>("Respon baca bit Modbus TCP terlalu pendek.", PlcErrorCode.InvalidResponse);
                }

                if ((resp[7] & 0x80) != 0)
                {
                    return PlcResult.Fail<bool>("PLC IDEC mengembalikan exception Modbus: " + resp[8], PlcErrorCode.ProtocolError);
                }

                bool bitVal = (resp[9] & 0x01) != 0;
                return PlcResult.Ok(bitVal);
            }
            else
            {
                byte[] req = IdecMaintenanceProtocol.BuildReadBitFrame(targetStation, addr, 1);
                PlcResult<byte[]> netRes = SendAndReceive(req);

                if (!netRes.IsSuccess || netRes.Data == null)
                {
                    return PlcResult.Fail<bool>(netRes.ErrorMessage, netRes.ErrorCode);
                }

                byte[] resp = netRes.Data;
                if (resp.Length >= 6 && resp[0] == IdecMaintenanceProtocol.ACK)
                {
                    if (resp[3] == '0' && resp.Length >= 7)
                    {
                        string hexStr = Encoding.ASCII.GetString(resp, 4, 2);
                        int val;
                        if (int.TryParse(hexStr, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out val))
                        {
                            return PlcResult.Ok(val != 0);
                        }
                    }
                    else if (resp[3] == '2')
                    {
                        return PlcResult.Fail<bool>("PLC IDEC mengembalikan status error saat membaca bit: " + address, PlcErrorCode.ProtocolError);
                    }
                }
                else if (resp.Length > 0 && resp[0] == IdecMaintenanceProtocol.NAK)
                {
                    return PlcResult.Fail<bool>("PLC IDEC menolak perintah baca bit (NAK) untuk alamat: " + address, PlcErrorCode.ProtocolError);
                }

                string text = Encoding.ASCII.GetString(resp);
                return PlcResult.Ok(text.Contains("1"));
            }
        }

        /// <inheritdoc/>
        public override async Task<PlcResult<bool>> ReadBoolAsync(string address, byte? slaveId = null)
        {
            IdecAddress addr;
            try
            {
                addr = IdecAddress.Parse(address, Model);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<bool>("Alamat bit tidak valid: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            byte targetStation = ResolveEffectiveStation(addr, slaveId);

            if (addr.DeviceType == IdecDeviceType.DataRegisterBit)
            {
                PlcResult<ushort[]> regRes = await ReadWordsAsync("D" + addr.AddressNumber, 1, targetStation).ConfigureAwait(false);
                if (!regRes.IsSuccess)
                {
                    return PlcResult.Fail<bool>(regRes.ErrorMessage, regRes.ErrorCode);
                }

                int mask = 1 << addr.BitIndex;
                bool isSet = (regRes.Data[0] & mask) != 0;
                return PlcResult.Ok(isSet);
            }

            if (Port == 502)
            {
                ushort txId = IdecModbusProtocol.NextTransactionId();
                byte fc;
                ushort startAddr;
                IdecModbusProtocol.MapAddressToModbus(addr, out fc, out startAddr);

                byte[] req = IdecModbusProtocol.BuildModbusReadFrame(txId, targetStation, fc, startAddr, 1);
                PlcResult<byte[]> netRes = await SendAndReceiveAsync(req).ConfigureAwait(false);

                if (!netRes.IsSuccess || netRes.Data == null)
                {
                    return PlcResult.Fail<bool>(netRes.ErrorMessage, netRes.ErrorCode);
                }

                byte[] resp = netRes.Data;
                if (resp.Length < 10)
                {
                    return PlcResult.Fail<bool>("Respon baca bit Modbus TCP async terlalu pendek.", PlcErrorCode.InvalidResponse);
                }

                if ((resp[7] & 0x80) != 0)
                {
                    return PlcResult.Fail<bool>("PLC IDEC mengembalikan exception Modbus: " + resp[8], PlcErrorCode.ProtocolError);
                }

                bool bitVal = (resp[9] & 0x01) != 0;
                return PlcResult.Ok(bitVal);
            }
            else
            {
                byte[] req = IdecMaintenanceProtocol.BuildReadBitFrame(targetStation, addr, 1);
                PlcResult<byte[]> netRes = await SendAndReceiveAsync(req).ConfigureAwait(false);

                if (!netRes.IsSuccess || netRes.Data == null)
                {
                    return PlcResult.Fail<bool>(netRes.ErrorMessage, netRes.ErrorCode);
                }

                byte[] resp = netRes.Data;
                if (resp.Length >= 6 && resp[0] == IdecMaintenanceProtocol.ACK)
                {
                    if (resp[3] == '0' && resp.Length >= 7)
                    {
                        string hexStr = Encoding.ASCII.GetString(resp, 4, 2);
                        int val;
                        if (int.TryParse(hexStr, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out val))
                        {
                            return PlcResult.Ok(val != 0);
                        }
                    }
                    else if (resp[3] == '2')
                    {
                        return PlcResult.Fail<bool>("PLC IDEC mengembalikan status error saat membaca bit: " + address, PlcErrorCode.ProtocolError);
                    }
                }
                else if (resp.Length > 0 && resp[0] == IdecMaintenanceProtocol.NAK)
                {
                    return PlcResult.Fail<bool>("PLC IDEC menolak perintah baca bit (NAK) untuk alamat: " + address, PlcErrorCode.ProtocolError);
                }

                string text = Encoding.ASCII.GetString(resp);
                return PlcResult.Ok(text.Contains("1"));
            }
        }

        /// <inheritdoc/>
        public override PlcResult<bool[]> ReadBool(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<bool[]>("Quantity harus lebih besar dari 0.", PlcErrorCode.InvalidQuantity);
            }

            IdecAddress addr;
            try
            {
                addr = IdecAddress.Parse(address, Model);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<bool[]>("Alamat bit tidak valid: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            byte targetStation = ResolveEffectiveStation(addr, slaveId);

            if (addr.DeviceType == IdecDeviceType.DataRegisterBit)
            {
                int totalBits = addr.BitIndex + quantity;
                ushort wordCount = (ushort)((totalBits + 15) / 16);
                PlcResult<ushort[]> wordRes = ReadWords("D" + addr.AddressNumber, wordCount, targetStation);
                if (!wordRes.IsSuccess)
                {
                    return PlcResult.Fail<bool[]>(wordRes.ErrorMessage, wordRes.ErrorCode);
                }

                bool[] bits = new bool[quantity];
                for (int i = 0; i < quantity; i++)
                {
                    int linearBit = addr.BitIndex + i;
                    bits[i] = ((wordRes.Data[linearBit / 16] >> (linearBit % 16)) & 1) != 0;
                }
                return PlcResult.Ok(bits);
            }

            if (Port == 502)
            {
                ushort txId = IdecModbusProtocol.NextTransactionId();
                byte fc;
                ushort startAddr;
                IdecModbusProtocol.MapAddressToModbus(addr, out fc, out startAddr);

                byte[] req = IdecModbusProtocol.BuildModbusReadFrame(txId, targetStation, fc, startAddr, quantity);
                PlcResult<byte[]> netRes = SendAndReceive(req);

                if (!netRes.IsSuccess || netRes.Data == null)
                {
                    return PlcResult.Fail<bool[]>(netRes.ErrorMessage, netRes.ErrorCode);
                }

                byte[] resp = netRes.Data;
                if (resp.Length < 9)
                {
                    return PlcResult.Fail<bool[]>("Respon baca bit Modbus TCP terlalu pendek.", PlcErrorCode.InvalidResponse);
                }

                if ((resp[7] & 0x80) != 0)
                {
                    return PlcResult.Fail<bool[]>("PLC IDEC mengembalikan exception Modbus: " + resp[8], PlcErrorCode.ProtocolError);
                }

                bool[] results = new bool[quantity];
                for (int i = 0; i < quantity; i++)
                {
                    int byteIdx = 9 + (i / 8);
                    int bitIdx = i % 8;
                    if (byteIdx < resp.Length)
                    {
                        results[i] = ((resp[byteIdx] >> bitIdx) & 1) != 0;
                    }
                }
                return PlcResult.Ok(results);
            }
            else
            {
                bool[] results = new bool[quantity];
                for (int i = 0; i < quantity; i++)
                {
                    string itemAddr;
                    if (addr.DeviceType == IdecDeviceType.Input || addr.DeviceType == IdecDeviceType.Output)
                    {
                        itemAddr = addr.ProtocolCode + Convert.ToString(addr.AddressNumber + i, 8);
                    }
                    else
                    {
                        itemAddr = addr.ProtocolCode + (addr.AddressNumber + i).ToString();
                    }

                    PlcResult<bool> single = ReadBool(itemAddr, targetStation);
                    if (!single.IsSuccess)
                    {
                        return PlcResult.Fail<bool[]>(single.ErrorMessage, single.ErrorCode);
                    }
                    results[i] = single.Data;
                }
                return PlcResult.Ok(results);
            }
        }

        /// <inheritdoc/>
        public override async Task<PlcResult<bool[]>> ReadBoolAsync(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<bool[]>("Quantity harus lebih besar dari 0.", PlcErrorCode.InvalidQuantity);
            }

            IdecAddress addr;
            try
            {
                addr = IdecAddress.Parse(address, Model);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<bool[]>("Alamat bit tidak valid: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            byte targetStation = ResolveEffectiveStation(addr, slaveId);

            if (addr.DeviceType == IdecDeviceType.DataRegisterBit)
            {
                int totalBits = addr.BitIndex + quantity;
                ushort wordCount = (ushort)((totalBits + 15) / 16);
                PlcResult<ushort[]> wordRes = await ReadWordsAsync("D" + addr.AddressNumber, wordCount, targetStation).ConfigureAwait(false);
                if (!wordRes.IsSuccess)
                {
                    return PlcResult.Fail<bool[]>(wordRes.ErrorMessage, wordRes.ErrorCode);
                }

                bool[] bits = new bool[quantity];
                for (int i = 0; i < quantity; i++)
                {
                    int linearBit = addr.BitIndex + i;
                    bits[i] = ((wordRes.Data[linearBit / 16] >> (linearBit % 16)) & 1) != 0;
                }
                return PlcResult.Ok(bits);
            }

            if (Port == 502)
            {
                ushort txId = IdecModbusProtocol.NextTransactionId();
                byte fc;
                ushort startAddr;
                IdecModbusProtocol.MapAddressToModbus(addr, out fc, out startAddr);

                byte[] req = IdecModbusProtocol.BuildModbusReadFrame(txId, targetStation, fc, startAddr, quantity);
                PlcResult<byte[]> netRes = await SendAndReceiveAsync(req).ConfigureAwait(false);

                if (!netRes.IsSuccess || netRes.Data == null)
                {
                    return PlcResult.Fail<bool[]>(netRes.ErrorMessage, netRes.ErrorCode);
                }

                byte[] resp = netRes.Data;
                if (resp.Length < 9)
                {
                    return PlcResult.Fail<bool[]>("Respon baca bit Modbus TCP async terlalu pendek.", PlcErrorCode.InvalidResponse);
                }

                if ((resp[7] & 0x80) != 0)
                {
                    return PlcResult.Fail<bool[]>("PLC IDEC mengembalikan exception Modbus: " + resp[8], PlcErrorCode.ProtocolError);
                }

                bool[] results = new bool[quantity];
                for (int i = 0; i < quantity; i++)
                {
                    int byteIdx = 9 + (i / 8);
                    int bitIdx = i % 8;
                    if (byteIdx < resp.Length)
                    {
                        results[i] = ((resp[byteIdx] >> bitIdx) & 1) != 0;
                    }
                }
                return PlcResult.Ok(results);
            }
            else
            {
                bool[] results = new bool[quantity];
                for (int i = 0; i < quantity; i++)
                {
                    string itemAddr;
                    if (addr.DeviceType == IdecDeviceType.Input || addr.DeviceType == IdecDeviceType.Output)
                    {
                        itemAddr = addr.ProtocolCode + Convert.ToString(addr.AddressNumber + i, 8);
                    }
                    else
                    {
                        itemAddr = addr.ProtocolCode + (addr.AddressNumber + i).ToString();
                    }

                    PlcResult<bool> single = await ReadBoolAsync(itemAddr, targetStation).ConfigureAwait(false);
                    if (!single.IsSuccess)
                    {
                        return PlcResult.Fail<bool[]>(single.ErrorMessage, single.ErrorCode);
                    }
                    results[i] = single.Data;
                }
                return PlcResult.Ok(results);
            }
        }

        /// <inheritdoc/>
        public override PlcResult WriteBool(string address, bool value, byte? slaveId = null)
        {
            IdecAddress addr;
            try
            {
                addr = IdecAddress.Parse(address, Model);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Alamat bit tidak valid: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            byte targetStation = ResolveEffectiveStation(addr, slaveId);

            if (addr.DeviceType == IdecDeviceType.DataRegisterBit)
            {
                string regAddr = "D" + addr.AddressNumber;
                PlcResult<ushort[]> readRes = ReadWords(regAddr, 1, targetStation);
                if (!readRes.IsSuccess)
                {
                    return PlcResult.Fail("Gagal membaca register dasar sebelum menulis bit: " + readRes.ErrorMessage, readRes.ErrorCode);
                }

                ushort current = readRes.Data[0];
                int mask = 1 << addr.BitIndex;
                ushort modified;

                if (value)
                {
                    modified = (ushort)(current | mask);
                }
                else
                {
                    modified = (ushort)(current & ~mask);
                }

                return WriteWords(regAddr, new ushort[] { modified }, targetStation);
            }

            if (Port == 502)
            {
                ushort txId = IdecModbusProtocol.NextTransactionId();
                byte fc;
                ushort startAddr;
                IdecModbusProtocol.MapAddressToModbus(addr, out fc, out startAddr);

                byte[] req = IdecModbusProtocol.BuildModbusWriteSingleCoilFrame(txId, targetStation, startAddr, value);
                PlcResult<byte[]> netRes = SendAndReceive(req);

                if (!netRes.IsSuccess || netRes.Data == null)
                {
                    return PlcResult.Fail(netRes.ErrorMessage, netRes.ErrorCode);
                }

                byte[] resp = netRes.Data;
                if (resp.Length >= 9 && (resp[7] & 0x80) != 0)
                {
                    return PlcResult.Fail("PLC IDEC mengembalikan exception Modbus saat menulis bit: " + resp[8], PlcErrorCode.ProtocolError);
                }

                return PlcResult.Ok();
            }
            else
            {
                byte[] req = IdecMaintenanceProtocol.BuildWriteBitFrame(targetStation, addr, value);
                PlcResult<byte[]> netRes = SendAndReceive(req);

                if (!netRes.IsSuccess || netRes.Data == null)
                {
                    return PlcResult.Fail(netRes.ErrorMessage, netRes.ErrorCode);
                }

                return PlcResult.Ok();
            }
        }

        /// <inheritdoc/>
        public override async Task<PlcResult> WriteBoolAsync(string address, bool value, byte? slaveId = null)
        {
            IdecAddress addr;
            try
            {
                addr = IdecAddress.Parse(address, Model);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Alamat bit tidak valid: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            byte targetStation = ResolveEffectiveStation(addr, slaveId);

            if (addr.DeviceType == IdecDeviceType.DataRegisterBit)
            {
                string regAddr = "D" + addr.AddressNumber;
                PlcResult<ushort[]> readRes = await ReadWordsAsync(regAddr, 1, targetStation).ConfigureAwait(false);
                if (!readRes.IsSuccess)
                {
                    return PlcResult.Fail("Gagal membaca register dasar sebelum menulis bit: " + readRes.ErrorMessage, readRes.ErrorCode);
                }

                ushort current = readRes.Data[0];
                int mask = 1 << addr.BitIndex;
                ushort modified;

                if (value)
                {
                    modified = (ushort)(current | mask);
                }
                else
                {
                    modified = (ushort)(current & ~mask);
                }

                return await WriteWordsAsync(regAddr, new ushort[] { modified }, targetStation).ConfigureAwait(false);
            }

            if (Port == 502)
            {
                ushort txId = IdecModbusProtocol.NextTransactionId();
                byte fc;
                ushort startAddr;
                IdecModbusProtocol.MapAddressToModbus(addr, out fc, out startAddr);

                byte[] req = IdecModbusProtocol.BuildModbusWriteSingleCoilFrame(txId, targetStation, startAddr, value);
                PlcResult<byte[]> netRes = await SendAndReceiveAsync(req).ConfigureAwait(false);

                if (!netRes.IsSuccess || netRes.Data == null)
                {
                    return PlcResult.Fail(netRes.ErrorMessage, netRes.ErrorCode);
                }

                byte[] resp = netRes.Data;
                if (resp.Length >= 9 && (resp[7] & 0x80) != 0)
                {
                    return PlcResult.Fail("PLC IDEC mengembalikan exception Modbus saat menulis bit async: " + resp[8], PlcErrorCode.ProtocolError);
                }

                return PlcResult.Ok();
            }
            else
            {
                byte[] req = IdecMaintenanceProtocol.BuildWriteBitFrame(targetStation, addr, value);
                PlcResult<byte[]> netRes = await SendAndReceiveAsync(req).ConfigureAwait(false);

                if (!netRes.IsSuccess || netRes.Data == null)
                {
                    return PlcResult.Fail(netRes.ErrorMessage, netRes.ErrorCode);
                }

                return PlcResult.Ok();
            }
        }

        /// <inheritdoc/>
        public override PlcResult WriteBool(string address, bool[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array cannot be null or empty.", PlcErrorCode.InvalidValue);
            }

            if (Port == 502)
            {
                IdecAddress addr;
                try
                {
                    addr = IdecAddress.Parse(address, Model);
                }
                catch (Exception ex)
                {
                    return PlcResult.Fail("Alamat bit tidak valid: " + ex.Message, PlcErrorCode.InvalidAddress);
                }

                if (addr.DeviceType != IdecDeviceType.DataRegisterBit)
                {
                    byte targetStation = ResolveEffectiveStation(addr, slaveId);
                    ushort txId = IdecModbusProtocol.NextTransactionId();
                    byte fc;
                    ushort startAddr;
                    IdecModbusProtocol.MapAddressToModbus(addr, out fc, out startAddr);

                    byte[] req = IdecModbusProtocol.BuildModbusWriteMultipleCoilsFrame(txId, targetStation, startAddr, values);
                    PlcResult<byte[]> netRes = SendAndReceive(req);
                    if (!netRes.IsSuccess || netRes.Data == null)
                    {
                        return PlcResult.Fail(netRes.ErrorMessage, netRes.ErrorCode);
                    }

                    byte[] resp = netRes.Data;
                    if (resp.Length >= 9 && (resp[7] & 0x80) != 0)
                    {
                        return PlcResult.Fail("PLC IDEC mengembalikan exception Modbus saat menulis banyak bit: " + resp[8], PlcErrorCode.ProtocolError);
                    }

                    return PlcResult.Ok();
                }
            }

            return base.WriteBool(address, values, slaveId);
        }

        /// <inheritdoc/>
        public override async Task<PlcResult> WriteBoolAsync(string address, bool[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array cannot be null or empty.", PlcErrorCode.InvalidValue);
            }

            if (Port == 502)
            {
                IdecAddress addr;
                try
                {
                    addr = IdecAddress.Parse(address, Model);
                }
                catch (Exception ex)
                {
                    return PlcResult.Fail("Alamat bit tidak valid: " + ex.Message, PlcErrorCode.InvalidAddress);
                }

                if (addr.DeviceType != IdecDeviceType.DataRegisterBit)
                {
                    byte targetStation = ResolveEffectiveStation(addr, slaveId);
                    ushort txId = IdecModbusProtocol.NextTransactionId();
                    byte fc;
                    ushort startAddr;
                    IdecModbusProtocol.MapAddressToModbus(addr, out fc, out startAddr);

                    byte[] req = IdecModbusProtocol.BuildModbusWriteMultipleCoilsFrame(txId, targetStation, startAddr, values);
                    PlcResult<byte[]> netRes = await SendAndReceiveAsync(req).ConfigureAwait(false);
                    if (!netRes.IsSuccess || netRes.Data == null)
                    {
                        return PlcResult.Fail(netRes.ErrorMessage, netRes.ErrorCode);
                    }

                    byte[] resp = netRes.Data;
                    if (resp.Length >= 9 && (resp[7] & 0x80) != 0)
                    {
                        return PlcResult.Fail("PLC IDEC mengembalikan exception Modbus saat menulis banyak bit async: " + resp[8], PlcErrorCode.ProtocolError);
                    }

                    return PlcResult.Ok();
                }
            }

            return await base.WriteBoolAsync(address, values, slaveId).ConfigureAwait(false);
        }

        #endregion

        /// <inheritdoc/>
        public override void Dispose()
        {
            Disconnect();
            _asyncLock.Dispose();
        }
    }

    /// <summary>
    /// TCP communication client for IDEC MicroSmart FC6A PLC (FC6A All-in-One and FC6A Plus).
    /// </summary>
    public class NWIdecFC6ATcp : NWIdecBase
    {
        /// <inheritdoc/>
        public override IdecPlcModel Model
        {
            get
            {
                return IdecPlcModel.FC6A;
            }
        }

        /// <summary>
        /// Initializes a new instance of <see cref="NWIdecFC6ATcp"/>.
        /// </summary>
        public NWIdecFC6ATcp(string ipAddress = "192.168.0.1", int port = 502, byte stationId = 1, bool autoReconnect = false)
            : base(ipAddress, port, stationId, autoReconnect)
        {
        }
    }

    /// <summary>
    /// TCP communication client for IDEC MicroSmart PLC (FC4A / FC5A Pentra).
    /// </summary>
    public class NWIdecMicroSmartTcp : NWIdecBase
    {
        /// <inheritdoc/>
        public override IdecPlcModel Model
        {
            get
            {
                return IdecPlcModel.MicroSmart;
            }
        }

        /// <summary>
        /// Initializes a new instance of <see cref="NWIdecMicroSmartTcp"/>.
        /// </summary>
        public NWIdecMicroSmartTcp(string ipAddress = "192.168.0.1", int port = 502, byte stationId = 1, bool autoReconnect = false)
            : base(ipAddress, port, stationId, autoReconnect)
        {
        }
    }

    /// <summary>
    /// TCP communication client for legacy IDEC Micro PLC (Micro 1, Micro 3, FA Series).
    /// </summary>
    public class NWIdecMicroTcp : NWIdecBase
    {
        /// <inheritdoc/>
        public override IdecPlcModel Model
        {
            get
            {
                return IdecPlcModel.Micro;
            }
        }

        /// <summary>
        /// Initializes a new instance of <see cref="NWIdecMicroTcp"/>.
        /// </summary>
        public NWIdecMicroTcp(string ipAddress = "192.168.0.1", int port = 502, byte stationId = 1, bool autoReconnect = false)
            : base(ipAddress, port, stationId, autoReconnect)
        {
        }
    }

    /// <summary>
    /// Backward-compatibility alias class for <see cref="NWIdecFC6ATcp"/>.
    /// </summary>
    public class IdecMicroSmartFC6A : NWIdecFC6ATcp
    {
        /// <summary>
        /// Initializes a new instance of <see cref="IdecMicroSmartFC6A"/>.
        /// </summary>
        public IdecMicroSmartFC6A(string ipAddress = "192.168.0.1", int port = 502, byte stationId = 1, bool autoReconnect = false)
            : base(ipAddress, port, stationId, autoReconnect)
        {
        }
    }

    /// <summary>
    /// Backward-compatibility alias class for <see cref="NWIdecMicroSmartTcp"/>.
    /// </summary>
    public class IdecMicroSmart : NWIdecMicroSmartTcp
    {
        /// <summary>
        /// Initializes a new instance of <see cref="IdecMicroSmart"/>.
        /// </summary>
        public IdecMicroSmart(string ipAddress = "192.168.0.1", int port = 502, byte stationId = 1, bool autoReconnect = false)
            : base(ipAddress, port, stationId, autoReconnect)
        {
        }
    }

    /// <summary>
    /// Backward-compatibility alias class for <see cref="NWIdecMicroTcp"/>.
    /// </summary>
    public class IdecMicro : NWIdecMicroTcp
    {
        /// <summary>
        /// Initializes a new instance of <see cref="IdecMicro"/>.
        /// </summary>
        public IdecMicro(string ipAddress = "192.168.0.1", int port = 502, byte stationId = 1, bool autoReconnect = false)
            : base(ipAddress, port, stationId, autoReconnect)
        {
        }
    }
}

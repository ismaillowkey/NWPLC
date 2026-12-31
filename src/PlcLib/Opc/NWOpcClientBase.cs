using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace NWPLC
{
    public sealed class OpcBrowseItem
    {
        public string Address { get; }
        public string Name { get; }
        public bool IsVariable { get; }
        public bool MayHaveChildren { get; }

        public OpcBrowseItem(string address, string name, bool isVariable, bool mayHaveChildren)
        {
            Address = address;
            Name = name;
            IsVariable = isVariable;
            MayHaveChildren = mayHaveChildren;
        }
    }

    public sealed class OpcTagValue
    {
        public string Address { get; }
        public object? Value { get; }
        public bool IsGood { get; }
        public string Quality { get; }
        public DateTime Timestamp { get; }
        public DateTime SourceTimestamp { get; }
        public DateTime ServerTimestamp { get; }

        public OpcTagValue(string address, object? value, bool isGood, string quality, DateTime timestamp,
            DateTime? sourceTimestamp = null, DateTime? serverTimestamp = null)
        {
            Address = address;
            Value = value;
            IsGood = isGood;
            Quality = quality;
            Timestamp = timestamp;
            SourceTimestamp = sourceTimestamp ?? timestamp;
            ServerTimestamp = serverTimestamp ?? DateTime.MinValue;
        }
    }

    public abstract class NWOpcClientBase : PlcClientBase
    {
        private readonly SemaphoreSlim gate = new SemaphoreSlim(1, 1);
        private bool requested;
        private bool disposed;

        protected NWOpcClientBase()
        {
            AutoReconnect = false;
        }

        protected abstract Task OpenAsync();
        protected abstract Task CloseAsync();
        protected abstract bool IsConnectionError(Exception error);
        protected abstract Task<OpcBrowseItem[]> BrowseCoreAsync(string? parent);
        protected abstract Task<OpcTagValue[]> ReadCoreAsync(string[] addresses);
        protected abstract Task WriteCoreAsync(string address, object value);

        public override PlcResult Connect() => ConnectAsync().GetAwaiter().GetResult();

        public override async Task<PlcResult> ConnectAsync()
        {
            await gate.WaitAsync().ConfigureAwait(false);
            try
            {
                if (disposed)
                    return PlcResult.Fail("Client disposed.", PlcErrorCode.NotConnected);
                requested = true;
                if (!IsConnected)
                    await ReopenAsync().ConfigureAwait(false);
                return PlcResult.Ok();
            }
            catch (Exception ex)
            {
                await CleanupAsync().ConfigureAwait(false);
                return PlcResult.Fail(ex.Message, PlcErrorCode.ConnectionFailed);
            }
            finally { gate.Release(); }
        }

        private async Task ReopenAsync()
        {
            await CleanupAsync().ConfigureAwait(false);
            await Task.Run(OpenAsync).ConfigureAwait(false);
        }

        private async Task CleanupAsync()
        {
            try { await Task.Run(CloseAsync).ConfigureAwait(false); }
            catch (Exception) { /* A lost server may already have removed the session. */ }
        }

        public override void Disconnect() => DisconnectAsync().GetAwaiter().GetResult();

        public override async Task DisconnectAsync()
        {
            await gate.WaitAsync().ConfigureAwait(false);
            try
            {
                requested = false;
                await CleanupAsync().ConfigureAwait(false);
            }
            finally { gate.Release(); }
        }

        public override void Dispose()
        {
            disposed = true;
            Disconnect();
        }

        private protected async Task<PlcResult<T>> ExecuteAsync<T>(Func<Task<T>> operation)
        {
            await gate.WaitAsync().ConfigureAwait(false);
            try
            {
                if (disposed || !requested || (!IsConnected && !AutoReconnect))
                    return PlcResult.Fail<T>("OPC server is disconnected.", PlcErrorCode.NotConnected);

                bool retry = AutoReconnect && IsConnected;
                if (!IsConnected)
                    await ReopenAsync().ConfigureAwait(false);
                try
                {
                    return PlcResult.Ok(await Task.Run(operation).ConfigureAwait(false));
                }
                catch (Exception ex) when (retry && IsConnectionError(ex))
                {
                    await ReopenAsync().ConfigureAwait(false);
                    return PlcResult.Ok(await Task.Run(operation).ConfigureAwait(false));
                }
            }
            catch (Exception ex)
            {
                if (IsConnectionError(ex))
                {
                    await CleanupAsync().ConfigureAwait(false);
                    return PlcResult.Fail<T>(ex.Message, PlcErrorCode.ConnectionLost);
                }
                if (ex is FormatException || ex is ArgumentException)
                    return PlcResult.Fail<T>(ex.Message, PlcErrorCode.InvalidAddress);
                return PlcResult.Fail<T>(ex.Message, PlcErrorCode.ProtocolError);
            }
            finally { gate.Release(); }
        }

        public Task<PlcResult<OpcBrowseItem[]>> BrowseAsync(string? parent = null)
            => ExecuteAsync(() => BrowseCoreAsync(parent));

        public PlcResult<OpcBrowseItem[]> Browse(string? parent = null)
            => BrowseAsync(parent).GetAwaiter().GetResult();

        public Task<PlcResult<OpcTagValue[]>> ReadTagsAsync(params string[] addresses)
        {
            if (addresses == null || addresses.Length == 0 || Array.Exists(addresses, string.IsNullOrWhiteSpace))
                return Task.FromResult(PlcResult.Fail<OpcTagValue[]>("Specify an OPC address.", PlcErrorCode.InvalidAddress));
            var snapshot = (string[])addresses.Clone();
            return ExecuteAsync(() => ReadCoreAsync(snapshot));
        }

        public async Task<PlcResult<OpcTagValue>> ReadTagAsync(string address)
        {
            var result = await ReadTagsAsync(address).ConfigureAwait(false);
            if (!result.IsSuccess)
                return PlcResult.Fail<OpcTagValue>(result.ErrorMessage, result.ErrorCode);
            return PlcResult.Ok(result.Data[0]);
        }

        public PlcResult<OpcTagValue> ReadTag(string address) => ReadTagAsync(address).GetAwaiter().GetResult();

        public async Task<PlcResult> WriteValueAsync(string address, object value)
        {
            if (string.IsNullOrWhiteSpace(address))
                return PlcResult.Fail("Specify an OPC address.", PlcErrorCode.InvalidAddress);
            if (value == null)
                return PlcResult.Fail("Specify a value.", PlcErrorCode.InvalidValue);
            return await ExecuteAsync(async () =>
            {
                await WriteCoreAsync(address, value).ConfigureAwait(false);
                return true;
            }).ConfigureAwait(false);
        }

        public PlcResult WriteValue(string address, object value)
            => WriteValueAsync(address, value).GetAwaiter().GetResult();

        private async Task<PlcResult<T>> ReadNativeAsync<T>(string address)
        {
            var result = await ReadTagAsync(address).ConfigureAwait(false);
            if (!result.IsSuccess)
                return PlcResult.Fail<T>(result.ErrorMessage, result.ErrorCode);
            if (!result.Data.IsGood)
                return PlcResult.Fail<T>(result.Data.Quality, PlcErrorCode.InvalidResponse);
            if (result.Data.Value is T value)
                return PlcResult.Ok(value);
            return PlcResult.Fail<T>("Expected " + typeof(T).Name + " at " + address, PlcErrorCode.InvalidValue);
        }

        private async Task<PlcResult<T[]>> ReadArrayAsync<T>(string address, ushort quantity)
        {
            if (quantity == 0)
                return PlcResult.Fail<T[]>("Quantity must be positive.", PlcErrorCode.InvalidQuantity);
            var result = await ReadNativeAsync<object>(address).ConfigureAwait(false);
            if (!result.IsSuccess)
                return PlcResult.Fail<T[]>(result.ErrorMessage, result.ErrorCode);
            if (quantity == 1 && result.Data is T scalar)
                return PlcResult.Ok(new[] { scalar });
            if (!(result.Data is T[] values))
                return PlcResult.Fail<T[]>("Expected " + typeof(T[]).Name, PlcErrorCode.InvalidValue);
            if (quantity > values.Length)
                return PlcResult.Fail<T[]>("Quantity exceeds array length.", PlcErrorCode.InvalidQuantity);
            var data = new T[quantity];
            Array.Copy(values, data, quantity);
            return PlcResult.Ok(data);
        }

        public PlcResult<string> ReadString(string address) => ReadNativeAsync<string>(address).GetAwaiter().GetResult();
        public Task<PlcResult<string>> ReadStringAsync(string address) => ReadNativeAsync<string>(address);

        // OPC transports typed values. Register order and string packing do not apply.
        public override PlcResult<bool> ReadBool(string address, byte? slaveId = null)
            => ReadNativeAsync<bool>(address).GetAwaiter().GetResult();

        public override Task<PlcResult<bool>> ReadBoolAsync(string address, byte? slaveId = null)
            => ReadNativeAsync<bool>(address);

        public override PlcResult<bool[]> ReadBool(string address, ushort quantity, byte? slaveId = null)
            => ReadArrayAsync<bool>(address, quantity).GetAwaiter().GetResult();

        public override Task<PlcResult<bool[]>> ReadBoolAsync(string address, ushort quantity, byte? slaveId = null)
            => ReadArrayAsync<bool>(address, quantity);

        public override PlcResult WriteBool(string address, bool value, byte? slaveId = null)
            => WriteValueAsync(address, value).GetAwaiter().GetResult();

        public override Task<PlcResult> WriteBoolAsync(string address, bool value, byte? slaveId = null)
            => WriteValueAsync(address, value);

        public override PlcResult WriteBool(string address, bool[] values, byte? slaveId = null)
            => WriteValueAsync(address, values).GetAwaiter().GetResult();

        public override Task<PlcResult> WriteBoolAsync(string address, bool[] values, byte? slaveId = null)
            => WriteValueAsync(address, values);

        public override PlcResult<ushort[]> ReadWords(string address, ushort quantity, byte? slaveId = null)
            => ReadArrayAsync<ushort>(address, quantity).GetAwaiter().GetResult();

        public override Task<PlcResult<ushort[]>> ReadWordsAsync(string address, ushort quantity, byte? slaveId = null)
            => ReadArrayAsync<ushort>(address, quantity);

        public override PlcResult WriteWords(string address, ushort[] values, byte? slaveId = null)
            => WriteValueAsync(address, values).GetAwaiter().GetResult();

        public override Task<PlcResult> WriteWordsAsync(string address, ushort[] values, byte? slaveId = null)
            => WriteValueAsync(address, values);

        public override PlcResult<short> ReadInt16(string address, byte? slaveId = null)
            => ReadNativeAsync<short>(address).GetAwaiter().GetResult();

        public override Task<PlcResult<short>> ReadInt16Async(string address, byte? slaveId = null)
            => ReadNativeAsync<short>(address);

        public override PlcResult<short[]> ReadInt16(string address, ushort quantity, byte? slaveId = null)
            => ReadArrayAsync<short>(address, quantity).GetAwaiter().GetResult();

        public override Task<PlcResult<short[]>> ReadInt16Async(string address, ushort quantity, byte? slaveId = null)
            => ReadArrayAsync<short>(address, quantity);

        public override PlcResult WriteInt16(string address, short value, byte? slaveId = null)
            => WriteValueAsync(address, value).GetAwaiter().GetResult();

        public override Task<PlcResult> WriteInt16Async(string address, short value, byte? slaveId = null)
            => WriteValueAsync(address, value);

        public override PlcResult WriteInt16(string address, short[] values, byte? slaveId = null)
            => WriteValueAsync(address, values).GetAwaiter().GetResult();

        public override Task<PlcResult> WriteInt16Async(string address, short[] values, byte? slaveId = null)
            => WriteValueAsync(address, values);

        public override PlcResult<ushort> ReadUInt16(string address, byte? slaveId = null)
            => ReadNativeAsync<ushort>(address).GetAwaiter().GetResult();

        public override Task<PlcResult<ushort>> ReadUInt16Async(string address, byte? slaveId = null)
            => ReadNativeAsync<ushort>(address);

        public override PlcResult<ushort[]> ReadUInt16(string address, ushort quantity, byte? slaveId = null)
            => ReadArrayAsync<ushort>(address, quantity).GetAwaiter().GetResult();

        public override Task<PlcResult<ushort[]>> ReadUInt16Async(string address, ushort quantity, byte? slaveId = null)
            => ReadArrayAsync<ushort>(address, quantity);

        public override PlcResult WriteUInt16(string address, ushort value, byte? slaveId = null)
            => WriteValueAsync(address, value).GetAwaiter().GetResult();

        public override Task<PlcResult> WriteUInt16Async(string address, ushort value, byte? slaveId = null)
            => WriteValueAsync(address, value);

        public override PlcResult WriteUInt16(string address, ushort[] values, byte? slaveId = null)
            => WriteValueAsync(address, values).GetAwaiter().GetResult();

        public override Task<PlcResult> WriteUInt16Async(string address, ushort[] values, byte? slaveId = null)
            => WriteValueAsync(address, values);

        public override PlcResult<int> ReadInt32(string address, byte? slaveId = null, EndianFormat? byteOrder = null)
            => ReadNativeAsync<int>(address).GetAwaiter().GetResult();

        public override Task<PlcResult<int>> ReadInt32Async(string address, byte? slaveId = null, EndianFormat? byteOrder = null)
            => ReadNativeAsync<int>(address);

        public override PlcResult<int[]> ReadInt32(string address, ushort quantity, byte? slaveId = null, EndianFormat? byteOrder = null)
            => ReadArrayAsync<int>(address, quantity).GetAwaiter().GetResult();

        public override Task<PlcResult<int[]>> ReadInt32Async(string address, ushort quantity, byte? slaveId = null, EndianFormat? byteOrder = null)
            => ReadArrayAsync<int>(address, quantity);

        public override PlcResult WriteInt32(string address, int value, byte? slaveId = null, EndianFormat? byteOrder = null)
            => WriteValueAsync(address, value).GetAwaiter().GetResult();

        public override Task<PlcResult> WriteInt32Async(string address, int value, byte? slaveId = null, EndianFormat? byteOrder = null)
            => WriteValueAsync(address, value);

        public override PlcResult WriteInt32(string address, int[] values, byte? slaveId = null, EndianFormat? byteOrder = null)
            => WriteValueAsync(address, values).GetAwaiter().GetResult();

        public override Task<PlcResult> WriteInt32Async(string address, int[] values, byte? slaveId = null, EndianFormat? byteOrder = null)
            => WriteValueAsync(address, values);

        public override PlcResult<uint> ReadUInt32(string address, byte? slaveId = null, EndianFormat? byteOrder = null)
            => ReadNativeAsync<uint>(address).GetAwaiter().GetResult();

        public override Task<PlcResult<uint>> ReadUInt32Async(string address, byte? slaveId = null, EndianFormat? byteOrder = null)
            => ReadNativeAsync<uint>(address);

        public override PlcResult<uint[]> ReadUInt32(string address, ushort quantity, byte? slaveId = null, EndianFormat? byteOrder = null)
            => ReadArrayAsync<uint>(address, quantity).GetAwaiter().GetResult();

        public override Task<PlcResult<uint[]>> ReadUInt32Async(string address, ushort quantity, byte? slaveId = null, EndianFormat? byteOrder = null)
            => ReadArrayAsync<uint>(address, quantity);

        public override PlcResult WriteUInt32(string address, uint value, byte? slaveId = null, EndianFormat? byteOrder = null)
            => WriteValueAsync(address, value).GetAwaiter().GetResult();

        public override Task<PlcResult> WriteUInt32Async(string address, uint value, byte? slaveId = null, EndianFormat? byteOrder = null)
            => WriteValueAsync(address, value);

        public override PlcResult WriteUInt32(string address, uint[] values, byte? slaveId = null, EndianFormat? byteOrder = null)
            => WriteValueAsync(address, values).GetAwaiter().GetResult();

        public override Task<PlcResult> WriteUInt32Async(string address, uint[] values, byte? slaveId = null, EndianFormat? byteOrder = null)
            => WriteValueAsync(address, values);

        public override PlcResult<long> ReadInt64(string address, byte? slaveId = null, EndianFormat? byteOrder = null)
            => ReadNativeAsync<long>(address).GetAwaiter().GetResult();

        public override Task<PlcResult<long>> ReadInt64Async(string address, byte? slaveId = null, EndianFormat? byteOrder = null)
            => ReadNativeAsync<long>(address);

        public override PlcResult<long[]> ReadInt64(string address, ushort quantity, byte? slaveId = null, EndianFormat? byteOrder = null)
            => ReadArrayAsync<long>(address, quantity).GetAwaiter().GetResult();

        public override Task<PlcResult<long[]>> ReadInt64Async(string address, ushort quantity, byte? slaveId = null, EndianFormat? byteOrder = null)
            => ReadArrayAsync<long>(address, quantity);

        public override PlcResult WriteInt64(string address, long value, byte? slaveId = null, EndianFormat? byteOrder = null)
            => WriteValueAsync(address, value).GetAwaiter().GetResult();

        public override Task<PlcResult> WriteInt64Async(string address, long value, byte? slaveId = null, EndianFormat? byteOrder = null)
            => WriteValueAsync(address, value);

        public override PlcResult WriteInt64(string address, long[] values, byte? slaveId = null, EndianFormat? byteOrder = null)
            => WriteValueAsync(address, values).GetAwaiter().GetResult();

        public override Task<PlcResult> WriteInt64Async(string address, long[] values, byte? slaveId = null, EndianFormat? byteOrder = null)
            => WriteValueAsync(address, values);

        public override PlcResult<ulong> ReadUInt64(string address, byte? slaveId = null, EndianFormat? byteOrder = null)
            => ReadNativeAsync<ulong>(address).GetAwaiter().GetResult();

        public override Task<PlcResult<ulong>> ReadUInt64Async(string address, byte? slaveId = null, EndianFormat? byteOrder = null)
            => ReadNativeAsync<ulong>(address);

        public override PlcResult<ulong[]> ReadUInt64(string address, ushort quantity, byte? slaveId = null, EndianFormat? byteOrder = null)
            => ReadArrayAsync<ulong>(address, quantity).GetAwaiter().GetResult();

        public override Task<PlcResult<ulong[]>> ReadUInt64Async(string address, ushort quantity, byte? slaveId = null, EndianFormat? byteOrder = null)
            => ReadArrayAsync<ulong>(address, quantity);

        public override PlcResult WriteUInt64(string address, ulong value, byte? slaveId = null, EndianFormat? byteOrder = null)
            => WriteValueAsync(address, value).GetAwaiter().GetResult();

        public override Task<PlcResult> WriteUInt64Async(string address, ulong value, byte? slaveId = null, EndianFormat? byteOrder = null)
            => WriteValueAsync(address, value);

        public override PlcResult WriteUInt64(string address, ulong[] values, byte? slaveId = null, EndianFormat? byteOrder = null)
            => WriteValueAsync(address, values).GetAwaiter().GetResult();

        public override Task<PlcResult> WriteUInt64Async(string address, ulong[] values, byte? slaveId = null, EndianFormat? byteOrder = null)
            => WriteValueAsync(address, values);

        public override PlcResult<float> ReadFloat(string address, byte? slaveId = null, EndianFormat? byteOrder = null)
            => ReadNativeAsync<float>(address).GetAwaiter().GetResult();

        public override Task<PlcResult<float>> ReadFloatAsync(string address, byte? slaveId = null, EndianFormat? byteOrder = null)
            => ReadNativeAsync<float>(address);

        public override PlcResult<float[]> ReadFloat(string address, ushort quantity, byte? slaveId = null, EndianFormat? byteOrder = null)
            => ReadArrayAsync<float>(address, quantity).GetAwaiter().GetResult();

        public override Task<PlcResult<float[]>> ReadFloatAsync(string address, ushort quantity, byte? slaveId = null, EndianFormat? byteOrder = null)
            => ReadArrayAsync<float>(address, quantity);

        public override PlcResult WriteFloat(string address, float value, byte? slaveId = null, EndianFormat? byteOrder = null)
            => WriteValueAsync(address, value).GetAwaiter().GetResult();

        public override Task<PlcResult> WriteFloatAsync(string address, float value, byte? slaveId = null, EndianFormat? byteOrder = null)
            => WriteValueAsync(address, value);

        public override PlcResult WriteFloat(string address, float[] values, byte? slaveId = null, EndianFormat? byteOrder = null)
            => WriteValueAsync(address, values).GetAwaiter().GetResult();

        public override Task<PlcResult> WriteFloatAsync(string address, float[] values, byte? slaveId = null, EndianFormat? byteOrder = null)
            => WriteValueAsync(address, values);

        public override PlcResult<double> ReadDouble(string address, byte? slaveId = null, EndianFormat? byteOrder = null)
            => ReadNativeAsync<double>(address).GetAwaiter().GetResult();

        public override Task<PlcResult<double>> ReadDoubleAsync(string address, byte? slaveId = null, EndianFormat? byteOrder = null)
            => ReadNativeAsync<double>(address);

        public override PlcResult<double[]> ReadDouble(string address, ushort quantity, byte? slaveId = null, EndianFormat? byteOrder = null)
            => ReadArrayAsync<double>(address, quantity).GetAwaiter().GetResult();

        public override Task<PlcResult<double[]>> ReadDoubleAsync(string address, ushort quantity, byte? slaveId = null, EndianFormat? byteOrder = null)
            => ReadArrayAsync<double>(address, quantity);

        public override PlcResult WriteDouble(string address, double value, byte? slaveId = null, EndianFormat? byteOrder = null)
            => WriteValueAsync(address, value).GetAwaiter().GetResult();

        public override Task<PlcResult> WriteDoubleAsync(string address, double value, byte? slaveId = null, EndianFormat? byteOrder = null)
            => WriteValueAsync(address, value);

        public override PlcResult WriteDouble(string address, double[] values, byte? slaveId = null, EndianFormat? byteOrder = null)
            => WriteValueAsync(address, values).GetAwaiter().GetResult();

        public override Task<PlcResult> WriteDoubleAsync(string address, double[] values, byte? slaveId = null, EndianFormat? byteOrder = null)
            => WriteValueAsync(address, values);

        public override PlcResult<string> ReadString(string address, ushort length, byte? slaveId = null, Encoding? encoding = null)
            => ReadNativeAsync<string>(address).GetAwaiter().GetResult();

        public override PlcResult<string> ReadString(string address, ushort length, StringDataFormat dataFormat, byte? slaveId = null, Encoding? encoding = null)
            => ReadNativeAsync<string>(address).GetAwaiter().GetResult();

        public override Task<PlcResult<string>> ReadStringAsync(string address, ushort length, byte? slaveId = null, Encoding? encoding = null)
            => ReadNativeAsync<string>(address);

        public override Task<PlcResult<string>> ReadStringAsync(string address, ushort length, StringDataFormat dataFormat, byte? slaveId = null, Encoding? encoding = null)
            => ReadNativeAsync<string>(address);

        public override PlcResult WriteString(string address, string value, byte? slaveId = null, Encoding? encoding = null)
            => WriteValueAsync(address, value).GetAwaiter().GetResult();

        public override PlcResult WriteString(string address, string value, ushort characterLength, StringDataFormat dataFormat, byte? slaveId = null, Encoding? encoding = null)
            => WriteValueAsync(address, value).GetAwaiter().GetResult();

        public override Task<PlcResult> WriteStringAsync(string address, string value, byte? slaveId = null, Encoding? encoding = null)
            => WriteValueAsync(address, value);

        public override Task<PlcResult> WriteStringAsync(string address, string value, ushort characterLength, StringDataFormat dataFormat, byte? slaveId = null, Encoding? encoding = null)
            => WriteValueAsync(address, value);

        public override PlcResult<byte[]> ReadBytes(string address, ushort byteCount, byte? slaveId = null)
            => ReadArrayAsync<byte>(address, byteCount).GetAwaiter().GetResult();

        public override Task<PlcResult<byte[]>> ReadBytesAsync(string address, ushort byteCount, byte? slaveId = null)
            => ReadArrayAsync<byte>(address, byteCount);

        public override PlcResult WriteBytes(string address, byte[] values, byte? slaveId = null)
            => WriteValueAsync(address, values).GetAwaiter().GetResult();

        public override Task<PlcResult> WriteBytesAsync(string address, byte[] values, byte? slaveId = null)
            => WriteValueAsync(address, values);
    }
}

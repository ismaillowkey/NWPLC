using System;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using NWPLC.PlcLib.Schneider;

namespace NWPLC
{

    /// <summary>
    /// Communication client for Schneider Electric Modicon M221 Series PLCs (TM221) over Modbus TCP.
    /// </summary>
    public class NWSchneiderM221Tcp : NWSchneiderBase
    {
        /// <inheritdoc/>
        public override SchneiderPlcModel Model
        {
            get { return SchneiderPlcModel.M221; }
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="NWSchneiderM221Tcp"/> class.
        /// </summary>
        public NWSchneiderM221Tcp(string ipAddress = "192.168.0.1", int port = 502, byte unitId = 1, bool autoReconnect = true)
            : base(ipAddress, port, unitId, autoReconnect)
        {
        }

        public override PlcResult<bool[]> ReadBool(string address, ushort quantity, byte? slaveId = null)
        {
            if (!IsIoAddress(address))
            {
                return base.ReadBool(address, quantity, slaveId);
            }
            return ReadIoAsync(address, quantity, slaveId, false).GetAwaiter().GetResult();
        }

        public override Task<PlcResult<bool[]>> ReadBoolAsync(string address, ushort quantity, byte? slaveId = null)
        {
            if (!IsIoAddress(address))
            {
                return base.ReadBoolAsync(address, quantity, slaveId);
            }
            return ReadIoAsync(address, quantity, slaveId, true);
        }

        private static bool IsIoAddress(string address)
        {
            if (string.IsNullOrWhiteSpace(address))
            {
                return false;
            }
            int prefix = Math.Max(address.LastIndexOf('#'), address.LastIndexOf(';'));
            string device = address.Substring(prefix + 1).Trim().TrimStart('%');
            return device.StartsWith("I", StringComparison.OrdinalIgnoreCase) ||
                   device.StartsWith("Q", StringComparison.OrdinalIgnoreCase);
        }

        private async Task<PlcResult<bool[]>> ReadIoAsync(string address, ushort quantity, byte? slaveId, bool useAsync)
        {
            if (quantity == 0 || quantity > 2000)
            {
                return PlcResult.Fail<bool[]>("Expected 1 to 2000 bits.", PlcErrorCode.InvalidQuantity);
            }

            byte unit = slaveId ?? SlaveId;
            var io = M221IoAddress.Parse(address, quantity, ref unit, slaveId.HasValue);
            if (!io.IsSuccess)
            {
                return PlcResult.Fail<bool[]>(io.ErrorMessage, io.ErrorCode);
            }

            var source = io.Data!;
            bool[] result = new bool[quantity];
            int offset = 0;
            while (offset < quantity)
            {
                int count = Math.Min(quantity - offset, source.MaxBatch);
                byte[] request = source.BuildRead(unit, offset, count);
                PlcResult<byte[]> reply;
                if (useAsync)
                {
                    reply = await SendAndReceiveAsync(request).ConfigureAwait(false);
                }
                else
                {
                    reply = SendAndReceive(request);
                }
                if (!reply.IsSuccess)
                {
                    return PlcResult.Fail<bool[]>(reply.ErrorMessage, reply.ErrorCode);
                }
                if (!source.Decode(request, reply.Data, result, offset, count))
                {
                    return PlcResult.Fail<bool[]>("Invalid M221 I/O read response for " + address, PlcErrorCode.InvalidResponse);
                }
                offset += count;
            }
            return PlcResult.Ok(result);
        }
    }

    /// <summary>
    /// Backward-compatibility alias for <see cref="NWSchneiderM221Tcp"/>.
    /// </summary>
    [Obsolete("Use NWSchneiderM221Tcp instead.", false)]
    public class SchneiderM221 : NWSchneiderM221Tcp
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="SchneiderM221"/> class.
        /// </summary>
        public SchneiderM221(string ipAddress = "192.168.0.1", int port = 502, byte unitId = 1, bool autoReconnect = true)
            : base(ipAddress, port, unitId, autoReconnect)
        {
        }
    }

}

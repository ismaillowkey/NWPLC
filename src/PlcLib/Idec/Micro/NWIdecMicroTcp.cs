using System;
using NWPLC.PlcLib.Idec;

namespace NWPLC
{
    /// <summary>
    /// TCP communication client for legacy IDEC Micro PLC (Micro 1, Micro 3, FA Series) over Modbus TCP (default port 502).
    /// </summary>
    /// <remarks>
    /// Exposes the same <see cref="IPlcClient"/> read/write API as <see cref="NWIdecFC6ATcp"/>;
    /// only the internal wire protocol differs (Modbus TCP instead of IDEC Maintenance ASCII).
    /// </remarks>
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
        public NWIdecMicroTcp(string ipAddress = "192.168.0.1", int port = 502, byte stationId = 1, bool autoReconnect = true)
            : base(ipAddress, port, stationId, autoReconnect)
        {
        }
    }

    /// <summary>
    /// Backward-compatibility alias class for <see cref="NWIdecMicroTcp"/>.
    /// </summary>
    [Obsolete("Use NWIdecMicroTcp instead.", false)]
    public class IdecMicro : NWIdecMicroTcp
    {
        /// <summary>
        /// Initializes a new instance of <see cref="IdecMicro"/>.
        /// </summary>
        public IdecMicro(string ipAddress = "192.168.0.1", int port = 502, byte stationId = 1, bool autoReconnect = true)
            : base(ipAddress, port, stationId, autoReconnect)
        {
        }
    }
}

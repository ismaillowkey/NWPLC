namespace NWPLC
{
    /// <summary>
    /// Standard error codes returned in <see cref="PlcResult.ErrorCode"/> by every PLC client.
    /// Use these constants instead of raw numbers so all protocols report the same meaning.
    /// </summary>
    public static class PlcErrorCode
    {
        /// <summary>Operation succeeded.</summary>
        public const int Success = 0;

        /// <summary>Unclassified failure.</summary>
        public const int Unknown = -1;

        /// <summary>The connection could not be opened (bad endpoint, refused, host unreachable).</summary>
        public const int ConnectionFailed = -100;

        /// <summary>The connection attempt timed out.</summary>
        public const int ConnectionTimeout = -101;

        /// <summary>The client is not connected, or the transport is not initialized.</summary>
        public const int NotConnected = -102;

        /// <summary>Writing the request to the transport failed.</summary>
        public const int SendFailed = -103;

        /// <summary>No (complete) response was received before the receive timeout.</summary>
        public const int ReceiveTimeout = -104;

        /// <summary>The connection was closed or the response frame was truncated.</summary>
        public const int ConnectionLost = -105;

        /// <summary>A generic transport or communication exception occurred.</summary>
        public const int CommunicationError = -106;

        /// <summary>The address string is invalid or not supported by the device.</summary>
        public const int InvalidAddress = -200;

        /// <summary>The quantity is zero or otherwise invalid.</summary>
        public const int InvalidQuantity = -201;

        /// <summary>The value or value array is null, empty, or out of range.</summary>
        public const int InvalidValue = -202;

        /// <summary>The device rejected the request with a protocol error (end code, Modbus exception, NAK).</summary>
        public const int ProtocolError = -300;

        /// <summary>The response frame is malformed, too short, or fails a checksum.</summary>
        public const int InvalidResponse = -301;

        /// <summary>The operation is not supported for this address or device.</summary>
        public const int NotSupported = -302;
    }
}

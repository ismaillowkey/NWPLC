namespace NWPLC.PlcLib.Delta
{
    /// <summary>
    /// Supported Delta DVP PLC device / memory types for Ethernet Modbus TCP communication.
    /// </summary>
    public enum DeltaDeviceType
    {
        /// <summary>
        /// Physical Digital Input X (Octal 0..377, decimal 0..255). Read-only bit (FC 0x02).
        /// </summary>
        X,

        /// <summary>
        /// Physical Digital Output Y (Octal 0..377, decimal 0..255). Read/Write bit (FC 0x01 / 0x05 / 0x0F).
        /// </summary>
        Y,

        /// <summary>
        /// Auxiliary Relay M (Decimal 0..4095). Read/Write bit (FC 0x01 / 0x05 / 0x0F).
        /// </summary>
        M,

        /// <summary>
        /// Step Relay S (Decimal 0..1023). Read/Write bit (FC 0x01 / 0x05 / 0x0F).
        /// </summary>
        S,

        /// <summary>
        /// Timer T (Decimal 0..255). Supports bit contact access (FC 0x01 / 0x05 / 0x0F) and 16-bit value access (FC 0x03 / 0x10).
        /// </summary>
        T,

        /// <summary>
        /// Explicit Timer Bit Contact T_Bit (Decimal 0..255). Read/Write bit (FC 0x01 / 0x05 / 0x0F).
        /// </summary>
        T_Bit,

        /// <summary>
        /// Counter C (Decimal 0..255). Supports bit contact access (FC 0x01 / 0x05 / 0x0F) and value access (16-bit C0..C199, 32-bit C200..C255).
        /// </summary>
        C,

        /// <summary>
        /// Explicit Counter Bit Contact C_Bit (Decimal 0..255). Read/Write bit (FC 0x01 / 0x05 / 0x0F).
        /// </summary>
        C_Bit,

        /// <summary>
        /// Explicit 32-bit High-Speed Counter C_32Bit (Decimal 200..255). Each counter occupies 4 bytes (2 words) per Modbus register address.
        /// </summary>
        C_32Bit,

        /// <summary>
        /// Data Register D (Decimal 0..11999). Read/Write word (FC 0x03 / 0x10), supports bit-in-word access (e.g. D100.5).
        /// </summary>
        D
    }
}

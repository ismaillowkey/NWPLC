using System;

namespace NWPLC.PlcLibServer.Modbus
{
    /// <summary>
    /// Thread-safe in-memory Modbus data store for a single virtual Slave / Unit ID (1..247).
    /// Addresses are 0-based (0..65535), matching the Modbus PDU wire protocol.
    /// </summary>
    public sealed class ModbusSlaveDataStore
    {
        private readonly object _lock = new object();
        private readonly ushort[] _holdingRegisters = new ushort[65536];
        private readonly ushort[] _inputRegisters = new ushort[65536];
        private readonly bool[] _coils = new bool[65536];
        private readonly bool[] _discreteInputs = new bool[65536];

        /// <summary>Modbus Unit / Slave ID (1..247).</summary>
        public byte SlaveId { get; }

        /// <summary>Optional friendly display name for this virtual slave.</summary>
        public string Name { get; set; }

        /// <summary>
        /// When false, the server simulates this slave being offline / disconnected.
        /// </summary>
        public bool IsActive { get; set; }

        public ModbusSlaveDataStore(byte slaveId, string? name = null)
        {
            SlaveId = slaveId;
            if (string.IsNullOrWhiteSpace(name))
            {
                Name = "Slave #" + slaveId;
            }
            else
            {
                Name = name!;
            }
            IsActive = true;
        }

        public bool TryReadHoldingRegisters(ushort startAddress, ushort quantity, out ushort[] values)
        {
            if (quantity == 0 || (int)startAddress + quantity > 65536)
            {
                values = Array.Empty<ushort>();
                return false;
            }

            lock (_lock)
            {
                values = new ushort[quantity];
                Array.Copy(_holdingRegisters, startAddress, values, 0, quantity);
                return true;
            }
        }

        public bool TryWriteHoldingRegisters(ushort startAddress, ushort[] values)
        {
            if (values == null || values.Length == 0 || (int)startAddress + values.Length > 65536)
            {
                return false;
            }

            lock (_lock)
            {
                Array.Copy(values, 0, _holdingRegisters, startAddress, values.Length);
                return true;
            }
        }

        public bool TryReadInputRegisters(ushort startAddress, ushort quantity, out ushort[] values)
        {
            if (quantity == 0 || (int)startAddress + quantity > 65536)
            {
                values = Array.Empty<ushort>();
                return false;
            }

            lock (_lock)
            {
                values = new ushort[quantity];
                Array.Copy(_inputRegisters, startAddress, values, 0, quantity);
                return true;
            }
        }

        public bool TryWriteInputRegisters(ushort startAddress, ushort[] values)
        {
            if (values == null || values.Length == 0 || (int)startAddress + values.Length > 65536)
            {
                return false;
            }

            lock (_lock)
            {
                Array.Copy(values, 0, _inputRegisters, startAddress, values.Length);
                return true;
            }
        }

        public bool TryReadCoils(ushort startAddress, ushort quantity, out bool[] values)
        {
            if (quantity == 0 || (int)startAddress + quantity > 65536)
            {
                values = Array.Empty<bool>();
                return false;
            }

            lock (_lock)
            {
                values = new bool[quantity];
                Array.Copy(_coils, startAddress, values, 0, quantity);
                return true;
            }
        }

        public bool TryWriteCoils(ushort startAddress, bool[] values)
        {
            if (values == null || values.Length == 0 || (int)startAddress + values.Length > 65536)
            {
                return false;
            }

            lock (_lock)
            {
                Array.Copy(values, 0, _coils, startAddress, values.Length);
                return true;
            }
        }

        public bool TryReadDiscreteInputs(ushort startAddress, ushort quantity, out bool[] values)
        {
            if (quantity == 0 || (int)startAddress + quantity > 65536)
            {
                values = Array.Empty<bool>();
                return false;
            }

            lock (_lock)
            {
                values = new bool[quantity];
                Array.Copy(_discreteInputs, startAddress, values, 0, quantity);
                return true;
            }
        }

        public bool TryWriteDiscreteInputs(ushort startAddress, bool[] values)
        {
            if (values == null || values.Length == 0 || (int)startAddress + values.Length > 65536)
            {
                return false;
            }

            lock (_lock)
            {
                Array.Copy(values, 0, _discreteInputs, startAddress, values.Length);
                return true;
            }
        }

        public void ResetAll()
        {
            lock (_lock)
            {
                Array.Clear(_holdingRegisters, 0, _holdingRegisters.Length);
                Array.Clear(_inputRegisters, 0, _inputRegisters.Length);
                Array.Clear(_coils, 0, _coils.Length);
                Array.Clear(_discreteInputs, 0, _discreteInputs.Length);
            }
        }
    }
}

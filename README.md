# NWPLC — Unified Industrial PLC & Modbus Communication Library for C# (.NET)

**NWPLC** unifies 6 industrial PLC and Modbus driver families (`NWModbus`, `NWHaiwell`, `NWIdec`, `NWKeyence`, `NWSchneider`, and `NWOmron`) into a **single, cohesive C# library** featuring:

- **One Standardized Interface (`IPlcClient`)**: Every PLC client shares the exact same read/write method signatures (`ReadBool`, `ReadInt16`, `ReadUInt16`, `ReadInt32`, `ReadUInt32`, `ReadInt64`, `ReadUInt64`, `ReadFloat`, `ReadDouble`, `ReadString`, `ReadWords`, `ReadBytes`, and their `Write*` counterparts).
- **Synchronous & Asynchronous (`*Async`)**: Full thread-safe support for both blocking and non-blocking operations (`SemaphoreSlim` without deadlock risks).
- **Uniform Response Envelope (`PlcResult` & `PlcResult<T>`)**: Every operation returns `IsSuccess`, `Data`, `ErrorMessage`, and `ErrorCode` (along with compatibility aliases `Content` and `Message`).
- **Single & Multiple / Batch Operations (`quantity`)**: Read or write a single element or contiguous arrays of values in one request.
- **Multi-Slave Gateway Support (Optional `slaveId`)**: Defaults to `SlaveId = 1`, and can be overridden per call (`slaveId: 2`) or inline via address prefixes (`"2#4x1"` or `"s=2;4x1"`).
- **`AutoReconnect = false` by Default**: Safe out-of-the-box for Modbus TCP-to-RTU Gateways (e.g., multi-drop RS-485 power meters) — if one slave device times out or goes offline, the shared TCP socket to the gateway is **not torn down**.

---

## Project Structure

```text
NWPLC/
├── src/
│   ├── Core/
│   │   ├── PlcResult.cs              # Standardized result wrapper (IsSuccess, Data, ErrorMessage, ErrorCode)
│   │   ├── PlcEnums.cs               # EndianFormat (ABCD, CDAB, BADC, DCBA) & PlcTransportType
│   │   ├── ByteTransformHelper.cs    # Multi-endian word/byte conversion & batch array helpers
│   │   └── PlcClientBase.cs          # Base class implementing IPlcClient
│   ├── Interfaces/
│   │   └── IPlcClient.cs             # Unified contract across all PLC protocols
│   ├── PlcLib/
│   │   ├── Modbus/                   # NWModbusTcp (Modbus TCP & Multi-Slave Gateway)
│   │   ├── Haiwell/                  # NWHaiwellTcp, NWHaiwellUdp, NWHaiwellSerial
│   │   ├── Idec/                     # NWIdecFC6ATcp, NWIdecMicroSmartTcp, NWIdecMicroTcp
│   │   ├── Keyence/                  # NWKeyenceTcp, NWKeyenceUdp
│   │   ├── Schneider/                # NWSchneiderM221Tcp, NWSchneiderM241Tcp, NWSchneiderM251Tcp
│   │   └── Omron/                    # NWOmronFinsTcp, NWOmronFinsUdp, NWOmronSerial, NWOmronUsb
│   ├── NWPlcRootShortcuts.cs         # Root-level shortcuts (NWModbus, NWOmron, NWHaiwell, NWIdec, NWKeyence, NWSchneider)
│   └── NWPLC.csproj                  # Multi-target library (net47, net472, netstandard2.0, net6.0, net8.0, net10.0)
├── NWPLC.Demo/                       # Interactive WinForms GUI Test Tool (.NET Framework 4.7.2)
├── exampleConsole/                   # Console examples per PLC protocol (.NET 8.0)
└── NWPLC.Tests/                      # Automated Unit Test Suite
```

---

## Supported PLC Clients by Transport

| Brand / Protocol | Primary Client Class | Shortcut / Compatibility Alias | Default Endian |
| :--- | :--- | :--- | :--- |
| **Modbus TCP** | `NWModbusTcp` | `NWModbus`, `ModbusTcpClient` | `CDAB` |
| **Omron FINS/TCP** | `NWOmronFinsTcp` | `NWOmron`, `OmronFinsTcp` | `ABCD` |
| **Omron FINS/UDP** | `NWOmronFinsUdp` | `OmronFinsUdp` | `ABCD` |
| **Omron HostLink Serial** | `NWOmronSerial` | `OmronSerialCJCSCP` | `ABCD` |
| **Omron Direct USB** | `NWOmronUsb` | `OmronCPUsb` | `ABCD` |
| **Haiwell TCP** | `NWHaiwellTcp` | `NWHaiwell`, `HaiwellTcp` | `CDAB` |
| **Haiwell UDP** | `NWHaiwellUdp` | `HaiwellUdp` | `CDAB` |
| **Haiwell Serial RTU** | `NWHaiwellSerial` | `HaiwellSerial` | `CDAB` |
| **IDEC FC6A TCP** | `NWIdecFC6ATcp` | `NWIdec`, `IdecMicroSmartFC6A` | `CDAB` |
| **IDEC MicroSmart TCP** | `NWIdecMicroSmartTcp` | `IdecMicroSmart` | `CDAB` |
| **IDEC Micro TCP** | `NWIdecMicroTcp` | `IdecMicro` | `CDAB` |
| **Keyence HostLink TCP** | `NWKeyenceTcp` | `NWKeyence`, `KeyenceEthernet` | `ABCD` |
| **Keyence HostLink UDP** | `NWKeyenceUdp` | `KeyenceEthernet` | `ABCD` |
| **Schneider M221 TCP** | `NWSchneiderM221Tcp` | `NWSchneider`, `SchneiderM221` | `CDAB` |
| **Schneider M241 TCP** | `NWSchneiderM241Tcp` | `SchneiderM241` | `CDAB` |
| **Schneider M251 TCP** | `NWSchneiderM251Tcp` | `SchneiderM251` | `CDAB` |

---

## Quick Start Examples

### 1. Polymorphism with `IPlcClient` (Identical API Across All PLCs)
```csharp
using NWPLC;

IPlcClient plc = new NWOmronFinsTcp("192.168.250.1", 9600);
// Can be swapped seamlessly with any other PLC driver:
// IPlcClient plc = new NWModbusTcp("192.168.1.10", 502, slaveId: 1);
// IPlcClient plc = new NWHaiwellTcp("192.168.1.111", 502);
// IPlcClient plc = new NWKeyenceTcp("192.168.0.10", 8501);
// IPlcClient plc = new NWIdecFC6ATcp("192.168.0.1", 502);
// IPlcClient plc = new NWSchneiderM221Tcp("192.168.0.10", 502);

PlcResult conn = await plc.ConnectAsync();
if (conn.IsSuccess)
{
    // Single Read (Sync & Async)
    PlcResult<bool> bitRes = await plc.ReadBoolAsync("D100.0");
    PlcResult<short> i16Res = await plc.ReadInt16Async("D100");
    PlcResult<int> i32Res = await plc.ReadInt32Async("D102");
    PlcResult<float> fltRes = await plc.ReadFloatAsync("D104");
    // length is the number of 16-bit registers; default: one character from each register's high byte.
    PlcResult<string> strRes = await plc.ReadStringAsync("D110", length: 10);

    // Select another register layout when needed:
    PlcResult<string> twoCharsPerRegister = await plc.ReadStringAsync(
        "D110", length: 10, dataFormat: StringDataFormat.OneRegisterIs2CharacterNonSwap);
    PlcResult<string> swappedTwoCharsPerRegister = await plc.ReadStringAsync(
        "D110", length: 10, dataFormat: StringDataFormat.OneRegisterIs2CharacterSwap);

    if (fltRes.IsSuccess)
    {
        Console.WriteLine($"Float Value: {fltRes.Data}");
    }
    else
    {
        Console.WriteLine($"Error: {fltRes.ErrorMessage}");
    }

    // Multiple / Batch Read (quantity)
    PlcResult<short[]> batchI16 = await plc.ReadInt16Async("D200", quantity: 10);
    PlcResult<float[]> batchFlt = await plc.ReadFloatAsync("D220", quantity: 5);
}

await plc.DisconnectAsync();
```

`ReadString` and `ReadStringAsync` support `StringDataFormat.OneRegisterIs1Character` (the default, using the high byte), `OneRegisterIs2CharacterNonSwap` (high byte then low byte), and `OneRegisterIs2CharacterSwap` (low byte then high byte). The `length` argument is always the number of registers read; two-character formats therefore return up to two characters per register.

### 2. Multi-Slave Modbus TCP Gateway (Multiple RS-485 Slaves Over One TCP Connection)
```csharp
using NWPLC;

// AutoReconnect defaults to false (safe for multi-slave gateways)
using var gateway = new NWModbusTcp("192.168.1.200", port: 502, slaveId: 1);
await gateway.ConnectAsync();

// Method 1: Override slaveId per call
var pm1 = await gateway.ReadFloatAsync("4x1", quantity: 3, slaveId: 1); // Read Power Meter Slave 1
var pm2 = await gateway.ReadFloatAsync("4x1", quantity: 3, slaveId: 2); // Read Power Meter Slave 2
var pm3 = await gateway.ReadFloatAsync("4x1", quantity: 3, slaveId: 3); // Read Power Meter Slave 3

// Method 1b: The address may also be written in Modicon notation ("400001" instead of "4x1")
// "4x1", "40001", and "400001" all resolve to the same Holding Register (register number 1)
var pm1b = await gateway.ReadFloatAsync("400001", quantity: 3, slaveId: 1); // Read Power Meter Slave 1
var pm2b = await gateway.ReadFloatAsync("400001", quantity: 3, slaveId: 2); // Read Power Meter Slave 2
var pm3b = await gateway.ReadFloatAsync("400001", quantity: 3, slaveId: 3); // Read Power Meter Slave 3

// Method 2: Use Weintek ("2#4x1") or HslCommunication ("s=2;4x1") inline station prefixes
var v1 = gateway.ReadFloat("1#4x1");
var v2 = gateway.ReadFloat("2#4x1");
var v3 = gateway.ReadFloat("s=3;4x1");

// Station prefixes also work with Modicon notation ("2#400001" = slave 2, holding register 1)
var v4 = gateway.ReadFloat("2#400001");
var v5 = gateway.ReadFloat("s=3;400001");
```

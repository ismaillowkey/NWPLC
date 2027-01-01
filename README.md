# NWPLC — Unified Industrial PLC & Modbus Communication Library for C# (.NET)

[NuGet package](https://www.nuget.org/packages/NWPLC) · [GitHub repository](https://github.com/ismaillowkey/nwplc)

> **Breaking changes notice — 0.7.x (current version: 0.8.2)**
>
> Upgrading from 0.6.x or earlier to 0.7.x requires reviewing API naming changes and deprecations. Public protocol client and server entry points now use the `NW` prefix; several legacy class names are marked `[Obsolete]` and remain available for compatibility. Replace deprecated names with the replacement indicated in each obsolete warning and use the current class names listed below. Rebuild and test your application after upgrading; builds that treat obsolete warnings as errors may require these changes before they compile.

**NWPLC** brings together nine PLC and Modbus client families: Modbus, Haiwell, IDEC, Keyence, Schneider, Omron, Mitsubishi, Siemens, and Delta DVP. OPC UA and OPC DA clients, TCP servers, and local simulator integrations are also included.

- **One Standardized Interface (`IPlcClient`)**: Every PLC client shares the exact same read/write method signatures (`ReadBool`, `ReadInt16`, `ReadUInt16`, `ReadInt32`, `ReadUInt32`, `ReadInt64`, `ReadUInt64`, `ReadFloat`, `ReadDouble`, `ReadString`, `ReadWords`, `ReadBytes`, and their `Write*` counterparts).
- **Synchronous & Asynchronous (`*Async`)**: Full thread-safe support for both blocking and non-blocking operations (`SemaphoreSlim` without deadlock risks).
- **Uniform Response Envelope (`PlcResult` & `PlcResult<T>`)**: Every operation returns `IsSuccess`, `Data`, `ErrorMessage`, and `ErrorCode` (along with compatibility aliases `Content` and `Message`).
- **Single & Multiple / Batch Operations (`quantity`)**: Read or write a single element or contiguous arrays of values in one request.
- **Multi-Slave Gateway Support (Optional `slaveId`)**: Defaults to `SlaveId = 1`, and can be overridden per call (`slaveId: 2`) or inline via address prefixes (`"2#4x1"` or `"s=2;4x1"`).
- **`AutoReconnect = false` by Default**: Safe out-of-the-box for Modbus TCP-to-RTU Gateways (e.g., multi-drop RS-485 power meters) — if one slave device times out or goes offline, the shared TCP socket to the gateway is **not torn down**.

---

## What's New

### v0.8.2

- Added the `NWMachineExpertBasicSimulator` integration for Schneider Machine Expert Basic.
- Added the `NWSchneiderM221ServerTcp` server for Schneider M221.
- Added OPC UA and OPC DA clients with native typed read/write and browsing.
- Fixed OPC UA monitor restoration after reconnect and added connection status events.
- Updated IDEC error messages and demo code explanations to English.
- Fixed IDEC FC6A `I`/`Q`/`M` group-bit addressing, counter/timer word reads, and multi-bit reads.
- Fixed Mitsubishi FX5U MC 3E bit-write packing and added write-range validation.
- Fixed Siemens S7 `MF` float address alias mapping.
- Fixed Delta DVP batch chunk limits to avoid Modbus exception `0x03`.
- Fixed Haiwell and Schneider M221/M241/M251 missing word chunking and `byteCount` overflow guards.
- Fixed Keyence `TS`/`TC`/`CS`/`CC` formatting and added `T`/`C` contact bit parsing.
- Fixed Omron `CNT` (`C`/`CNT`/`C_Bit`) `+0x8000` offset and added word chunking.
- Added `exampleSchneiderM221Tcp.cs` and updated protocol test examples.

### v0.7.1

- Added Delta DVP Ethernet and Modbus RTU over TCP drivers.
- Fixed Haiwell device offsets and function codes.

---

## Project Structure

```text
NWPLC/
├── src/
│   ├── Core/
│   │   ├── PlcResult.cs              # Standardized result wrapper (IsSuccess, Data, ErrorMessage, ErrorCode)
│   │   ├── PlcErrorCode.cs           # Shared error categories
│   │   ├── PlcEnums.cs               # EndianFormat (ABCD, CDAB, BADC, DCBA) & PlcTransportType
│   │   ├── ByteTransformHelper.cs    # Multi-endian word/byte conversion & batch array helpers
│   │   └── PlcClientBase.cs          # Base class implementing IPlcClient
│   ├── Interfaces/
│   │   └── IPlcClient.cs             # Unified contract across all PLC protocols
│   ├── PlcLib/
│   │   ├── Modbus/                   # ModbusAddress, ModbusEnums, ModbusCrc16, ModbusRtuProtocol, ModbusTcpProtocol
│   │   │   ├── Tcp/                  # NWModbusTcp
│   │   │   ├── RTU/                  # NWModbusRTU
│   │   │   └── RTUOverTCP/           # NWModbusRTUOverTCP
│   │   ├── Haiwell/                  # NWHaiwellBase, HaiwellAddress, HaiwellEnums, HaiwellCrc16, HaiwellModbusProtocol
│   │   │   ├── Ethernet/             # NWHaiwellEthernet, NWHaiwellTcp, NWHaiwellUdp
│   │   │   └── Serial/               # NWHaiwellSerial
│   │   ├── Idec/                     # NWIdecBase, IdecAddress, IdecEnums, IdecModbusProtocol
│   │   │   ├── FC6A/                 # NWIdecFC6ATcp, IdecMaintenanceProtocol
│   │   │   ├── MicroSmart/           # NWIdecMicroSmartTcp
│   │   │   └── Micro/                # NWIdecMicroTcp
│   │   ├── Keyence/                  # KeyenceAddress, KeyenceEnums, KeyenceHostLinkProtocol
│   │   │   └── Ethernet/             # NWKeyenceEthernet, NWKeyenceTcp
│   │   ├── Schneider/                # NWSchneiderBase, SchneiderAddress, SchneiderEnums, SchneiderModbusProtocol
│   │   │   ├── M221/                 # NWSchneiderM221Tcp
│   │   │   ├── M241/                 # NWSchneiderM241Tcp
│   │   │   └── M251/                 # NWSchneiderM251Tcp
│   │   ├── Mitsubishi/               # MitsubishiAddress, MitsubishiEnums
│   │   │   ├── FX5U/                 # NWMitsubishiFX5UEthernet, MitsubishiMcProtocol
│   │   │   ├── FX3U/                 # NWMitsubishiFX3UEthernet, MitsubishiFx3uProtocol
│   │   │   ├── QJ71/                 # NWMitsubishiQJ71E71Ethernet, MitsubishiQj71Address
│   │   │   ├── MelsecQ/              # NWMitsubishiMelsecQ
│   │   │   └── EasySocket/           # NWMitsubishiEasySocket, MitsubishiEasySocketProtocol
│   │   ├── Siemens/                  # SiemensS7Address, SiemensS7Enums, SiemensS7Protocol, SiemensS7String
│   │   │   └── S7/                   # NWSiemensS7Tcp
│   │   ├── Delta/                    # DeltaAddress, DeltaEnums, DeltaModbusProtocol
│   │   │   └── Ethernet/             # NWDeltaDVPEthernet
│   │   ├── Opc/                      # NWOpcClientBase, OpcTagValue, OpcBrowseItem
│   │   │   ├── OpcUa/                # NWOpcUaClient, discovery, connection events, subscriptions
│   │   │   └── OpcDa/                # NWOpcDaClient, local COM discovery and native item access
│   │   ├── NetToCXSim.Core/          # IOmronSimulatorEngine, OmronSimulatorEngine (namespace NetToCXSim.Core)
│   │   ├── NetToHaiwellHappy.Core/   # HaiwellSimulatorEngine (namespace NetToHaiwellHappy.Core)
│   │   ├── NetToGXSim2.Core/         # GxSimulatorEngine (namespace NetToGXSim2.Core)
│   │   ├── NetToGXSim3.Core/         # GxSimulatorEngine, GxSimMemoryBridge, PlcMemoryMirror (namespace NetToGXSim3.Core)
│   │   └── Omron/                    # NWOmronBase, OmronAddress, OmronEnums, OmronFinsProtocol
│   │       ├── FinsTcp/              # NWOmronFinsTcp
│   │       ├── FinsUdp/              # NWOmronFinsUdp
│   │       ├── HostLink/             # NWOmronSerial
│   │       └── Usb/                  # NWOmronUsb
│   ├── PlcLibServer/                # Modbus, Haiwell, Omron, Mitsubishi, IDEC, Keyence servers
│   ├── NWPlcRootShortcuts.cs         # Root-level shortcuts (NWModbus, NWOmron, NWHaiwell, NWIdec, NWKeyence, NWSchneider, NWMitsubishi, NWSiemens)
│   └── NWPLC.csproj                  # Multi-target library (net47, net472, netstandard2.0, net6.0, net8.0, net10.0)
├── NWPLC.Demo/                       # Interactive WinForms GUI Test Tool (.NET Framework 4.7.2)
├── NWPLC.DemoAvalonia/               # Avalonia GUI Test Tool (.NET 10)
├── exampleConsole/                   # Console examples per PLC protocol (.NET 8.0)
├── NWPLC.Tests/                      # Automated Unit Test Suite
└── publish.bat                       # Library DLL / NuGet publishing menu
```

---

## Supported PLC Clients by Transport

| Brand / Protocol | Primary Client Class | Shortcut / Compatibility Alias | Default Endian |
| :--- | :--- | :--- | :--- |
| **Modbus TCP** | `NWModbusTcp` | `NWModbus`, `ModbusTcpClient` | `CDAB` |
| **Modbus RTU over TCP** | `NWModbusRTUOverTCP` | — | `CDAB` |
| **Modbus RTU Serial** | `NWModbusRTU` | `NWModbusSerial` | `CDAB` |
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
| **Schneider M221 TCP** | `NWSchneiderM221Tcp` | `NWSchneider`, `SchneiderM221` | `CDAB` |
| **Schneider M241 TCP** | `NWSchneiderM241Tcp` | `SchneiderM241` | `CDAB` |
| **Schneider M251 TCP** | `NWSchneiderM251Tcp` | `SchneiderM251` | `CDAB` |
| **Mitsubishi FX5U (MC 3E)** | `NWMitsubishiFX5UEthernet` | `NWMitsubishi`, `NWMitsubishiFx5u` | `ABCD` |
| **Mitsubishi MELSEC-Q EasySocket TCP/UDP** | `NWMitsubishiEasySocket` | — | `ABCD` |
| **Siemens S7-1200/1500 (S7comm)** | `NWSiemensS7Tcp` | `NWSiemens` | `ABCD` |
| **Delta DVP Ethernet** | `NWDeltaDVPEthernet` | `NWDelta` | `CDAB` |
| **OPC UA** | `NWOpcUaClient` | None | Native values |
| **OPC DA (Windows)** | `NWOpcDaClient` | None | Native values |

### Read/write test results

| PLC | Protocol | Single read/write | Batch read/write | Areas tested |
| :--- | :--- | :--- | :--- | :--- |
| [Haiwell](example/exampleTest/exampleHaiwellTcp.cs) | Modbus TCP | Passed | Passed | `M`, `Y`, `V`, `S`; read-only: `X`, `T`, `C`, `TCV`, `CCV`, `SM`, `SV`, `AI` |
| [Keyence KV](example/exampleTest/exampleKeyenceTcp.cs) | HostLink TCP | Passed | Passed | `MR`, `R`, `DM`, `EM`, `FM`, `W`, `B`, `LR`, `VB`; read-only: `CR`, `CM` |
| [IDEC FC6A](example/exampleTest/exampleIdecFC6ATcp.cs) | Maintenance ASCII over TCP | Passed | Passed | `M`, `Q`, `D` |
| [Mitsubishi FX5U](example/exampleTest/exampleMitsubishiFX5UEthernet.cs) | MC 3E binary over TCP | Passed | Passed | `M`, `D`, `R` |
| [Omron FINS/TCP](example/exampleTest/exampleOmronFinsTcp.cs) | FINS TCP | Passed | Passed | `CIO`, `W`, `D`, `H`, `T`, `C`; read-only: `T_Bit`, `C_Bit`, `A` |
| [Omron FINS/UDP](example/exampleTest/exampleOmronFinsUdp.cs) | FINS UDP | Passed | Passed | `CIO`, `W`, `D`, `H`, `T`, `C`; read-only: `T_Bit`, `C_Bit`, `A` |
| [Schneider M221](example/exampleTest/exampleSchneiderM221Tcp.cs) | Modbus TCP | Passed | Passed | `%M`, `%MW`, `%MW0.5`, `%MD10`; read-only: `%I0.0`, `%Q0.0` |
| [Siemens S7-1200](example/exampleTest/exampleSiemensS7Tcp.cs) | S7comm over ISO-on-TCP | Passed | Passed | `M` (bits, `MW`, `MD`, `MF`) and `DB1` |
| [Delta DVP](example/exampleTest/exampleDeltaDVPEthernet.cs) | Modbus TCP | Passed | Passed | `M`, `Y`, `D`, `S`, `T`, `C`; read-only: `X` |

---

## Local Simulator Integrations

These clients attach to simulator processes on the same Windows machine and use `IPlcClient`:

| Simulator integration | Client class | Example address |
| :--- | :--- | :--- |
| Omron CX Simulator | `NetToCXSim.Core.OmronSimulatorEngine` | `D100`, `W0.00` |
| HaiwellHappy | `NetToHaiwellHappy.Core.HaiwellSimulatorEngine` | `V10`, `M0`, `V10.3` |
| Mitsubishi GX Simulator 2 | `NetToGXSim2.Core.GxSimulatorEngine` | `D100`, `M0` |
| Mitsubishi GX Simulator 3 | `NetToGXSim3.Core.GxSimulatorEngine` | `D100`, `M0` |
| IDEC WindLDR | `NWPLC.NWIdecWindLdrSimulator` | `D100`, `M0` |
| Schneider Machine Expert Basic | `NWPLC.NWMachineExpertBasicSimulator` | `%MW0`, `%M0`, `%MW0:X3` |

For the Haiwell simulator, start the simulator first, then connect through the local engine:

```csharp
using NWPLC;
using NetToHaiwellHappy.Core;

using IPlcClient plc = new HaiwellSimulatorEngine();
plc.AutoReconnect = false;
var connection = await plc.ConnectAsync();
if (connection.IsSuccess)
{
    var value = await plc.ReadUInt16Async("V10");
    if (value.IsSuccess)
    {
        Console.WriteLine(value.Data);
    }
    else
    {
        Console.WriteLine(value.ErrorMessage);
    }
}
else
{
    Console.WriteLine(connection.ErrorMessage);
}
```

---

## Quick Start Examples

### 1. Polymorphism with `IPlcClient` (Identical API Across All PLCs)
```csharp
using NWPLC;

IPlcClient plc = new NWOmronFinsTcp("192.168.250.1", 9600);
plc.AutoReconnect = false;
// Can be swapped seamlessly with any other PLC driver:
// IPlcClient plc = new NWModbusTcp("192.168.1.10", 502, slaveId: 1);
// IPlcClient plc = new NWHaiwellTcp("192.168.1.111", 502);
// IPlcClient plc = new NWKeyenceTcp("192.168.0.10", 8501);
// IPlcClient plc = new NWIdecFC6ATcp("192.168.0.1", 2101);
// IPlcClient plc = new NWSchneiderM221Tcp("192.168.0.10", 502);

var conn = await plc.ConnectAsync();
if (conn.IsSuccess)
{
    // Single Read (Sync & Async)
    var bitRes = await plc.ReadBoolAsync("D100.0");
    var i16Res = await plc.ReadInt16Async("D100");
    var i32Res = await plc.ReadInt32Async("D102");
    var fltRes = await plc.ReadFloatAsync("D104");
    // length is the number of 16-bit registers; default: one character from each register's high byte.
    var strRes = await plc.ReadStringAsync("D110", length: 10);

    // Select another register layout when needed:
    var twoCharsPerRegister = await plc.ReadStringAsync(
        "D110", length: 10, dataFormat: StringDataFormat.OneRegisterIs2CharacterNonSwap);
    var swappedTwoCharsPerRegister = await plc.ReadStringAsync(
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
    var batchI16 = await plc.ReadInt16Async("D200", quantity: 10);
    var batchFlt = await plc.ReadFloatAsync("D220", quantity: 5);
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

// Method 2: Use inline station prefixes
var v1 = gateway.ReadFloat("1#4x1"); // 1# = slave 1, 4x1 = 400001
var v2 = gateway.ReadFloat("2#4x1"); // 2# = slave 2, 4x1 = 400001
var v3 = gateway.ReadFloat("s=3;4x1"); // s=3 = slave 3, 4x1 = 400001

// Station prefixes also work with Modicon notation ("2#400001" = slave 2, holding register 1)
var v4 = gateway.ReadFloat("2#400001"); // 2# = slave 2, 400001 = holding register 1
var v5 = gateway.ReadFloat("s=3;400001"); // s=3 = slave 3, 400001 = holding register 1
```

## 3. Protocol Examples

All protocols use `IPlcClient`, `PlcResult`, synchronous methods, and `*Async` methods.

### 3.1 Modbus TCP

```csharp
using NWPLC;

using var plc = new NWModbusTcp(
    "192.168.1.10",
    port: 502,
    slaveId: 1,
    zeroBasedAddressing: false);

plc.AutoReconnect = false;

await plc.ConnectAsync();
// Write Coil 1
var writeCoil = await plc.WriteBoolAsync("0x1", true);
// Read Coil 1
var readCoil = await plc.ReadBoolAsync("0x1");
if (readCoil.IsSuccess)
{
    Console.WriteLine($"Coil 1: {readCoil.Data}");
}
else
{
    Console.WriteLine($"Read Coil 1 failed: {readCoil.ErrorMessage}");
}
// Write Int16 to Holding Register 10
var writeInt16 = await plc.WriteInt16Async("4x10", 1234);
// Read Int16 from Holding Register 10
var readInt16 = await plc.ReadInt16Async("4x10");
if (readInt16.IsSuccess)
{
    Console.WriteLine($"Register 10: {readInt16.Data}");
}
else
{
    Console.WriteLine($"Read Register 10 failed: {readInt16.ErrorMessage}");
}
// Write Float to Holding Registers 30 and 31
var writeFloat = await plc.WriteFloatAsync("4x30", 123.45f);
// Read Float from Holding Registers 30 and 31
var readFloat = await plc.ReadFloatAsync("4x30");
if (readFloat.IsSuccess)
{
    Console.WriteLine($"Float: {readFloat.Data}");
}
else
{
    Console.WriteLine($"Read Float failed: {readFloat.ErrorMessage}");
}
await plc.DisconnectAsync();
```

### 3.1b Modbus RTU Serial

```csharp
using System.IO.Ports;
using NWPLC;

using var plc = new NWModbusRTU(
    portName: "COM3",
    baudRate: 9600,
    slaveId: 1,
    parity: Parity.None,
    dataBits: 8,
    stopBits: StopBits.One,
    zeroBasedAddressing: false);

plc.AutoReconnect = false;
plc.ReceiveTimeout = 1000;

var open = await plc.ConnectAsync();
if (!open.IsSuccess)
{
    Console.WriteLine($"Open COM3 failed: {open.ErrorMessage}");
    return;
}

await plc.WriteInt16Async("4x10", 1234);
var holding = await plc.ReadInt16Async("4x10");
var coil = await plc.ReadBoolAsync("0x1");
var inputWord = await plc.ReadUInt16Async("3x1");

plc.Disconnect();
```

Modbus RTU uses the same address grammar as Modbus TCP (`0x`, `1x`, `3x`, `4x`, `4x1.5`, `2#4x1`, `s=2;4x1`) and the same `CDAB` default byte order. FC 01/02/03/04 read, FC 05/06/0F/10 write; CRC-16 is handled by the driver.

### 3.2 Haiwell

```csharp
using NWPLC;

using var plc = new NWHaiwellTcp("192.168.1.111", 502, stationId: 1);
plc.AutoReconnect = false;
await plc.ConnectAsync();

// Write and read Internal Relay M0
var writeRelay = await plc.WriteBoolAsync("M0", true);
var readRelay = await plc.ReadBoolAsync("M0");
if (readRelay.IsSuccess)
{
    Console.WriteLine($"M0: {readRelay.Data}");
}
else
{
    Console.WriteLine($"Read M0 failed: {readRelay.ErrorMessage}");
}
// Write and read Register V0
var writeWord = await plc.WriteInt16Async("V0", 2500);
var readWord = await plc.ReadInt16Async("V0");
if (readWord.IsSuccess)
{
    Console.WriteLine($"V0: {readWord.Data}");
}
else
{
    Console.WriteLine($"Read V0 failed: {readWord.ErrorMessage}");
}
// Write and read Float at V10
var writeFloat = await plc.WriteFloatAsync("V10", 50.75f);
var readFloat = await plc.ReadFloatAsync("V10");
if (readFloat.IsSuccess)
{
    Console.WriteLine($"V10: {readFloat.Data}");
}
else
{
    Console.WriteLine($"Read V10 failed: {readFloat.ErrorMessage}");
}

await plc.DisconnectAsync();
```

Other Haiwell transports:

```csharp
using var serial = new NWHaiwellSerial("COM3", 19200, stationId: 1);
```

### 3.3 Omron

```csharp
using NWPLC;

using var plc = new NWOmronFinsTcp(
    "192.168.250.1",
    9600,
    destinationNode: 0,
    sourceNode: 1);
plc.AutoReconnect = false;
await plc.ConnectAsync();

// Write and read Work Area bit W0.00
var writeBit = await plc.WriteBoolAsync("W0.00", true);
var readBit = await plc.ReadBoolAsync("W0.00");
if (readBit.IsSuccess)
{
    Console.WriteLine($"W0.00: {readBit.Data}");
}
else
{
    Console.WriteLine($"Read W0.00 failed: {readBit.ErrorMessage}");
}
// Write and read Data Memory word D0
var writeWord = await plc.WriteInt16Async("D0", 2026);
var readWord = await plc.ReadInt16Async("D0");
if (readWord.IsSuccess)
{
    Console.WriteLine($"D0: {readWord.Data}");
}
else
{
    Console.WriteLine($"Read D0 failed: {readWord.ErrorMessage}");
}
// Write and read Float at D10
var writeFloat = await plc.WriteFloatAsync("D10", 98.6f);
var readFloat = await plc.ReadFloatAsync("D10");
if (readFloat.IsSuccess)
{
    Console.WriteLine($"D10: {readFloat.Data}");
}
else
{
    Console.WriteLine($"Read D10 failed: {readFloat.ErrorMessage}");
}

await plc.DisconnectAsync();
```

Other Omron transports:

```csharp
using var udp = new NWOmronFinsUdp("192.168.2.32", 9600);
using var serial = new NWOmronSerial("COM1", 9600);
using var usb = new NWOmronUsb();
```

### 3.4 Keyence KV

```csharp
using NWPLC;

using var plc = new NWKeyenceTcp("192.168.0.10", 8501);
plc.AutoReconnect = false;
await plc.ConnectAsync();

// Write and read Internal Relay MR0
var writeRelay = await plc.WriteBoolAsync("MR0", true);
var readRelay = await plc.ReadBoolAsync("MR0");
if (readRelay.IsSuccess)
{
    Console.WriteLine($"MR0: {readRelay.Data}");
}
else
{
    Console.WriteLine($"Read MR0 failed: {readRelay.ErrorMessage}");
}
// Write and read Data Memory word DM100
var writeWord = await plc.WriteInt16Async("DM100", 4500);
var readWord = await plc.ReadInt16Async("DM100");
if (readWord.IsSuccess)
{
    Console.WriteLine($"DM100: {readWord.Data}");
}
else
{
    Console.WriteLine($"Read DM100 failed: {readWord.ErrorMessage}");
}
// Write and read Float at DM110
var writeFloat = await plc.WriteFloatAsync("DM110", 3.14159f);
var readFloat = await plc.ReadFloatAsync("DM110");
if (readFloat.IsSuccess)
{
    Console.WriteLine($"DM110: {readFloat.Data}");
}
else
{
    Console.WriteLine($"Read DM110 failed: {readFloat.ErrorMessage}");
}

await plc.DisconnectAsync();
```

### 3.5 IDEC

`NWIdecFC6ATcp` uses the IDEC Maintenance ASCII protocol (default port `2101`), while `NWIdecMicroSmartTcp` and `NWIdecMicroTcp` use Modbus TCP (default port `502`). All IDEC clients expose the same `IPlcClient` read/write API.

```csharp
using NWPLC;

using var plc = new NWIdecFC6ATcp("192.168.0.1", 2101, stationId: 1);
plc.AutoReconnect = false;
await plc.ConnectAsync();

// Write and read Internal Relay M0 (M0 = internal relay bit 0)
var writeRelay = await plc.WriteBoolAsync("M0", true);
var readRelay = await plc.ReadBoolAsync("M0");
if (readRelay.IsSuccess)
{
    Console.WriteLine($"M0: {readRelay.Data}");
}
else
{
    Console.WriteLine($"Read M0 failed: {readRelay.ErrorMessage}");
}
// Write and read Data Register D100 (D100 = 16-bit data register 100)
var writeWord = await plc.WriteInt16Async("D100", 3210);
var readWord = await plc.ReadInt16Async("D100");
if (readWord.IsSuccess)
{
    Console.WriteLine($"D100: {readWord.Data}");
}
else
{
    Console.WriteLine($"Read D100 failed: {readWord.ErrorMessage}");
}
// Write and read Float at D110 (D110 = 32-bit float starting at register 110)
var writeFloat = await plc.WriteFloatAsync("D110", 75.25f);
var readFloat = await plc.ReadFloatAsync("D110");
if (readFloat.IsSuccess)
{
    Console.WriteLine($"D110: {readFloat.Data}");
}
else
{
    Console.WriteLine($"Read D110 failed: {readFloat.ErrorMessage}");
}

await plc.DisconnectAsync();
```

Other IDEC TCP classes (Modbus TCP, default port `502`):

```csharp
using var microSmart = new NWIdecMicroSmartTcp("192.168.0.1", 502);
using var micro = new NWIdecMicroTcp("192.168.0.1", 502);
```

### 3.6 Schneider Modicon

```csharp
using NWPLC;

using var plc = new NWSchneiderM221Tcp("192.168.0.10", 502, unitId: 1);
plc.AutoReconnect = false;
await plc.ConnectAsync();

// Write and read Memory Bit %M0
var writeMemoryBit = await plc.WriteBoolAsync("%M0", true);
var readMemoryBit = await plc.ReadBoolAsync("%M0");
if (readMemoryBit.IsSuccess)
{
    Console.WriteLine($"%M0: {readMemoryBit.Data}");
}
else
{
    Console.WriteLine($"Read %M0 failed: {readMemoryBit.ErrorMessage}");
}
// Write and read Memory Word %MW0
var writeWord = await plc.WriteInt16Async("%MW0", 1500);
var readWord = await plc.ReadInt16Async("%MW0");
if (readWord.IsSuccess)
{
    Console.WriteLine($"%MW0: {readWord.Data}");
}
else
{
    Console.WriteLine($"Read %MW0 failed: {readWord.ErrorMessage}");
}
// Write and read Float at %MW20
var writeFloat = await plc.WriteFloatAsync("%MW20", 60.0f);
var readFloat = await plc.ReadFloatAsync("%MW20");
if (readFloat.IsSuccess)
{
    Console.WriteLine($"%MW20: {readFloat.Data}");
}
else
{
    Console.WriteLine($"Read %MW20 failed: {readFloat.ErrorMessage}");
}

await plc.DisconnectAsync();
```

Other Schneider TCP classes:

```csharp
using var m241 = new NWSchneiderM241Tcp("192.168.0.10", 502);
using var m251 = new NWSchneiderM251Tcp("192.168.0.10", 502);
```

### 3.7 Mitsubishi FX5U (MC Protocol 3E)

```csharp
using NWPLC;
using System.Text;

using var plc = new NWMitsubishiFX5UEthernet("192.168.0.10", port: 5007);
plc.AutoReconnect = false;
await plc.ConnectAsync();

// Write and read internal relay M0 (bit device)
var writeBit = await plc.WriteBoolAsync("M0", true);
var readBit = await plc.ReadBoolAsync("M0");
if (readBit.IsSuccess)
{
    Console.WriteLine($"M0: {readBit.Data}");
}
else
{
    Console.WriteLine($"Read M0 failed: {readBit.ErrorMessage}");
}
// Write and read input X0 and output Y0 (X and Y are OCTAL: X7 -> X10 -> X11)
var readInput = await plc.ReadBoolAsync("X0");
if (readInput.IsSuccess)
{
    Console.WriteLine($"X0: {readInput.Data}");
}
else
{
    Console.WriteLine($"Read X0 failed: {readInput.ErrorMessage}");
}
var writeOutput = await plc.WriteBoolAsync("Y0", true);
// Write and read data register D100 (word device)
var writeWord = await plc.WriteInt16Async("D100", 1234);
var readWord = await plc.ReadInt16Async("D100");
if (readWord.IsSuccess)
{
    Console.WriteLine($"D100: {readWord.Data}");
}
else
{
    Console.WriteLine($"Read D100 failed: {readWord.ErrorMessage}");
}
// Write and read one bit inside a word device (D100.5 = bit 5 of D100)
var writeWordBit = await plc.WriteBoolAsync("D100.5", true);
var readWordBit = await plc.ReadBoolAsync("D100.5");
if (readWordBit.IsSuccess)
{
    Console.WriteLine($"D100.5: {readWordBit.Data}");
}
else
{
    Console.WriteLine($"Read D100.5 failed: {readWordBit.ErrorMessage}");
}
// Write and read Float at D110 (spans D110-D111, ByteOrder default ABCD)
var writeFloat = await plc.WriteFloatAsync("D110", 123.45f);
var readFloat = await plc.ReadFloatAsync("D110");
if (readFloat.IsSuccess)
{
    Console.WriteLine($"D110: {readFloat.Data}");
}
else
{
    Console.WriteLine($"Read D110 failed: {readFloat.ErrorMessage}");
}
// Write and read a string in D120 with an explicit character length (10 characters)
var writeText = await plc.WriteStringAsync(
    "D120",
    "HELLO",
    characterLength: 10,
    dataFormat: StringDataFormat.OneRegisterIs1Character,
    encoding: Encoding.ASCII);
var readText = await plc.ReadStringAsync("D120", length: 10, encoding: Encoding.ASCII);
if (readText.IsSuccess)
{
    Console.WriteLine($"D120: {readText.Data}");
}
else
{
    Console.WriteLine($"Read D120 failed: {readText.ErrorMessage}");
}

await plc.DisconnectAsync();
```

Supported device names, radix, and address ranges:

| Device | Name | Type | Radix | Range | Notes |
| :--- | :--- | :--- | :--- | :--- | :--- |
| Internal Relay | `M` | Bit | Decimal | 0 - 32767 | `M0`, `M100` |
| Latch Relay | `L` | Bit | Decimal | 0 - 32767 | `L0` |
| Annunciator | `F` | Bit | Decimal | 0 - 32767 | `F0` |
| Input | `X` | Bit | **Octal** | 0 - 1023 | `X0`, `X7`, `X10` (octal, not decimal) |
| Output | `Y` | Bit | **Octal** | 0 - 1023 | `Y0`, `Y7`, `Y10` (octal, not decimal) |
| Link Relay | `B` | Bit | **Hex** | 0 - 32767 | `B1F`, `BFF` |
| Step Relay | `S` | Bit | Decimal | 0 - 4095 | `S0` |
| Special Relay | `SM` | Bit | Decimal | 0 - 9999 | `SM400` (always ON) |
| Link Special Relay | `SB` | Bit | **Hex** | 0 - 32767 | `SB1F` |
| Data Register | `D` | Word | Decimal | 0 - 7999 | `D100`, bit access `D100.5` |
| File Register | `R` | Word | Decimal | 0 - 32767 | `R100`, bit access `R100.5` |
| Link Register | `W` | Word | **Hex** | 0 - 32767 | `W1F0`, bit access `W1F0.5` |
| Special Register | `SD` | Word | Decimal | 0 - 11999 | `SD1000`, bit access `SD1000.5` |
| Link Special Register | `SW` | Word | **Hex** | 0 - 32767 | `SW1F0`, bit access `SW1F0.5` |
| Index Register | `Z` | Word | Decimal | 0 - 19 | `Z0` |
| Timer (contact / coil / current) | `TS` / `TC` / `TN` | Bit / Bit / Word | Decimal | 0 - 1023 | `TS0`, `TC0`, `TN0` |
| Counter (contact / coil / current) | `CS` / `CC` / `CN` | Bit / Bit / Word | Decimal | 0 - 1023 | `CS0`, `CC0`, `CN0` |
| Link relay local / other / register | `LCS` / `LCC` / `LCN` | Bit / Bit / Word | Decimal | 0 - 1023 | `LCS0`, `LCC0`, `LCN0` |
| Link special relay / register | `SS` / `SC` / `SN` / `LZ` | Bit / Bit / Word / Word | Decimal | 0 - 1023 / 0 - 1 | `SS0`, `SC0`, `SN0`, `LZ0` |

Address rules:

- Device names are case-insensitive: `d100` and `D100` are the same address.
- `X` and `Y` are **octal**. After `X7` comes `X10`, which is decimal 8 on the wire.
- `B`, `W`, `SB`, and `SW` are **hexadecimal**, so `W1F0` means W + 0x1F0.
- Bit inside a word device uses a dot suffix: `D100.5`, `R200.15`, `W1F0.3`.
- Station number can be prefixed with `1#D100` or `s=1;D100` when the PLC is behind a network module.

Transport settings (all exposed as properties, never as constructor arguments except `ipAddress` and `port`):

```csharp
using var plc = new NWMitsubishiFX5UEthernet("192.168.0.10", port: 5007);
plc.NetworkNumber = 0;             // Network number in the MC 3E header
plc.PcNumber = 0xFF;               // PC number in the MC 3E header (0xFF = own station)
plc.DestinationModuleIo = 0x03FF;  // Destination module I/O number (0x03FF = own station)
plc.DestinationModuleStation = 0;  // Destination module station number
plc.MonitoringTimer = 0x0010;      // PLC monitoring timer, unit 250 ms (0x0010 = 4 seconds)
```

Root shortcut:

```csharp
using var plc = new NWMitsubishi("192.168.0.10", 5007);
```

### 3.7b Mitsubishi MELSEC-Q EasySocket

`NWMitsubishiEasySocket` uses TCP port 5007 by default. Set `UseUDP = true` and `Port = 5006` before connecting for UDP. It supports MELSEC-Q device addresses such as `D100`, `M0`, and Motion CPU registers such as `#0`.

```csharp
using NWPLC;

using var plc = new NWMitsubishiEasySocket("192.168.1.10");
plc.AutoReconnect = false;
var connection = await plc.ConnectAsync();
if (connection.IsSuccess)
{
    var value = await plc.ReadUInt16Async("D100");
    if (value.IsSuccess)
    {
        Console.WriteLine(value.Data);
    }
    else
    {
        Console.WriteLine(value.ErrorMessage);
    }
}
else
{
    Console.WriteLine(connection.ErrorMessage);
}
```

### 3.8 Siemens S7-1200 / S7-1500 (S7comm, ISO-on-TCP)

```csharp
using NWPLC;

using var plc = new NWSiemensS7Tcp("192.168.0.1", port: 102, rack: 0, slot: 1);
plc.AutoReconnect = false;
await plc.ConnectAsync();

// Bit memory (M), inputs (I), outputs (Q)
var m0 = await plc.ReadBoolAsync("M0.0");
var i0 = await plc.ReadBoolAsync("I0.1");
await plc.WriteBoolAsync("M10.3", true);

// Word and 32-bit memory
var mw100 = await plc.ReadInt16Async("MW100");
var md200 = await plc.ReadFloatAsync("MD200");
await plc.WriteInt16Async("MW110", 1234);

// Data Block (must be non-optimized in TIA Portal)
var dbWords = await plc.ReadWordsAsync("DB1.DBW0", quantity: 10);
var dbBit = await plc.ReadBoolAsync("DB1.DBX0.2");
await plc.WriteFloatAsync("DB1.DBD10", 12.5f);

// S7 STRING stored at DBB20 with a 20-character capacity
var text = await plc.ReadStringAsync("DB1.DBB20", 20);
await plc.WriteStringAsync("DB1.DBB20", "LINE-01", characterLength: 20,
    dataFormat: StringDataFormat.OneRegisterIs2CharacterNonSwap);
```

Notes:
- Default endpoint is port `102`, rack `0`, slot `1` (typical S7-1200/S7-1500 connection).
- In TIA Portal enable **"Permit access with PUT/GET communication from remote partner"**.
- Target Data Blocks must be **non-optimized** (`Optimized block access` off). Symbolic addressing is not supported by this client.
- S7 `STRING` is handled natively: the 2-byte header `[max][actual]` is read/written by `SiemensS7String`. The `length` argument is the STRING **capacity** (max characters), and `StringDataFormat` is ignored because S7 stores characters as consecutive bytes.
- Byte order is `ABCD` (S7 is big-endian), so `ReadFloat("MD200")` is correct out of the box.

### 3.9 Delta DVP Ethernet (Modbus TCP)

`NWDeltaDVPEthernet` connects to Delta DVP-Series PLCs equipped with Ethernet (such as DVPEN01-SL, DVP-SE, DVP-ES2-E, and DVP-SV2) on default Port `502` with `CDAB` byte order.

```csharp
using NWPLC;

using var plc = new NWDeltaDVPEthernet("192.168.1.5", port: 502, stationId: 1);
plc.AutoReconnect = false;
await plc.ConnectAsync();

// Write and read Auxiliary Relay M0 (M0 = internal relay 0)
var writeM = await plc.WriteBoolAsync("M0", true);
var readM = await plc.ReadBoolAsync("M0");
if (readM.IsSuccess)
{
    Console.WriteLine($"M0: {readM.Data}");
}
else
{
    Console.WriteLine($"Read M0 failed: {readM.ErrorMessage}");
}

// Read digital input X0 and write output Y0 (X and Y use octal numbering: X0..X377, Y0..Y377)
var readX = await plc.ReadBoolAsync("X0");
var writeY = await plc.WriteBoolAsync("Y10", true);

// Write and read Data Register D100 (D100 = 16-bit data register 100)
var writeD = await plc.WriteInt16Async("D100", 1234);
var readD = await plc.ReadInt16Async("D100");
if (readD.IsSuccess)
{
    Console.WriteLine($"D100: {readD.Data}");
}
else
{
    Console.WriteLine($"Read D100 failed: {readD.ErrorMessage}");
}

// Read/write 32-bit counter C200 (4 bytes per counter register)
var writeC200 = await plc.WriteInt32Async("C200", 100000);
var readC200 = await plc.ReadInt32Async("C200");

await plc.DisconnectAsync();
```

Supported Delta DVP device areas:

| Device | Type | Radix | Range | Access |
| :--- | :--- | :--- | :--- | :--- |
| `X` | Bit | **Octal** | `0..377` (`0..255` dec) | Read-only (FC `0x02`) |
| `Y` | Bit | **Octal** | `0..377` (`0..255` dec) | Read / Write (FC `0x01`, `0x05`, `0x0F`) |
| `M` | Bit | Decimal | `0..4095` | Read / Write (`0..1535` at `0x0800+n`, `1536..4095` at `0xAA00+n`) |
| `S` | Bit | Decimal | `0..1023` | Read / Write (FC `0x01`, `0x05`, `0x0F`) |
| `T` | Bit / Word | Decimal | `0..255` | Bit via `ReadBool`/`WriteBool`; 16-bit value via `ReadInt16`/`WriteInt16` |
| `C` | Bit / Word | Decimal | `0..255` | Bit via `ReadBool`/`WriteBool`; `0..199` 16-bit, `200..255` 32-bit (`C_32Bit`) |
| `D` | Word | Decimal | `0..11999` | Read / Write (`0..4095` at `0x1000+n`, `4096..11999` at `0x8000+n`), bit access `D100.5` |

### 3.10 OPC UA

`NWOpcUaClient` uses `opc.tcp://` endpoints. Both OPC clients inherit `IPlcClient` through `NWOpcClientBase` and `PlcClientBase`; typed `Read*` and `Write*` methods remain available. Access discovery, browsing, tag metadata, and other OPC-specific methods through the concrete client.

| Client | Included target frameworks | Runtime requirement |
| :--- | :--- | :--- |
| `NWOpcUaClient` | `net472`, `net6.0`, `net8.0`, `net10.0` | A reachable OPC UA server |
| `NWOpcDaClient` | `net47`, `net472`, `net6.0`, `net8.0`, `net10.0` | Windows and a registered local OPC DA COM server |

Neither concrete OPC client is included in `netstandard2.0`. OPC UA is also excluded from `net47`.

#### Discovery, connection, and typed access

Discover endpoints and select the server's security policy, security mode, and supported authentication method. `OpcUaEndpoint.CreateClient()` preserves that selection. This example selects a secure endpoint with anonymous authentication; choose a policy and authentication method offered by your server.

```csharp
using System;
using NWPLC;

using var discovery = new NWOpcUaClient("opc.tcp://127.0.0.1:4840");
var endpoints = await discovery.DiscoverAsync();
if (!endpoints.IsSuccess)
{
    Console.WriteLine(endpoints.ErrorMessage);
    return;
}
var selected = Array.Find(endpoints.Data, endpoint =>
    endpoint.SecurityMode == "Sign & Encrypt" &&
    endpoint.SecurityPolicy == "Basic256Sha256" && endpoint.SupportsAnonymous);
if (selected == null)
{
    Console.WriteLine("No matching endpoint. Choose a policy and authentication method offered by the server.");
    return;
}

using var plc = selected.CreateClient();
plc.AutoReconnect = true; // Optional; the default is false.
plc.SessionName = "NWPLC";
// Set this variable only after independently verifying the server certificate thumbprint.
// An already trusted server certificate does not need this override.
plc.TrustedServerThumbprint = Environment.GetEnvironmentVariable("OPC_UA_SERVER_THUMBPRINT");

// Register before connecting to receive the initial connection notification.
plc.ConnectionOpened += (_, __) => Console.WriteLine("Connected or reconnected");
plc.ConnectionClosed += (_, __) => Console.WriteLine("Disconnected");
var connected = await plc.ConnectAsync();
if (!connected.IsSuccess)
{
    Console.WriteLine(connected.ErrorMessage);
    return;
}
try
{
    // ns=0;i=2258 is the standard Server CurrentTime node.
    var tag = await plc.ReadTagAsync("ns=0;i=2258");
    if (!tag.IsSuccess)
        Console.WriteLine(tag.ErrorMessage);
    else if (!tag.Data.IsGood)
        Console.WriteLine(tag.Data.Quality);
    else
        Console.WriteLine(tag.Data.Value);

    // Replace ns=2;s=Counter with an actual Int32 variable found through Browse.
    var number = await plc.ReadInt32Async("ns=2;s=Counter");
    if (number.IsSuccess)
        Console.WriteLine(number.Data); // int, without a cast from object.
    else
        Console.WriteLine(number.ErrorMessage);

    // This example requires a writable Int32 variable with the matching NodeId.
    var written = await plc.WriteInt32Async("ns=2;s=Counter", 123);
    if (!written.IsSuccess)
        Console.WriteLine(written.ErrorMessage);
}
finally
{
    await plc.DisconnectAsync();
}
```

`ConnectionOpened` reports the first successful connection, successful reconnect, or recovery of the current session. `ConnectionClosed` reports a loss detected by keep-alive or a failed request, an explicit disconnect, or disposal of an established connection. Initial connection failure does not raise `ConnectionClosed`. Events run in order on a worker thread; marshal UI changes with WinForms `BeginInvoke` or Avalonia `Dispatcher.UIThread`.

For username authentication, select an endpoint with `SupportsUserName == true` and set `UserName` and `Password` before connecting. Password authentication requires an encrypted channel or encrypted user token. For certificate authentication, select an endpoint with `SupportsCertificate == true` and set `UserCertificateFile`, `PrivateKeyFile` (PEM), and optionally `PrivateKeyPassword`. Choose one authentication method. `UseClientCertificateUri` can use the application URI in the client certificate. Server certificates are validated; verify a certificate independently before trusting its thumbprint.

#### Browse, attributes, and subscriptions

`BrowseAsync()` starts at the Objects folder. Pass a returned branch `Address` to `BrowseAsync(address)` to expand it, and read variables where `IsVariable` is true. `ReadDisplayNameAsync(nodeId)` returns the display name. `ReadAttributesAsync(nodeId)` returns the node's attribute rows.

`ReadTagAsync(nodeId)` returns an `OpcTagValue` with `Address`, native `Value`, `IsGood`, `Quality`, `Timestamp`, `SourceTimestamp`, and `ServerTimestamp`. Check request `IsSuccess` and tag `IsGood`. `ReadTagsAsync(id1, id2)` reads explicit NodeIds and preserves each tag's quality.

Run this subscription example while the client from the connection example remains connected:

```csharp
// Replace ns=2;s=Counter with the actual NodeId of the variable to monitor.
var nodeId = "ns=2;s=Counter";
var updates = new Progress<OpcTagValue>(tag =>
{
    if (tag.IsGood)
        Console.WriteLine(tag.Value);
    else
        Console.WriteLine(tag.Quality);
});
var monitored = await plc.SubscribeAsync(nodeId, interval: 500, updates: updates);
if (!monitored.IsSuccess)
    Console.WriteLine(monitored.ErrorMessage);
```

Intervals range from `100` to `60000` milliseconds. Keep the client and callback alive while monitoring. Successful registrations are restored when the session reconnects. When monitoring ends, call `UnsubscribeAsync(nodeId)` and check the returned `IsSuccess`. Explicit disconnect or disposal clears registrations; subscribe again after a new manual connection.

#### Native value semantics and reconnect (both OPC clients)

| Read method | Required native type | Type of `result.Data` |
| :--- | :--- | :--- |
| `ReadBoolAsync(address)` | Boolean | `bool` |
| `ReadInt16Async(address)` | Int16 | `short` |
| `ReadUInt16Async(address)` | UInt16 | `ushort` |
| `ReadInt32Async(address)` | Int32 | `int` |
| `ReadUInt32Async(address)` | UInt32 | `uint` |
| `ReadInt64Async(address)` | Int64 | `long` |
| `ReadUInt64Async(address)` | UInt64 | `ulong` |
| `ReadFloatAsync(address)` | Float | `float` |
| `ReadDoubleAsync(address)` | Double | `double` |
| `ReadStringAsync(address, length: 100)` | String | `string` |

Use a NodeId for OPC UA and an Item ID for OPC DA. Synchronous methods such as `ReadBool(address)` and `ReadInt32(address)` are also available. Typed reads validate quality and type: `ReadInt32Async` rejects an Int16 value rather than converting it. Generic `ReadTagAsync` exposes the native value through an `object` property. `var` performs compiler type inference, not runtime conversion.

Typed writes, or `WriteValueAsync(address, value)`, require a value matching the server variable's type. `ReadInt32Async(address, quantity: 4)` reads four elements from one native Int32 array; it does not read consecutive NodeIds or Item IDs. Use `ReadTagsAsync` for different addresses.

OPC transports native values, so PLC register byte order, slave IDs, and register string packing do not apply. Compatibility parameters such as string-read `length` do not truncate the native string. The length-aware string-write overload sends the native string without register padding.

For both clients, `AutoReconnect` defaults to `false`. After an explicit connection, setting it to `true` allows a request that fails because of connection loss to reconnect once and retry that same request once. Reads, writes, and browsing use this recovery path. Recovery is request-driven; it does not start a periodic background retry loop. Account for repeated write effects when retrying writes. Explicit `Disconnect` / `DisconnectAsync` stops recovery until the next explicit connection. An idle OPC UA subscription needs a new request to trigger reconnect after session loss.

### 3.11 OPC DA (Windows)

`NWOpcDaClient` uses a local Windows COM server registered under a ProgID. Install and register the server first and use compatible client/server architectures. This client has no remote-host constructor argument. OPC UA security policies, NodeIds, connection events, and subscriptions are not OPC DA APIs in this library; the OPC DA demo refreshes monitored items by polling.

```csharp
using System;
using NWPLC;

// Enumerate the OPC DA server ProgIDs registered on this Windows computer.
var servers = NWOpcDaClient.DiscoverLocalServers();
foreach (var progId in servers)
    Console.WriteLine(progId);

// Replace this placeholder with a ProgID returned by discovery or the demo's Scan button.
using var plc = new NWOpcDaClient("Your.Server.ProgID");
plc.AutoReconnect = true; // Optional, request-driven recovery; the default is false.
var connected = await plc.ConnectAsync();
if (!connected.IsSuccess)
{
    Console.WriteLine(connected.ErrorMessage);
    return;
}
try
{
    // Replace this placeholder with the exact Item ID of an Int32 item on the server.
    var itemId = "Your.Int32.Item.ID";
    var result = await plc.ReadInt32Async(itemId);
    if (result.IsSuccess)
        Console.WriteLine(result.Data);
    else
        Console.WriteLine(result.ErrorMessage);

    // The same Item ID must identify a writable Int32 item.
    var written = await plc.WriteInt32Async(itemId, 123);
    if (!written.IsSuccess)
        Console.WriteLine(written.ErrorMessage);
}
finally
{
    await plc.DisconnectAsync();
}
```

`NWOpcDaClient` also inherits `IPlcClient`; its native reads and writes follow the table above. `ReadTagAsync(itemId)` returns native `Value`, `IsGood`, `Quality`, and `Timestamp`. Check request success and tag quality. `BrowseAsync()` lists the root, and `BrowseAsync(branch.Address)` expands a branch. Pass returned branch addresses unchanged. If browsing is unsupported, enter an Item ID supplied by the server. Item IDs have no universal PLC prefix format.

Both demos provide **Connect**, **Read**, **Write**, and **Address List** reference tabs with **Copy Code** for OPC UA/DA. OPC DA examples follow the selected ProgID and entered or selected Item ID. Monitor rows provide an address copy button and **Delete Monitor**.

## 4. Reading and Writing Strings

For register-based PLC protocols, strings are stored inside 16-bit PLC registers. OPC UA and OPC DA use native strings as described above. Three register layouts are supported through `StringDataFormat`:

| `StringDataFormat` | Layout | Example `"AB"` |
| :--- | :--- | :--- |
| `OneRegisterIs1Character` | 1 register = 1 character, character in high byte, low byte ignored | Register 1 = `0x4100`, Register 2 = `0x4200` |
| `OneRegisterIs2CharacterNonSwap` | 1 register = 2 characters, high byte first | Register 1 = `0x4142` |
| `OneRegisterIs2CharacterSwap` | 1 register = 2 characters, low byte first | Register 1 = `0x4241` |

`length` is always the number of registers read. Two-character formats therefore return up to two characters per register.

### 4.1 Read String

```csharp
using NWPLC;
using System.Text;

using var plc = new NWModbusTcp("192.168.1.10", 502, slaveId: 1);
plc.AutoReconnect = false;
await plc.ConnectAsync();

// 1 register = 1 character (default)
var readOneChar = await plc.ReadStringAsync(
    "4x100",
    length: 10,
    dataFormat: StringDataFormat.OneRegisterIs1Character,
    encoding: Encoding.ASCII);
if (readOneChar.IsSuccess)
{
    Console.WriteLine($"OneRegisterIs1Character: {readOneChar.Data}");
}
else
{
    Console.WriteLine($"Read failed: {readOneChar.ErrorMessage}");
}

// 1 register = 2 characters, high byte first (no swap)
var readNoSwap = await plc.ReadStringAsync(
    "4x100",
    length: 10,
    dataFormat: StringDataFormat.OneRegisterIs2CharacterNonSwap,
    encoding: Encoding.ASCII);
if (readNoSwap.IsSuccess)
{
    Console.WriteLine($"OneRegisterIs2CharacterNonSwap: {readNoSwap.Data}");
}
else
{
    Console.WriteLine($"Read failed: {readNoSwap.ErrorMessage}");
}

// 1 register = 2 characters, low byte first (swap)
var readSwap = await plc.ReadStringAsync(
    "4x100",
    length: 10,
    dataFormat: StringDataFormat.OneRegisterIs2CharacterSwap,
    encoding: Encoding.ASCII);
if (readSwap.IsSuccess)
{
    Console.WriteLine($"OneRegisterIs2CharacterSwap: {readSwap.Data}");
}
else
{
    Console.WriteLine($"Read failed: {readSwap.ErrorMessage}");
}

await plc.DisconnectAsync();
```

Omitting `dataFormat` uses `OneRegisterIs1Character`:

```csharp
var readDefault = await plc.ReadStringAsync("4x100", length: 10);
```

### 4.2 Write String

Point the address at the fixed character area of your PLC and pass `characterLength`:

- shorter text is padded with `0x00` up to `characterLength`
- longer text is truncated to `characterLength`
- the written register count always matches the declared area

```csharp
using NWPLC;
using System.Text;

using var plc = new NWModbusTcp("192.168.1.10", 502, slaveId: 1);
plc.AutoReconnect = false;
await plc.ConnectAsync();

// The PLC field at 4x100 holds 10 characters.
// "HELLO" is 5 characters, so the remaining 5 are padded with 0x00.
var writeText = await plc.WriteStringAsync(
    "4x100",
    "HELLO",
    characterLength: 10,
    dataFormat: StringDataFormat.OneRegisterIs1Character,
    encoding: Encoding.ASCII);
if (writeText.IsSuccess)
{
    Console.WriteLine("Write string succeeded.");
}
else
{
    Console.WriteLine($"Write failed: {writeText.ErrorMessage}");
}

await plc.DisconnectAsync();
```

The same call works with the other two layouts:

```csharp
// 1 register = 2 characters, high byte first -> 5 registers for 10 characters
var writeNoSwap = await plc.WriteStringAsync(
    "4x200",
    "HELLO",
    characterLength: 10,
    dataFormat: StringDataFormat.OneRegisterIs2CharacterNonSwap,
    encoding: Encoding.ASCII);

// 1 register = 2 characters, low byte first -> 5 registers for 10 characters
var writeSwap = await plc.WriteStringAsync(
    "4x300",
    "HELLO",
    characterLength: 10,
    dataFormat: StringDataFormat.OneRegisterIs2CharacterSwap,
    encoding: Encoding.ASCII);
```

### 4.3 Read Back After Write

Use a matching field length and `dataFormat` on read and write so the text round-trips exactly. Trailing `0x00` padding is trimmed automatically.

```csharp
using NWPLC;
using System.Text;

using var plc = new NWModbusTcp("192.168.1.10", 502, slaveId: 1);
plc.AutoReconnect = false;
await plc.ConnectAsync();

// The PLC field at 4x100 holds 10 characters.
var writeText = await plc.WriteStringAsync(
    "4x100",
    "HELLO",
    characterLength: 10,
    dataFormat: StringDataFormat.OneRegisterIs1Character,
    encoding: Encoding.ASCII);
if (writeText.IsSuccess)
{
    Console.WriteLine("Write string succeeded.");
}
else
{
    Console.WriteLine($"Write failed: {writeText.ErrorMessage}");
}

// Read the same area back: length = number of registers, not characters.
var readText = await plc.ReadStringAsync(
    "4x100",
    length: 10,
    dataFormat: StringDataFormat.OneRegisterIs1Character,
    encoding: Encoding.ASCII);
if (readText.IsSuccess)
{
    // Prints "HELLO" (the 5 padding characters are trimmed)
    Console.WriteLine($"Read back: {readText.Data}");
}
else
{
    Console.WriteLine($"Read failed: {readText.ErrorMessage}");
}

await plc.DisconnectAsync();
```

| `StringDataFormat` | `characterLength: 10` needs |
| :--- | :--- |
| `OneRegisterIs1Character` | `length: 10` registers |
| `OneRegisterIs2CharacterNonSwap` | `length: 5` registers |
| `OneRegisterIs2CharacterSwap` | `length: 5` registers |

---

## 5. NetToCXSim.Core (Omron CX-Simulator Direct Memory Access)

`NetToCXSim.Core` is bundled inside `NWPLC.dll` under its own dedicated namespace (`NetToCXSim.Core`) with its original class name (`OmronSimulatorEngine`) and interface (`IOmronSimulatorEngine`). `OmronSimulatorEngine` inherits `PlcClientBase` (`IPlcClient`), so it uses the exact same `ConnectAsync`, `Read*Async`, `Write*Async`, and `PlcResult` API as every other PLC client in `NWPLC`, while keeping all original `IOmronSimulatorEngine` methods (`Attach`, `Detach`, `ReadBit`, `ReadWord`, `ReadBytes`, `WriteBytes`) intact.

> **Platform note:** Direct process memory access (`CxCpuMain.exe` / `CxCpuMainCS2.exe`) is Windows-only and requires a running CX-Simulator instance on the same machine.

### 5.1 Connect, Read, Write, and Disconnect (`IPlcClient`)

```csharp
using System;
using System.Text;
using NWPLC;
using NetToCXSim.Core;

using IPlcClient plc = new OmronSimulatorEngine();
plc.AutoReconnect = false;

var conn = await plc.ConnectAsync();
if (!conn.IsSuccess)
{
    Console.WriteLine($"Connect failed: {conn.ErrorMessage}");
    return;
}

// Single Read (Sync & Async)
var rBit = await plc.ReadBoolAsync("W0.00");   // W0.00 = Work Area word 0, bit 0
var rI16 = await plc.ReadInt16Async("D0");     // D0    = Data Memory word 0
var rI32 = await plc.ReadInt32Async("D2");     // D2    = 32-bit integer at D2..D3
var rFlt = await plc.ReadFloatAsync("D10");    // D10   = 32-bit float at D10..D11
// --- String Read (length = number of 16-bit registers to read, NOT character count) ---
// Example: start at D20 with length: 5 reads 5 consecutive registers (D20..D24):
// 1) OneRegisterIs1Character        -> 5 registers = up to 5 characters (high byte of each register)
var rStr1Ch = await plc.ReadStringAsync(
    "D20",
    length: 5,
    dataFormat: StringDataFormat.OneRegisterIs1Character,
    encoding: Encoding.ASCII);

// 2) OneRegisterIs2CharacterNonSwap -> 5 registers = up to 10 characters (high byte first, then low byte)
var rStr2Ch = await plc.ReadStringAsync(
    "D20",
    length: 5,
    dataFormat: StringDataFormat.OneRegisterIs2CharacterNonSwap,
    encoding: Encoding.ASCII);

// 3) OneRegisterIs2CharacterSwap    -> 5 registers = up to 10 characters (low byte first, then high byte)
var rStr2ChSwap = await plc.ReadStringAsync(
    "D20",
    length: 5,
    dataFormat: StringDataFormat.OneRegisterIs2CharacterSwap,
    encoding: Encoding.ASCII);

if (rStr2ChSwap.IsSuccess)
{
    Console.WriteLine($"D20..D24 string = {rStr2ChSwap.Data}");
}
else
{
    Console.WriteLine($"String read failed: {rStr2ChSwap.ErrorMessage}");
}

if (rI16.IsSuccess)
{
    Console.WriteLine($"D0 = {rI16.Data}");
}
else
{
    Console.WriteLine($"Read failed: {rI16.ErrorMessage}");
}

// Multiple / Batch Read (always pass quantity: by name)
var batchWords = await plc.ReadInt16Async("D0", quantity: 10);   // D0..D9
var batchFloats = await plc.ReadFloatAsync("D10", quantity: 5);  // 5 floats starting at D10

// Single & Batch Write
var wBit = await plc.WriteBoolAsync("W0.00", true);              // W0.00 = ON
var wI16 = await plc.WriteInt16Async("D0", 1234);                // D0 = 1234
// --- String Write (characterLength = total PLC field width in characters; remaining bytes padded with 0x00) ---
// 1) OneRegisterIs1Character        -> characterLength: 5 writes 5 registers (D20..D24); read back with length: 5
var wStr1Ch = await plc.WriteStringAsync(
    "D20",
    "HELLO",
    characterLength: 5,
    dataFormat: StringDataFormat.OneRegisterIs1Character,
    encoding: Encoding.ASCII);

// 2) OneRegisterIs2CharacterNonSwap -> characterLength: 10 writes 5 registers (D20..D24); read back with length: 5
var wStr2Ch = await plc.WriteStringAsync(
    "D20",
    "HELLO",
    characterLength: 10,
    dataFormat: StringDataFormat.OneRegisterIs2CharacterNonSwap,
    encoding: Encoding.ASCII);

// 3) OneRegisterIs2CharacterSwap    -> characterLength: 10 writes 5 registers (D20..D24); read back with length: 5
var wStr2ChSwap = await plc.WriteStringAsync(
    "D20",
    "HELLO",
    characterLength: 10,
    dataFormat: StringDataFormat.OneRegisterIs2CharacterSwap,
    encoding: Encoding.ASCII);

if (!wStr2ChSwap.IsSuccess)
{
    Console.WriteLine($"String write failed: {wStr2ChSwap.ErrorMessage}");
}

if (!wI16.IsSuccess)
{
    Console.WriteLine($"Write failed: {wI16.ErrorMessage}");
}

await plc.DisconnectAsync();
```

### 5.2 Supported Memory Areas (`NetToCXSim.Core`)

| Area Enum (`OmronSimulatorEngine.MemoryArea`) | Address Syntax | Example | Description |
| :--- | :--- | :--- | :--- |
| `CIO` | `CIO<word>`, `CIO<word>.<bit>`, `<word>.<bit>` | `CIO0`, `CIO100.0`, `0.00` | Core I/O Area |
| `WR` | `W<word>`, `W<word>.<bit>` | `W0`, `W0.0` | Work Area |
| `HR` | `H<word>`, `H<word>.<bit>` | `H0`, `H10.5` | Holding Area |
| `AR` | `A` (via enum `MemoryArea.AR`) | `ReadWord(MemoryArea.AR, 0)` | Auxiliary Area |
| `DM` | `D<word>`, `D<word>.<bit>` | `D0`, `D100.5` | Data Memory Area |
| `EM` | via enum `MemoryArea.EM` | `ReadWord(MemoryArea.EM, 0)` | Extended Memory Area |
| `TIM_PV` / `TIM_FLAG` | `T<n>`, `TIM<n>` | `T0`, `TIM10` | Timer Present Value (word) & Completion Flag (bit) |
| `CNT_PV` / `CNT_FLAG` | `C<n>`, `CNT<n>` | `C0`, `CNT10` | Counter Present Value (word) & Completion Flag (bit) |

---

## 6. NetToGXSim3.Core (Mitsubishi GX Simulator 3 Direct Memory Access)

`NetToGXSim3.Core` is bundled inside `NWPLC.dll` under its own dedicated namespace (`NetToGXSim3.Core`) with its original class name (`GxSimulatorEngine`). `GxSimulatorEngine` inherits `PlcClientBase` (`IPlcClient`), so it uses the exact same `ConnectAsync`, `Read*Async`, `Write*Async`, and `PlcResult` API as every other PLC client in `NWPLC`, while preserving all original `GxSimulatorEngine` methods (`Connect(int)`, `ReadDevice`, `WriteDevice`, `ReadDeviceBlockWords`, `WriteDeviceBlockWords`, `ReadDeviceBlockBits`, `WriteDeviceBlockBits`).

> **Platform note:** Direct shared-memory (`FSimRun3` / `RSimRun3` / `LSimRun3`) and COM fallback access is Windows-only and requires a running GX Simulator 3 instance on the same machine.

### 6.1 Connect, Read, Write, and Disconnect (`IPlcClient`)

```csharp
using System;
using System.Text;
using NWPLC;
using NetToGXSim3.Core;

using IPlcClient plc = new GxSimulatorEngine();
plc.AutoReconnect = false;

var conn = await plc.ConnectAsync();
if (!conn.IsSuccess)
{
    Console.WriteLine($"Connect failed: {conn.ErrorMessage}");
    return;
}

// Single Read (Sync & Async)
var rBit = await plc.ReadBoolAsync("M0");      // M0  = internal relay bit 0
var rI16 = await plc.ReadInt16Async("D0");     // D0  = data register 0
var rI32 = await plc.ReadInt32Async("D2");     // D2  = 32-bit integer at D2..D3
var rFlt = await plc.ReadFloatAsync("D10");    // D10 = 32-bit float at D10..D11

// --- String Read (length = number of 16-bit registers to read, NOT character count) ---
// Example: start at D20 with length: 5 reads 5 consecutive registers (D20..D24):
// 1) OneRegisterIs1Character        -> 5 registers = up to 5 characters (high byte of each register)
var rStr1Ch = await plc.ReadStringAsync(
    "D20",
    length: 5,
    dataFormat: StringDataFormat.OneRegisterIs1Character,
    encoding: Encoding.ASCII);

// 2) OneRegisterIs2CharacterNonSwap -> 5 registers = up to 10 characters (high byte first, then low byte)
var rStr2Ch = await plc.ReadStringAsync(
    "D20",
    length: 5,
    dataFormat: StringDataFormat.OneRegisterIs2CharacterNonSwap,
    encoding: Encoding.ASCII);

// 3) OneRegisterIs2CharacterSwap    -> 5 registers = up to 10 characters (low byte first, then high byte)
var rStr2ChSwap = await plc.ReadStringAsync(
    "D20",
    length: 5,
    dataFormat: StringDataFormat.OneRegisterIs2CharacterSwap,
    encoding: Encoding.ASCII);

if (rStr2ChSwap.IsSuccess)
{
    Console.WriteLine($"D20..D24 string = {rStr2ChSwap.Data}");
}
else
{
    Console.WriteLine($"String read failed: {rStr2ChSwap.ErrorMessage}");
}

// Multiple / Batch Read (always pass quantity: by name)
var batchWords = await plc.ReadInt16Async("D0", quantity: 10);   // D0..D9
var batchFloats = await plc.ReadFloatAsync("D10", quantity: 5);  // 5 floats starting at D10

// Single & Batch Write
var wBit = await plc.WriteBoolAsync("M0", true);                 // M0 = ON
var wI16 = await plc.WriteInt16Async("D0", 1234);                // D0 = 1234

// --- String Write (characterLength = total PLC field width in characters; remaining bytes padded with 0x00) ---
// 1) OneRegisterIs1Character        -> characterLength: 5 writes 5 registers (D20..D24); read back with length: 5
var wStr1Ch = await plc.WriteStringAsync(
    "D20",
    "HELLO",
    characterLength: 5,
    dataFormat: StringDataFormat.OneRegisterIs1Character,
    encoding: Encoding.ASCII);

// 2) OneRegisterIs2CharacterNonSwap -> characterLength: 10 writes 5 registers (D20..D24); read back with length: 5
var wStr2Ch = await plc.WriteStringAsync(
    "D20",
    "HELLO",
    characterLength: 10,
    dataFormat: StringDataFormat.OneRegisterIs2CharacterNonSwap,
    encoding: Encoding.ASCII);

// 3) OneRegisterIs2CharacterSwap    -> characterLength: 10 writes 5 registers (D20..D24); read back with length: 5
var wStr2ChSwap = await plc.WriteStringAsync(
    "D20",
    "HELLO",
    characterLength: 10,
    dataFormat: StringDataFormat.OneRegisterIs2CharacterSwap,
    encoding: Encoding.ASCII);

if (!wStr2ChSwap.IsSuccess)
{
    Console.WriteLine($"String write failed: {wStr2ChSwap.ErrorMessage}");
}

await plc.DisconnectAsync();
```

### 6.2 Supported Devices (`NetToGXSim3.Core`)

| Device | Prefix | Example | Data Type | Notes |
| :--- | :--- | :--- | :--- | :--- |
| **Data Register** | `D` | `D0`, `D100`, `D7999` | Word / Int32 / Float / String | Decimal word registers |
| **Data Register Bit** | `D.bit` | `D100.0`, `D100.15` | Bit (`bool`) | Bit 0..15 inside a D register |
| **File Register** | `R` / `ZR` | `R0`, `R100`, `ZR0` | Word / Int32 / Float | File registers (`R0..R32767`) |
| **Link Register** | `W` | `W0`, `W100` | Word (16-bit) | Link registers (`W0..W511`) |
| **Internal Relay** | `M` | `M0`, `M100`, `M7679` | Bit (`bool`) | Decimal bit relays |
| **Latch Relay** | `L` | `L0`, `L100`, `L7679` | Bit (`bool`) | Decimal latch bit relays |
| **Input Relay** | `X` | `X0`, `X7`, `X10` | Bit (`bool`) | Octal input bits |
| **Output Relay** | `Y` | `Y0`, `Y7`, `Y10` | Bit (`bool`) | Octal output bits |

---

## 7. Result Envelope & Error Codes

### 7.1 `PlcResult` / `PlcResult<T>` contract

Every public operation returns `PlcResult` (or `PlcResult<T>`), never throws for PLC, address, or transport failures.

| Member | Failure value | Meaning |
| :--- | :--- | :--- |
| `IsSuccess` | `false` | Operation did not complete successfully |
| `Data` / `Content` | `null` / `default(T)` | No payload is produced on failure (never zero-filled) |
| `ErrorMessage` / `Message` | non-empty string | Human-readable reason, including protocol detail |
| `ErrorCode` | one of `PlcErrorCode` | Stable numeric category (see 7.2) |

```csharp
var res = await plc.ReadWordsAsync("DB1.DBW0", 10);
if (!res.IsSuccess)
{
    Console.WriteLine($"Code: {res.ErrorCode} - {res.ErrorMessage}");
    // e.g. Code: -300 - S7 read item rejected: address out of range or invalid (0x05)
}
```

### 7.2 Error code table (`src/Core/PlcErrorCode.cs`)

All drivers use the same constants. Protocol-specific detail (S7 item code, Modbus exception code, end code) is appended to `ErrorMessage`, so the numeric code never changes per brand.

| Code | Constant | Meaning | Typical cause / action |
| :--- | :--- | :--- | :--- |
| `0` | `Success` | Operation succeeded | - |
| `-1` | `Unknown` | Unclassified failure | Inspect `ErrorMessage` |
| `-100` | `ConnectionFailed` | Connection could not be opened | Wrong IP/port, refused, host unreachable; Siemens COTP/TSAP rejected |
| `-101` | `ConnectionTimeout` | Connect attempt timed out | `ConnectTimeout` elapsed; check cable, IP, rack/slot |
| `-102` | `NotConnected` | Client is not connected | Call `Connect()`; with `AutoReconnect = false` the driver fails fast |
| `-103` | `SendFailed` | Writing the request to the transport failed | Socket closed mid-request; reconnect |
| `-104` | `ReceiveTimeout` | No complete response before `ReceiveTimeout` | PLC slow/not answering; driver disconnects so retry can fire |
| `-105` | `ConnectionLost` | Peer closed or frame truncated mid-read | PLC reboot/cable drop; reconnect |
| `-106` | `CommunicationError` | Other transport/socket exception | Inspect `ErrorMessage` |
| `-200` | `InvalidAddress` | Address syntax or device not supported | Fix string (e.g. `M0.8` is invalid: bit is 0-7) |
| `-201` | `InvalidQuantity` | Quantity is zero or invalid | Pass `quantity >= 1` |
| `-202` | `InvalidValue` | Value/array null, empty, or out of range | e.g. S7 STRING longer than its capacity |
| `-300` | `ProtocolError` | PLC received the request and rejected it | Bad/absent address, DB optimized, permission denied, Modbus exception |
| `-301` | `InvalidResponse` | Response malformed, truncated, or checksum failed | Frame length/header mismatch; not a PLC rejection |
| `-302` | `NotSupported` | Operation not implemented for this driver/address | Use a supported API/address form |

### 7.3 Triage order

1. `-200` / `-201` / `-202` → caller input problem; no network involved.
2. `-102` → connect first (or enable `AutoReconnect`).
3. `-100` / `-101` / `-103` / `-104` / `-105` / `-106` → transport problem; check network/PLC.
4. `-300` / `-301` → the PLC was reached. Fix address/DB/permissions; do not treat as a connection loss.
5. `IsSuccess = true` with unexpected values → wrong address area, offset, or byte order, not an error path.

Only transport failures trigger the `AutoReconnect` retry path. A `ProtocolError` is never retried automatically.

### 7.4 Siemens S7 detail (reported inside `ErrorMessage`)

The S7 protocol has two rejection layers. Both surface as `ErrorCode = -300 (ProtocolError)`; the exact class/code is in the message. Truncated frames surface as `-301` instead.

Header error class (`DescribeS7HeaderError`):

| Class | Meaning |
| :--- | :--- |
| `0x81` | Application relationship error |
| `0x82` | Object definition error |
| `0x83` | No resources available |
| `0x84` | Service processing error |
| `0x85` | Supplies error |
| `0x87` | Access error (permission / PUT-GET disabled) |

Per-item return code (`DescribeItemError`):

| Return code | Meaning | Typical fix |
| :--- | :--- | :--- |
| `0x01` | Hardware fault | Check CPU diagnostics |
| `0x03` | Access not allowed | Enable DB "Accessible from HMI" / PUT-GET |
| `0x05` | Address out of range or invalid | Offset beyond DB size, or **DB is optimized** |
| `0x06` | Data type not supported | Check the requested area/element |
| `0x07` | Data type inconsistent | Mixing symbolic/absolute assumptions |
| `0x0A` | Object does not exist | DB number not present/not downloaded |

Rules of thumb for `NWSiemensS7Tcp`:

- `DBx` read rejected with `0x05`/`0x0A` → the DB does not exist, the offset is outside its size, or **`Optimized block access` is ON**. Set it OFF and download again.
- CPU-wide access requires **"Permit access with PUT/GET communication from remote partner"**; otherwise expect class `0x87`.
- `ReadString` returns `-202` when the text exceeds the STRING capacity and `-301` when the header is malformed (`actual > max` or truncated payload).
- `M`/`MW`/`I`/`Q` are absolute by design; only DB addresses depend on the optimization setting.

---

## TCP Servers

Server sessions have their own `Start()` and `Stop()` lifecycle. The WinForms and Avalonia demos show them under **Server**.

| Server class | Protocol | Default port |
| :--- | :--- | ---: |
| `NWModbusTCPServer` | Modbus TCP | 502 |
| `NWModbusRTUOverTCPServer` | Modbus RTU frames over TCP | 502 |
| `NWHaiwellTCPServer` | Haiwell Modbus TCP | 502 |
| `NWOmronFinsTcpServer` | Omron FINS TCP | 9600 |
| `NWMitsubishiFX5UEthernetServer` | Mitsubishi MC 3E TCP (UDP when `IsUDP = true`) | 5007 |
| `NWIdecTcpServer` | IDEC TCP | 2101 |
| `NWKeyenceKVTCPServer` | Keyence KV Upper Link TCP | 8501 |

`NWModbusRTUOverTCPServer` is in the `NWPLC.PlcLibServer.Modbus` namespace.

For a local Keyence test, seed the server memory before connecting a `NWKeyenceTcp` client:

```csharp
using NWPLC;
using NWPLC.PlcLib.Keyence;

using var server = new NWKeyenceKVTCPServer("127.0.0.1", port: 8501);
server.Devices.TryWriteWords(KeyenceDeviceType.DM, 100, new ushort[] { 1234 });
var started = server.Start();
if (started.IsSuccess)
{
    using var plc = new NWKeyenceTcp("127.0.0.1", port: 8501);
    plc.AutoReconnect = false;
    var connected = await plc.ConnectAsync();
    if (connected.IsSuccess)
    {
        var value = await plc.ReadUInt16Async("DM100");
        if (value.IsSuccess)
        {
            Console.WriteLine(value.Data);
        }
        else
        {
            Console.WriteLine(value.ErrorMessage);
        }
    }
    else
    {
        Console.WriteLine(connected.ErrorMessage);
    }
    server.Stop();
}
else
{
    Console.WriteLine(started.ErrorMessage);
}
```

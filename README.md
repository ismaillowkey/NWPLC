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
- **`AutoReconnect = true` by Default**: Safe out-of-the-box for Modbus TCP-to-RTU Gateways (e.g., multi-drop RS-485 power meters) — if one slave device times out or goes offline, the shared TCP socket to the gateway is **not torn down**.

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

## Test Tool

![NWPLC Test Tool](docs/assets/tester-screenshot.png)

**Demo Avalonia (run on Ubuntu)**

![NWPLC Demo Avalonia on Ubuntu](docs/assets/tester-avalonia-ubuntu.jpg)

---

## Install

```bash
dotnet add package NWPLC
```

**Target frameworks**: `net47`, `net472`, `netstandard2.0`, `net6.0`, `net8.0`, `net10.0`.
- `NWOpcUaClient` is excluded from `net47` and `netstandard2.0`.
- `NWOpcDaClient` is excluded from `netstandard2.0` and requires Windows.
- `NWOmronUsb` and all local simulator integrations require Windows.

---

## Supported PLC & OPC Clients

Click a class name to open its address list and connection guide in the [User Manual](https://ismaillowkey.github.io/NWPLC/).

| Family | Class | Protocol | Default Port | OS | Default `ByteOrder` | Default `AutoReconnect` | Address Areas |
| :--- | :--- | :--- | :---: | :---: | :---: | :---: | :--- |
| Modbus | [`NWModbusTcp`](https://ismaillowkey.github.io/NWPLC/#modbus-tcp) | Modbus TCP | 502 | Cross-platform | `CDAB` | `true` | `0x, 1x, 3x, 4x, 6x, 3x_Bit, 4x_Bit` |
| Modbus | [`NWModbusRTUOverTCP`](https://ismaillowkey.github.io/NWPLC/#modbus-rtu-tcp) | Modbus RTU over TCP | 502 | Cross-platform | `CDAB` | `true` | `0x, 1x, 3x, 4x, 6x, 3x_Bit, 4x_Bit` |
| Modbus | [`NWModbusRTU`](https://ismaillowkey.github.io/NWPLC/#modbus-rtu) | Modbus RTU Serial | COM | Cross-platform | `CDAB` | `true` | `0x, 1x, 3x, 4x, 6x, 3x_Bit, 4x_Bit` |
| Haiwell | [`NWHaiwellTcp`](https://ismaillowkey.github.io/NWPLC/#haiwell-tcp) | Modbus TCP | 502 | Cross-platform | `CDAB` | `true` | `X, Y, M, S, T, C, SM, V, CR, SV, TCV, CCV, AI, AQ` |
| Haiwell | [`NWHaiwellSerial`](https://ismaillowkey.github.io/NWPLC/#haiwell-serial) | Modbus RTU Serial | COM | Cross-platform | `CDAB` | `true` | `X, Y, M, S, T, C, SM, V, CR, SV, TCV, CCV, AI, AQ` |
| Omron | [`NWOmronFinsTcp`](https://ismaillowkey.github.io/NWPLC/#omron-tcp) | FINS/TCP | 9600 | Cross-platform | `ABCD` | `true` | `D, W, H, A, CIO, T/TIM, C/CNT, TIM_BIT, CNT_BIT` |
| Omron | [`NWOmronFinsUdp`](https://ismaillowkey.github.io/NWPLC/#omron-udp) | FINS/UDP | 9600 | Cross-platform | `ABCD` | `true` | `D, W, H, A, CIO, T/TIM, C/CNT, TIM_BIT, CNT_BIT` |
| Omron | [`NWOmronSerial`](https://ismaillowkey.github.io/NWPLC/#omron-serial) | HostLink Serial | COM | Cross-platform | `ABCD` | `true` | `D, W, H, A, CIO, T/TIM, C/CNT, TIM_BIT, CNT_BIT` |
| Omron | [`NWOmronUsb`](https://ismaillowkey.github.io/NWPLC/#omron-usb) | Direct USB (FINS) | USB | Windows | `ABCD` | `true` | `D, W, H, A, CIO, T/TIM, C/CNT, TIM_BIT, CNT_BIT` |
| Keyence | [`NWKeyenceTcp`](https://ismaillowkey.github.io/NWPLC/#keyence-tcp) | HostLink TCP | 8501 | Cross-platform | `ABCD` | `true` | `R, MR, LR, CR, B, VB, DM, EM, FM, ZF, W, TM, CM, VM, T/TS/TC, C/CS/CC, CTH, CTC` |
| IDEC | [`NWIdecFC6ATcp`](https://ismaillowkey.github.io/NWPLC/#idec-fc6a) | Maintenance ASCII TCP | 2101 | Cross-platform | `CDAB` | `true` | `D, M, I, Q, R, T/TP/TC, C/CP/CC` |
| IDEC | [`NWIdecMicroSmartTcp`](https://ismaillowkey.github.io/NWPLC/#idec-microsmart) | Modbus TCP | 502 | Cross-platform | `CDAB` | `true` | `D, M, I, Q, R, T/TP/TC, C/CP/CC` |
| IDEC | [`NWIdecMicroTcp`](https://ismaillowkey.github.io/NWPLC/#idec-micro) | Modbus TCP | 502 | Cross-platform | `CDAB` | `true` | `D, M, I, Q, R, T/TP/TC, C/CP/CC` |
| Schneider | [`NWSchneiderM221Tcp`](https://ismaillowkey.github.io/NWPLC/#schneider-m221) | Modbus TCP | 502 | Cross-platform | `CDAB` | `true` | `%M, %MW, %MD, %IW, %QW, %S, %SW, %KW, %X, %TM, %I, %Q` |
| Schneider | [`NWSchneiderM241Tcp`](https://ismaillowkey.github.io/NWPLC/#schneider-m241) | Modbus TCP | 502 | Cross-platform | `CDAB` | `true` | `%M, %MW, %MD, %IW, %QW, %S, %SW, %KW, %X, %TM, %I, %Q` |
| Schneider | [`NWSchneiderM251Tcp`](https://ismaillowkey.github.io/NWPLC/#schneider-m251) | Modbus TCP | 502 | Cross-platform | `CDAB` | `true` | `%M, %MW, %MD, %IW, %QW, %S, %SW, %KW, %X, %TM, %I, %Q` |
| Mitsubishi | [`NWMitsubishiFX3UEthernet`](https://ismaillowkey.github.io/NWPLC/#fx3u) | MC 1E binary TCP | 5000 | Cross-platform | `ABCD` | `true` | `X, Y, M, SM, S, T/TS/TV/TN, C/CS/CV/CN, CV200, D, SD, R` |
| Mitsubishi | [`NWMitsubishiFX5UEthernet`](https://ismaillowkey.github.io/NWPLC/#fx5u) | MC 3E binary TCP | 5007 | Cross-platform | `ABCD` | `true` | `X, Y, M, L, F, S, SM, D, SD, R, B, SB, W, SW, Z, LZ, TS/TC/TN, SS/SC/SN, CS/CC/CN, LCS/LCC/LCN` |
| Mitsubishi | [`NWMitsubishiQJ71E71Ethernet`](https://ismaillowkey.github.io/NWPLC/#qj71) | MC 3E binary TCP/UDP | 5000 | Cross-platform | `ABCD` | `true` | `X, Y, DX, DY, M, L, F, V, S, SM, SD, D, R, ZR, B, W, SB, SW, TS/TC/TN, SS/SC/SN, CS/CC/CN, Z, #` |
| Mitsubishi | [`NWMitsubishiMelsecQ`](https://ismaillowkey.github.io/NWPLC/#melsec-q) | MC 3E binary TCP/UDP | 5000 | Cross-platform | `ABCD` | `true` | `X, Y, DX, DY, M, L, F, V, S, SM, SD, D, R, ZR, B, W, SB, SW, TS/TC/TN, SS/SC/SN, CS/CC/CN, Z, #` |
| Mitsubishi | [`NWMitsubishiEasySocket`](https://ismaillowkey.github.io/NWPLC/#easy-socket) | EasySocket TCP/UDP | 5007 (UDP 5006) | Cross-platform | `ABCD` | `true` | `X, Y, DX, DY, M, L, F, V, S, SM, SD, D, R, ZR, B, W, SB, SW, TS/TC/TN, SS/SC/SN, CS/CC/CN, Z, #` |
| Siemens | [`NWSiemensS7Tcp`](https://ismaillowkey.github.io/NWPLC/#siemens) | S7comm ISO-on-TCP | 102 | Cross-platform | `ABCD` | `true` | `M/MB/MW/MD/MF/ML, I/IB/IW/ID/IL, Q/QB/QW/QD/QL, DB (DBX/DBB/DBW/DBD/DBL)` |
| Delta | [`NWDeltaDVPEthernet`](https://ismaillowkey.github.io/NWPLC/#delta) | Modbus TCP | 502 | Cross-platform | `CDAB` | `false` | `X, Y, M, S, T/T_Bit, C/C_Bit/C_32Bit, D` |
| OPC UA | [`NWOpcUaClient`](https://ismaillowkey.github.io/NWPLC/#opc-ua) | `opc.tcp://` | 4840 | Cross-platform (`net472+`, `net6.0+`) | Native | `false` | `NodeId` (e.g. `ns=2;s=Counter`) |
| OPC DA | [`NWOpcDaClient`](https://ismaillowkey.github.io/NWPLC/#opc-da) | Local COM ProgID | COM | Windows (`net47+`, `net6.0+`) | Native | `false` | `Item ID` (local COM ProgID) |

### Tested Areas

| Class | Protocol | Test File | Areas Tested |
| :--- | :--- | :--- | :--- |
| `NWHaiwellTcp` | Modbus TCP | [exampleHaiwellTcp.cs](example/exampleTest/exampleHaiwellTcp.cs) | `M, Y, V, S`; read-only: `X, T, C, TCV, CCV, SM, SV, AI` |
| `NWOmronFinsTcp` | FINS/TCP | [exampleOmronFinsTcp.cs](example/exampleTest/exampleOmronFinsTcp.cs) | `CIO, W, D, H, T, C`; read-only: `T_Bit, C_Bit, A` |
| `NWOmronFinsUdp` | FINS/UDP | [exampleOmronFinsUdp.cs](example/exampleTest/exampleOmronFinsUdp.cs) | `CIO, W, D, H, T, C`; read-only: `T_Bit, C_Bit, A` |
| `NWKeyenceTcp` | HostLink TCP | [exampleKeyenceTcp.cs](example/exampleTest/exampleKeyenceTcp.cs) | `MR, R, DM, EM, FM, W, B, LR, VB`; read-only: `CR, CM` |
| `NWIdecFC6ATcp` | Maintenance ASCII TCP | [exampleIdecFC6ATcp.cs](example/exampleTest/exampleIdecFC6ATcp.cs) | `M, Q, D, TP5, TC5, CP3, CC3`, multi-bit `Q77, M7` |
| `NWSchneiderM221Tcp` | Modbus TCP | [exampleSchneiderM221Tcp.cs](example/exampleTest/exampleSchneiderM221Tcp.cs) | `%M, %MW, %MW0.5, %MD10`; read-only: `%I0.0, %Q0.0` |
| `NWMitsubishiFX5UEthernet` | MC 3E binary TCP | [exampleMitsubishiFX5UEthernet.cs](example/exampleTest/exampleMitsubishiFX5UEthernet.cs) | `M, D, R` |
| `NWSiemensS7Tcp` | S7comm ISO-on-TCP | [exampleSiemensS7Tcp.cs](example/exampleTest/exampleSiemensS7Tcp.cs) | `M` (bits, `MW`, `MD`, `MF`), `DB1` |
| `NWDeltaDVPEthernet` | Modbus TCP | [exampleDeltaDVPEthernet.cs](example/exampleTest/exampleDeltaDVPEthernet.cs) | `M, Y, D, S, T, C`; read-only: `X` |

---

## User Manual (How to Use)

For full address tables, driver-specific notes (octal/hex numbering, S7 non-optimized DB & PUT/GET setup, OPC UA discovery/subscriptions, OPC DA browsing), server memory maps, and simulator guides, open the User Manual:

**https://ismaillowkey.github.io/NWPLC/**

---

## Quick Start

Swap the constructor for any driver in the table above; all read/write methods stay identical.

```csharp
using System;
using System.Text;
using NWPLC;

using IPlcClient plc = new NWModbusTcp("192.168.1.10", port: 502, slaveId: 1);
plc.AutoReconnect = false; // Recommended for multi-slave Modbus gateways
plc.ConnectTimeout = 3000;
plc.ReceiveTimeout = 3000;

var conn = await plc.ConnectAsync();
if (!conn.IsSuccess)
{
    Console.WriteLine($"[{conn.ErrorCode}] {conn.ErrorMessage}");
    return;
}

try
{
    // Single read & write
    var coil = await plc.ReadBoolAsync("0x1");
    if (coil.IsSuccess)
    {
        Console.WriteLine($"0x1: {coil.Data}");
    }
    else
    {
        Console.WriteLine($"[{coil.ErrorCode}] {coil.ErrorMessage}");
    }

    var reg = await plc.ReadInt16Async("4x1");
    if (reg.IsSuccess)
    {
        Console.WriteLine($"4x1: {reg.Data}");
    }
    else
    {
        Console.WriteLine($"[{reg.ErrorCode}] {reg.ErrorMessage}");
    }

    var flt = await plc.ReadFloatAsync("4x30");
    if (flt.IsSuccess)
    {
        Console.WriteLine($"4x30: {flt.Data}");
    }
    else
    {
        Console.WriteLine($"[{flt.ErrorCode}] {flt.ErrorMessage}");
    }

    var writeReg = await plc.WriteInt16Async("4x1", 123);
    if (!writeReg.IsSuccess)
    {
        Console.WriteLine($"[{writeReg.ErrorCode}] {writeReg.ErrorMessage}");
    }

    // Batch read (quantity = number of typed elements, not words)
    var batch = await plc.ReadFloatAsync("4x10", quantity: 5, slaveId: 2);
    if (batch.IsSuccess)
    {
        foreach (var value in batch.Data)
        {
            Console.WriteLine(value);
        }
    }
    else
    {
        Console.WriteLine($"[{batch.ErrorCode}] {batch.ErrorMessage}");
    }

    // String write & read (always specify characterLength on write)
    var writeText = await plc.WriteStringAsync(
        "4x100",
        "HELLO",
        characterLength: 10,
        dataFormat: StringDataFormat.OneRegisterIs1Character,
        encoding: Encoding.ASCII);
    if (!writeText.IsSuccess)
    {
        Console.WriteLine($"[{writeText.ErrorCode}] {writeText.ErrorMessage}");
    }

    var text = await plc.ReadStringAsync(
        "4x100",
        length: 10,
        dataFormat: StringDataFormat.OneRegisterIs1Character,
        encoding: Encoding.ASCII);
    if (text.IsSuccess)
    {
        Console.WriteLine($"4x100: {text.Data}");
    }
    else
    {
        Console.WriteLine($"[{text.ErrorCode}] {text.ErrorMessage}");
    }
}
finally
{
    await plc.DisconnectAsync();
}
```

### Result Properties (`PlcResult`)

Every read and write returns a result object instead of throwing on PLC, address, or transport errors.

| Property | Type | Meaning |
| :--- | :--- | :--- |
| `IsSuccess` | `bool` | `true` if the operation succeeded, `false` if it failed |
| `Data` | `T` | Returned value on read (`float[]` for batch, `string` for string, etc.; `default` on failure; alias: `Content`) |
| `ErrorCode` | `int` | Numeric `PlcErrorCode` (`0` = success, `-100..-106` = transport, `-200..-202` = input, `-300..-302` = protocol) |
| `ErrorMessage` | `string` | Error detail on failure (alias: `Message`) |

### Read / Write Methods (`IPlcClient`)

Every client exposes the same 12 method groups in both synchronous and `*Async` forms. Every call returns `IsSuccess`, `Data`, `ErrorCode`, and `ErrorMessage` as listed above.

| Read | Write | `Data` Type | Single | Multi |
| :--- | :--- | :--- | :--- | :--- |
| `ReadBool` | `WriteBool` | `bool` / `bool[]` | `// Read`<br>`await plc.ReadBoolAsync("0x1");`<br>`// Write`<br>`await plc.WriteBoolAsync("0x1", true);` | `// Read`<br>`await plc.ReadBoolAsync("0x1", quantity: 4);`<br>`// Write`<br>`await plc.WriteBoolAsync("0x1", new bool[] { true, false });` |
| `ReadInt16` | `WriteInt16` | `short` / `short[]` | `// Read`<br>`await plc.ReadInt16Async("4x1");`<br>`// Write`<br>`await plc.WriteInt16Async("4x1", 123);` | `// Read`<br>`await plc.ReadInt16Async("4x1", quantity: 4);`<br>`// Write`<br>`await plc.WriteInt16Async("4x1", new short[] { 10, 20 });` |
| `ReadUInt16` | `WriteUInt16` | `ushort` / `ushort[]` | `// Read`<br>`await plc.ReadUInt16Async("4x1");`<br>`// Write`<br>`await plc.WriteUInt16Async("4x1", 50000);` | `// Read`<br>`await plc.ReadUInt16Async("4x1", quantity: 4);`<br>`// Write`<br>`await plc.WriteUInt16Async("4x1", new ushort[] { 10, 20 });` |
| `ReadInt32` | `WriteInt32` | `int` / `int[]` | `// Read`<br>`await plc.ReadInt32Async("4x10");`<br>`// Write`<br>`await plc.WriteInt32Async("4x10", 100000);` | `// Read`<br>`await plc.ReadInt32Async("4x10", quantity: 4);`<br>`// Write`<br>`await plc.WriteInt32Async("4x10", new int[] { 100, 200 });` |
| `ReadUInt32` | `WriteUInt32` | `uint` / `uint[]` | `// Read`<br>`await plc.ReadUInt32Async("4x10");`<br>`// Write`<br>`await plc.WriteUInt32Async("4x10", 100000u);` | `// Read`<br>`await plc.ReadUInt32Async("4x10", quantity: 4);`<br>`// Write`<br>`await plc.WriteUInt32Async("4x10", new uint[] { 100u, 200u });` |
| `ReadInt64` | `WriteInt64` | `long` / `long[]` | `// Read`<br>`await plc.ReadInt64Async("4x20");`<br>`// Write`<br>`await plc.WriteInt64Async("4x20", 1234567890L);` | `// Read`<br>`await plc.ReadInt64Async("4x20", quantity: 2);`<br>`// Write`<br>`await plc.WriteInt64Async("4x20", new long[] { 10L, 20L });` |
| `ReadUInt64` | `WriteUInt64` | `ulong` / `ulong[]` | `// Read`<br>`await plc.ReadUInt64Async("4x20");`<br>`// Write`<br>`await plc.WriteUInt64Async("4x20", 1234567890UL);` | `// Read`<br>`await plc.ReadUInt64Async("4x20", quantity: 2);`<br>`// Write`<br>`await plc.WriteUInt64Async("4x20", new ulong[] { 10UL, 20UL });` |
| `ReadFloat` | `WriteFloat` | `float` / `float[]` | `// Read`<br>`await plc.ReadFloatAsync("4x30");`<br>`// Write`<br>`await plc.WriteFloatAsync("4x30", 12.5f);` | `// Read`<br>`await plc.ReadFloatAsync("4x30", quantity: 4);`<br>`// Write`<br>`await plc.WriteFloatAsync("4x30", new float[] { 1.5f, 2.5f });` |
| `ReadDouble` | `WriteDouble` | `double` / `double[]` | `// Read`<br>`await plc.ReadDoubleAsync("4x40");`<br>`// Write`<br>`await plc.WriteDoubleAsync("4x40", 123.456);` | `// Read`<br>`await plc.ReadDoubleAsync("4x40", quantity: 2);`<br>`// Write`<br>`await plc.WriteDoubleAsync("4x40", new double[] { 1.5, 2.5 });` |
| `ReadString` | `WriteString` | `string` | `// Read`<br>`await plc.ReadStringAsync("4x100", length: 10);`<br>`// Write`<br>`await plc.WriteStringAsync("4x100", "HELLO", characterLength: 10, dataFormat: StringDataFormat.OneRegisterIs1Character);` | — |
| `ReadWords` | `WriteWords` | `ushort[]` | — | `// Read`<br>`await plc.ReadWordsAsync("4x1", quantity: 4);`<br>`// Write`<br>`await plc.WriteWordsAsync("4x1", new ushort[] { 1, 2 });` |
| `ReadBytes` | `WriteBytes` | `byte[]` | — | `// Read`<br>`await plc.ReadBytesAsync("4x1", byteCount: 4);`<br>`// Write`<br>`await plc.WriteBytesAsync("4x1", new byte[] { 0x01, 0x02 });` |

- **Optional parameters** (always pass literals by name so numbers do not bind to `slaveId`): `quantity:`, `slaveId:`, `byteOrder:` (`EndianFormat`: `ABCD`, `CDAB`, `BADC`, `DCBA` for 32/64-bit integers and floats/doubles), `encoding:`, `dataFormat:`, `characterLength:`.
- **Synchronous API**: remove the `Async` suffix (e.g., `plc.ReadInt16("4x1")`).
- **Connection properties (`IPlcClient`)**: `IsConnected`, `AutoReconnect`, `ConnectTimeout`, `ReceiveTimeout`, `ByteOrder`, `SlaveId`.

### Multi-slave addressing

Override the unit ID per call (`slaveId: 2`) or inline in the address string (`"2#4x1"` or `"s=2;4x1"`). Modicon 5/6-digit notation (`"40001"`, `"400001"`) is supported on Modbus clients.

### `StringDataFormat`

| Format | Layout | Example `"AB"` |
| :--- | :--- | :--- |
| `OneRegisterIs1Character` (default) | 1 register = 1 char (high byte) | `0x4100`, `0x4200` |
| `OneRegisterIs2CharacterNonSwap` | 1 register = 2 chars (high, then low) | `0x4142` |
| `OneRegisterIs2CharacterSwap` | 1 register = 2 chars (low, then high) | `0x4241` |

`length` is the number of 16-bit registers on register-based PLCs, the declared capacity on Siemens S7 `STRING` (`DB1.DBB20`), and ignored on native OPC strings.

---

## Examples by PLC

Short, copy-ready snippets showing each client constructor and typical addresses. Every client uses the same `IPlcClient` API (`ConnectAsync`, `Read*`, `Write*`, `DisconnectAsync`). Full address tables are in the [User Manual](https://ismaillowkey.github.io/NWPLC/).

### Modbus RTU over TCP & RTU Serial

```csharp
// Connect Modbus RTU over TCP
var plc = new NWModbusRTUOverTCP("192.168.1.10", port: 502, slaveId: 1);
// Connect Modbus RTU Serial
// var plc = new NWModbusRTU("COM3", baudRate: 9600, slaveId: 1, parity: Parity.None, dataBits: 8, stopBits: StopBits.One);

plc.AutoReconnect = false;
await plc.ConnectAsync();

// Read
var holding = await plc.ReadInt16Async("4x10");
if (holding.IsSuccess)
{
    Console.WriteLine(holding.Data);
}
else
{
    Console.WriteLine($"[{holding.ErrorCode}] {holding.ErrorMessage}");
}

var coil = await plc.ReadBoolAsync("0x1");
if (coil.IsSuccess)
{
    Console.WriteLine(coil.Data);
}
else
{
    Console.WriteLine($"[{coil.ErrorCode}] {coil.ErrorMessage}");
}

var inputWord = await plc.ReadUInt16Async("3x1");
if (inputWord.IsSuccess)
{
    Console.WriteLine(inputWord.Data);
}
else
{
    Console.WriteLine($"[{inputWord.ErrorCode}] {inputWord.ErrorMessage}");
}
```

Read / write areas: `0x`, `4x` (`4x1.5`, `4x_Bit`), `6x`.

Read-only areas: `1x`, `3x` (`3x10.15`, `3x_Bit`).

### Modbus RTU Multiple Slave

```csharp
// Connect Modbus RTU Serial (shared RS-485 bus)
var plc = new NWModbusRTU("COM3", baudRate: 9600, slaveId: 1, parity: Parity.None, dataBits: 8, stopBits: StopBits.One);
plc.AutoReconnect = false;
await plc.ConnectAsync();

// Option 1: Override slaveId per call
var slave1 = await plc.ReadFloatAsync("4x1", quantity: 3, slaveId: 1);
if (slave1.IsSuccess)
{
    foreach (var value in slave1.Data)
    {
        Console.WriteLine(value);
    }
}
else
{
    Console.WriteLine($"[{slave1.ErrorCode}] {slave1.ErrorMessage}");
}

var slave2 = await plc.ReadFloatAsync("4x1", quantity: 3, slaveId: 2);
if (slave2.IsSuccess)
{
    foreach (var value in slave2.Data)
    {
        Console.WriteLine(value);
    }
}
else
{
    Console.WriteLine($"[{slave2.ErrorCode}] {slave2.ErrorMessage}");
}

// Option 2: Inline slave prefix ("1#4x1" or "s=3;4x1")
var v2 = await plc.ReadFloatAsync("2#4x1");
if (v2.IsSuccess)
{
    Console.WriteLine(v2.Data);
}
else
{
    Console.WriteLine($"[{v2.ErrorCode}] {v2.ErrorMessage}");
}

var v3 = await plc.ReadFloatAsync("s=3;4x1");
if (v3.IsSuccess)
{
    Console.WriteLine(v3.Data);
}
else
{
    Console.WriteLine($"[{v3.ErrorCode}] {v3.ErrorMessage}");
}
```

### Modbus TCP Multiple Slave (Power Meter Gateway)

```csharp
// Connect Modbus TCP-to-RTU Gateway (multiple RS-485 power meters over one TCP socket)
var plc = new NWModbusTcp("192.168.1.200", port: 502, slaveId: 1);
plc.AutoReconnect = false; // Keep shared gateway socket open if one slave times out
await plc.ConnectAsync();

// Option 1: Override slaveId per call ("4x1", "40001", and "400001" refer to the same register)
var pm1 = await plc.ReadFloatAsync("4x1", quantity: 3, slaveId: 1);
if (pm1.IsSuccess)
{
    foreach (var value in pm1.Data)
    {
        Console.WriteLine(value);
    }
}
else
{
    Console.WriteLine($"[{pm1.ErrorCode}] {pm1.ErrorMessage}");
}

var pm2 = await plc.ReadFloatAsync("400001", quantity: 3, slaveId: 2);
if (pm2.IsSuccess)
{
    foreach (var value in pm2.Data)
    {
        Console.WriteLine(value);
    }
}
else
{
    Console.WriteLine($"[{pm2.ErrorCode}] {pm2.ErrorMessage}");
}

// Option 2: Inline slave prefix ("2#4x1" or "s=3;400001")
var v2 = await plc.ReadFloatAsync("2#4x1");
if (v2.IsSuccess)
{
    Console.WriteLine(v2.Data);
}
else
{
    Console.WriteLine($"[{v2.ErrorCode}] {v2.ErrorMessage}");
}

var v3 = await plc.ReadFloatAsync("s=3;400001");
if (v3.IsSuccess)
{
    Console.WriteLine(v3.Data);
}
else
{
    Console.WriteLine($"[{v3.ErrorCode}] {v3.ErrorMessage}");
}
```

### Haiwell (TCP & Serial)

```csharp
// Connect Haiwell TCP
var plc = new NWHaiwellTcp("192.168.1.111", port: 502, stationId: 1);
// Connect Haiwell Serial
// var plc = new NWHaiwellSerial("COM3", baudRate: 19200, stationId: 1);

plc.AutoReconnect = false;
await plc.ConnectAsync();

// Write
var wM0 = await plc.WriteBoolAsync("M0", true);
if (!wM0.IsSuccess)
{
    Console.WriteLine($"[{wM0.ErrorCode}] {wM0.ErrorMessage}");
}

var wV0 = await plc.WriteInt16Async("V0", 2500);
if (!wV0.IsSuccess)
{
    Console.WriteLine($"[{wV0.ErrorCode}] {wV0.ErrorMessage}");
}

// Read
var v10 = await plc.ReadFloatAsync("V10");
if (v10.IsSuccess)
{
    Console.WriteLine(v10.Data);
}
else
{
    Console.WriteLine($"[{v10.ErrorCode}] {v10.ErrorMessage}");
}
```

Read / write areas: `Y`, `M`, `S`, `V` (`V100.5`), `CR`, `AQ`.

Read-only areas: `X`, `T`, `C`, `TCV`, `CCV`, `SM`, `SV` (`SV0.12`), `AI`.

### Omron (FINS TCP / UDP / Serial / USB)

```csharp
// Connect FINS TCP
var plc = new NWOmronFinsTcp("192.168.250.1", port: 9600, destinationNode: 0, sourceNode: 1);
// Connect FINS UDP
// var plc = new NWOmronFinsUdp("192.168.2.32", port: 9600);
// Connect HostLink Serial
// var plc = new NWOmronSerial("COM1", baudRate: 9600, unitNumber: 0);
// Connect USB (Windows only)
// var plc = new NWOmronUsb();

plc.AutoReconnect = false;
await plc.ConnectAsync();

// Write
var wBit = await plc.WriteBoolAsync("W0.00", true);
if (!wBit.IsSuccess)
{
    Console.WriteLine($"[{wBit.ErrorCode}] {wBit.ErrorMessage}");
}

var wD0 = await plc.WriteInt16Async("D0", 2026);
if (!wD0.IsSuccess)
{
    Console.WriteLine($"[{wD0.ErrorCode}] {wD0.ErrorMessage}");
}

// Read
var d10 = await plc.ReadFloatAsync("D10");
if (d10.IsSuccess)
{
    Console.WriteLine(d10.Data);
}
else
{
    Console.WriteLine($"[{d10.ErrorCode}] {d10.ErrorMessage}");
}
```

Read / write areas: `D`/`DM`, `W`/`WR`, `H`/`HR` (and `.bit`).

By CPU: `A`/`AR`, `CIO`, `T`/`TIM`, `C`/`CNT`, `TIM_BIT`, `CNT_BIT` (`A`, `T_Bit`, `C_Bit` tested read-only).

### Keyence KV (HostLink TCP)

```csharp
// Connect HostLink TCP
var plc = new NWKeyenceTcp("192.168.0.10", port: 8501);

plc.AutoReconnect = false;
await plc.ConnectAsync();

// Write
var wMr0 = await plc.WriteBoolAsync("MR0", true);
if (!wMr0.IsSuccess)
{
    Console.WriteLine($"[{wMr0.ErrorCode}] {wMr0.ErrorMessage}");
}

var wDm100 = await plc.WriteInt16Async("DM100", 4500);
if (!wDm100.IsSuccess)
{
    Console.WriteLine($"[{wDm100.ErrorCode}] {wDm100.ErrorMessage}");
}

// Read
var dm110 = await plc.ReadFloatAsync("DM110");
if (dm110.IsSuccess)
{
    Console.WriteLine(dm110.Data);
}
else
{
    Console.WriteLine($"[{dm110.ErrorCode}] {dm110.ErrorMessage}");
}

var t0 = await plc.ReadBoolAsync("T0"); // Timer contact (read-only)
if (t0.IsSuccess)
{
    Console.WriteLine(t0.Data);
}
else
{
    Console.WriteLine($"[{t0.ErrorCode}] {t0.ErrorMessage}");
}

var tc0 = await plc.ReadInt32Async("TC0"); // Timer current value (32-bit, read-only)
if (tc0.IsSuccess)
{
    Console.WriteLine(tc0.Data);
}
else
{
    Console.WriteLine($"[{tc0.ErrorCode}] {tc0.ErrorMessage}");
}
```

Read / write areas: `R`, `MR`, `LR`, `B`, `VB`, `DM`, `EM`, `FM`, `ZF`, `W`, `TM`, `VM`, `TS`, `CS`, `DM100.5`.

Read-only areas: `T`, `C`, `TC`, `CC`.

By CPU: `CR`, `CM`, `CTH`, `CTC` (`CR`, `CM` tested read-only).

### IDEC (FC6A / MicroSmart / Micro)

```csharp
// Connect FC6A
var plc = new NWIdecFC6ATcp("192.168.0.1", port: 2101, stationId: 1);
// Connect MicroSmart
// var plc = new NWIdecMicroSmartTcp("192.168.0.1", port: 502);
// Connect Micro
// var plc = new NWIdecMicroTcp("192.168.0.1", port: 502);

plc.AutoReconnect = false;
await plc.ConnectAsync();

// Write
var wM0 = await plc.WriteBoolAsync("M0", true);
if (!wM0.IsSuccess)
{
    Console.WriteLine($"[{wM0.ErrorCode}] {wM0.ErrorMessage}");
}

var wD100 = await plc.WriteInt16Async("D100", 3210);
if (!wD100.IsSuccess)
{
    Console.WriteLine($"[{wD100.ErrorCode}] {wD100.ErrorMessage}");
}

// Read
var d110 = await plc.ReadFloatAsync("D110");
if (d110.IsSuccess)
{
    Console.WriteLine(d110.Data);
}
else
{
    Console.WriteLine($"[{d110.ErrorCode}] {d110.ErrorMessage}");
}
```

`I`, `Q`, and `M` use decimal group + bit `0–7` (e.g. `Q7`, `Q10`, `Q80`).

Read / write areas: `D` (`D100.5`), `M`, `Q`, `R`, `T`/`TP`/`TC`, `C`/`CP`/`CC`.

Read-only areas: `I`.

### Schneider Modicon (M221 / M241 / M251)

```csharp
// Connect M221
var plc = new NWSchneiderM221Tcp("192.168.0.10", port: 502, unitId: 1);
// Connect M241
// var plc = new NWSchneiderM241Tcp("192.168.0.10", port: 502);
// Connect M251
// var plc = new NWSchneiderM251Tcp("192.168.0.10", port: 502);

plc.AutoReconnect = false;
await plc.ConnectAsync();

// Write
var wM0 = await plc.WriteBoolAsync("%M0", true);
if (!wM0.IsSuccess)
{
    Console.WriteLine($"[{wM0.ErrorCode}] {wM0.ErrorMessage}");
}

var wMw0 = await plc.WriteInt16Async("%MW0", 1500);
if (!wMw0.IsSuccess)
{
    Console.WriteLine($"[{wMw0.ErrorCode}] {wMw0.ErrorMessage}");
}

// Read
var mwBit = await plc.ReadBoolAsync("%MW0.5");
if (mwBit.IsSuccess)
{
    Console.WriteLine(mwBit.Data);
}
else
{
    Console.WriteLine($"[{mwBit.ErrorCode}] {mwBit.ErrorMessage}");
}

var md10 = await plc.ReadFloatAsync("%MD10");
if (md10.IsSuccess)
{
    Console.WriteLine(md10.Data);
}
else
{
    Console.WriteLine($"[{md10.ErrorCode}] {md10.ErrorMessage}");
}
```

Read / write areas: `%M`/`%MX`, `%MW`/`MW` (`%MW100:X5`, `%MW100.5`), `%MD`, `%QW`/`%QWS` (plus `%Q`/`%QX` on M241/M251).

Read-only areas: `%IW`/`%IWS`, `%KW`, `%X`, `%I`/`%IX` (plus `%Q`/`%QX` on M221).

By CPU / field: `%S`, `%SW`, `%TM` (`.V`, `.P`, `.Q`).

### Mitsubishi (FX3U / FX5U / QJ71E71 / MELSEC-Q)

```csharp
// Connect FX5U (MC 3E binary, default port 5007)
var plc = new NWMitsubishiFX5UEthernet("192.168.0.10", port: 5007);
// Connect FX3U (MC 1E binary, default port 5000)
// var plc = new NWMitsubishiFX3UEthernet("192.168.0.10", port: 5000);
// Connect QJ71E71 (MC 3E binary, default port 5000; X/Y/B/W/SB/SW are hex)
// var plc = new NWMitsubishiQJ71E71Ethernet("192.168.0.10", port: 5000);
// Connect MELSEC-Q (MC 3E binary, default port 5000; X/Y/B/W/SB/SW are hex)
// var plc = new NWMitsubishiMelsecQ("192.168.0.10", port: 5000);

plc.AutoReconnect = false;
await plc.ConnectAsync();

// Write
var wM0 = await plc.WriteBoolAsync("M0", true);
if (!wM0.IsSuccess)
{
    Console.WriteLine($"[{wM0.ErrorCode}] {wM0.ErrorMessage}");
}

var wD100 = await plc.WriteInt16Async("D100", 1234);
if (!wD100.IsSuccess)
{
    Console.WriteLine($"[{wD100.ErrorCode}] {wD100.ErrorMessage}");
}

var wD100Bit = await plc.WriteBoolAsync("D100.5", true);
if (!wD100Bit.IsSuccess)
{
    Console.WriteLine($"[{wD100Bit.ErrorCode}] {wD100Bit.ErrorMessage}");
}

// Read
var x0 = await plc.ReadBoolAsync("X0"); // X/Y are octal on FX3U & FX5U
if (x0.IsSuccess)
{
    Console.WriteLine(x0.Data);
}
else
{
    Console.WriteLine($"[{x0.ErrorCode}] {x0.ErrorMessage}");
}

var d110 = await plc.ReadFloatAsync("D110");
if (d110.IsSuccess)
{
    Console.WriteLine(d110.Data);
}
else
{
    Console.WriteLine($"[{d110.ErrorCode}] {d110.ErrorMessage}");
}
```

- **FX3U** — Read / write: `M`, `S`, `T`/`TS`/`TV`/`TN`, `C`/`CS`/`CV`/`CN`, `CV200`, `D` (`D100.5`), `R`. By CPU: `X`, `Y`, `SM`, `SD` (`SD8000.0`).
- **FX5U** — Read / write: `M`, `L`, `F`, `S`, `D` (`D100.5`), `R`, `B`, `W` (`W1F0.0`), `Z`, `LZ`, `TS`/`TC`/`TN`, `SS`/`SC`/`SN`, `CS`/`CC`/`CN`, `LCS`/`LCC`/`LCN`. By CPU: `X`, `Y`, `SM`, `SD`, `SB`, `SW`.
- **QJ71E71 / MELSEC-Q** — Read / write: `M`, `L`, `F`, `V`, `S`, `D` (`D100.5`), `R`, `ZR`, `B`, `W`, `TS`/`TC`/`TN`, `SS`/`SC`/`SN`, `CS`/`CC`/`CN`, `Z`. By CPU: `X`, `Y`, `DX`, `DY`, `SM`, `SD`, `SB`, `SW`, `#`.

### Mitsubishi EasySocket (MELSEC-Q / Motion CPU)

```csharp
// Connect EasySocket TCP (default port 5007)
var plc = new NWMitsubishiEasySocket("192.168.1.10", port: 5007);
// Connect EasySocket UDP (port 5006)
// var plc = new NWMitsubishiEasySocket("192.168.1.10", port: 5006, useUdp: true);

plc.AutoReconnect = false;
await plc.ConnectAsync();

// Write
var wM0 = await plc.WriteBoolAsync("M0", true);
if (!wM0.IsSuccess)
{
    Console.WriteLine($"[{wM0.ErrorCode}] {wM0.ErrorMessage}");
}

var wD100 = await plc.WriteUInt16Async("D100", 1234);
if (!wD100.IsSuccess)
{
    Console.WriteLine($"[{wD100.ErrorCode}] {wD100.ErrorMessage}");
}

// Read
var d100 = await plc.ReadUInt16Async("D100");
if (d100.IsSuccess)
{
    Console.WriteLine(d100.Data);
}
else
{
    Console.WriteLine($"[{d100.ErrorCode}] {d100.ErrorMessage}");
}

var motion0 = await plc.ReadUInt16Async("#0"); // Motion CPU register (depends on CPU)
if (motion0.IsSuccess)
{
    Console.WriteLine(motion0.Data);
}
else
{
    Console.WriteLine($"[{motion0.ErrorCode}] {motion0.ErrorMessage}");
}
```

Read / write areas: `M`, `L`, `F`, `V`, `S`, `D` (`D100.5`), `R`, `ZR`, `B`, `W`, `TS`/`TC`/`TN`, `SS`/`SC`/`SN`, `CS`/`CC`/`CN`, `Z`.

By CPU: `X`, `Y`, `DX`, `DY`, `SM`, `SD`, `SB`, `SW`, `#`.

### Siemens S7-1200 / S7-1500 (S7comm)

```csharp
// Connect S7-1200 / S7-1500
var plc = new NWSiemensS7Tcp("192.168.0.1", port: 102, rack: 0, slot: 1);

plc.AutoReconnect = false;
await plc.ConnectAsync();

// Write
var wM10 = await plc.WriteBoolAsync("M10.3", true);
if (!wM10.IsSuccess)
{
    Console.WriteLine($"[{wM10.ErrorCode}] {wM10.ErrorMessage}");
}

var wDbFloat = await plc.WriteFloatAsync("DB1.DBD10", 12.5f);
if (!wDbFloat.IsSuccess)
{
    Console.WriteLine($"[{wDbFloat.ErrorCode}] {wDbFloat.ErrorMessage}");
}

// S7 STRING (2-byte [max][actual] header handled natively; length = capacity)
var wStr = await plc.WriteStringAsync("DB1.DBB20", "LINE-01", characterLength: 20, dataFormat: StringDataFormat.OneRegisterIs2CharacterNonSwap);
if (!wStr.IsSuccess)
{
    Console.WriteLine($"[{wStr.ErrorCode}] {wStr.ErrorMessage}");
}

// Read
var i0 = await plc.ReadBoolAsync("I0.1");
if (i0.IsSuccess)
{
    Console.WriteLine(i0.Data);
}
else
{
    Console.WriteLine($"[{i0.ErrorCode}] {i0.ErrorMessage}");
}

var mw100 = await plc.ReadInt16Async("MW100");
if (mw100.IsSuccess)
{
    Console.WriteLine(mw100.Data);
}
else
{
    Console.WriteLine($"[{mw100.ErrorCode}] {mw100.ErrorMessage}");
}

var mf200 = await plc.ReadFloatAsync("MF200");
if (mf200.IsSuccess)
{
    Console.WriteLine(mf200.Data);
}
else
{
    Console.WriteLine($"[{mf200.ErrorCode}] {mf200.ErrorMessage}");
}

var dbWords = await plc.ReadWordsAsync("DB1.DBW0", quantity: 10);
if (dbWords.IsSuccess)
{
    Console.WriteLine($"DBW0: {dbWords.Data[0]}, count: {dbWords.Data.Length}");
}
else
{
    Console.WriteLine($"[{dbWords.ErrorCode}] {dbWords.ErrorMessage}");
}

var dbBit = await plc.ReadBoolAsync("DB1.DBX0.2");
if (dbBit.IsSuccess)
{
    Console.WriteLine(dbBit.Data);
}
else
{
    Console.WriteLine($"[{dbBit.ErrorCode}] {dbBit.ErrorMessage}");
}

var text = await plc.ReadStringAsync("DB1.DBB20", length: 20);
if (text.IsSuccess)
{
    Console.WriteLine(text.Data);
}
else
{
    Console.WriteLine($"[{text.ErrorCode}] {text.ErrorMessage}");
}
```

Enable **Permit access with PUT/GET communication from remote partner** and turn off **Optimized block access** on target DBs in TIA Portal.

Read / write areas: `M` (`MB`/`MW`/`MD`/`MF`/`ML`), `Q` (`QB`/`QW`/`QD`/`QL`), `DB` (`DBX`/`DBB`/`DBW`/`DBD`/`DBL`, S7 `STRING`).

Read-only areas: `I` (`IB`/`IW`/`ID`/`IL`).

### Delta DVP Ethernet (Modbus TCP)

```csharp
// Connect Delta DVP
var plc = new NWDeltaDVPEthernet("192.168.1.5", port: 502, stationId: 1);

plc.AutoReconnect = false;
await plc.ConnectAsync();

// Write
var wY10 = await plc.WriteBoolAsync("Y10", true);
if (!wY10.IsSuccess)
{
    Console.WriteLine($"[{wY10.ErrorCode}] {wY10.ErrorMessage}");
}

var wM0 = await plc.WriteBoolAsync("M0", true);
if (!wM0.IsSuccess)
{
    Console.WriteLine($"[{wM0.ErrorCode}] {wM0.ErrorMessage}");
}

var wD100 = await plc.WriteInt16Async("D100", 1234);
if (!wD100.IsSuccess)
{
    Console.WriteLine($"[{wD100.ErrorCode}] {wD100.ErrorMessage}");
}

// Read
var x0 = await plc.ReadBoolAsync("X0"); // X/Y are octal (0..377)
if (x0.IsSuccess)
{
    Console.WriteLine(x0.Data);
}
else
{
    Console.WriteLine($"[{x0.ErrorCode}] {x0.ErrorMessage}");
}

var c200 = await plc.ReadInt32Async("C200"); // C200..C255 are 32-bit counters
if (c200.IsSuccess)
{
    Console.WriteLine(c200.Data);
}
else
{
    Console.WriteLine($"[{c200.ErrorCode}] {c200.ErrorMessage}");
}
```

Read / write areas: `Y`, `M`, `S`, `T`/`T_Bit`, `C`/`C_Bit`/`C_32Bit`, `D` (`D100.5`).

Read-only areas: `X`.

### OPC UA & OPC DA

```csharp
// Connect OPC UA (net472+, net6.0+)
var discovery = new NWOpcUaClient("opc.tcp://127.0.0.1:4840");
var endpoints = await discovery.DiscoverAsync();
if (!endpoints.IsSuccess)
{
    Console.WriteLine($"[{endpoints.ErrorCode}] {endpoints.ErrorMessage}");
    return;
}

var selected = Array.Find(endpoints.Data, e => e.SecurityMode == "Sign & Encrypt" && e.SupportsAnonymous);
if (selected == null)
{
    return;
}

var ua = selected.CreateClient();
ua.AutoReconnect = false;
await ua.ConnectAsync();

// Write
var wCount = await ua.WriteInt32Async("ns=2;s=Counter", 123);
if (!wCount.IsSuccess)
{
    Console.WriteLine($"[{wCount.ErrorCode}] {wCount.ErrorMessage}");
}

// Read
var count = await ua.ReadInt32Async("ns=2;s=Counter");
if (count.IsSuccess)
{
    Console.WriteLine(count.Data);
}
else
{
    Console.WriteLine($"[{count.ErrorCode}] {count.ErrorMessage}");
}

// Connect OPC DA (Windows only, local COM ProgID)
var servers = NWOpcDaClient.DiscoverLocalServers(); // Optional: list local COM ProgIDs
var da = new NWOpcDaClient("Your.Server.ProgID");
da.AutoReconnect = false;
await da.ConnectAsync();

// Read
var item = await da.ReadInt32Async("Your.Int32.Item.ID");
if (item.IsSuccess)
{
    Console.WriteLine(item.Data);
}
else
{
    Console.WriteLine($"[{item.ErrorCode}] {item.ErrorMessage}");
}
```

Access level is defined by the server for each `NodeId` / `Item ID`.

---

## TCP Servers & Local Simulators

### TCP Servers

| Server Class | Protocol | Default Port |
| :--- | :--- | :---: |
| [`NWModbusTCPServer`](https://ismaillowkey.github.io/NWPLC/#server-modbus-tcp) | Modbus TCP | 502 |
| [`NWModbusRTUOverTCPServer`](https://ismaillowkey.github.io/NWPLC/#server-modbus-rtu-tcp) | Modbus RTU frames over TCP (`NWPLC.PlcLibServer.Modbus`) | 502 |
| [`NWHaiwellTCPServer`](https://ismaillowkey.github.io/NWPLC/#server-haiwell-tcp) | Haiwell Modbus TCP | 502 |
| [`NWOmronFinsTcpServer`](https://ismaillowkey.github.io/NWPLC/#server-omron-fins-tcp) | Omron FINS TCP | 9600 |
| [`NWMitsubishiFX5UEthernetServer`](https://ismaillowkey.github.io/NWPLC/#server-fx5u) | Mitsubishi MC 3E TCP (UDP when `IsUDP = true`) | 5007 |
| [`NWIdecTcpServer`](https://ismaillowkey.github.io/NWPLC/#server-idec-tcp) | IDEC Maintenance ASCII (Modbus TCP on port 502) | 2101 |
| [`NWKeyenceKVTCPServer`](https://ismaillowkey.github.io/NWPLC/#server-keyence-kv-tcp) | Keyence KV HostLink TCP | 8501 |
| [`NWSchneiderM221ServerTcp`](https://ismaillowkey.github.io/NWPLC/#server-schneider-m221) | Schneider M221 Modbus TCP | 502 |

```csharp
using NWPLC;
using NWPLC.PlcLib.Idec;
using NWPLC.PlcLib.Keyence;
using NWPLC.PlcLibServer.Idec;
using NWPLC.PlcLibServer.Modbus;

// Modbus TCP Server
using var modbusServer = new NWModbusTCPServer("127.0.0.1", port: 1502, slaveCount: 1);
modbusServer.WriteCoil(slaveId: 1, address: 0, value: false);            // 0x1 (1-based client)
modbusServer.WriteHoldingRegister(slaveId: 1, address: 0, value: 42);    // 4x1 (1-based client)
modbusServer.Start();

// Modbus RTU over TCP Server
using var rtuServer = new NWModbusRTUOverTCPServer("127.0.0.1", port: 1502, slaveCount: 1);
rtuServer.Start();

// Haiwell TCP Server (0-based offsets: M0 = 3072, V0 = 512)
using var haiwellServer = new NWHaiwellTCPServer("127.0.0.1", port: 502, slaveCount: 1);
haiwellServer.WriteCoil(slaveId: 1, address: 3072, value: true);
haiwellServer.WriteHoldingRegister(slaveId: 1, address: 512, value: 42);
haiwellServer.Start();

// Omron FINS TCP Server
using var omronServer = new NWOmronFinsTcpServer("127.0.0.1", port: 9600, serverNode: 1);
omronServer.WriteBool("W0.00", true);
omronServer.WriteInt16("D100", 123);
omronServer.Start();

// Mitsubishi FX5U Server (set IsUDP = true before Start() for UDP)
using var fx5uServer = new NWMitsubishiFX5UEthernetServer("127.0.0.1", port: 5007);
fx5uServer.IsUDP = false;
fx5uServer.Devices.TryWriteWords(0xA8, 100, new ushort[] { 1234 }); // D100
fx5uServer.Start();

// IDEC TCP Server (port 502 = Modbus TCP, other ports = Maintenance ASCII)
using var idecServer = new NWIdecTcpServer("127.0.0.1", port: 2101);
idecServer.Devices.Model = IdecPlcModel.FC6A;
idecServer.Devices.TryWriteWords(IdecServerArea.DataRegisterD, 100, new ushort[] { 1234 });
idecServer.Start();

// Keyence KV TCP Server
using var keyenceServer = new NWKeyenceKVTCPServer("127.0.0.1", port: 8501);
keyenceServer.Devices.TryWriteBits(KeyenceDeviceType.MR, 0, new bool[] { true });
keyenceServer.Devices.TryWriteWords(KeyenceDeviceType.DM, 100, new ushort[] { 1234 });
keyenceServer.Start();

// Schneider M221 Server
using var m221Server = new NWSchneiderM221ServerTcp("127.0.0.1", port: 502);
m221Server.WriteBool("%I0.0", true);
m221Server.WriteBool("%M0", true);
m221Server.WriteWords("%MW10", new ushort[] { 123 });
m221Server.Start();
```

Call `Stop()` (or dispose the server) when finished. See the [User Manual](https://ismaillowkey.github.io/NWPLC/#server-modbus-tcp) for memory maps and events.

### Local Simulators (Windows only)

| Simulator | Client Class | Example Address |
| :--- | :--- | :--- |
| Omron CX-Simulator | [`NetToCXSim.Core.OmronSimulatorEngine`](https://ismaillowkey.github.io/NWPLC/#cx-simulator) | `D100`, `W0.00` |
| HaiwellHappy | [`NetToHaiwellHappy.Core.HaiwellSimulatorEngine`](https://ismaillowkey.github.io/NWPLC/#haiwell-simulator) | `V10`, `M0`, `V10.3` |
| IDEC WindLDR | [`NWPLC.NWIdecWindLdrSimulator`](https://ismaillowkey.github.io/NWPLC/#windldr) | `D100`, `M0` |
| Schneider Machine Expert Basic | [`NWPLC.NWMachineExpertBasicSimulator`](https://ismaillowkey.github.io/NWPLC/#machine-expert) | `%MW0`, `%M0`, `%MW0:X3` |
| Mitsubishi GX Simulator 2 | [`NetToGXSim2.Core.GxSimulatorEngine`](https://ismaillowkey.github.io/NWPLC/#gx2) | `D100`, `M0` |
| Mitsubishi GX Simulator 3 | [`NetToGXSim3.Core.GxSimulatorEngine`](https://ismaillowkey.github.io/NWPLC/#gx3) | `D100`, `M0` |

---

## Error Codes (`PlcErrorCode`)

| Code | Constant | Meaning |
| :---: | :--- | :--- |
| `0` | `Success` | Operation succeeded |
| `-1` | `Unknown` | Unclassified failure |
| `-100` | `ConnectionFailed` | Failed to open connection |
| `-101` | `ConnectionTimeout` | Connect attempt exceeded `ConnectTimeout` |
| `-102` | `NotConnected` | Client is not connected |
| `-103` | `SendFailed` | Request write failed |
| `-104` | `ReceiveTimeout` | Response exceeded `ReceiveTimeout` |
| `-105` | `ConnectionLost` | Peer closed or frame truncated |
| `-106` | `CommunicationError` | Other transport/socket exception |
| `-200` | `InvalidAddress` | Invalid address syntax or unsupported device |
| `-201` | `InvalidQuantity` | Quantity is zero or invalid |
| `-202` | `InvalidValue` | Value/array null, empty, or out of range |
| `-300` | `ProtocolError` | PLC rejected the request (detail in `ErrorMessage`) |
| `-301` | `InvalidResponse` | Malformed response or bad checksum |
| `-302` | `NotSupported` | Operation not supported for this driver/address |

Only transport failures (`-100`..`-106`) trigger the `AutoReconnect` single retry path. `ProtocolError` (`-300`) is never retried automatically. When `AutoReconnect = true`, account for repeated effects on retried writes.

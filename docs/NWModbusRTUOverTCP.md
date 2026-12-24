# Modbus RTU over TCP - Data Frame Guide

Modbus RTU over TCP carries RTU frames directly inside a TCP stream. There is no MBAP header, transaction ID, or additional TCP length field in the Modbus frame.

This document describes RTU frames carried over TCP, not a particular library or API. This transport is distinct from standard Modbus TCP with an MBAP header. Both endpoints must support the same RTU-over-TCP framing convention.

All example bytes below are hexadecimal. Register values are also explained in decimal.

## 1. Basic Frame

```text
[Slave ID: 1 byte] [Function Code: 1 byte] [Data: variable] [CRC: 2 bytes]
```

| Field | Meaning |
|---|---|
| Slave ID | Address of the target device |
| Function Code | Read or write operation |
| Data | Starting address, quantity, or values, depending on the operation |
| CRC | Error-checking value for all preceding frame bytes |

- Addresses, quantities, and 16-bit register values use **high byte first**.
- CRC uses **low byte first**: CRC low, then CRC high.
- CRC-16 settings: initial value `FFFF`, polynomial `A001`.
- Protocol addresses are zero-based offsets. The first register in an area is `00 00`, the second is `00 01`. Device documentation determines how displayed register numbers map to these offsets; displayed register labels are not transmitted.
- TCP is a byte stream. A frame may arrive in several chunks, or several frames may arrive together. Determine frame size from the function and its fields; a single receive is not necessarily a complete frame. Serial RTU silence intervals are not reliable TCP message boundaries.
- These frames have no Transaction ID. Keep one request outstanding at a time on a connection so responses can be matched without ambiguity.

Frame notation:

```text
ID       = Slave ID
FC       = Function Code
AH AL    = Starting address, high byte then low byte
QH QL    = Quantity, high byte then low byte
VH VL    = Value, high byte then low byte
BC       = Payload byte count
CL CH    = CRC, low byte then high byte
```

## 2. Reading Data

| FC | Operation | Quantity unit | Protocol maximum quantity |
|---|---|---|---|
| `01` | Read Coils | Bits | 2000 |
| `02` | Read Discrete Inputs | Bits | 2000 |
| `03` | Read Holding Registers | 16-bit registers | 125 |
| `04` | Read Input Registers | 16-bit registers | 125 |

Quantity must be at least 1. A device may support fewer points or only part of an address area.

**Request - 8 bytes:**

```text
ID FC AH AL QH QL CL CH
```

**Successful response - 5 + BC bytes:**

```text
ID FC BC Data... CL CH
```

For FC `01` and `02`, bits are packed into bytes. The first requested bit is bit 0 of the first data byte. BC is the quantity divided by 8, rounded up.

For FC `03` and `04`, each register occupies two bytes. BC is quantity multiplied by 2. Register data is ordered as:

```text
Reg0Hi Reg0Lo Reg1Hi Reg1Lo ...
```

### Example: Read Two Holding Registers

Read two registers starting at wire address 0 from slave 1:

```text
Request:  01 03 00 00 00 02 C4 0B
          ID FC Addr  Qty   CRC
```

If the registers contain decimal 10 and 20:

```text
Response: 01 03 04 00 0A 00 14 DA 3E
          ID FC BC Reg0  Reg1  CRC
```

`04` means four payload bytes. `00 0A` is 10, and `00 14` is 20. The read response does not repeat the starting address or quantity.

## 3. Writing One Coil or Register

| FC | Operation | Value bytes |
|---|---|---|
| `05` | Write Single Coil | `FF 00` = ON, `00 00` = OFF |
| `06` | Write Single Register | 16-bit register value, high byte first |

**Request - 8 bytes:**

```text
ID FC AH AL VH VL CL CH
```

A successful response echoes the complete request, including address and value.

### Example: Write Register Value 1234

Write decimal 1234 (`04 D2`) to wire address 0 on slave 1:

```text
Request:  01 06 00 00 04 D2 0B 57
Response: 01 06 00 00 04 D2 0B 57
          ID FC Addr  Value CRC
```

## 4. Writing Multiple Coils or Registers

| FC | Operation | Protocol maximum quantity | Payload |
|---|---|---|---|
| `0F` | Write Multiple Coils | 1968 bits | Packed bits, first coil in bit 0 |
| `10` | Write Multiple Registers | 123 registers | Two bytes per register, high byte first |

Quantity must be at least 1. Device-specific limits may be lower. FC `0F` and `10` can also carry a quantity of 1; using FC `05` or `06` instead is a client choice, not a protocol requirement.

**Request - 9 + BC bytes:**

```text
ID FC AH AL QH QL BC Data... CL CH
```

- For coils, BC is the quantity divided by 8, rounded up. Unused bits in the last byte are zero.
- For registers, BC is quantity multiplied by 2.
- CRC follows the payload directly, without extra padding bytes.

**Successful response - 8 bytes:**

```text
ID FC AH AL QH QL CL CH
```

The response echoes the starting address and quantity, not the written values.

### Example: Write Two Register Values

Write decimal 10 and 20 starting at wire address 0 on slave 1:

```text
Request:  01 10 00 00 00 02 04 00 0A 00 14 D3 A2
          ID FC Addr  Qty   BC Reg0  Reg1  CRC

Response: 01 10 00 00 00 02 41 C8
          ID FC Addr  Qty   CRC
```

`00 02` means two registers. `04` means four payload bytes.

## 5. Error Response

**Exception response - 5 bytes:**

```text
ID (FC OR 80) ExceptionCode CL CH
```

The device sets the high bit of the requested function code. For example, FC `03` becomes `83`:

```text
01 83 02 C0 F1
```

This means slave 1 rejected a holding-register read with exception `02` (Illegal Data Address).

For a normal response, check the Slave ID, function code, CRC, and expected length. Read byte counts must match the requested quantity; write responses must echo the requested address and value or quantity. A partial frame is not a complete response.

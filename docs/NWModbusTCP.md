# Modbus TCP - Data Frame Guide

Modbus TCP uses an MBAP header followed by a function code and its data. Unlike RTU over TCP, **there is no CRC at the end of the frame**.

This document describes the protocol on the wire, not a particular library or API. All example bytes below are hexadecimal. Register values are also explained in decimal.

## 1. Basic Frame

```text
[Transaction ID: 2] [Protocol ID: 2] [Length: 2] [Unit ID: 1] [Function Code: 1] [Data: variable]
```

Field sizes above are in bytes. The first seven bytes form the MBAP header:

| Byte offset | Field | Meaning |
|---|---|---|
| 0-1 | Transaction ID | Chosen by the client to match a response to its request; the server copies it into the response |
| 2-3 | Protocol ID | Always `00 00` for Modbus TCP |
| 4-5 | Length | Number of following bytes, including Unit ID, function code, and data |
| 6 | Unit ID | Routes a request to a downstream device through a gateway; its use on a directly connected server depends on that device |
| 7 | Function Code | Read or write operation |
| 8 onward | Data | Starting address, quantity, or values, depending on the operation |

- All two-byte fields use **high byte first**.
- Total frame size is **6 + Length**, not 7 + Length: Unit ID is already counted in Length.
- Protocol addresses are zero-based offsets. The first register in an area is `00 00`, the second is `00 01`. Device documentation determines how displayed register numbers map to these offsets; displayed register labels are not transmitted.
- TCP is a byte stream. A frame may arrive in several chunks, or several frames may arrive together. Use the Length field to locate each complete frame.

Transaction IDs do **not** have to increase sequentially. The client should avoid reusing an ID while a request with that ID is still outstanding on the same connection. The IDs `00 01`, `00 02`, and `00 03` below are example choices, not a required sequence. A Transaction ID is neither a Unit ID nor a register address.

Frame notation:

```text
TH TL    = Transaction ID
LH LL    = Length
ID       = Unit ID
FC       = Function Code
AH AL    = Starting address
QH QL    = Quantity
VH VL    = Value
BC       = Payload byte count, 1 byte
```

## 2. Reading Data

| FC | Operation | Quantity unit | Protocol maximum quantity |
|---|---|---|---|
| `01` | Read Coils | Bits | 2000 |
| `02` | Read Discrete Inputs | Bits | 2000 |
| `03` | Read Holding Registers | 16-bit registers | 125 |
| `04` | Read Input Registers | 16-bit registers | 125 |

Quantity must be at least 1. A device may support fewer points or only part of an address area.

**Request - 12 bytes, Length = 6:**

```text
TH TL 00 00 00 06 ID FC AH AL QH QL
```

**Successful response - 9 + BC bytes, Length = 3 + BC:**

```text
TH TL 00 00 LH LL ID FC BC Data...
```

For FC `01` and `02`, bits are packed into bytes. The first requested bit is bit 0 of the first data byte. BC is the quantity divided by 8, rounded up.

For FC `03` and `04`, each register occupies two bytes. BC is quantity multiplied by 2. Register data is ordered as:

```text
Reg0Hi Reg0Lo Reg1Hi Reg1Lo ...
```

### Example: Read Two Holding Registers

Read two registers starting at wire address 0 from unit 1, using transaction ID 1:

```text
Request:  00 01 00 00 00 06 01 03 00 00 00 02
          TxID  Proto Len   ID FC Addr  Qty
```

If the registers contain decimal 10 and 20:

```text
Response: 00 01 00 00 00 07 01 03 04 00 0A 00 14
          TxID  Proto Len   ID FC BC Reg0  Reg1
```

`04` means four payload bytes. `00 0A` is 10, and `00 14` is 20. Length is 7: one Unit ID byte, one function byte, one byte-count byte, and four data bytes. The response does not repeat the starting address or quantity.

## 3. Writing One Coil or Register

| FC | Operation | Value bytes |
|---|---|---|
| `05` | Write Single Coil | `FF 00` = ON, `00 00` = OFF |
| `06` | Write Single Register | 16-bit register value, high byte first |

**Request and successful response - 12 bytes each, Length = 6:**

```text
TH TL 00 00 00 06 ID FC AH AL VH VL
```

A successful response echoes the request, including address and value.

### Example: Write Register Value 1234

Write decimal 1234 (`04 D2`) to wire address 0 on unit 1:

```text
Request:  00 02 00 00 00 06 01 06 00 00 04 D2
Response: 00 02 00 00 00 06 01 06 00 00 04 D2
          TxID  Proto Len   ID FC Addr  Value
```

## 4. Writing Multiple Coils or Registers

| FC | Operation | Protocol maximum quantity | Payload |
|---|---|---|---|
| `0F` | Write Multiple Coils | 1968 bits | Packed bits, first coil in bit 0 |
| `10` | Write Multiple Registers | 123 registers | Two bytes per register, high byte first |

Quantity must be at least 1. Device-specific limits may be lower. FC `0F` and `10` can also carry a quantity of 1; using FC `05` or `06` instead is a client choice, not a protocol requirement.

**Request - 13 + BC bytes, Length = 7 + BC:**

```text
TH TL 00 00 LH LL ID FC AH AL QH QL BC Data...
```

- For coils, BC is the quantity divided by 8, rounded up. Unused bits in the last byte are zero.
- For registers, BC is quantity multiplied by 2.
- The frame ends immediately after the payload: no CRC or extra padding follows it.

**Successful response - 12 bytes, Length = 6:**

```text
TH TL 00 00 00 06 ID FC AH AL QH QL
```

The response echoes the starting address and quantity, not the written values.

### Example: Write Two Register Values

Write decimal 10 and 20 starting at wire address 0 on unit 1:

```text
Request:  00 03 00 00 00 0B 01 10 00 00 00 02 04 00 0A 00 14
          TxID  Proto Len   ID FC Addr  Qty   BC Reg0  Reg1

Response: 00 03 00 00 00 06 01 10 00 00 00 02
          TxID  Proto Len   ID FC Addr  Qty
```

`00 02` means two registers. `04` means four payload bytes. Request Length is `00 0B` (11 decimal); the complete request is 17 bytes.

## 5. Error Response

**Exception response - 9 bytes, Length = 3:**

```text
TH TL 00 00 00 03 ID (FC OR 80) ExceptionCode
```

The device sets the high bit of the requested function code. For example, FC `03` becomes `83`:

```text
00 01 00 00 00 03 01 83 02
```

This means unit 1 rejected transaction 1's holding-register read with exception `02` (Illegal Data Address).

For a normal response, check the transaction ID, protocol ID, Unit ID, function code, and Length. Read byte counts must match the requested quantity; write responses must echo the requested address and value or quantity. A partial frame is not a complete response.
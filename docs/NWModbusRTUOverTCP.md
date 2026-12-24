# NWModbusRTUOverTCP — Panduan Frame

Dokumen ini menjelaskan alur frame `NWModbusRTUOverTCP`, bukan Modbus TCP dengan header MBAP.

## 1. Bentuk dasar

Frame RTU dikirim langsung melalui koneksi TCP:

`[Slave ID: 1 byte] [Function Code: 1 byte] [Data: variabel] [CRC: 2 byte]`

- Tidak ada header MBAP, transaction ID, atau length TCP tambahan.
- Alamat, quantity, dan nilai register: **high byte dahulu** (big-endian).
- CRC-16: initial `0xFFFF`, polynomial `0xA001`, **low byte dahulu**.
- CRC dihitung dari Slave ID sampai akhir data, tidak termasuk dua byte CRC itu sendiri.
- TCP adalah byte stream: satu frame dapat diterima melalui beberapa pembacaan socket.

Notasi di bawah: `ID` = Slave ID; `AH AL` = alamat wire; `QH QL` = quantity; `VH VL` = nilai register; `CL CH` = CRC low/high. Semua kolom selain `Data` berukuran satu byte.

## 2. Alamat dan Slave ID

Alamat pengguna diproses sebelum dimasukkan ke frame:

- `ZeroBasedAddressing = false` (default): offset wire = nomor alamat − 1.
- `ZeroBasedAddressing = true`: offset wire = nomor alamat.
- Contoh: `4x1` berarti holding register 1; dengan default, byte alamat wire adalah `00 00`.
- Prioritas Slave ID: argumen `slaveId` → prefix alamat → properti `SlaveId`.

## 3. Read — FC 01, 02, 03, 04

| FC (hex) | Operasi | Jalur API |
|---|---|---|
| `01` | Read Coils | `ReadBool` pada `0x` |
| `02` | Read Discrete Inputs | `ReadBool` pada `1x` |
| `03` | Read Holding Registers | `ReadWords` pada `4x`/`6x` |
| `04` | Read Input Registers | `ReadWords` pada `3x` |

**Request — 8 byte:**

`ID FC AH AL QH QL CL CH`

**Response sukses — 5 + byteCount byte:**

`ID FC byteCount Data... CL CH`

- FC `01`/`02`: quantity = jumlah bit, byteCount = `(quantity + 7) / 8` dengan pembagian integer. Bit pertama berada di bit 0 (LSB) byte data pertama.
- FC `03`/`04`: quantity = jumlah register, byteCount = `quantity × 2`. Setiap register dikirim high byte lalu low byte.
- Batas satu request: 1–2000 bit atau 1–125 register. Driver tidak memecah request besar secara otomatis.
- Typed read seperti `ReadInt32` dan `ReadFloat` diteruskan ke pembacaan register, lalu hasilnya dikonversi.

## 4. Write Single Coil — FC 05

Dipakai oleh `WriteBool` pada coil (`0x`), termasuk array berisi satu bit.

**Request — 8 byte:**

`ID 05 AH AL ValueHi ValueLo CL CH`

- ON: `ValueHi ValueLo = FF 00`.
- OFF: `ValueHi ValueLo = 00 00`.

**Response sukses:** echo request, termasuk alamat dan nilai. Panjang 8 byte.

## 5. Write Single Register — FC 06

Dipakai ketika `WriteWords` menerima **tepat satu register**.

**Request — 8 byte:**

`ID 06 AH AL VH VL CL CH`

**Response sukses:** echo request, termasuk alamat dan nilai. Panjang 8 byte.

`WriteInt16` atau `WriteUInt16` satu nilai menghasilkan satu register, sehingga memakai FC `06`. Versi async mengikuti jalur yang sama.

## 6. Write Multiple Coils — FC 0F

Dipakai oleh `WriteBool` pada coil (`0x`) ketika array berisi **lebih dari satu bit**.

**Request — 9 + byteCount byte:**

`ID 0F AH AL QH QL byteCount Data... CL CH`

- Quantity = jumlah bit; byteCount = `(quantity + 7) / 8` dengan pembagian integer.
- Bit pertama berada di bit 0 (LSB) byte data pertama. Bit padding pada byte terakhir bernilai 0.
- Batas: maksimal 1968 bit per request.
- CRC langsung setelah payload; tidak ada dua byte padding tambahan.

**Response sukses — 8 byte:**

`ID 0F AH AL QH QL CL CH`

Respons mengembalikan alamat awal dan jumlah bit, bukan payload yang ditulis.

## 7. Write Multiple Registers — FC 10

Dipakai ketika `WriteWords` menerima **lebih dari satu register**.

**Request — 9 + byteCount byte:**

`ID 10 AH AL QH QL byteCount Data... CL CH`

- Quantity = jumlah register; byteCount = `quantity × 2`.
- Payload: `Reg0Hi Reg0Lo Reg1Hi Reg1Lo ...`.
- Batas: maksimal 123 register per request.
- CRC langsung setelah payload; tidak ada dua byte padding tambahan.

**Response sukses — 8 byte:**

`ID 10 AH AL QH QL CL CH`

Respons mengembalikan alamat awal dan jumlah register, bukan payload yang ditulis.

## 8. Pemilihan single/multiple write

Driver memilih dari **jumlah register/bit setelah konversi**, bukan membaca PLC terlebih dahulu.

| Input | Frame yang dipilih |
|---|---|
| `WriteBool` satu coil atau array satu coil | FC `05` |
| `WriteBool` array lebih dari satu coil | FC `0F` |
| `WriteWords` satu register | FC `06` |
| `WriteWords` lebih dari satu register | FC `10` |
| `WriteInt16` / `WriteUInt16` satu nilai | 1 register → FC `06` |
| `WriteInt32` / `WriteUInt32` / `WriteFloat` satu nilai | 2 register → FC `10` |
| `WriteInt64` / `WriteUInt64` / `WriteDouble` satu nilai | 4 register → FC `10` |

`ByteOrder` mengatur susunan byte/word nilai typed saat konversi. Register mentah tetap dikirim high byte lalu low byte. Metode async memakai aturan frame yang sama.

**Bit di holding register**, misalnya `4x100.5` (bit 5 holding register 100), bukan coil: `WriteBool` membaca satu register dengan FC `03`, mengubah bit di sisi client, lalu menulis satu register dengan FC `06`. Ini dua transaksi terpisah, bukan operasi atomik.

## 9. Exception dan validasi respons

**Response exception — 5 byte:**

`ID (FC | 80) ExceptionCode CL CH`

Contoh: exception untuk FC `03` memakai function code `83` (hex). Driver mengembalikannya sebagai kegagalan `ProtocolError`.

Driver memeriksa:

- Slave ID, function code, dan CRC respons.
- Byte count read harus sesuai quantity request.
- Respons write harus mengembalikan alamat serta nilai/quantity yang sesuai request.
- Respons yang terpotong atau koneksi yang ditutup tidak dianggap sukses.

## 10. Pengiriman dan retry

- Satu instance menserialisasi transaksi dengan lock.
- Data yang sudah tersedia di socket dibuang sebelum mengirim request baru.
- `AutoReconnect` default `false`.
- Jika aktif dan terjadi kegagalan transport yang membuat koneksi terputus, driver mencoba reconnect sekali dan mengirim ulang **frame request yang sama** sekali.
- Exception perangkat atau frame tidak valid tidak memicu retry transport.

Catatan: retry write dapat mengulang penulisan apabila perangkat sudah memproses request pertama tetapi responsnya hilang. Dokumen ini menjelaskan format/alur driver; bukan bukti kesamaan byte-per-byte dengan implementasi lain.

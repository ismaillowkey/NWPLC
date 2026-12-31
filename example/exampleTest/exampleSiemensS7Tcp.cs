#:project ..\..\src\NWPLC.csproj

using System;
using NWPLC;

const string plcIp = "127.0.0.1";
const int plcPort = 1020;
const int rack = 0;
const int slot = 1;

const int valueCount = 1001;
const int valuesPerBatch = 64;
const int markerByteCount = valueCount * sizeof(float);
const int dbByteCount = valueCount * sizeof(double);
const int bitCount = 1001;
const int bitBatchSize = 256;

Console.WriteLine($"Siemens S7-1200 TCP  {plcIp}:{plcPort}  Rack {rack}, slot {slot}");
Console.WriteLine($"Bit test: M0.0..{BitAddress(bitCount - 1)} (single and batches of {bitBatchSize})");
Console.WriteLine($"Single and multi: {valueCount} values per type, {valuesPerBatch} values per batch.");
Console.WriteLine("MW: Int16, UInt16 | MD: Int32, UInt32 | MF: Float | ML: Int64, UInt64, Double");
Console.WriteLine("DB1: DBX (bit), DBB (byte), DBW (Int16/UInt16), DBD (Int32/UInt32/Float), DBL (Int64/UInt64/Double)");
Console.WriteLine("Q (Outputs, write + read-back): Q0.0, QB0, QW0, QD0, QL0");
Console.WriteLine("I (Inputs, read-only check): I0.0, IB0, IW0, ID0");
Console.WriteLine($"Use a non-optimized test DB1 with at least {dbByteCount} bytes and PUT/GET enabled.");
Console.WriteLine($"[WARNING] This test overwrites MB0..MB{markerByteCount - 1}, DB1.DBB0..DB1.DBB{dbByteCount - 1}, and QB0..QB7.");
Console.WriteLine("The program clears and verifies each tested register range before switching types.");
Console.Write("Continue? (Y/N): ");
if (!string.Equals(Console.ReadLine()?.Trim(), "Y", StringComparison.OrdinalIgnoreCase))
{
    Console.WriteLine("Test cancelled.");
    return 1;
}

using var plc = new NWSiemensS7Tcp(plcIp, plcPort, rack, slot);
plc.AutoReconnect = false;

var connection = plc.Connect();
if (!connection.IsSuccess)
{
    Console.WriteLine("[ERROR] Connect failed: " + connection.ErrorMessage);
    return 1;
}

const bool bit = true;
bool singleBitPassed = CheckWrite("WriteBool M0.0", plc.WriteBool("M0.0", bit))
    && CheckRead("ReadBool M0.0", plc.ReadBool("M0.0"), bit);

Random random = new Random();
bool[] bits = new bool[bitCount];
for (int i = 0; i < bits.Length; i++)
{
    bits[i] = random.Next(2) == 1;
}

bool bitsPassed = TestBatch(BitAddress, bits, bitBatchSize,
    (address, values) => plc.WriteBool(address, values),
    (address, count) => plc.ReadBool(address, quantity: count));

var tests = new (string Name, string? Marker, string Block, Func<string, bool> Run)[]
{
    ("Int16", "MW", "DB1.DBW", prefix => TestRegisters<short>(prefix, 2, -1234, () => (short)random.Next(short.MinValue, short.MaxValue + 1),
        (address, value) => plc.WriteInt16(address, value),
        address => plc.ReadInt16(address),
        (address, values) => plc.WriteInt16(address, values),
        (address, count) => plc.ReadInt16(address, quantity: count))),
    ("UInt16", "MW", "DB1.DBW", prefix => TestRegisters<ushort>(prefix, 2, 60000, () => (ushort)random.Next(ushort.MaxValue + 1),
        (address, value) => plc.WriteUInt16(address, value),
        address => plc.ReadUInt16(address),
        (address, values) => plc.WriteUInt16(address, values),
        (address, count) => plc.ReadUInt16(address, quantity: count))),
    ("Int32", "MD", "DB1.DBD", prefix => TestRegisters<int>(prefix, 4, -123456789, () => (int)random.NextInt64(int.MinValue, (long)int.MaxValue + 1),
        (address, value) => plc.WriteInt32(address, value),
        address => plc.ReadInt32(address),
        (address, values) => plc.WriteInt32(address, values),
        (address, count) => plc.ReadInt32(address, quantity: count))),
    ("UInt32", "MD", "DB1.DBD", prefix => TestRegisters<uint>(prefix, 4, 3456789012U, () => (uint)random.NextInt64(0, (long)uint.MaxValue + 1),
        (address, value) => plc.WriteUInt32(address, value),
        address => plc.ReadUInt32(address),
        (address, values) => plc.WriteUInt32(address, values),
        (address, count) => plc.ReadUInt32(address, quantity: count))),
    ("Int64", null, "DB1.DBL", prefix => TestRegisters<long>(prefix, 8, -1234567890123456789L, () => random.NextInt64(long.MinValue, long.MaxValue),
        (address, value) => plc.WriteInt64(address, value),
        address => plc.ReadInt64(address),
        (address, values) => plc.WriteInt64(address, values),
        (address, count) => plc.ReadInt64(address, quantity: count))),
    ("UInt64", null, "DB1.DBL", prefix => TestRegisters<ulong>(prefix, 8, 12345678901234567890UL, () => (ulong)random.NextInt64() << 1 | (uint)random.Next(2),
        (address, value) => plc.WriteUInt64(address, value),
        address => plc.ReadUInt64(address),
        (address, values) => plc.WriteUInt64(address, values),
        (address, count) => plc.ReadUInt64(address, quantity: count))),
    ("Float", "MF", "DB1.DBD", prefix => TestRegisters<float>(prefix, 4, -123.75f, () => (random.NextSingle() - 0.5f) * 100000f,
        (address, value) => plc.WriteFloat(address, value),
        address => plc.ReadFloat(address),
        (address, values) => plc.WriteFloat(address, values),
        (address, count) => plc.ReadFloat(address, quantity: count))),
    ("Double", null, "DB1.DBL", prefix => TestRegisters<double>(prefix, 8, -123456.875, () => (random.NextDouble() - 0.5) * 1000000000.0,
        (address, value) => plc.WriteDouble(address, value),
        address => plc.ReadDouble(address),
        (address, values) => plc.WriteDouble(address, values),
        (address, count) => plc.ReadDouble(address, quantity: count)))
};

bool passed = singleBitPassed && bitsPassed;
Console.WriteLine();
PrintResult("Single bit M0.0", singleBitPassed);
PrintResult($"Multi bit M0.0..{BitAddress(bitCount - 1)}", bitsPassed);

for (int i = 0; i < tests.Length; i++)
{
    var test = tests[i];
    Console.WriteLine();
    if (i > 0)
    {
        var previous = tests[i - 1];
        if (previous.Marker != null && !ClearAndVerify("MB", markerByteCount))
        {
            Console.WriteLine($"[FAIL] Marker clear failed. Stopped before {test.Name}.");
            return 1;
        }
        if (!ClearAndVerify("DB1.DBB", dbByteCount))
        {
            Console.WriteLine($"[FAIL] DB1 clear failed. Stopped before {test.Name}.");
            return 1;
        }
    }

    if (test.Marker != null)
    {
        Console.WriteLine($"[{test.Name}] {test.Marker}");
        bool markerPassed = test.Run(test.Marker);
        PrintResult($"{test.Name} {test.Marker} single and multi", markerPassed);
        passed = passed && markerPassed;
    }

    Console.WriteLine($"[{test.Name}] DB1");
    bool blockPassed = test.Run(test.Block);
    PrintResult($"{test.Name} DB1 single and multi", blockPassed);
    passed = passed && blockPassed;
}

// --- DB1.DBX (Bit access in Data Block) ---
Console.WriteLine();
Console.WriteLine("[DB1.DBX] Single bit DB1.DBX0.0 and batch DB1.DBX0.0..DB1.DBX1.7");
bool dbSingleBitPassed = CheckWrite("WriteBool DB1.DBX0.0", plc.WriteBool("DB1.DBX0.0", true))
    && CheckRead("ReadBool DB1.DBX0.0", plc.ReadBool("DB1.DBX0.0"), true);

const int dbBitCount = 16;
bool[] dbBits = new bool[dbBitCount];
for (int i = 0; i < dbBitCount; i++)
{
    dbBits[i] = random.Next(2) == 1;
}

bool dbBatchBitPassed = TestBatch(DbBitAddress, dbBits, dbBitCount,
    (address, values) => plc.WriteBool(address, values),
    (address, count) => plc.ReadBool(address, quantity: count));
bool dbBitPassed = dbSingleBitPassed && dbBatchBitPassed;
PrintResult("DB1.DBX single and multi", dbBitPassed);
passed = passed && dbBitPassed;

// --- ML (Memory 64-bit: Int64, UInt64, Double) ---
Console.WriteLine();
Console.WriteLine("[ML] Memory 64-bit ML0 (Int64, UInt64, Double)");
bool mlInt64Passed = CheckWrite("WriteInt64 ML0", plc.WriteInt64("ML0", -1234567890123456789L))
    && CheckRead("ReadInt64 ML0", plc.ReadInt64("ML0"), -1234567890123456789L);
bool mlUInt64Passed = CheckWrite("WriteUInt64 ML0", plc.WriteUInt64("ML0", 12345678901234567890UL))
    && CheckRead("ReadUInt64 ML0", plc.ReadUInt64("ML0"), 12345678901234567890UL);
bool mlDoublePassed = CheckWrite("WriteDouble ML0", plc.WriteDouble("ML0", -123456.875))
    && CheckRead("ReadDouble ML0", plc.ReadDouble("ML0"), -123456.875);
bool mlPassed = mlInt64Passed && mlUInt64Passed && mlDoublePassed;
PrintResult("ML0 Int64, UInt64, Double", mlPassed);
passed = passed && mlPassed;

// --- Area Q (Outputs: write + read-back) ---
Console.WriteLine();
Console.WriteLine("[Q] Outputs Q0.0, QB0, QW0, QD0, QL0");
bool qBitPassed = CheckWrite("WriteBool Q0.0", plc.WriteBool("Q0.0", true))
    && CheckRead("ReadBool Q0.0", plc.ReadBool("Q0.0"), true);
bool qBytePassed = CheckWriteBytes("WriteBytes QB0", plc.WriteBytes("QB0", new byte[] { 0x5A }))
    && CheckReadBytes("ReadBytes QB0", plc.ReadBytes("QB0", byteCount: 1), new byte[] { 0x5A });
bool qWordPassed = CheckWrite("WriteUInt16 QW0", plc.WriteUInt16("QW0", 0x1234))
    && CheckRead("ReadUInt16 QW0", plc.ReadUInt16("QW0"), (ushort)0x1234);
bool qDWordPassed = CheckWrite("WriteUInt32 QD0", plc.WriteUInt32("QD0", 0x12345678U))
    && CheckRead("ReadUInt32 QD0", plc.ReadUInt32("QD0"), 0x12345678U);
bool qLongPassed = CheckWrite("WriteInt64 QL0", plc.WriteInt64("QL0", 0x0102030405060708L))
    && CheckRead("ReadInt64 QL0", plc.ReadInt64("QL0"), 0x0102030405060708L);
bool qPassed = qBitPassed && qBytePassed && qWordPassed && qDWordPassed && qLongPassed;
PrintResult("Q area Q0.0, QB0, QW0, QD0, QL0", qPassed);
passed = passed && qPassed;

// --- Area I (Inputs: read-only safe check) ---
Console.WriteLine();
Console.WriteLine("[I] Inputs (read-only) I0.0, IB0, IW0, ID0");
bool iPassed = true;
iPassed = CheckReadOk("ReadBool I0.0", plc.ReadBool("I0.0")) && iPassed;
iPassed = CheckReadBytesOk("ReadBytes IB0", plc.ReadBytes("IB0", byteCount: 1)) && iPassed;
iPassed = CheckReadOk("ReadUInt16 IW0", plc.ReadUInt16("IW0")) && iPassed;
iPassed = CheckReadOk("ReadUInt32 ID0", plc.ReadUInt32("ID0")) && iPassed;
PrintResult("I area read-only I0.0, IB0, IW0, ID0", iPassed);
passed = passed && iPassed;

Console.WriteLine();
PrintResult("Siemens S7-1200 overall", passed);
if (passed)
{
    return 0;
}
return 1;

static string BitAddress(int index)
{
    return $"M{index / 8}.{index % 8}";
}

static string DbBitAddress(int index)
{
    return $"DB1.DBX{index / 8}.{index % 8}";
}

bool TestRegisters<T>(
    string prefix,
    int bytesPerValue,
    T singleValue,
    Func<T> nextValue,
    Func<string, T, PlcResult> writeSingle,
    Func<string, PlcResult<T>> readSingle,
    Func<string, T[], PlcResult> writeBatch,
    Func<string, ushort, PlcResult<T[]>> readBatch) where T : struct
{
    string AddressAt(int index) => prefix + (index * bytesPerValue);

    string address = AddressAt(0);
    bool singlePassed = CheckWrite("Single write " + address, writeSingle(address, singleValue))
        && CheckRead("Single read " + address, readSingle(address), singleValue);

    T[] expected = new T[valueCount];
    for (int i = 0; i < expected.Length; i++)
    {
        expected[i] = nextValue();
    }

    bool batchPassed = TestBatch(AddressAt, expected, valuesPerBatch, writeBatch, readBatch);
    return singlePassed && batchPassed;
}

bool ClearAndVerify(string prefix, ushort byteCount)
{
    string start = prefix + "0";
    var write = plc.WriteBytes(start, new byte[byteCount]);
    if (!write.IsSuccess)
    {
        Console.WriteLine($"[ERROR] Clear {start}: {write.ErrorMessage}");
        return false;
    }

    var read = plc.ReadBytes(start, byteCount: byteCount);
    if (!read.IsSuccess)
    {
        Console.WriteLine($"[ERROR] Verify {start}: {read.ErrorMessage}");
        return false;
    }
    if (read.Data == null || read.Data.Length != byteCount)
    {
        Console.WriteLine($"[ERROR] Verify {start}: expected {byteCount} bytes, received {read.Data?.Length ?? 0}.");
        return false;
    }

    for (int i = 0; i < byteCount; i++)
    {
        if (read.Data[i] != 0)
        {
            Console.WriteLine($"[FAIL] {prefix}{i}: expected 0, received {read.Data[i]}.");
            return false;
        }
    }
    Console.WriteLine($"[OK] Cleared and verified {start}..{prefix}{byteCount - 1}.");
    return true;
}

static bool CheckWrite(string operation, PlcResult result)
{
    if (!result.IsSuccess)
    {
        Console.WriteLine($"[ERROR] {operation}: {result.ErrorMessage}");
        return false;
    }

    Console.WriteLine($"[OK] {operation}");
    return true;
}

static bool CheckWriteBytes(string operation, PlcResult result)
{
    return CheckWrite(operation, result);
}

static bool CheckReadBytes(string operation, PlcResult<byte[]> result, byte[] expected)
{
    if (!result.IsSuccess)
    {
        Console.WriteLine($"[ERROR] {operation}: {result.ErrorMessage}");
        return false;
    }
    if (result.Data == null || result.Data.Length != expected.Length)
    {
        Console.WriteLine($"[FAIL] {operation}: expected {expected.Length} bytes, received {result.Data?.Length ?? 0}");
        return false;
    }

    for (int i = 0; i < expected.Length; i++)
    {
        if (result.Data[i] != expected[i])
        {
            Console.WriteLine($"[FAIL] {operation}: byte[{i}] expected 0x{expected[i]:X2}, received 0x{result.Data[i]:X2}");
            return false;
        }
    }

    Console.WriteLine($"[OK] {operation}: {BitConverter.ToString(result.Data)}");
    return true;
}

static bool CheckReadBytesOk(string operation, PlcResult<byte[]> result)
{
    if (!result.IsSuccess || result.Data == null)
    {
        Console.WriteLine($"[ERROR] {operation}: {result.ErrorMessage}");
        return false;
    }

    Console.WriteLine($"[OK] {operation}: {BitConverter.ToString(result.Data)}");
    return true;
}

static bool CheckReadOk<T>(string operation, PlcResult<T> result) where T : struct
{
    if (!result.IsSuccess)
    {
        Console.WriteLine($"[ERROR] {operation}: {result.ErrorMessage}");
        return false;
    }

    Console.WriteLine($"[OK] {operation}: {result.Data}");
    return true;
}

static bool CheckRead<T>(string operation, PlcResult<T> result, T expected) where T : struct
{
    if (!result.IsSuccess)
    {
        Console.WriteLine($"[ERROR] {operation}: {result.ErrorMessage}");
        return false;
    }
    if (!expected.Equals(result.Data))
    {
        Console.WriteLine($"[FAIL] {operation}: expected {expected}, received {result.Data}");
        return false;
    }

    Console.WriteLine($"[OK] {operation}: {result.Data}");
    return true;
}

static bool TestBatch<T>(
    Func<int, string> addressAt,
    T[] expected,
    int batchSize,
    Func<string, T[], PlcResult> write,
    Func<string, ushort, PlcResult<T[]>> read) where T : struct
{
    string range = $"{addressAt(0)}..{addressAt(expected.Length - 1)}";
    Console.WriteLine();
    Console.WriteLine($"Writing {expected.Length} values to {range}...");
    for (int offset = 0; offset < expected.Length; offset += batchSize)
    {
        int count = Math.Min(batchSize, expected.Length - offset);
        T[] batch = new T[count];
        Array.Copy(expected, offset, batch, 0, count);
        string address = addressAt(offset);
        var result = write(address, batch);
        if (!result.IsSuccess)
        {
            Console.WriteLine($"[ERROR] Write {address} ({count} points): {result.ErrorMessage}");
            return false;
        }
    }

    Console.WriteLine($"Reading back {range}...");
    T[] actual = new T[expected.Length];
    for (int offset = 0; offset < expected.Length; offset += batchSize)
    {
        int count = Math.Min(batchSize, expected.Length - offset);
        string address = addressAt(offset);
        var result = read(address, (ushort)count);
        if (!result.IsSuccess)
        {
            Console.WriteLine($"[ERROR] Read {address}: {result.ErrorMessage}");
            return false;
        }
        if (result.Data == null || result.Data.Length != count)
        {
            Console.WriteLine($"[ERROR] Read {address}: expected {count} values, received {result.Data?.Length ?? 0}.");
            return false;
        }
        Array.Copy(result.Data, 0, actual, offset, count);
    }

    int mismatches = 0;
    for (int i = 0; i < expected.Length; i++)
    {
        if (!expected[i].Equals(actual[i]))
        {
            mismatches++;
            if (mismatches <= 10)
            {
                Console.WriteLine($"[MISMATCH] {addressAt(i)}: wrote {expected[i]}, read {actual[i]}");
            }
        }
    }

    int middle = expected.Length / 2;
    int last = expected.Length - 1;
    Console.WriteLine($"Sample: {addressAt(0)}={actual[0]}, {addressAt(middle)}={actual[middle]}, {addressAt(last)}={actual[last]}");
    Console.WriteLine($"{range}: matched {expected.Length - mismatches}/{expected.Length}, mismatched {mismatches}");
    return mismatches == 0;
}

static void PrintResult(string label, bool passed)
{
    if (passed)
    {
        Console.WriteLine($"[PASS] {label}");
    }
    else
    {
        Console.WriteLine($"[FAIL] {label}");
    }
}

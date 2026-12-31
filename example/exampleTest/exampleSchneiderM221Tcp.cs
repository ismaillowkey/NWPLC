#:project ..\..\src\NWPLC.csproj

using System;
using NWPLC;

const string plcIp = "127.0.0.1";
const int plcPort = 502;
const byte unitId = 1;

const int valueCount = 500;
const int valuesPerBatch = 64;
const int mwWordCount = valueCount * 4; // Four %MW words per 64-bit value (%MW0..%MW1999, default M221 range).
const int relayCount = 512; // M221 supports 512 memory bits (%M0..%M511).
const int relayBatchSize = 256;

Console.WriteLine("============================================================");
Console.WriteLine(" Schneider Modicon M221 TCP Full Test (NWSchneiderM221Tcp)");
Console.WriteLine($" Target       : {plcIp}:{plcPort} (Unit ID: {unitId})");
Console.WriteLine($" Bit %M       : %M0..%M{relayCount - 1} (single and batches of {relayBatchSize})");
Console.WriteLine($" Register %MW : %MW0..%MW{mwWordCount - 1} (single and {valueCount} values per type, {valuesPerBatch} per batch)");
Console.WriteLine(" Types        : Int16, UInt16, Int32, UInt32, Int64, UInt64, Float, Double");
Console.WriteLine(" Extra        : %MW0.5, %MD10 (Int32)");
Console.WriteLine(" Read-Only    : %I0.0, %Q0.0");
Console.WriteLine("============================================================");
Console.WriteLine();
Console.WriteLine($"[WARNING] This test overwrites %M0..%M{relayCount - 1}, clears %MW0..%MW{mwWordCount - 1} between types, and writes %MW0.5 and %MD10 (%MW20..%MW21).");
Console.WriteLine("Please make sure the PLC program is empty (or not driving the tested devices) before testing.");
Console.Write("Do you want to continue? (Y/N): ");

bool confirmed = false;
if (Console.IsInputRedirected)
{
    string? line = Console.ReadLine();
    if (line != null && line.Trim().Equals("Y", StringComparison.OrdinalIgnoreCase))
    {
        confirmed = true;
    }
}
else
{
    ConsoleKeyInfo keyInfo = Console.ReadKey(intercept: false);
    Console.WriteLine();
    if (keyInfo.Key == ConsoleKey.Y)
    {
        confirmed = true;
    }
}

if (!confirmed)
{
    Console.WriteLine("[CANCELLED] Test aborted by user. No data was written to the PLC.");
    return 0;
}

Console.WriteLine();

using NWSchneiderM221Tcp plc = new NWSchneiderM221Tcp(plcIp, plcPort, unitId);
plc.AutoReconnect = true;
plc.ConnectTimeout = 5000;
plc.ReceiveTimeout = 5000;

Console.WriteLine($"Connecting to {plc.IpAddress}:{plc.Port} (Unit ID: {plc.SlaveId})...");
var connectResult = plc.Connect();
if (!connectResult.IsSuccess)
{
    WriteColoredLine($"[ERROR] Connect failed: {connectResult.ErrorMessage} (Code: {connectResult.ErrorCode})", ConsoleColor.Red);
    return 1;
}

WriteColoredLine("[OK] Connected.", ConsoleColor.Green);

Random random = new Random();

// --- Part 1: Memory Bit %M Test (single + batch) ---
Console.WriteLine();
Console.WriteLine($"[Relay %M Test] Single %M0 and batch %M0..%M{relayCount - 1}");
bool singleMPassed = WriteThenRead(
    "%M0",
    true,
    () => plc.WriteBool("%M0", true),
    () => plc.ReadBool("%M0"));

bool[] expectedRelays = new bool[relayCount];
for (int i = 0; i < relayCount; i++)
{
    expectedRelays[i] = random.Next(2) == 1;
}

bool batchMPassed = TestBatch("%M", expectedRelays, relayBatchSize, 1,
    (address, values) => plc.WriteBool(address, values),
    (address, count) => plc.ReadBool(address, quantity: count));

bool relayPassed = singleMPassed && batchMPassed;
PrintResult($"Relay %M (single %M0, %M0..%M{relayCount - 1})", relayPassed);

// --- Part 2: Register %MW Tests (Int16..Double, single + multi) ---
var tests = new (string Name, Func<string, bool> Run)[]
{
    ("Int16", device => TestRegisters<short>(device, 1, -1234, () => (short)random.Next(short.MinValue, short.MaxValue + 1),
        (address, value) => plc.WriteInt16(address, value),
        address => plc.ReadInt16(address),
        (address, values) => plc.WriteInt16(address, values),
        (address, count) => plc.ReadInt16(address, quantity: count))),
    ("UInt16", device => TestRegisters<ushort>(device, 1, 60000, () => (ushort)random.Next(ushort.MaxValue + 1),
        (address, value) => plc.WriteUInt16(address, value),
        address => plc.ReadUInt16(address),
        (address, values) => plc.WriteUInt16(address, values),
        (address, count) => plc.ReadUInt16(address, quantity: count))),
    ("Int32", device => TestRegisters<int>(device, 2, -123456789, () => (int)random.NextInt64(int.MinValue, (long)int.MaxValue + 1),
        (address, value) => plc.WriteInt32(address, value),
        address => plc.ReadInt32(address),
        (address, values) => plc.WriteInt32(address, values),
        (address, count) => plc.ReadInt32(address, quantity: count))),
    ("UInt32", device => TestRegisters<uint>(device, 2, 3456789012U, () => (uint)random.NextInt64(0, (long)uint.MaxValue + 1),
        (address, value) => plc.WriteUInt32(address, value),
        address => plc.ReadUInt32(address),
        (address, values) => plc.WriteUInt32(address, values),
        (address, count) => plc.ReadUInt32(address, quantity: count))),
    ("Int64", device => TestRegisters<long>(device, 4, -1234567890123456789L, () => random.NextInt64(long.MinValue, long.MaxValue),
        (address, value) => plc.WriteInt64(address, value),
        address => plc.ReadInt64(address),
        (address, values) => plc.WriteInt64(address, values),
        (address, count) => plc.ReadInt64(address, quantity: count))),
    ("UInt64", device => TestRegisters<ulong>(device, 4, 12345678901234567890UL, () => ((ulong)random.NextInt64() << 1) | (uint)random.Next(2),
        (address, value) => plc.WriteUInt64(address, value),
        address => plc.ReadUInt64(address),
        (address, values) => plc.WriteUInt64(address, values),
        (address, count) => plc.ReadUInt64(address, quantity: count))),
    ("Float", device => TestRegisters<float>(device, 2, -123.75f, () => (random.NextSingle() - 0.5f) * 100000f,
        (address, value) => plc.WriteFloat(address, value),
        address => plc.ReadFloat(address),
        (address, values) => plc.WriteFloat(address, values),
        (address, count) => plc.ReadFloat(address, quantity: count))),
    ("Double", device => TestRegisters<double>(device, 4, -123456.875, () => (random.NextDouble() - 0.5) * 1000000000.0,
        (address, value) => plc.WriteDouble(address, value),
        address => plc.ReadDouble(address),
        (address, values) => plc.WriteDouble(address, values),
        (address, count) => plc.ReadDouble(address, quantity: count)))
};

bool registersPassed = true;
for (int i = 0; i < tests.Length; i++)
{
    var test = tests[i];
    if (i > 0)
    {
        Console.WriteLine();
        Console.WriteLine($"Clearing %MW0..%MW{mwWordCount - 1} before {test.Name}...");
        if (!ClearRegisters("%MW", mwWordCount, valuesPerBatch))
        {
            WriteColoredLine("[FAIL] Register clear failed. Test stopped.", ConsoleColor.Red);
            return 1;
        }
    }

    Console.WriteLine();
    Console.WriteLine($"[{test.Name}] %MW registers");
    bool result = test.Run("%MW");
    PrintResult($"{test.Name} %MW single and multi", result);
    registersPassed = registersPassed && result;
}

// --- Part 3: Extra M221 Devices ---
Console.WriteLine();
Console.WriteLine("[Extra] %MW0.5 (bit in word), %MD10 (Int32)");
bool mwBitPassed = WriteThenRead("%MW0.5", true, () => plc.WriteBool("%MW0.5", true), () => plc.ReadBool("%MW0.5"));
bool md10Passed = WriteThenRead("%MD10", -987654321, () => plc.WriteInt32("%MD10", -987654321), () => plc.ReadInt32("%MD10"));
bool extraPassed = mwBitPassed && md10Passed;
PrintResult("Extra (%MW0.5, %MD10)", extraPassed);

// --- Part 4: Physical I/O Read-Only ---
Console.WriteLine();
Console.WriteLine("[Read-Only] %I0.0, %Q0.0");
bool readOnlyPassed = true;
readOnlyPassed = CheckReadOk("ReadBool %I0.0", plc.ReadBool("%I0.0")) && readOnlyPassed;
readOnlyPassed = CheckReadOk("ReadBool %Q0.0", plc.ReadBool("%Q0.0")) && readOnlyPassed;
PrintResult("Read-only (%I0.0, %Q0.0)", readOnlyPassed);

plc.Disconnect();

// --- Final Summary ---
bool overallPassed = relayPassed && registersPassed && extraPassed && readOnlyPassed;
Console.WriteLine();
Console.WriteLine("============================================================");
Console.WriteLine(" FINAL TEST SUMMARY (NWSchneiderM221Tcp)");
Console.WriteLine("============================================================");
PrintResult($"Relay %M (%M0, %M0..%M{relayCount - 1})", relayPassed);
PrintResult($"Register %MW (%MW0..%MW{mwWordCount - 1}, Int16..Double)", registersPassed);
PrintResult("Extra (%MW0.5, %MD10)", extraPassed);
PrintResult("Read-only (%I0.0, %Q0.0)", readOnlyPassed);
Console.WriteLine("============================================================");
PrintResult("Schneider M221 TCP overall", overallPassed);

if (overallPassed)
{
    return 0;
}
return 1;

bool TestRegisters<T>(
    string device,
    int wordsPerValue,
    T singleValue,
    Func<T> nextValue,
    Func<string, T, PlcResult> writeSingle,
    Func<string, PlcResult<T>> readSingle,
    Func<string, T[], PlcResult> writeBatch,
    Func<string, ushort, PlcResult<T[]>> readBatch) where T : struct
{
    string address = device + "0";
    bool singlePassed = WriteThenRead(
        address,
        singleValue,
        () => writeSingle(address, singleValue),
        () => readSingle(address));

    if (!singlePassed)
    {
        WriteColoredLine($"[SKIP] Batch test for {device} skipped because single write/read failed.", ConsoleColor.Yellow);
        return false;
    }

    T[] expected = new T[valueCount];
    for (int i = 0; i < expected.Length; i++)
    {
        expected[i] = nextValue();
    }

    return TestBatch(device, expected, valuesPerBatch, wordsPerValue, writeBatch, readBatch);
}

bool ClearRegisters(string device, int count, int chunkSize)
{
    for (int offset = 0; offset < count; offset += chunkSize)
    {
        int chunkWords = Math.Min(chunkSize, count - offset);
        string addr = device + offset;
        var write = plc.WriteWords(addr, new ushort[chunkWords]);
        if (!write.IsSuccess)
        {
            WriteColoredLine($"[ERROR] Clear {addr}: {write.ErrorMessage}", ConsoleColor.Red);
            WriteColoredLine($"[SKIP] Verify {addr} skipped because write failed.", ConsoleColor.Yellow);
            return false;
        }
    }

    for (int offset = 0; offset < count; offset += chunkSize)
    {
        int chunkWords = Math.Min(chunkSize, count - offset);
        string addr = device + offset;
        var read = plc.ReadWords(addr, quantity: (ushort)chunkWords);
        if (!read.IsSuccess)
        {
            WriteColoredLine($"[ERROR] Verify {addr}: {read.ErrorMessage}", ConsoleColor.Red);
            return false;
        }
        if (read.Data == null || read.Data.Length != chunkWords)
        {
            WriteColoredLine($"[ERROR] Verify {addr}: expected {chunkWords} words, received {read.Data?.Length ?? 0}.", ConsoleColor.Red);
            return false;
        }

        for (int i = 0; i < chunkWords; i++)
        {
            if (read.Data[i] != 0)
            {
                WriteColoredLine($"[FAIL] Clear {device}{offset + i}: expected 0, received {read.Data[i]}.", ConsoleColor.Red);
                return false;
            }
        }
    }

    Console.WriteLine($"[OK] Cleared and verified {device}0..{device}{count - 1}.");
    return true;
}

static bool WriteThenRead<T>(
    string address,
    T expected,
    Func<PlcResult> writeAction,
    Func<PlcResult<T>> readAction) where T : struct
{
    var writeRes = writeAction();
    if (!writeRes.IsSuccess)
    {
        WriteColoredLine($"[ERROR] Write {address}: {writeRes.ErrorMessage}", ConsoleColor.Red);
        WriteColoredLine($"[SKIP] Read {address} skipped because write failed.", ConsoleColor.Yellow);
        return false;
    }

    Console.WriteLine($"[OK] Write {address}");

    var readRes = readAction();
    if (!readRes.IsSuccess)
    {
        WriteColoredLine($"[ERROR] Read {address}: {readRes.ErrorMessage}", ConsoleColor.Red);
        return false;
    }

    if (!expected.Equals(readRes.Data))
    {
        WriteColoredLine($"[FAIL] Read {address}: expected {expected}, received {readRes.Data}", ConsoleColor.Red);
        return false;
    }

    Console.WriteLine($"[OK] Read {address}: {readRes.Data}");
    return true;
}

static bool CheckReadOk<T>(string operation, PlcResult<T> result) where T : struct
{
    if (!result.IsSuccess)
    {
        WriteColoredLine($"[ERROR] {operation}: {result.ErrorMessage}", ConsoleColor.Red);
        return false;
    }

    Console.WriteLine($"[OK] {operation}: {result.Data}");
    return true;
}

static bool TestBatch<T>(
    string device,
    T[] expected,
    int batchSize,
    int pointsPerValue,
    Func<string, T[], PlcResult> write,
    Func<string, ushort, PlcResult<T[]>> read) where T : struct
{
    int lastPoint = (expected.Length * pointsPerValue) - 1;
    string range = $"{device}0..{device}{lastPoint}";
    Console.WriteLine();
    Console.WriteLine($"Writing {expected.Length} values to {range}...");
    for (int offset = 0; offset < expected.Length; offset += batchSize)
    {
        int count = Math.Min(batchSize, expected.Length - offset);
        T[] batch = new T[count];
        Array.Copy(expected, offset, batch, 0, count);
        string address = device + (offset * pointsPerValue);
        var result = write(address, batch);
        if (!result.IsSuccess)
        {
            WriteColoredLine($"[ERROR] Write {address} ({count} points): {result.ErrorMessage}", ConsoleColor.Red);
            WriteColoredLine($"[SKIP] Read back {range} skipped because write failed.", ConsoleColor.Yellow);
            return false;
        }
    }

    Console.WriteLine($"Reading back {range}...");
    T[] actual = new T[expected.Length];
    for (int offset = 0; offset < expected.Length; offset += batchSize)
    {
        int count = Math.Min(batchSize, expected.Length - offset);
        string address = device + (offset * pointsPerValue);
        var result = read(address, (ushort)count);
        if (!result.IsSuccess)
        {
            WriteColoredLine($"[ERROR] Read {address}: {result.ErrorMessage}", ConsoleColor.Red);
            return false;
        }
        if (result.Data == null || result.Data.Length != count)
        {
            WriteColoredLine($"[ERROR] Read {address}: expected {count} values, received {result.Data?.Length ?? 0}.", ConsoleColor.Red);
            return false;
        }
        Array.Copy(result.Data, 0, actual, offset, count);
    }

    int mismatches = 0;
    for (int i = 0; i < expected.Length; i++)
    {
        if (!expected[i].Equals(actual[i]))
        {
            mismatches = mismatches + 1;
            if (mismatches <= 10)
            {
                WriteColoredLine($"[MISMATCH] {device}{i * pointsPerValue}: wrote {expected[i]}, read {actual[i]}", ConsoleColor.Red);
            }
        }
    }

    int middle = expected.Length / 2;
    int last = expected.Length - 1;
    Console.WriteLine($"Sample: {device}0={actual[0]}, {device}{middle * pointsPerValue}={actual[middle]}, {device}{last * pointsPerValue}={actual[last]}");
    Console.WriteLine($"{range}: matched {expected.Length - mismatches}/{expected.Length}, mismatched {mismatches}");
    return mismatches == 0;
}

static void PrintResult(string label, bool passed)
{
    if (passed)
    {
        WriteColoredLine($"[PASS] {label}", ConsoleColor.Green);
    }
    else
    {
        WriteColoredLine($"[FAIL] {label}", ConsoleColor.Red);
    }
}

static void WriteColoredLine(string message, ConsoleColor color)
{
    ConsoleColor previousColor = Console.ForegroundColor;
    try
    {
        Console.ForegroundColor = color;
        Console.WriteLine(message);
    }
    finally
    {
        Console.ForegroundColor = previousColor;
    }
}

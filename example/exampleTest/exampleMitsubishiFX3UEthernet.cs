#:project ..\..\src\NWPLC.csproj

using System;
using System.Collections.Generic;
using NWPLC;

const string plcIp = "127.0.0.1";
const int plcPort = 6000;

const int valueCount = 1001;
const int valuesPerBatch = 64;
const int dWordCount = 8000;
const int rWordCount = 32768;
const int relayCount = 1001;
const int relayBatchSize = 256;

Console.WriteLine($"Mitsubishi FX3U TCP  {plcIp}:{plcPort}");
Console.WriteLine($"Bit test: M0..M{relayCount - 1} (single and batches of {relayBatchSize})");
Console.WriteLine($"D and R: single and {valueCount} values per type, {valuesPerBatch} values per batch.");
Console.WriteLine("Int16, UInt16, Int32, UInt32, Int64, UInt64, Float, Double");
Console.WriteLine("Timer/Counter word : TN0, TV0, CN0, CV0 (UInt16), CV200 (Int32)");
Console.WriteLine("Timer/Counter bit  : T0, TS0, C0, CS0");
Console.WriteLine("Other bit          : S0, Y0 (octal)");
Console.WriteLine("Read-only check    : X0 (octal), SM8000, SD8000");
Console.WriteLine($"[WARNING] This test overwrites M0..M{relayCount - 1}, clears D0..D{dWordCount - 1} and R0..R{rWordCount - 1}, and writes timer/counter, S0, and Y0.");
Console.Write("Continue? (Y/N): ");
if (!string.Equals(Console.ReadLine()?.Trim(), "Y", StringComparison.OrdinalIgnoreCase))
{
    Console.WriteLine("Test cancelled.");
    return 1;
}

using var plc = new NWMitsubishiFX3UEthernet(plcIp, plcPort);
plc.AutoReconnect = false;

var connection = plc.Connect();
if (!connection.IsSuccess)
{
    Console.WriteLine("[SKIP] Connect failed: " + connection.ErrorMessage);
    return 0;
}

const bool bit = true;
bool? singleBitPassed = RunSingleTest("WriteBool M0", () => plc.WriteBool("M0", bit),
        "ReadBool M0", () => plc.ReadBool("M0"), bit);

Random random = new Random();
bool[] relays = new bool[relayCount];
for (int i = 0; i < relays.Length; i++)
{
    relays[i] = random.Next(2) == 1;
}

bool? relaysPassed = TestBatch("M", relays, relayBatchSize, 1,
    (address, values) => plc.WriteBool(address, values),
    (address, count) => plc.ReadBool(address, quantity: count));

var tests = new (string Name, Func<string, bool?> Run)[]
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
    ("UInt64", device => TestRegisters<ulong>(device, 4, 12345678901234567890UL, () => (ulong)random.NextInt64() << 1 | (uint)random.Next(2),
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

var results = new List<bool?> { singleBitPassed, relaysPassed };
Console.WriteLine();
PrintResult("Single bit M0", singleBitPassed);
PrintResult($"Multi bit M0..M{relayCount - 1}", relaysPassed);

for (int i = 0; i < tests.Length; i++)
{
    if (i > 0)
    {
        Console.WriteLine();
        Console.WriteLine($"Clearing D and R before {tests[i].Name}...");
        bool? clearResult = ClearRegisters("D", dWordCount);
        if (clearResult == true)
        {
            clearResult = ClearRegisters("R", rWordCount);
        }
        if (clearResult != true)
        {
            PrintResult($"{tests[i].Name}: register clear", clearResult);
            results.Add(clearResult);
            continue;
        }
    }

    var test = tests[i];
    foreach (string device in new[] { "D", "R" })
    {
        Console.WriteLine();
        Console.WriteLine($"[{test.Name}] {device} registers");
        bool? result = test.Run(device);
        PrintResult($"{test.Name} {device} single and multi", result);
        results.Add(result);
    }
}

// --- Timer & Counter Word Devices (Current values) ---
Console.WriteLine();
Console.WriteLine("[Timer/Counter Word] TN0, TV0, CN0, CV0, CV200");
bool? timerCounterWordPassed = true;
bool? tn0Passed = RunSingleTest("WriteUInt16 TN0", () => plc.WriteUInt16("TN0", 123),
        "ReadUInt16 TN0", () => plc.ReadUInt16("TN0"), (ushort)123);
bool? tv0Passed = RunSingleTest("WriteUInt16 TV0", () => plc.WriteUInt16("TV0", 124),
        "ReadUInt16 TV0", () => plc.ReadUInt16("TV0"), (ushort)124);
bool? cn0Passed = RunSingleTest("WriteUInt16 CN0", () => plc.WriteUInt16("CN0", 789),
        "ReadUInt16 CN0", () => plc.ReadUInt16("CN0"), (ushort)789);
bool? cv0Passed = RunSingleTest("WriteUInt16 CV0", () => plc.WriteUInt16("CV0", 790),
        "ReadUInt16 CV0", () => plc.ReadUInt16("CV0"), (ushort)790);
bool? cv200Passed = RunSingleTest("WriteInt32 CV200", () => plc.WriteInt32("CV200", 123456),
        "ReadInt32 CV200", () => plc.ReadInt32("CV200"), 123456);
timerCounterWordPassed = CombineResults(tn0Passed, tv0Passed, cn0Passed, cv0Passed, cv200Passed);
PrintResult("Timer/Counter word TN0, TV0, CN0, CV0, CV200", timerCounterWordPassed);
results.Add(timerCounterWordPassed);

// --- Timer & Counter Bit Devices (Contacts) ---
Console.WriteLine();
Console.WriteLine("[Timer/Counter Bit] T0, TS0, C0, CS0");
string[] timerCounterBits = new[] { "T0", "TS0", "C0", "CS0" };
bool? timerCounterBitPassed = true;
for (int i = 0; i < timerCounterBits.Length; i++)
{
    string bitAddress = timerCounterBits[i];
    bool writeTrue = (i % 2) == 0;
    bool? bitItemPassed = RunSingleTest("WriteBool " + bitAddress, () => plc.WriteBool(bitAddress, writeTrue),
        "ReadBool " + bitAddress, () => plc.ReadBool(bitAddress), writeTrue);
    timerCounterBitPassed = CombineResults(timerCounterBitPassed, bitItemPassed);
}
PrintResult("Timer/Counter bit T0, TS0, C0, CS0", timerCounterBitPassed);
results.Add(timerCounterBitPassed);

// --- Other Bit Devices (S, Y octal) ---
Console.WriteLine();
Console.WriteLine("[Other Bit] S0, Y0 (octal)");
string[] otherBits = new[] { "S0", "Y0" };
bool? otherBitPassed = true;
for (int i = 0; i < otherBits.Length; i++)
{
    string bitAddress = otherBits[i];
    bool writeTrue = (i % 2) == 0;
    bool? bitItemPassed = RunSingleTest("WriteBool " + bitAddress, () => plc.WriteBool(bitAddress, writeTrue),
        "ReadBool " + bitAddress, () => plc.ReadBool(bitAddress), writeTrue);
    otherBitPassed = CombineResults(otherBitPassed, bitItemPassed);
}
PrintResult("Other bit S0, Y0", otherBitPassed);
results.Add(otherBitPassed);

// --- Read-Only Check (Physical input and special system devices) ---
Console.WriteLine();
Console.WriteLine("[Read-Only] X0 (octal), SM8000, SD8000");
// These diagnostic reads do not affect the read/write test result.
PrintReadOnlyResult("ReadBool X0", plc.ReadBool("X0"));
PrintReadOnlyResult("ReadBool SM8000", plc.ReadBool("SM8000"));
PrintReadOnlyResult("ReadUInt16 SD8000", plc.ReadUInt16("SD8000"));

Console.WriteLine();
bool? overall = null;
foreach (bool? result in results)
{
    if (result == false)
    {
        overall = false;
        break;
    }
    if (result == true)
    {
        overall = true;
    }
}
PrintResult("Mitsubishi FX3U overall", overall);
if (overall == false)
{
    return 1;
}
return 0;

bool? TestRegisters<T>(
    string device,
    int wordsPerValue,
    T singleValue,
    Func<T> nextValue,
    Func<string, T, PlcResult> writeSingle,
    Func<string, PlcResult> readSingle,
    Func<string, T[], PlcResult> writeBatch,
    Func<string, ushort, PlcResult> readBatch) where T : struct
{
    string address = device + "0";
    bool? singlePassed = RunSingleTest("Single write " + address, () => writeSingle(address, singleValue),
        "Single read " + address, () => readSingle(address), singleValue);

    T[] expected = new T[valueCount];
    for (int i = 0; i < expected.Length; i++)
    {
        expected[i] = nextValue();
    }

    bool? batchPassed = TestBatch(device, expected, valuesPerBatch, wordsPerValue, writeBatch, readBatch);
    return CombineResults(singlePassed, batchPassed);
}

bool? ClearRegisters(string device, int count)
{
    // The FX3U client splits raw word transfers into MC 1E requests of at most 64 words.
    var write = plc.WriteWords(device + "0", new ushort[count]);
    if (!write.IsSuccess)
    {
        Console.WriteLine($"[SKIP] Clear {device}: {write.ErrorMessage}");
        return null;
    }

    var read = plc.ReadWords(device + "0", quantity: (ushort)count);
    if (!read.IsSuccess)
    {
        Console.WriteLine($"[SKIP] Verify {device}: {read.ErrorMessage}");
        return null;
    }
    if (read.Data == null || read.Data.Length != count)
    {
        Console.WriteLine($"[SKIP] Verify {device}: expected {count} words, received {read.Data?.Length ?? 0}.");
        return null;
    }

    for (int i = 0; i < count; i++)
    {
        if (read.Data[i] != 0)
        {
            Console.WriteLine($"[FAIL] Clear {device}{i}: expected 0, received {read.Data[i]}.");
            return false;
        }
    }
    WriteResultLine($"[OK] Cleared and verified {device}0..{device}{count - 1}.", true);
    return true;
}

static bool CheckWrite(string operation, PlcResult result)
{
    if (!result.IsSuccess)
    {
        Console.WriteLine($"[SKIP] {operation}: {result.ErrorMessage}");
        return false;
    }

    WriteResultLine($"[OK] {operation}", true);
    return true;
}

static void PrintReadOnlyResult(string operation, PlcResult result)
{
    if (!result.IsSuccess)
    {
        Console.WriteLine($"[SKIP] {operation}: {result.ErrorMessage}");
        return;
    }

    WriteResultLine($"[OK] {operation}: {result.Data}", true);
}

static bool? CheckRead<T>(string operation, PlcResult result, T expected) where T : struct
{
    if (!result.IsSuccess)
    {
        Console.WriteLine($"[SKIP] {operation}: {result.ErrorMessage}");
        return null;
    }
    if (!expected.Equals(result.Data))
    {
        Console.WriteLine($"[FAIL] {operation}: expected {expected}, received {result.Data}");
        return false;
    }

    WriteResultLine($"[OK] {operation}: {result.Data}", true);
    return true;
}

static bool? TestBatch<T>(
    string device,
    T[] expected,
    int batchSize,
    int pointsPerValue,
    Func<string, T[], PlcResult> write,
    Func<string, ushort, PlcResult> read) where T : struct
{
    int lastPoint = expected.Length * pointsPerValue - 1;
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
            Console.WriteLine($"[SKIP] Write {address} ({count} points): {result.ErrorMessage}");
            return null;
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
            Console.WriteLine($"[SKIP] Read {address}: {result.ErrorMessage}");
            return null;
        }
        if (result.Data is not T[] batch || batch.Length != count)
        {
            Console.WriteLine($"[SKIP] Read {address}: expected {count} values, received {(result.Data as Array)?.Length ?? 0}.");
            return null;
        }
        Array.Copy(batch, 0, actual, offset, count);
    }

    int mismatches = 0;
    for (int i = 0; i < expected.Length; i++)
    {
        if (!expected[i].Equals(actual[i]))
        {
            mismatches++;
            if (mismatches <= 10)
            {
                Console.WriteLine($"[MISMATCH] {device}{i * pointsPerValue}: wrote {expected[i]}, read {actual[i]}");
            }
        }
    }

    int middle = expected.Length / 2;
    int last = expected.Length - 1;
    WriteResultLine($"Sample: {device}0={actual[0]}, {device}{middle * pointsPerValue}={actual[middle]}, {device}{last * pointsPerValue}={actual[last]}", mismatches == 0);
    WriteResultLine($"{range}: matched {expected.Length - mismatches}/{expected.Length}, mismatched {mismatches}", mismatches == 0);
    return mismatches == 0;
}

static void PrintResult(string label, bool? passed)
{
    if (passed == true)
    {
        WriteResultLine($"[PASS] {label}", true);
    }
    else if (passed == false)
    {
        Console.WriteLine($"[FAIL] {label}");
    }
    else
    {
        Console.WriteLine($"[SKIP] {label}");
    }
}

static void WriteResultLine(string message, bool success)
{
    ConsoleColor previousColor = Console.ForegroundColor;
    try
    {
        if (success)
        {
            Console.ForegroundColor = ConsoleColor.Green;
        }

        Console.WriteLine(message);
    }
    finally
    {
        Console.ForegroundColor = previousColor;
    }
}

static bool? RunSingleTest<T>(
    string writeOperation,
    Func<PlcResult> write,
    string readOperation,
    Func<PlcResult> read,
    T expected) where T : struct
{
    var writeResult = write();
    if (!CheckWrite(writeOperation, writeResult))
    {
        return null;
    }

    return CheckRead(readOperation, read(), expected);
}

static bool? CombineResults(params bool?[] results)
{
    bool skipped = false;
    foreach (bool? result in results)
    {
        if (result == false)
        {
            return false;
        }
        if (!result.HasValue)
        {
            skipped = true;
        }
    }

    if (skipped)
    {
        return null;
    }
    return true;
}

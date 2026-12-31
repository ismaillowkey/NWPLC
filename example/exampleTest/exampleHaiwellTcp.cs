#:project ..\..\src\NWPLC.csproj

using System;
using NWPLC;

const string plcIp = "192.168.2.30";
const int plcPort = 502;

const int valueCount = 1001;
const int valuesPerBatch = 64;
const int vWordCount = valueCount * 4; // Four V words per 64-bit value (V0..V4003).
const int bitCount = 101;
const int relayCount = 1001;
const int relayBatchSize = 256;

Console.WriteLine("============================================================");
Console.WriteLine(" Haiwell TCP Full Test (NWHaiwellTcp)");
Console.WriteLine($" Target     : {plcIp}:{plcPort}");
Console.WriteLine($" Bit M      : M0..M{relayCount - 1} (single and batches of {relayBatchSize})");
Console.WriteLine($" Output Y   : Y0..Y{bitCount - 1} ({bitCount} bool, single and batch)");
Console.WriteLine($" Register V : V0..V{vWordCount - 1} (single and {valueCount} values per type, {valuesPerBatch} per batch)");
Console.WriteLine(" Types      : Int16, UInt16, Int32, UInt32, Int64, UInt64, Float, Double");
Console.WriteLine(" Extra Word : TCV0, CCV0 (UInt16)");
Console.WriteLine(" Extra Bit  : V0.5, S0, T0, C0");
Console.WriteLine(" Read-Only  : X0, SM0, SV0, AI0");
Console.WriteLine("============================================================");
Console.WriteLine();
Console.WriteLine($"[WARNING] This test overwrites M0..M{relayCount - 1}, Y0..Y{bitCount - 1}, clears V0..V{vWordCount - 1} between types, and writes V0.5, S0, T0, TCV0, C0, and CCV0.");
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

using NWHaiwellTcp plc = new NWHaiwellTcp(plcIp, plcPort);
plc.AutoReconnect = true;
plc.ConnectTimeout = 5000;
plc.ReceiveTimeout = 5000;

Console.WriteLine($"Connecting to {plc.IpAddress}:{plc.Port}...");
var connectResult = plc.Connect();
if (!connectResult.IsSuccess)
{
    WriteColoredLine($"[ERROR] Connect failed: {connectResult.ErrorMessage} (Code: {connectResult.ErrorCode})", ConsoleColor.Red);
    return 1;
}

WriteColoredLine("[OK] Connected.", ConsoleColor.Green);

Random random = new Random();

// --- Part 1: Relay M Bit Test (single + batch) ---
Console.WriteLine();
Console.WriteLine($"[Relay M Test] Single M0 and batch M0..M{relayCount - 1}");
bool singleMPassed = WriteThenRead(
    "M0",
    true,
    () => plc.WriteBool("M0", true),
    () => plc.ReadBool("M0"));

bool[] expectedRelays = new bool[relayCount];
for (int i = 0; i < relayCount; i++)
{
    expectedRelays[i] = random.Next(2) == 1;
}

bool batchMPassed = TestBatch("M", expectedRelays, relayBatchSize, 1,
    (address, values) => plc.WriteBool(address, values),
    (address, count) => plc.ReadBool(address, quantity: count));

bool relayPassed = singleMPassed && batchMPassed;
PrintResult($"Relay M (single M0, M0..M{relayCount - 1})", relayPassed);

// --- Part 2: Output Bit Y Test (single + batch) ---
Console.WriteLine();
Console.WriteLine($"[Output Bit Y Test] Single Y0 and batch Y0..Y{bitCount - 1}");
bool singleYPassed = WriteThenRead(
    "Y0",
    true,
    () => plc.WriteBool("Y0", true),
    () => plc.ReadBool("Y0"));

bool[] expectedBits = new bool[bitCount];
for (int i = 0; i < bitCount; i++)
{
    expectedBits[i] = random.Next(2) == 1;
}

bool batchYPassed = false;
var yWriteRes = plc.WriteBool("Y0", expectedBits);
if (!yWriteRes.IsSuccess)
{
    WriteColoredLine($"[ERROR] WriteBool Y0..Y{bitCount - 1}: {yWriteRes.ErrorMessage}", ConsoleColor.Red);
    WriteColoredLine($"[SKIP] ReadBool Y0..Y{bitCount - 1} skipped because write failed.", ConsoleColor.Yellow);
}
else
{
    var yReadRes = plc.ReadBool("Y0", quantity: (ushort)bitCount);
    if (!yReadRes.IsSuccess)
    {
        WriteColoredLine($"[ERROR] ReadBool Y0..Y{bitCount - 1}: {yReadRes.ErrorMessage}", ConsoleColor.Red);
    }
    else if (yReadRes.Data == null || yReadRes.Data.Length != bitCount)
    {
        WriteColoredLine($"[ERROR] ReadBool Y0..Y{bitCount - 1}: expected {bitCount} bits, received {yReadRes.Data?.Length ?? 0}.", ConsoleColor.Red);
    }
    else
    {
        int yMismatches = 0;
        for (int i = 0; i < bitCount; i++)
        {
            if (yReadRes.Data[i] != expectedBits[i])
            {
                yMismatches = yMismatches + 1;
                if (yMismatches <= 10)
                {
                    WriteColoredLine($"[MISMATCH] Y{i}: wrote {expectedBits[i]}, read {yReadRes.Data[i]}", ConsoleColor.Red);
                }
            }
        }
        int midIdx = bitCount / 2;
        Console.WriteLine($"Sample: Y0={yReadRes.Data[0]}, Y{midIdx}={yReadRes.Data[midIdx]}, Y{bitCount - 1}={yReadRes.Data[bitCount - 1]}");
        Console.WriteLine($"Y0..Y{bitCount - 1}: matched {bitCount - yMismatches}/{bitCount}, mismatched {yMismatches}");
        batchYPassed = yMismatches == 0;
    }
}

bool outputYPassed = singleYPassed && batchYPassed;
PrintResult($"Output Y (single Y0, Y0..Y{bitCount - 1})", outputYPassed);

// --- Part 3: Register V Tests (Int16..Double, single + multi) ---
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
        Console.WriteLine($"Clearing V0..V{vWordCount - 1} before {test.Name}...");
        if (!ClearRegisters("V", vWordCount, valuesPerBatch))
        {
            WriteColoredLine("[FAIL] Register clear failed. Test stopped.", ConsoleColor.Red);
            return 1;
        }
    }

    Console.WriteLine();
    Console.WriteLine($"[{test.Name}] V registers");
    bool result = test.Run("V");
    PrintResult($"{test.Name} V single and multi", result);
    registersPassed = registersPassed && result;
}

// --- Part 4: Extra Haiwell Devices ---
Console.WriteLine();
Console.WriteLine("[Extra Word] TCV0, CCV0 (UInt16)");
bool tcv0Passed = WriteThenRead("TCV0", (ushort)123, () => plc.WriteUInt16("TCV0", 123), () => plc.ReadUInt16("TCV0"));
bool ccv0Passed = WriteThenRead("CCV0", (ushort)456, () => plc.WriteUInt16("CCV0", 456), () => plc.ReadUInt16("CCV0"));
bool extraWordPassed = tcv0Passed && ccv0Passed;
PrintResult("Extra word TCV0, CCV0", extraWordPassed);

Console.WriteLine();
Console.WriteLine("[Extra Bit] V0.5, S0, T0, C0");
bool vBitPassed = WriteThenRead("V0.5", true, () => plc.WriteBool("V0.5", true), () => plc.ReadBool("V0.5"));
bool s0Passed = WriteThenRead("S0", true, () => plc.WriteBool("S0", true), () => plc.ReadBool("S0"));
bool t0Passed = WriteThenRead("T0", true, () => plc.WriteBool("T0", true), () => plc.ReadBool("T0"));
bool c0Passed = WriteThenRead("C0", true, () => plc.WriteBool("C0", true), () => plc.ReadBool("C0"));
bool extraBitPassed = vBitPassed && s0Passed && t0Passed && c0Passed;
PrintResult("Extra bit V0.5, S0, T0, C0", extraBitPassed);

Console.WriteLine();
Console.WriteLine("[Read-Only] X0, SM0, SV0, AI0");
bool readOnlyPassed = true;
readOnlyPassed = CheckReadOk("ReadBool X0", plc.ReadBool("X0")) && readOnlyPassed;
readOnlyPassed = CheckReadOk("ReadBool SM0", plc.ReadBool("SM0")) && readOnlyPassed;
readOnlyPassed = CheckReadOk("ReadUInt16 SV0", plc.ReadUInt16("SV0")) && readOnlyPassed;
readOnlyPassed = CheckReadOk("ReadUInt16 AI0", plc.ReadUInt16("AI0")) && readOnlyPassed;
PrintResult("Read-only X0, SM0, SV0, AI0", readOnlyPassed);

plc.Disconnect();

// --- Final Summary ---
bool overallPassed = relayPassed && outputYPassed && registersPassed && extraWordPassed && extraBitPassed && readOnlyPassed;
Console.WriteLine();
Console.WriteLine("============================================================");
Console.WriteLine(" FINAL TEST SUMMARY (NWHaiwellTcp)");
Console.WriteLine("============================================================");
PrintResult($"Relay M (M0, M0..M{relayCount - 1})", relayPassed);
PrintResult($"Output Y (Y0, Y0..Y{bitCount - 1})", outputYPassed);
PrintResult($"Register V (V0..V{vWordCount - 1}, Int16..Double)", registersPassed);
PrintResult("Extra word (TCV0, CCV0)", extraWordPassed);
PrintResult("Extra bit (V0.5, S0, T0, C0)", extraBitPassed);
PrintResult("Read-only (X0, SM0, SV0, AI0)", readOnlyPassed);
Console.WriteLine("============================================================");
PrintResult("Haiwell TCP overall", overallPassed);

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
    // NWHaiwellBase does not auto-chunk large word transfers, so clear and verify per chunk.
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

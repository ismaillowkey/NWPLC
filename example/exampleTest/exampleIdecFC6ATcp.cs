#:project ..\..\src\NWPLC.csproj

using System;
using NWPLC;

const string plcIp = "192.168.2.36";
const int plcPort = 2101;

const int valueCount = 1001;
const int registerCount = valueCount * 4; // Four D words per 64-bit value.
const int wordBatchSize = 64;

const int bitCount = 101;

const int relayStart = 0;
const int relayEnd = 1000;
const int relayCount = (relayEnd - relayStart) + 1;

string[] bitAddresses = new string[bitCount];
string[] relayAddresses = new string[relayCount];
bool[] expectedBits = new bool[bitCount];
bool[] actualBits = new bool[bitCount];
bool[] expectedRelays = new bool[relayCount];
bool[] actualRelays = new bool[relayCount];

Random rng = new Random();
int trueBitCount = 0;
int falseBitCount = 0;
for (int i = 0; i < bitCount; i++)
{
    // IDEC Output Q uses decimal group + bit 0..7 numbering (Q0..Q7, Q10..Q17, ..., Q80..Q87, ..., Q124)
    int groupBitNumber = ((i / 8) * 10) + (i % 8);
    bitAddresses[i] = "Q" + groupBitNumber;
    bool bitVal = rng.Next(0, 2) == 1;
    expectedBits[i] = bitVal;
    if (bitVal)
    {
        trueBitCount = trueBitCount + 1;
    }
    else
    {
        falseBitCount = falseBitCount + 1;
    }
}

int trueRelayCount = 0;
int falseRelayCount = 0;
for (int i = 0; i < relayCount; i++)
{
    // IDEC Internal Relay M uses decimal group + bit 0..7 numbering (M0..M7, M10..M17, ..., M1250)
    int groupBitNumber = (((relayStart + i) / 8) * 10) + ((relayStart + i) % 8);
    relayAddresses[i] = "M" + groupBitNumber;
    bool relayVal = rng.Next(0, 2) == 1;
    expectedRelays[i] = relayVal;
    if (relayVal)
    {
        trueRelayCount = trueRelayCount + 1;
    }
    else
    {
        falseRelayCount = falseRelayCount + 1;
    }
}

Console.WriteLine("============================================================");
Console.WriteLine(" IDEC FC6A Register, Output Bit, Relay M & Timer/Counter Test (NWIdecFC6ATcp)");
Console.WriteLine(" Target     : " + plcIp + ":" + plcPort);
Console.WriteLine($" Registers  : D0..D{registerCount - 1} (single and {valueCount} values per type, up to {wordBatchSize} words per frame)");
Console.WriteLine(" Types      : Int16, UInt16, Int32, UInt32, Int64, UInt64, Float, Double");
Console.WriteLine(" Output Bit : " + bitAddresses[0] + ".." + bitAddresses[bitCount - 1] + " (" + bitCount + " bool, True=" + trueBitCount + ", False=" + falseBitCount + ")");
Console.WriteLine(" Relay M    : " + relayAddresses[0] + ".." + relayAddresses[relayCount - 1] + " (" + relayCount + " random bool, True=" + trueRelayCount + ", False=" + falseRelayCount + ")");
Console.WriteLine(" Multi-Bit  : ReadBool(\"Q77\", quantity: 2), ReadBool(\"M7\", quantity: 3)");
Console.WriteLine(" Timer/Ctr  : TP5, TC5, CP3, CC3 (write + read-back)");
Console.WriteLine("============================================================");
Console.WriteLine();
Console.WriteLine($"[WARNING] This test overwrites D0..D{registerCount - 1}, outputs {bitAddresses[0]}..{bitAddresses[bitCount - 1]}, relays {relayAddresses[0]}..{relayAddresses[relayCount - 1]}, and timer/counter words TP5, TC5, CP3, CC3.");
Console.WriteLine($"D0..D{registerCount - 1} will be cleared and verified between register types.");
Console.WriteLine("Please make sure the PLC program is empty (or not driving D0..D" + (registerCount - 1) + ", " + bitAddresses[0] + ".." + bitAddresses[bitCount - 1] + ", " + relayAddresses[0] + ".." + relayAddresses[relayCount - 1] + ", TP5, TC5, CP3, and CC3) before testing.");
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

using NWIdecFC6ATcp plc = new NWIdecFC6ATcp(plcIp, plcPort);
plc.AutoReconnect = false;
plc.ConnectTimeout = 3000;
plc.ReceiveTimeout = 3000;

Console.WriteLine("Connecting to " + plc.IpAddress + ":" + plc.Port + "...");
var connectResult = plc.Connect();
if (!connectResult.IsSuccess)
{
    WriteColoredLine("[ERROR] Connect failed: " + connectResult.ErrorMessage + " (Code: " + connectResult.ErrorCode + ")", ConsoleColor.Red);
    return 1;
}

WriteColoredLine("[OK] Connected.", ConsoleColor.Green);

// --- Part 1: Data registers ---
var tests = new (string Name, Func<bool> Run)[]
{
    ("Int16", () => TestRegisters<short>(1, -1234, () => (short)rng.Next(short.MinValue, short.MaxValue + 1),
        (address, value) => plc.WriteInt16(address, value),
        address => plc.ReadInt16(address),
        (address, values) => plc.WriteInt16(address, values),
        (address, count) => plc.ReadInt16(address, quantity: count))),
    ("UInt16", () => TestRegisters<ushort>(1, 60000, () => (ushort)rng.Next(ushort.MaxValue + 1),
        (address, value) => plc.WriteUInt16(address, value),
        address => plc.ReadUInt16(address),
        (address, values) => plc.WriteUInt16(address, values),
        (address, count) => plc.ReadUInt16(address, quantity: count))),
    ("Int32", () => TestRegisters<int>(2, -123456789, () => (int)rng.NextInt64(int.MinValue, (long)int.MaxValue + 1),
        (address, value) => plc.WriteInt32(address, value),
        address => plc.ReadInt32(address),
        (address, values) => plc.WriteInt32(address, values),
        (address, count) => plc.ReadInt32(address, quantity: count))),
    ("UInt32", () => TestRegisters<uint>(2, 3456789012U, () => (uint)rng.NextInt64(0, (long)uint.MaxValue + 1),
        (address, value) => plc.WriteUInt32(address, value),
        address => plc.ReadUInt32(address),
        (address, values) => plc.WriteUInt32(address, values),
        (address, count) => plc.ReadUInt32(address, quantity: count))),
    ("Int64", () => TestRegisters<long>(4, -1234567890123456789L, () => rng.NextInt64(long.MinValue, long.MaxValue),
        (address, value) => plc.WriteInt64(address, value),
        address => plc.ReadInt64(address),
        (address, values) => plc.WriteInt64(address, values),
        (address, count) => plc.ReadInt64(address, quantity: count))),
    ("UInt64", () => TestRegisters<ulong>(4, 12345678901234567890UL, () => (ulong)rng.NextInt64() << 1 | (uint)rng.Next(2),
        (address, value) => plc.WriteUInt64(address, value),
        address => plc.ReadUInt64(address),
        (address, values) => plc.WriteUInt64(address, values),
        (address, count) => plc.ReadUInt64(address, quantity: count))),
    ("Float", () => TestRegisters<float>(2, -123.75f, () => (rng.NextSingle() - 0.5f) * 100000f,
        (address, value) => plc.WriteFloat(address, value),
        address => plc.ReadFloat(address),
        (address, values) => plc.WriteFloat(address, values),
        (address, count) => plc.ReadFloat(address, quantity: count))),
    ("Double", () => TestRegisters<double>(4, -123456.875, () => (rng.NextDouble() - 0.5) * 1000000000.0,
        (address, value) => plc.WriteDouble(address, value),
        address => plc.ReadDouble(address),
        (address, values) => plc.WriteDouble(address, values),
        (address, count) => plc.ReadDouble(address, quantity: count)))
};

bool registersPassed = true;
for (int i = 0; i < tests.Length; i++)
{
    var test = tests[i];
    Console.WriteLine();
    if (i > 0)
    {
        Console.WriteLine($"Clearing D0..D{registerCount - 1} before {test.Name}...");
        bool cleared = TestBatch(new ushort[registerCount], 1,
            (address, values) => plc.WriteWords(address, values),
            (address, count) => plc.ReadWords(address, quantity: count));
        if (!cleared)
        {
            WriteColoredLine($"[FAIL] Register clear failed. Stopped before {test.Name}.", ConsoleColor.Red);
            return 1;
        }
        Console.WriteLine($"[OK] Cleared and verified D0..D{registerCount - 1}.");
    }

    Console.WriteLine($"[{test.Name}] Data registers");
    bool passed = test.Run();
    PrintResult($"{test.Name} single and multi", passed);
    registersPassed = registersPassed && passed;
}

// --- Part 2: Output Bit Test (Q0..Q144 octal) ---
bool bitCompleted = true;
string bitError = string.Empty;
int bitMatchCount = 0;
int bitMismatchCount = 0;

Console.WriteLine();
Console.WriteLine("[Output Bit Test] Writing random bits to " + bitAddresses[0] + ".." + bitAddresses[bitCount - 1] + "...");
for (int i = 0; i < bitCount; i++)
{
    // Q{octal} = IDEC Output relay in octal notation
    var bitWriteRes = plc.WriteBool(bitAddresses[i], expectedBits[i]);
    if (!bitWriteRes.IsSuccess)
    {
        bitCompleted = false;
        bitError = "Write failed at " + bitAddresses[i] + ": " + bitWriteRes.ErrorMessage + " (Code: " + bitWriteRes.ErrorCode + ")";
        WriteColoredLine("[ERROR] " + bitError, ConsoleColor.Red);
        break;
    }
}

if (bitCompleted)
{
    Console.WriteLine("[Output Bit Test] Reading back " + bitAddresses[0] + ".." + bitAddresses[bitCount - 1] + "...");
    for (int i = 0; i < bitCount; i++)
    {
        var bitReadRes = plc.ReadBool(bitAddresses[i]);
        if (!bitReadRes.IsSuccess)
        {
            bitCompleted = false;
            bitError = "Read failed at " + bitAddresses[i] + ": " + bitReadRes.ErrorMessage + " (Code: " + bitReadRes.ErrorCode + ")";
            WriteColoredLine("[ERROR] " + bitError, ConsoleColor.Red);
            break;
        }
        actualBits[i] = bitReadRes.Data;
    }
}

if (bitCompleted)
{
    const int maxBitMismatch = 10;
    for (int i = 0; i < bitCount; i++)
    {
        if (expectedBits[i] == actualBits[i])
        {
            bitMatchCount = bitMatchCount + 1;
        }
        else
        {
            bitMismatchCount = bitMismatchCount + 1;
            if (bitMismatchCount <= maxBitMismatch)
            {
                WriteColoredLine("  [BIT MISMATCH] " + bitAddresses[i] + ": wrote " + expectedBits[i] + ", read " + actualBits[i], ConsoleColor.Red);
            }
        }
    }

    Console.WriteLine("  Sample " + bitAddresses[0] + "=" + expectedBits[0] + "/" + actualBits[0] +
        ", " + bitAddresses[50] + "=" + expectedBits[50] + "/" + actualBits[50] +
        ", " + bitAddresses[100] + "=" + expectedBits[100] + "/" + actualBits[100]);
}

// --- Part 3: Relay M Test (M0..M1000) ---
bool relayCompleted = true;
string relayError = string.Empty;
int relayMatchCount = 0;
int relayMismatchCount = 0;

Console.WriteLine();
Console.WriteLine("[Relay M Test] Writing random bits to " + relayAddresses[0] + ".." + relayAddresses[relayCount - 1] + "...");
for (int i = 0; i < relayCount; i++)
{
    string addr = relayAddresses[i];
    var relayWriteRes = plc.WriteBool(addr, expectedRelays[i]);
    if (!relayWriteRes.IsSuccess)
    {
        relayCompleted = false;
        relayError = "Write failed at " + addr + ": " + relayWriteRes.ErrorMessage + " (Code: " + relayWriteRes.ErrorCode + ")";
        WriteColoredLine("[ERROR] " + relayError, ConsoleColor.Red);
        break;
    }
}

if (relayCompleted)
{
    Console.WriteLine("[Relay M Test] Reading back " + relayAddresses[0] + ".." + relayAddresses[relayCount - 1] + "...");
    for (int i = 0; i < relayCount; i++)
    {
        string addr = relayAddresses[i];
        var relayReadRes = plc.ReadBool(addr);
        if (!relayReadRes.IsSuccess)
        {
            relayCompleted = false;
            relayError = "Read failed at " + addr + ": " + relayReadRes.ErrorMessage + " (Code: " + relayReadRes.ErrorCode + ")";
            WriteColoredLine("[ERROR] " + relayError, ConsoleColor.Red);
            break;
        }
        actualRelays[i] = relayReadRes.Data;
    }
}

if (relayCompleted)
{
    const int maxRelayMismatch = 10;
    for (int i = 0; i < relayCount; i++)
    {
        if (expectedRelays[i] == actualRelays[i])
        {
            relayMatchCount = relayMatchCount + 1;
        }
        else
        {
            relayMismatchCount = relayMismatchCount + 1;
            if (relayMismatchCount <= maxRelayMismatch)
            {
                WriteColoredLine("  [RELAY MISMATCH] " + relayAddresses[i] + ": wrote " + expectedRelays[i] + ", read " + actualRelays[i], ConsoleColor.Red);
            }
        }
    }

    Console.WriteLine("  Sample " + relayAddresses[0] + "=" + expectedRelays[0] + "/" + actualRelays[0] +
        ", " + relayAddresses[500] + "=" + expectedRelays[500] + "/" + actualRelays[500] +
        ", " + relayAddresses[1000] + "=" + expectedRelays[1000] + "/" + actualRelays[1000]);
}

// --- Part 4: Multi-Bit Read Boundary Test (Q77->Q80, M7->M10->M11) ---
bool multiBitPassed = true;
string multiBitError = string.Empty;

Console.WriteLine();
Console.WriteLine("[Multi-Bit Read Test] Verifying ReadBool across group boundaries...");
if (!bitCompleted || !relayCompleted)
{
    multiBitPassed = false;
    multiBitError = "Skipped because Output Bit or Relay M write did not complete.";
    WriteColoredLine("  [SKIP] " + multiBitError, ConsoleColor.Yellow);
}
else
{
    var multiQRes = plc.ReadBool("Q77", quantity: 2);
    if (!multiQRes.IsSuccess)
    {
        multiBitPassed = false;
        multiBitError = "ReadBool(\"Q77\", quantity: 2) failed: " + multiQRes.ErrorMessage + " (Code: " + multiQRes.ErrorCode + ")";
        WriteColoredLine("  [ERROR] " + multiBitError, ConsoleColor.Red);
    }
    else if (multiQRes.Data[0] != expectedBits[63] || multiQRes.Data[1] != expectedBits[64])
    {
        multiBitPassed = false;
        multiBitError = "Q77..Q80 mismatch: expected [" + expectedBits[63] + ", " + expectedBits[64] + "], got [" + multiQRes.Data[0] + ", " + multiQRes.Data[1] + "]";
        WriteColoredLine("  [ERROR] " + multiBitError, ConsoleColor.Red);
    }
    else
    {
        Console.WriteLine("  [OK] Q77=" + multiQRes.Data[0] + ", Q80=" + multiQRes.Data[1]);
    }

    var multiMRes = plc.ReadBool("M7", quantity: 3);
    if (!multiMRes.IsSuccess)
    {
        string err = "ReadBool(\"M7\", quantity: 3) failed: " + multiMRes.ErrorMessage + " (Code: " + multiMRes.ErrorCode + ")";
        WriteColoredLine("  [ERROR] " + err, ConsoleColor.Red);
        if (multiBitError.Length == 0)
        {
            multiBitError = err;
        }
        else
        {
            multiBitError = multiBitError + "; " + err;
        }
        multiBitPassed = false;
    }
    else if (multiMRes.Data[0] != expectedRelays[7] || multiMRes.Data[1] != expectedRelays[8] || multiMRes.Data[2] != expectedRelays[9])
    {
        string err = "M7..M11 mismatch: expected [" + expectedRelays[7] + ", " + expectedRelays[8] + ", " + expectedRelays[9] + "], got [" + multiMRes.Data[0] + ", " + multiMRes.Data[1] + ", " + multiMRes.Data[2] + "]";
        WriteColoredLine("  [ERROR] " + err, ConsoleColor.Red);
        if (multiBitError.Length == 0)
        {
            multiBitError = err;
        }
        else
        {
            multiBitError = multiBitError + "; " + err;
        }
        multiBitPassed = false;
    }
    else
    {
        Console.WriteLine("  [OK] M7=" + multiMRes.Data[0] + ", M10=" + multiMRes.Data[1] + ", M11=" + multiMRes.Data[2]);
    }
}

// --- Part 5: Timer & Counter Word Test (TP5, TC5, CP3, CC3) ---
string[] timerCounterAddresses = new string[] { "TP5", "TC5", "CP3", "CC3" };
ushort[] timerCounterValues = new ushort[] { 0x0123, 0x0045, 0x0456, 0x0078 };
bool timerCounterPassed = true;
string timerCounterError = string.Empty;

Console.WriteLine();
Console.WriteLine("[Timer/Counter Test] Writing and reading back TP5, TC5, CP3, CC3...");
for (int i = 0; i < timerCounterAddresses.Length; i++)
{
    string tcAddr = timerCounterAddresses[i];
    ushort expectedVal = timerCounterValues[i];

    var tcWriteRes = plc.WriteWords(tcAddr, new ushort[] { expectedVal });
    if (!tcWriteRes.IsSuccess)
    {
        string err = tcAddr + " write failed: " + tcWriteRes.ErrorMessage + " (Code: " + tcWriteRes.ErrorCode + ")";
        WriteColoredLine("  [ERROR] " + err, ConsoleColor.Red);
        if (timerCounterError.Length == 0)
        {
            timerCounterError = err;
        }
        else
        {
            timerCounterError = timerCounterError + "; " + err;
        }
        timerCounterPassed = false;
        continue;
    }

    var tcReadRes = plc.ReadWords(tcAddr, quantity: 1);
    if (!tcReadRes.IsSuccess)
    {
        string err = tcAddr + " read failed: " + tcReadRes.ErrorMessage + " (Code: " + tcReadRes.ErrorCode + ")";
        WriteColoredLine("  [ERROR] " + err, ConsoleColor.Red);
        if (timerCounterError.Length == 0)
        {
            timerCounterError = err;
        }
        else
        {
            timerCounterError = timerCounterError + "; " + err;
        }
        timerCounterPassed = false;
        continue;
    }

    ushort actualVal = tcReadRes.Data[0];
    if (actualVal != expectedVal)
    {
        string err = tcAddr + " mismatch: wrote 0x" + expectedVal.ToString("X4") + ", read 0x" + actualVal.ToString("X4");
        WriteColoredLine("  [ERROR] " + err, ConsoleColor.Red);
        if (timerCounterError.Length == 0)
        {
            timerCounterError = err;
        }
        else
        {
            timerCounterError = timerCounterError + "; " + err;
        }
        timerCounterPassed = false;
    }
    else
    {
        Console.WriteLine("  [OK] " + tcAddr + " = 0x" + actualVal.ToString("X4") + " (" + actualVal + ")");
    }
}

plc.Disconnect();

// --- Final Summary ---
Console.WriteLine();
Console.WriteLine("============================================================");
Console.WriteLine(" FINAL TEST SUMMARY (NWIdecFC6ATcp)");
Console.WriteLine("============================================================");

PrintResult($"Register tests D0..D{registerCount - 1}", registersPassed);

bool bitPassed = bitCompleted && bitMismatchCount == 0;
if (!bitCompleted)
{
    WriteColoredLine(" [BIT TEST   " + bitAddresses[0] + ".." + bitAddresses[bitCount - 1] + "]   : FAIL (" + bitError + ")", ConsoleColor.Red);
}
else if (bitPassed)
{
    WriteColoredLine(" [BIT TEST   " + bitAddresses[0] + ".." + bitAddresses[bitCount - 1] + "]   : PASS (Matched = " + bitMatchCount + "/" + bitCount + ", Mismatched = 0)", ConsoleColor.Green);
}
else
{
    WriteColoredLine(" [BIT TEST   " + bitAddresses[0] + ".." + bitAddresses[bitCount - 1] + "]   : FAIL (Matched = " + bitMatchCount + "/" + bitCount + ", Mismatched = " + bitMismatchCount + ")", ConsoleColor.Red);
}

bool relayPassed = relayCompleted && relayMismatchCount == 0;
if (!relayCompleted)
{
    WriteColoredLine(" [RELAY TEST " + relayAddresses[0] + ".." + relayAddresses[relayCount - 1] + "]  : FAIL (" + relayError + ")", ConsoleColor.Red);
}
else if (relayPassed)
{
    WriteColoredLine(" [RELAY TEST " + relayAddresses[0] + ".." + relayAddresses[relayCount - 1] + "]  : PASS (Matched = " + relayMatchCount + "/" + relayCount + ", Mismatched = 0)", ConsoleColor.Green);
}
else
{
    WriteColoredLine(" [RELAY TEST " + relayAddresses[0] + ".." + relayAddresses[relayCount - 1] + "]  : FAIL (Matched = " + relayMatchCount + "/" + relayCount + ", Mismatched = " + relayMismatchCount + ")", ConsoleColor.Red);
}

if (multiBitPassed)
{
    WriteColoredLine(" [MULTI-BIT  Q77..Q80 / M7..M11] : PASS", ConsoleColor.Green);
}
else
{
    WriteColoredLine(" [MULTI-BIT  Q77..Q80 / M7..M11] : FAIL (" + multiBitError + ")", ConsoleColor.Red);
}

if (timerCounterPassed)
{
    WriteColoredLine(" [TIMER/CTR  TP5,TC5,CP3,CC3]    : PASS", ConsoleColor.Green);
}
else
{
    WriteColoredLine(" [TIMER/CTR  TP5,TC5,CP3,CC3]    : FAIL (" + timerCounterError + ")", ConsoleColor.Red);
}

Console.WriteLine("============================================================");

if (registersPassed && bitPassed && relayPassed && multiBitPassed && timerCounterPassed)
{
    WriteColoredLine(" [OVERALL PASS] Register, Output Bit, Relay M, Multi-Bit, and Timer/Counter tests are 100% IDENTICAL.", ConsoleColor.Green);
    return 0;
}
else
{
    WriteColoredLine(" [OVERALL FAIL] One or more tests had errors or mismatches.", ConsoleColor.Red);
    return 1;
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

bool TestRegisters<T>(
    int wordsPerValue,
    T singleValue,
    Func<T> nextValue,
    Func<string, T, PlcResult> writeSingle,
    Func<string, PlcResult<T>> readSingle,
    Func<string, T[], PlcResult> writeBatch,
    Func<string, ushort, PlcResult<T[]>> readBatch) where T : struct
{
    const string address = "D0";
    bool singlePassed = CheckWrite("Single write " + address, writeSingle(address, singleValue))
        && CheckRead("Single read " + address, readSingle(address), singleValue);

    T[] expected = new T[valueCount];
    for (int i = 0; i < expected.Length; i++)
    {
        expected[i] = nextValue();
    }

    bool batchPassed = TestBatch(expected, wordsPerValue, writeBatch, readBatch);
    return singlePassed && batchPassed;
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
    T[] expected,
    int wordsPerValue,
    Func<string, T[], PlcResult> write,
    Func<string, ushort, PlcResult<T[]>> read) where T : struct
{
    // The ASCII length field counts bytes. Limit the number of words, including for 64-bit values.
    int batchSize = wordBatchSize / wordsPerValue;
    int lastPoint = expected.Length * wordsPerValue - 1;
    string range = $"D0..D{lastPoint}";
    Console.WriteLine();
    Console.WriteLine($"Writing {expected.Length} values to {range}...");
    for (int offset = 0; offset < expected.Length; offset += batchSize)
    {
        int count = Math.Min(batchSize, expected.Length - offset);
        T[] batch = new T[count];
        Array.Copy(expected, offset, batch, 0, count);
        string address = "D" + (offset * wordsPerValue);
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
        string address = "D" + (offset * wordsPerValue);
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
                Console.WriteLine($"[MISMATCH] D{i * wordsPerValue}: wrote {expected[i]}, read {actual[i]}");
            }
        }
    }

    int middle = expected.Length / 2;
    int last = expected.Length - 1;
    Console.WriteLine($"Sample: D0={actual[0]}, D{middle * wordsPerValue}={actual[middle]}, D{last * wordsPerValue}={actual[last]}");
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

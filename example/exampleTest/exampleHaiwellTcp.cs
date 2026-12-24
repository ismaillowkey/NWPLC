#:project ..\src\NWPLC.csproj

using System;
using NWPLC;

const string plcIp = "192.168.2.31";
const int plcPort = 502;

const int wordStart = 0;
const int wordEnd = 1000;
const int wordCount = (wordEnd - wordStart) + 1;
const int wordBatchSize = 64;

const int bitStart = 0;
const int bitEnd = 100;
const int bitCount = (bitEnd - bitStart) + 1;

const int relayStart = 0;
const int relayEnd = 1000;
const int relayCount = (relayEnd - relayStart) + 1;
const int relayBatchSize = 256;

short[] expectedWords = new short[wordCount];
short[] actualWords = new short[wordCount];
bool[] expectedBits = new bool[bitCount];
bool[] actualBits = new bool[bitCount];
bool[] expectedRelays = new bool[relayCount];
bool[] actualRelays = new bool[relayCount];

Random rng = new Random();
int negWordCount = 0;
int nonNegWordCount = 0;
int firstNegWordIdx = -1;
int firstPosWordIdx = -1;

for (int i = 0; i < wordCount; i++)
{
    short val = (short)rng.Next(short.MinValue, short.MaxValue + 1);
    expectedWords[i] = val;
    if (val < 0)
    {
        negWordCount = negWordCount + 1;
        if (firstNegWordIdx < 0)
        {
            firstNegWordIdx = i;
        }
    }
    else
    {
        nonNegWordCount = nonNegWordCount + 1;
        if (firstPosWordIdx < 0)
        {
            firstPosWordIdx = i;
        }
    }
}

int trueBitCount = 0;
int falseBitCount = 0;
for (int i = 0; i < bitCount; i++)
{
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
Console.WriteLine(" Haiwell TCP Combined Word, Output Bit & Relay M Test (NWHaiwellTcp)");
Console.WriteLine(" Target     : " + plcIp + ":" + plcPort);
Console.WriteLine(" Word Test  : V" + wordStart + "..V" + wordEnd + " (" + wordCount + " random Int16, Neg=" + negWordCount + ", NonNeg=" + nonNegWordCount + ")");
Console.WriteLine(" Output Bit : Y" + bitStart + "..Y" + bitEnd + " (" + bitCount + " random bool, True=" + trueBitCount + ", False=" + falseBitCount + ")");
Console.WriteLine(" Relay M    : M" + relayStart + "..M" + relayEnd + " (" + relayCount + " random bool, True=" + trueRelayCount + ", False=" + falseRelayCount + ")");
Console.WriteLine("============================================================");
Console.WriteLine();
Console.WriteLine("[WARNING] This test will overwrite V" + wordStart + "..V" + wordEnd + ", outputs Y" + bitStart + "..Y" + bitEnd + ", and relays M" + relayStart + "..M" + relayEnd + ".");
Console.WriteLine("Please make sure the PLC program is empty (or not driving V0..V1000, Y0..Y100, and M0..M1000) before testing.");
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

// --- Part 1: Word Test (V0..V1000) ---
bool wordCompleted = true;
string wordError = string.Empty;
int wordMatchCount = 0;
int wordMismatchCount = 0;

Console.WriteLine();
Console.WriteLine("[Word Test] Writing random Int16 values to V" + wordStart + "..V" + wordEnd + "...");
int offset = 0;
while (offset < wordCount)
{
    int remaining = wordCount - offset;
    int chunkLength;
    if (remaining > wordBatchSize)
    {
        chunkLength = wordBatchSize;
    }
    else
    {
        chunkLength = remaining;
    }

    short[] chunk = new short[chunkLength];
    Array.Copy(expectedWords, offset, chunk, 0, chunkLength);

    // V{n} = Haiwell Data Register n (signed Int16)
    string addr = "V" + (wordStart + offset);
    var writeRes = plc.WriteInt16(addr, chunk);
    if (!writeRes.IsSuccess)
    {
        wordCompleted = false;
        wordError = "Write failed at " + addr + ": " + writeRes.ErrorMessage + " (Code: " + writeRes.ErrorCode + ")";
        WriteColoredLine("[ERROR] " + wordError, ConsoleColor.Red);
        break;
    }

    offset = offset + chunkLength;
}

if (wordCompleted)
{
    Console.WriteLine("[Word Test] Reading back V" + wordStart + "..V" + wordEnd + "...");
    offset = 0;
    while (offset < wordCount)
    {
        int remaining = wordCount - offset;
        int chunkLength;
        if (remaining > wordBatchSize)
        {
            chunkLength = wordBatchSize;
        }
        else
        {
            chunkLength = remaining;
        }

        string addr = "V" + (wordStart + offset);
        var readRes = plc.ReadInt16(addr, quantity: (ushort)chunkLength);
        if (!readRes.IsSuccess || readRes.Data == null || readRes.Data.Length != chunkLength)
        {
            wordCompleted = false;
            if (readRes.ErrorMessage != null)
            {
                wordError = "Read failed at " + addr + ": " + readRes.ErrorMessage + " (Code: " + readRes.ErrorCode + ")";
            }
            else
            {
                wordError = "Read failed at " + addr + " (unexpected response length).";
            }
            WriteColoredLine("[ERROR] " + wordError, ConsoleColor.Red);
            break;
        }

        Array.Copy(readRes.Data, 0, actualWords, offset, chunkLength);
        offset = offset + chunkLength;
    }
}

if (wordCompleted)
{
    const int maxWordMismatch = 10;
    for (int i = 0; i < wordCount; i++)
    {
        if (expectedWords[i] == actualWords[i])
        {
            wordMatchCount = wordMatchCount + 1;
        }
        else
        {
            wordMismatchCount = wordMismatchCount + 1;
            if (wordMismatchCount <= maxWordMismatch)
            {
                WriteColoredLine("  [WORD MISMATCH] V" + (wordStart + i) + ": wrote " + expectedWords[i] + ", read " + actualWords[i], ConsoleColor.Red);
            }
        }
    }

    Console.WriteLine("  Sample V0=" + expectedWords[0] + "/" + actualWords[0] +
        ", V500=" + expectedWords[500] + "/" + actualWords[500] +
        ", V1000=" + expectedWords[1000] + "/" + actualWords[1000]);
    if (firstNegWordIdx >= 0)
    {
        Console.WriteLine("  Sample Neg V" + (wordStart + firstNegWordIdx) + ": wrote " + expectedWords[firstNegWordIdx] + ", read " + actualWords[firstNegWordIdx]);
    }
    if (firstPosWordIdx >= 0)
    {
        Console.WriteLine("  Sample Pos V" + (wordStart + firstPosWordIdx) + ": wrote " + expectedWords[firstPosWordIdx] + ", read " + actualWords[firstPosWordIdx]);
    }
}

// --- Part 2: Output Bit Test (Y0..Y100) ---
bool bitCompleted = true;
string bitError = string.Empty;
int bitMatchCount = 0;
int bitMismatchCount = 0;

Console.WriteLine();
Console.WriteLine("[Output Bit Test] Writing random bits to Y" + bitStart + "..Y" + bitEnd + "...");
// Y0 = Haiwell Output bit 0
var bitWriteRes = plc.WriteBool("Y0", expectedBits);
if (!bitWriteRes.IsSuccess)
{
    bitCompleted = false;
    bitError = "Write failed: " + bitWriteRes.ErrorMessage + " (Code: " + bitWriteRes.ErrorCode + ")";
    WriteColoredLine("[ERROR] " + bitError, ConsoleColor.Red);
}

if (bitCompleted)
{
    Console.WriteLine("[Output Bit Test] Reading back Y" + bitStart + "..Y" + bitEnd + "...");
    var bitReadRes = plc.ReadBool("Y0", quantity: (ushort)bitCount);
    if (!bitReadRes.IsSuccess || bitReadRes.Data == null || bitReadRes.Data.Length != bitCount)
    {
        bitCompleted = false;
        if (bitReadRes.ErrorMessage != null)
        {
            bitError = "Read failed: " + bitReadRes.ErrorMessage + " (Code: " + bitReadRes.ErrorCode + ")";
        }
        else
        {
            bitError = "Read failed (unexpected response length).";
        }
        WriteColoredLine("[ERROR] " + bitError, ConsoleColor.Red);
    }
    else
    {
        actualBits = bitReadRes.Data;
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
                WriteColoredLine("  [BIT MISMATCH] Y" + (bitStart + i) + ": wrote " + expectedBits[i] + ", read " + actualBits[i], ConsoleColor.Red);
            }
        }
    }

    Console.WriteLine("  Sample Y0=" + expectedBits[0] + "/" + actualBits[0] +
        ", Y50=" + expectedBits[50] + "/" + actualBits[50] +
        ", Y100=" + expectedBits[100] + "/" + actualBits[100]);
}

// --- Part 3: Relay M Test (M0..M1000) ---
bool relayCompleted = true;
string relayError = string.Empty;
int relayMatchCount = 0;
int relayMismatchCount = 0;

Console.WriteLine();
Console.WriteLine("[Relay M Test] Writing random bits to M" + relayStart + "..M" + relayEnd + "...");
offset = 0;
while (offset < relayCount)
{
    int remaining = relayCount - offset;
    int chunkLength;
    if (remaining > relayBatchSize)
    {
        chunkLength = relayBatchSize;
    }
    else
    {
        chunkLength = remaining;
    }

    bool[] chunk = new bool[chunkLength];
    Array.Copy(expectedRelays, offset, chunk, 0, chunkLength);

    // M{n} = Haiwell Internal Relay bit n
    string addr = "M" + (relayStart + offset);
    var writeRes = plc.WriteBool(addr, chunk);
    if (!writeRes.IsSuccess)
    {
        relayCompleted = false;
        relayError = "Write failed at " + addr + ": " + writeRes.ErrorMessage + " (Code: " + writeRes.ErrorCode + ")";
        WriteColoredLine("[ERROR] " + relayError, ConsoleColor.Red);
        break;
    }

    offset = offset + chunkLength;
}

if (relayCompleted)
{
    Console.WriteLine("[Relay M Test] Reading back M" + relayStart + "..M" + relayEnd + "...");
    offset = 0;
    while (offset < relayCount)
    {
        int remaining = relayCount - offset;
        int chunkLength;
        if (remaining > relayBatchSize)
        {
            chunkLength = relayBatchSize;
        }
        else
        {
            chunkLength = remaining;
        }

        string addr = "M" + (relayStart + offset);
        var readRes = plc.ReadBool(addr, quantity: (ushort)chunkLength);
        if (!readRes.IsSuccess || readRes.Data == null || readRes.Data.Length != chunkLength)
        {
            relayCompleted = false;
            if (readRes.ErrorMessage != null)
            {
                relayError = "Read failed at " + addr + ": " + readRes.ErrorMessage + " (Code: " + readRes.ErrorCode + ")";
            }
            else
            {
                relayError = "Read failed at " + addr + " (unexpected response length).";
            }
            WriteColoredLine("[ERROR] " + relayError, ConsoleColor.Red);
            break;
        }

        Array.Copy(readRes.Data, 0, actualRelays, offset, chunkLength);
        offset = offset + chunkLength;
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
                WriteColoredLine("  [RELAY MISMATCH] M" + (relayStart + i) + ": wrote " + expectedRelays[i] + ", read " + actualRelays[i], ConsoleColor.Red);
            }
        }
    }

    Console.WriteLine("  Sample M0=" + expectedRelays[0] + "/" + actualRelays[0] +
        ", M500=" + expectedRelays[500] + "/" + actualRelays[500] +
        ", M1000=" + expectedRelays[1000] + "/" + actualRelays[1000]);
}

plc.Disconnect();

// --- Final Summary ---
Console.WriteLine();
Console.WriteLine("============================================================");
Console.WriteLine(" FINAL TEST SUMMARY (NWHaiwellTcp)");
Console.WriteLine("============================================================");

bool wordPassed = wordCompleted && wordMismatchCount == 0;
if (!wordCompleted)
{
    WriteColoredLine(" [WORD TEST  V0..V1000] : FAIL (" + wordError + ")", ConsoleColor.Red);
}
else if (wordPassed)
{
    WriteColoredLine(" [WORD TEST  V0..V1000] : PASS (Matched = " + wordMatchCount + "/" + wordCount + ", Mismatched = 0)", ConsoleColor.Green);
}
else
{
    WriteColoredLine(" [WORD TEST  V0..V1000] : FAIL (Matched = " + wordMatchCount + "/" + wordCount + ", Mismatched = " + wordMismatchCount + ")", ConsoleColor.Red);
}

bool bitPassed = bitCompleted && bitMismatchCount == 0;
if (!bitCompleted)
{
    WriteColoredLine(" [BIT TEST   Y0..Y100]  : FAIL (" + bitError + ")", ConsoleColor.Red);
}
else if (bitPassed)
{
    WriteColoredLine(" [BIT TEST   Y0..Y100]  : PASS (Matched = " + bitMatchCount + "/" + bitCount + ", Mismatched = 0)", ConsoleColor.Green);
}
else
{
    WriteColoredLine(" [BIT TEST   Y0..Y100]  : FAIL (Matched = " + bitMatchCount + "/" + bitCount + ", Mismatched = " + bitMismatchCount + ")", ConsoleColor.Red);
}

bool relayPassed = relayCompleted && relayMismatchCount == 0;
if (!relayCompleted)
{
    WriteColoredLine(" [RELAY TEST M0..M1000] : FAIL (" + relayError + ")", ConsoleColor.Red);
}
else if (relayPassed)
{
    WriteColoredLine(" [RELAY TEST M0..M1000] : PASS (Matched = " + relayMatchCount + "/" + relayCount + ", Mismatched = 0)", ConsoleColor.Green);
}
else
{
    WriteColoredLine(" [RELAY TEST M0..M1000] : FAIL (Matched = " + relayMatchCount + "/" + relayCount + ", Mismatched = " + relayMismatchCount + ")", ConsoleColor.Red);
}

Console.WriteLine("============================================================");

if (wordPassed && bitPassed && relayPassed)
{
    WriteColoredLine(" [OVERALL PASS] Word, Output Bit, and Relay M tests are 100% IDENTICAL.", ConsoleColor.Green);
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

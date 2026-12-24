#:project ..\src\NWPLC.csproj

using System;
using NWPLC;

const string plcIp = "192.168.2.32";
const int plcPort = 9600;

const int wordStart = 0;
const int wordEnd = 1000;
const int wordCount = (wordEnd - wordStart) + 1;
const int wordBatchSize = 64;

const string startBitAddress = "CIO100.00";
const int bitCount = 101;

const string startWorkAddress = "W0.00";
const int workCount = 100;

short[] expectedWords = new short[wordCount];
short[] actualWords = new short[wordCount];
bool[] expectedBits = new bool[bitCount];
bool[] actualBits = new bool[bitCount];
bool[] expectedWork = new bool[workCount];
bool[] actualWork = new bool[workCount];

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

int trueWorkCount = 0;
int falseWorkCount = 0;
for (int i = 0; i < workCount; i++)
{
    bool workVal = rng.Next(0, 2) == 1;
    expectedWork[i] = workVal;
    if (workVal)
    {
        trueWorkCount = trueWorkCount + 1;
    }
    else
    {
        falseWorkCount = falseWorkCount + 1;
    }
}

Console.WriteLine("============================================================");
Console.WriteLine(" Omron FINS UDP Combined Word, Output Bit & Work W Test (NWOmronFinsUdp)");
Console.WriteLine(" Target     : " + plcIp + ":" + plcPort);
Console.WriteLine(" Word Test  : D" + wordStart + "..D" + wordEnd + " (" + wordCount + " random Int16, Neg=" + negWordCount + ", NonNeg=" + nonNegWordCount + ")");
Console.WriteLine(" Output Bit : " + startBitAddress + " + " + bitCount + " bits (CIO100.00..CIO106.04 random bool, True=" + trueBitCount + ", False=" + falseBitCount + ")");
Console.WriteLine(" Work Relay : " + startWorkAddress + " + " + workCount + " bits (W0.00..W6.03 random bool, True=" + trueWorkCount + ", False=" + falseWorkCount + ")");
Console.WriteLine("============================================================");
Console.WriteLine();
Console.WriteLine("[WARNING] This test will overwrite D" + wordStart + "..D" + wordEnd + ", CIO100.00..CIO106.04, and W0.00..W6.03.");
Console.WriteLine("Please make sure the PLC program is empty (or not driving D0..D1000, CIO100..CIO106, and W0..W6) before testing.");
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

using NWOmronFinsUdp plc = new NWOmronFinsUdp(plcIp, plcPort);
plc.AutoReconnect = false;
plc.ConnectTimeout = 3000;
plc.ReceiveTimeout = 3000;

Console.WriteLine("Connecting to " + plc.IpAddress + ":" + plc.Port + " (FINS/UDP)...");
var connectResult = plc.Connect();
if (!connectResult.IsSuccess)
{
    WriteColoredLine("[ERROR] Connect failed: " + connectResult.ErrorMessage + " (Code: " + connectResult.ErrorCode + ")", ConsoleColor.Red);
    return 1;
}

WriteColoredLine("[OK] Connected (DestNode=" + plc.DestinationNode + ", SrcNode=" + plc.SourceNode + ").", ConsoleColor.Green);

// --- Part 1: Word Test (D0..D1000) ---
bool wordCompleted = true;
string wordError = string.Empty;
int wordMatchCount = 0;
int wordMismatchCount = 0;

Console.WriteLine();
Console.WriteLine("[Word Test] Writing random Int16 values to D" + wordStart + "..D" + wordEnd + "...");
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

    // D{n} = Omron Data Memory word n (signed Int16)
    string addr = "D" + (wordStart + offset);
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
    Console.WriteLine("[Word Test] Reading back D" + wordStart + "..D" + wordEnd + "...");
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

        string addr = "D" + (wordStart + offset);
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
                WriteColoredLine("  [WORD MISMATCH] D" + (wordStart + i) + ": wrote " + expectedWords[i] + ", read " + actualWords[i], ConsoleColor.Red);
            }
        }
    }

    Console.WriteLine("  Sample D0=" + expectedWords[0] + "/" + actualWords[0] +
        ", D500=" + expectedWords[500] + "/" + actualWords[500] +
        ", D1000=" + expectedWords[1000] + "/" + actualWords[1000]);
    if (firstNegWordIdx >= 0)
    {
        Console.WriteLine("  Sample Neg D" + (wordStart + firstNegWordIdx) + ": wrote " + expectedWords[firstNegWordIdx] + ", read " + actualWords[firstNegWordIdx]);
    }
    if (firstPosWordIdx >= 0)
    {
        Console.WriteLine("  Sample Pos D" + (wordStart + firstPosWordIdx) + ": wrote " + expectedWords[firstPosWordIdx] + ", read " + actualWords[firstPosWordIdx]);
    }
}

// --- Part 2: Output Bit Test (CIO100.00..CIO106.04) ---
bool bitCompleted = true;
string bitError = string.Empty;
int bitMatchCount = 0;
int bitMismatchCount = 0;

Console.WriteLine();
Console.WriteLine("[Output Bit Test] Writing " + bitCount + " random bits starting at " + startBitAddress + "...");
// CIO100.00 = Omron CIO Output word 100, bit 00
var bitWriteRes = plc.WriteBool(startBitAddress, expectedBits);
if (!bitWriteRes.IsSuccess)
{
    bitCompleted = false;
    bitError = "Write failed: " + bitWriteRes.ErrorMessage + " (Code: " + bitWriteRes.ErrorCode + ")";
    WriteColoredLine("[ERROR] " + bitError, ConsoleColor.Red);
}

if (bitCompleted)
{
    Console.WriteLine("[Output Bit Test] Reading back " + bitCount + " bits starting at " + startBitAddress + "...");
    var bitReadRes = plc.ReadBool(startBitAddress, quantity: (ushort)bitCount);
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
                int wordOffset = 100 + (i / 16);
                int bitOffset = i % 16;
                WriteColoredLine("  [BIT MISMATCH] CIO" + wordOffset + "." + bitOffset.ToString("D2") + ": wrote " + expectedBits[i] + ", read " + actualBits[i], ConsoleColor.Red);
            }
        }
    }

    Console.WriteLine("  Sample CIO100.00=" + expectedBits[0] + "/" + actualBits[0] +
        ", CIO103.02=" + expectedBits[50] + "/" + actualBits[50] +
        ", CIO106.04=" + expectedBits[100] + "/" + actualBits[100]);
}

// --- Part 3: Work Relay W Test (W0.00..W6.03, 100 bits) ---
bool workCompleted = true;
string workError = string.Empty;
int workMatchCount = 0;
int workMismatchCount = 0;

Console.WriteLine();
Console.WriteLine("[Work Relay Test] Writing " + workCount + " random bits starting at " + startWorkAddress + "...");
// W0.00 = Omron Work Area word 0, bit 00
var workWriteRes = plc.WriteBool(startWorkAddress, expectedWork);
if (!workWriteRes.IsSuccess)
{
    workCompleted = false;
    workError = "Write failed: " + workWriteRes.ErrorMessage + " (Code: " + workWriteRes.ErrorCode + ")";
    WriteColoredLine("[ERROR] " + workError, ConsoleColor.Red);
}

if (workCompleted)
{
    Console.WriteLine("[Work Relay Test] Reading back " + workCount + " bits starting at " + startWorkAddress + "...");
    var workReadRes = plc.ReadBool(startWorkAddress, quantity: (ushort)workCount);
    if (!workReadRes.IsSuccess || workReadRes.Data == null || workReadRes.Data.Length != workCount)
    {
        workCompleted = false;
        if (workReadRes.ErrorMessage != null)
        {
            workError = "Read failed: " + workReadRes.ErrorMessage + " (Code: " + workReadRes.ErrorCode + ")";
        }
        else
        {
            workError = "Read failed (unexpected response length).";
        }
        WriteColoredLine("[ERROR] " + workError, ConsoleColor.Red);
    }
    else
    {
        actualWork = workReadRes.Data;
    }
}

if (workCompleted)
{
    const int maxWorkMismatch = 10;
    for (int i = 0; i < workCount; i++)
    {
        if (expectedWork[i] == actualWork[i])
        {
            workMatchCount = workMatchCount + 1;
        }
        else
        {
            workMismatchCount = workMismatchCount + 1;
            if (workMismatchCount <= maxWorkMismatch)
            {
                int wordOffset = i / 16;
                int bitOffset = i % 16;
                WriteColoredLine("  [WORK MISMATCH] W" + wordOffset + "." + bitOffset.ToString("D2") + ": wrote " + expectedWork[i] + ", read " + actualWork[i], ConsoleColor.Red);
            }
        }
    }

    Console.WriteLine("  Sample W0.00=" + expectedWork[0] + "/" + actualWork[0] +
        ", W3.02=" + expectedWork[50] + "/" + actualWork[50] +
        ", W6.03=" + expectedWork[99] + "/" + actualWork[99]);
}

plc.Disconnect();

// --- Final Summary ---
Console.WriteLine();
Console.WriteLine("============================================================");
Console.WriteLine(" FINAL TEST SUMMARY (NWOmronFinsUdp)");
Console.WriteLine("============================================================");

bool wordPassed = wordCompleted && wordMismatchCount == 0;
if (!wordCompleted)
{
    WriteColoredLine(" [WORD TEST  D0..D1000]         : FAIL (" + wordError + ")", ConsoleColor.Red);
}
else if (wordPassed)
{
    WriteColoredLine(" [WORD TEST  D0..D1000]         : PASS (Matched = " + wordMatchCount + "/" + wordCount + ", Mismatched = 0)", ConsoleColor.Green);
}
else
{
    WriteColoredLine(" [WORD TEST  D0..D1000]         : FAIL (Matched = " + wordMatchCount + "/" + wordCount + ", Mismatched = " + wordMismatchCount + ")", ConsoleColor.Red);
}

bool bitPassed = bitCompleted && bitMismatchCount == 0;
if (!bitCompleted)
{
    WriteColoredLine(" [BIT TEST   CIO100.00..106.04] : FAIL (" + bitError + ")", ConsoleColor.Red);
}
else if (bitPassed)
{
    WriteColoredLine(" [BIT TEST   CIO100.00..106.04] : PASS (Matched = " + bitMatchCount + "/" + bitCount + ", Mismatched = 0)", ConsoleColor.Green);
}
else
{
    WriteColoredLine(" [BIT TEST   CIO100.00..106.04] : FAIL (Matched = " + bitMatchCount + "/" + bitCount + ", Mismatched = " + bitMismatchCount + ")", ConsoleColor.Red);
}

bool workPassed = workCompleted && workMismatchCount == 0;
if (!workCompleted)
{
    WriteColoredLine(" [RELAY TEST W0.00..W6.03]      : FAIL (" + workError + ")", ConsoleColor.Red);
}
else if (workPassed)
{
    WriteColoredLine(" [RELAY TEST W0.00..W6.03]      : PASS (Matched = " + workMatchCount + "/" + workCount + ", Mismatched = 0)", ConsoleColor.Green);
}
else
{
    WriteColoredLine(" [RELAY TEST W0.00..W6.03]      : FAIL (Matched = " + workMatchCount + "/" + workCount + ", Mismatched = " + workMismatchCount + ")", ConsoleColor.Red);
}

Console.WriteLine("============================================================");

if (wordPassed && bitPassed && workPassed)
{
    WriteColoredLine(" [OVERALL PASS] Word, Output Bit, and Work Relay W tests are 100% IDENTICAL.", ConsoleColor.Green);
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

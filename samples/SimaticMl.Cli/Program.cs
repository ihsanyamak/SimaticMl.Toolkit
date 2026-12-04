using System.Text;
using SimaticMl.Toolkit.Lad;
using SimaticMl.Toolkit.PlcTags;
using SimaticMl.Toolkit.Scl;
using SimaticMl.Toolkit.WatchTables;
using SimaticMl.Toolkit.WinCc;

var csvPath = args.Length > 0 ? args[0] : Path.Combine(AppContext.BaseDirectory, "sample-io.csv");
var outDir = args.Length > 1 ? args[1] : Path.Combine(Environment.CurrentDirectory, "generated-tia-artifacts");

if (!File.Exists(csvPath))
{
    Console.Error.WriteLine($"Input I/O CSV not found: {csvPath}");
    return 1;
}

Directory.CreateDirectory(outDir);

var allocator = new PlcAddressAllocator(
    startInputByte: 0,
    startOutputByte: 0,
    startMarkerBitByte: 100,
    startMarkerWordByte: 500,
    startMarkerDWordByte: 2000);

var plcTags = new List<SimaticPlcTag>();
var watchEntries = new List<SimaticWatchEntry>();
var hmiTags = new List<WinCcHmiTag>();

foreach (var line in File.ReadLines(csvPath).Skip(1))
{
    if (string.IsNullOrWhiteSpace(line)) continue;
    var cols = line.Split(';');
    if (cols.Length < 5) continue;

    var name = cols[0].Trim();
    var dir = cols[1].Trim();
    var dataType = cols[2].Trim();
    var group = cols[3].Trim();
    var comment = cols[4].Trim();

    bool isBool = dataType.Equals("Bool", StringComparison.OrdinalIgnoreCase);
    var address = dir.ToLowerInvariant() switch
    {
        "input" => isBool ? allocator.NextInputBit() : allocator.NextInputWord(),
        "inputword" => allocator.NextInputWord(),
        "output" => isBool ? allocator.NextOutputBit() : allocator.NextOutputWord(),
        "outputword" => allocator.NextOutputWord(),
        "markerbit" => allocator.NextMarkerBit(),
        "markerword" => allocator.NextMarkerWord(),
        "markerdword" => allocator.NextMarkerDWord(),
        _ => isBool ? allocator.NextMarkerBit() : allocator.NextMarkerWord()
    };

    plcTags.Add(new SimaticPlcTag(name, dataType, address, comment, TableName: $"Tags_{group}"));

    var displayFmt = dataType.Equals("Real", StringComparison.OrdinalIgnoreCase)
        ? "Floating-point"
        : dataType.Equals("Word", StringComparison.OrdinalIgnoreCase) ? "Hex" : "Bool";
    watchEntries.Add(new SimaticWatchEntry($"\"{name}\"", displayFmt, Comment: comment));

    hmiTags.Add(new WinCcHmiTag(
        Name: $"HMI_{name}",
        PlcTag: name,
        DataType: dataType,
        Path: $"Plant/{group}",
        Connection: "HMI_Connection_1",
        Comment: comment));
}

// 1. PLC Tag Table (SimaticML XML + TIA CSV)
var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
var plcXmlPath = Path.Combine(outDir, "PLC_Tags.xml");
var plcCsvPath = Path.Combine(outDir, "PLC_Tags.csv");
File.WriteAllText(plcXmlPath, PlcTagTableWriter.WriteSimaticMlXml("Plant_IO_Tags", plcTags), utf8NoBom);
File.WriteAllText(plcCsvPath, PlcTagTableWriter.WriteTiaPortalCsv(plcTags), utf8NoBom);

// 2. Commissioning Watch Table (SimaticML XML + TIA CSV)
var watchXmlPath = Path.Combine(outDir, "WatchTable_Commissioning.xml");
var watchCsvPath = Path.Combine(outDir, "WatchTable_Commissioning.csv");
File.WriteAllText(watchXmlPath, WatchTableWriter.WriteSimaticMlXml("Watch_Commissioning", watchEntries), utf8NoBom);
File.WriteAllText(watchCsvPath, WatchTableWriter.WriteTiaPortalCsv(watchEntries), utf8NoBom);

// 3. WinCC RT Professional HMI Tag Table (.xlsx without Excel COM)
var hmiXlsxPath = Path.Combine(outDir, "WinCC_HmiTags.xlsx");
int hmiCount = WinCcHmiTagXlsxWriter.WriteToFile(hmiTags, hmiXlsxPath);

// 4. SimaticML LAD Function (SW.Blocks.FC) with seal-in latch and bit-slice access
var ladXml = new SimaticLadFcBuilder("FC_PlantControl")
    .WithEngineeringVersion("V20")
    .WithAuthor("AutomationTeam")
    .WithFamily("LineControl")
    .WithComment("Auto-generated motor start/stop seal-in and interlock networks")
    .AddParallelThenSeriesNetwork(
        title: "Conveyor 01 Start/Stop Seal-In Latch",
        parallelBranches:
        [
            [new LadContact("Conveyor_01_Start_PB")],
            [new LadContact("Conveyor_01_Run_Cmd")]
        ],
        seriesContacts:
        [
            new LadContact("Conveyor_01_Stop_PB"),
            new LadContact("Conveyor_01_Thermal_OK"),
            new LadContact("Emergency_Stop_OK")
        ],
        coils: [new LadCoil("Conveyor_01_Run_Cmd")],
        comment: "Standard 3-wire seal-in circuit with thermal & e-stop interlocks")
    .AddSeriesNetwork(
        title: "Feed Pump 01 Interlocked Command",
        contacts:
        [
            new LadContact("Pump_01_Start_PB"),
            new LadContact("Pump_01_Level_OK"),
            new LadContact("\"DB_Process\".StatusWord.%X0", Negated: true)
        ],
        coils:
        [
            new LadCoil("Pump_01_Run_Cmd"),
            new LadCoil("Valve_Inlet_Open_Cmd", SimaticCoilKind.SCoil)
        ],
        comment: "Starts pump and latches inlet valve when fault bit 0 is clear")
    .BuildXml();

var fcXmlPath = Path.Combine(outDir, "FC_PlantControl.xml");
File.WriteAllText(fcXmlPath, ladXml, utf8NoBom);

// 5. SCL Data Block (.db)
var sclSource = new SclDataBlockWriter("DB_Process")
    .WithOptimizedAccess(false)
    .WithVersion("1.0")
    .AddVariable("StatusWord", "Word", "16#0000", "Packed alarm and status flags")
    .AddVariable("TankLevelPct", "Real", "0.0", "Scaled tank level 0..100%")
    .AddVariable("BatchCounter", "DInt", "0", "Completed cycles counter")
    .AddVariable("ConveyorRunning", "Bool", "FALSE", "Conveyor 01 running status")
    .BuildSource();

var dbPath = Path.Combine(outDir, "DB_Process.db");
File.WriteAllText(dbPath, sclSource, utf8NoBom);

Console.WriteLine($"Generated Siemens TIA Portal artifacts in: {outDir}");
Console.WriteLine($"  - {Path.GetFileName(plcXmlPath)} ({plcTags.Count} PLC tags)");
Console.WriteLine($"  - {Path.GetFileName(plcCsvPath)}");
Console.WriteLine($"  - {Path.GetFileName(watchXmlPath)} ({watchEntries.Count} watch entries)");
Console.WriteLine($"  - {Path.GetFileName(watchCsvPath)}");
Console.WriteLine($"  - {Path.GetFileName(hmiXlsxPath)} ({hmiCount} WinCC HMI tags, TIA_Version=1.7)");
Console.WriteLine($"  - {Path.GetFileName(fcXmlPath)} (LAD SW.Blocks.FC FlgNet/v5)");
Console.WriteLine($"  - {Path.GetFileName(dbPath)} (Non-Optimized SCL Data Block)");
return 0;

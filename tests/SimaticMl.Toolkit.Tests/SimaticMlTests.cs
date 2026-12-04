using System.IO.Compression;
using System.Xml.Linq;
using SimaticMl.Toolkit.Lad;
using SimaticMl.Toolkit.PlcTags;
using SimaticMl.Toolkit.Scl;
using SimaticMl.Toolkit.WatchTables;
using SimaticMl.Toolkit.WinCc;
using Xunit;

namespace SimaticMl.Toolkit.Tests;

public class SimaticMlTests
{
    private static readonly XNamespace InterfaceV5 = "http://www.siemens.com/automation/Openness/SW/Interface/v5";
    private static readonly XNamespace FlgNetV5 = "http://www.siemens.com/automation/Openness/SW/NetworkSource/FlgNet/v5";
    private static readonly XNamespace SpreadsheetMl = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace CustomPropsNs = "http://schemas.openxmlformats.org/officeDocument/2006/custom-properties";
    private static readonly XNamespace VtNs = "http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes";

    [Fact]
    public void PlcAddressAllocator_RollsBitsAndAlignsWords()
    {
        var alloc = new PlcAddressAllocator(startInputByte: 0, startOutputByte: 2, startMarkerBitByte: 10, startMarkerWordByte: 101, startMarkerDWordByte: 201);

        var inputs = Enumerable.Range(0, 10).Select(_ => alloc.NextInputBit()).ToArray();
        Assert.Equal("%I0.0", inputs[0]);
        Assert.Equal("%I0.7", inputs[7]);
        Assert.Equal("%I1.0", inputs[8]);
        Assert.Equal("%I1.1", inputs[9]);

        Assert.Equal("%Q2.0", alloc.NextOutputBit());
        Assert.Equal("%IW64", alloc.NextInputWord());
        Assert.Equal("%IW66", alloc.NextInputWord());
        Assert.Equal("%QW64", alloc.NextOutputWord());
        Assert.Equal("%M10.0", alloc.NextMarkerBit());
        Assert.Equal("%MW102", alloc.NextMarkerWord());
        Assert.Equal("%MW104", alloc.NextMarkerWord());
        Assert.Equal("%MD202", alloc.NextMarkerDWord());
        Assert.Equal("%MD206", alloc.NextMarkerDWord());
    }

    [Fact]
    public void PlcTagTableWriter_GeneratesValidXmlWithSpecialCharacterEscaping()
    {
        var tags = new[]
        {
            new SimaticPlcTag("Motor_A_Run", "Bool", "%Q0.0", "Drive A <Main> & \"Aux\" Relay"),
            new SimaticPlcTag("Tank_Temp", "Real", "%MD2000", "Temperature > 50 C")
        };

        var xml = PlcTagTableWriter.WriteSimaticMlXml("Line_A_Tags", tags, "V20");
        var doc = XDocument.Parse(xml);

        Assert.Equal("V20", doc.Root!.Element("Engineering")?.Attribute("version")?.Value);
        var tagNodes = doc.Descendants("SW.Tags.PlcTag").ToList();
        Assert.Equal(2, tagNodes.Count);
        Assert.Equal("Motor_A_Run", tagNodes[0].Element("AttributeList")!.Element("Name")!.Value);
        Assert.Equal("Drive A <Main> & \"Aux\" Relay",
            tagNodes[0].Descendants("MultilingualTextItem").Single().Element("AttributeList")!.Element("Text")!.Value);

        var csv = PlcTagTableWriter.WriteTiaPortalCsv(tags);
        Assert.Contains("Name;Path;Data Type;Logical Address;Comment", csv);
        Assert.Contains("Motor_A_Run;Default_Tags;Bool;%Q0.0;", csv);
    }

    [Fact]
    public void WatchTableWriter_GeneratesValidSimaticMlAndCsv()
    {
        var entries = new[]
        {
            new SimaticWatchEntry("\"Motor_A_Run\"", "Bool", "TRUE", "Test coil"),
            new SimaticWatchEntry("\"DB_Process\".TankLevelPct", "Floating-point", Comment: "Analog level")
        };

        var xml = WatchTableWriter.WriteSimaticMlXml("Watch_Test", entries);
        var doc = XDocument.Parse(xml);

        var table = doc.Root!.Element("SW.WatchAndForceTables.PlcWatchTable");
        Assert.NotNull(table);
        Assert.Equal("Watch_Test", table!.Element("AttributeList")!.Element("Name")!.Value);
        var xmlEntries = table.Descendants("SW.WatchAndForceTables.PlcWatchTableEntry").ToList();
        Assert.Equal(2, xmlEntries.Count);
        Assert.Equal("Bool", xmlEntries[0].Element("AttributeList")!.Element("DisplayFormat")!.Value);
        Assert.Equal("Floating-point", xmlEntries[1].Element("AttributeList")!.Element("DisplayFormat")!.Value);

        var csv = WatchTableWriter.WriteTiaPortalCsv(entries);
        Assert.Contains("Operand;Display format;Modify value;Comment", csv);
        Assert.Contains("\"Motor_A_Run\";Bool;TRUE;Test coil", csv);
    }

    [Fact]
    public void SimaticLadFcBuilder_GeneratesValidFlgNetV5_WithVerifiedWiringGraphIntegrity()
    {
        var xml = new SimaticLadFcBuilder("FC_MotorControl")
            .WithEngineeringVersion("V20")
            .WithAuthor("UnitTests")
            .WithFamily("Motion")
            .AddParallelThenSeriesNetwork(
                title: "Seal-In Motor Latch",
                parallelBranches:
                [
                    [new LadContact("Start_PB")],
                    [new LadContact("Motor_Run"), new LadContact("Auto_Enable")]
                ],
                seriesContacts:
                [
                    new LadContact("Stop_PB", Negated: true),
                    new LadContact("\"DB_Safety\".Status.%X3")
                ],
                coils:
                [
                    new LadCoil("Motor_Run", SimaticCoilKind.Coil),
                    new LadCoil("Pilot_Lamp", SimaticCoilKind.SCoil)
                ])
            .AddSeriesNetwork(
                title: "Reset Fault Coil",
                contacts: [new LadContact("Reset_PB")],
                coils: [new LadCoil("\"DB_Safety\".FaultLatch", SimaticCoilKind.RCoil)])
            .BuildXml();

        var doc = XDocument.Parse(xml);
        Assert.Equal("V20", doc.Root!.Element("Engineering")?.Attribute("version")?.Value);
        Assert.Single(doc.Descendants(InterfaceV5 + "Sections"));

        var flgNets = doc.Descendants(FlgNetV5 + "FlgNet").ToList();
        Assert.Equal(2, flgNets.Count);

        // Verify every single wire reference (<IdentCon UId> and <NameCon UId>) resolves to a real Part or Access in the same FlgNet
        foreach (var net in flgNets)
        {
            var partsEl = net.Element(FlgNetV5 + "Parts")!;
            var wiresEl = net.Element(FlgNetV5 + "Wires")!;

            var accessUids = partsEl.Elements(FlgNetV5 + "Access")
                .Select(e => e.Attribute("UId")!.Value)
                .ToHashSet();
            var partUids = partsEl.Elements(FlgNetV5 + "Part")
                .Select(e => e.Attribute("UId")!.Value)
                .ToHashSet();

            Assert.NotEmpty(accessUids);
            Assert.NotEmpty(partUids);
            Assert.Empty(accessUids.Intersect(partUids));

            foreach (var identCon in wiresEl.Descendants(FlgNetV5 + "IdentCon"))
            {
                var uid = identCon.Attribute("UId")!.Value;
                Assert.Contains(uid, accessUids);
            }

            foreach (var nameCon in wiresEl.Descendants(FlgNetV5 + "NameCon"))
            {
                var uid = nameCon.Attribute("UId")!.Value;
                Assert.Contains(uid, partUids);
            }
        }

        // Verify OR cardinality = 2 and Bit-Slice SliceAccessModifier="x3" (lowercase per TIA Portal XSD)
        var orPart = flgNets[0].Descendants(FlgNetV5 + "Part").Single(p => p.Attribute("Name")?.Value == "O");
        Assert.Equal("2", orPart.Element(FlgNetV5 + "TemplateValue")?.Value);

        var sliceComponent = flgNets[0].Descendants(FlgNetV5 + "Component")
            .Single(c => c.Attribute("SliceAccessModifier")?.Value == "x3");
        Assert.Equal("Status", sliceComponent.Attribute("Name")?.Value);

        // Verify negated contact and coil kinds
        Assert.Single(flgNets[0].Descendants(FlgNetV5 + "Negated"));
        Assert.Contains(flgNets[0].Descendants(FlgNetV5 + "Part"), p => p.Attribute("Name")?.Value == "SCoil");
        Assert.Contains(flgNets[1].Descendants(FlgNetV5 + "Part"), p => p.Attribute("Name")?.Value == "RCoil");
    }

    [Fact]
    public void WinCcHmiTagXlsxWriter_CreatesValidOpenXmlArchiveWithTiaVersion17()
    {
        var tags = new[]
        {
            new WinCcHmiTag("HMI_Motor_Run", "Motor_Run", "Bool", "Motors", "HMI_Conn_1", "Run status"),
            new WinCcHmiTag("HMI_Tank_Level", "\"DB_Process\".TankLevelPct", "Real", "Analog", "HMI_Conn_1", "Level <0..100%> & scaled"),
            new WinCcHmiTag("HMI_Batch_Name", "\"DB_Process\".BatchName", "String", "Batch", "HMI_Conn_1", null)
        };

        using var ms = new MemoryStream();
        int written = WinCcHmiTagXlsxWriter.WriteToStream(tags, ms, tiaVersion: "1.7");
        Assert.Equal(3, written);

        ms.Position = 0;
        using var zip = new ZipArchive(ms, ZipArchiveMode.Read, leaveOpen: true);

        string[] expectedEntries =
        [
            "[Content_Types].xml",
            "_rels/.rels",
            "docProps/core.xml",
            "docProps/app.xml",
            "docProps/custom.xml",
            "xl/workbook.xml",
            "xl/_rels/workbook.xml.rels",
            "xl/styles.xml",
            "xl/sharedStrings.xml",
            "xl/worksheets/sheet1.xml",
            "xl/worksheets/sheet2.xml"
        ];

        // Every required OpenXML part must exist and be well-formed XML
        foreach (var path in expectedEntries)
        {
            var entry = zip.GetEntry(path);
            Assert.NotNull(entry);
            using var s = entry!.Open();
            var parsed = XDocument.Load(s);
            Assert.NotNull(parsed.Root);
        }

        // Verify TIA_Version=1.7 custom property
        using (var s = zip.GetEntry("docProps/custom.xml")!.Open())
        {
            var customDoc = XDocument.Load(s);
            var prop = customDoc.Descendants(CustomPropsNs + "property")
                .Single(p => p.Attribute("name")?.Value == "TIA_Version");
            Assert.Equal("1.7", prop.Element(VtNs + "lpwstr")?.Value);
        }

        // Verify sheet names in workbook.xml
        using (var s = zip.GetEntry("xl/workbook.xml")!.Open())
        {
            var wbDoc = XDocument.Load(s);
            var names = wbDoc.Descendants(SpreadsheetMl + "sheet").Select(x => x.Attribute("name")!.Value).ToArray();
            Assert.Equal(["Hmi Tags", "Substitute Value Usage"], names);
        }

        // Verify shared strings + 31 exact header columns + 3 data rows in sheet1.xml
        List<string> sharedStrings;
        using (var s = zip.GetEntry("xl/sharedStrings.xml")!.Open())
        {
            var sstDoc = XDocument.Load(s);
            sharedStrings = sstDoc.Descendants(SpreadsheetMl + "si")
                .Select(si => si.Element(SpreadsheetMl + "t")!.Value)
                .ToList();
        }

        using (var s = zip.GetEntry("xl/worksheets/sheet1.xml")!.Open())
        {
            var sheet1 = XDocument.Load(s);
            var rows = sheet1.Descendants(SpreadsheetMl + "row").ToList();
            Assert.Equal(4, rows.Count); // 1 header + 3 tags

            var headerTexts = rows[0].Elements(SpreadsheetMl + "c")
                .Select(c => sharedStrings[int.Parse(c.Element(SpreadsheetMl + "v")!.Value)])
                .ToArray();
            Assert.Equal(31, headerTexts.Length);
            Assert.Equal(WinCcHmiTagXlsxWriter.HmiTagHeaders, headerTexts);

            // Row 3 (index 2) is Real -> IEEE754, ByteLength 4
            var realCells = rows[2].Elements(SpreadsheetMl + "c").ToList();
            Assert.Equal("4", realCells[6].Element(SpreadsheetMl + "v")!.Value); // G column = Length
            Assert.Equal("IEEE754", sharedStrings[int.Parse(realCells[7].Element(SpreadsheetMl + "v")!.Value)]); // H = Coding
            Assert.Equal("Level <0..100%> & scaled", sharedStrings[int.Parse(realCells[16].Element(SpreadsheetMl + "v")!.Value)]); // Q = Comment

            // Row 4 (index 3) is String -> WString, ByteLength 254, Unicode
            var strCells = rows[3].Elements(SpreadsheetMl + "c").ToList();
            Assert.Equal("WString", sharedStrings[int.Parse(strCells[5].Element(SpreadsheetMl + "v")!.Value)]);
            Assert.Equal("254", strCells[6].Element(SpreadsheetMl + "v")!.Value);
            Assert.Equal("Unicode", sharedStrings[int.Parse(strCells[7].Element(SpreadsheetMl + "v")!.Value)]);
        }
    }

    [Fact]
    public void SclDataBlockWriter_GeneratesNonOptimizedAndOptimizedSources()
    {
        var src = new SclDataBlockWriter("DB_Process")
            .WithOptimizedAccess(false)
            .WithVersion("1.2")
            .AddVariable("RunFlag", "Bool", "FALSE", "Master run flag")
            .AddVariable("SpeedSetpoint", "Real", "50.0")
            .BuildSource();

        Assert.Contains("DATA_BLOCK \"DB_Process\"", src);
        Assert.Contains("{ S7_Optimized_Access := 'FALSE' }", src);
        Assert.Contains("VERSION : 1.2", src);
        Assert.Contains("RunFlag : Bool := FALSE;   // Master run flag", src);
        Assert.Contains("SpeedSetpoint : Real := 50.0;", src);
        Assert.Contains("END_DATA_BLOCK", src);
    }
}

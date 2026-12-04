using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace SimaticMl.Toolkit.WinCc;

public sealed record WinCcHmiTag(
    string Name,
    string PlcTag,
    string DataType = "Bool",
    string Path = "Process_Tags",
    string Connection = "HMI_Connection_1",
    string? Comment = null,
    string AccessMethod = "Symbolic access",
    string UpdateMode = "Client/Server wide");

/// <summary>
/// Zero-dependency OpenXML (<c>.xlsx</c>) generator for Siemens TIA Portal WinCC RT Professional
/// HMI Tag Tables (<c>TIA_Version=1.7</c>). Produces the exact 31-column <c>Hmi Tags</c> sheet,
/// <c>Substitute Value Usage</c> sheet, shared strings table, and TIA custom document properties
/// using only <see cref="ZipArchive"/> — no Excel COM, EPPlus, or ClosedXML required.
/// </summary>
public static class WinCcHmiTagXlsxWriter
{
    public static readonly IReadOnlyList<string> HmiTagHeaders =
    [
        "Name", "Path", "Connection", "PLC tag", "DataType", "HMI DataType",
        "Length", "Coding", "Access Method", "Address", "Start value",
        "Quality Code", "Persistency", "Substitute value", "Tag value [en-US]",
        "Update Mode", "Comment [en-US]", "Limit Upper 2 Type", "Limit Upper 2",
        "Limit Lower 2 Type", "Limit Lower 2", "Linear scaling", "End value PLC",
        "Start value PLC", "End value HMI", "Start value HMI", "Synchronization",
        "OPC Read Protection", "OPC Write Protection", "REST Read Access", "REST Write Access"
    ];

    private static readonly string[] ColLetters =
    [
        "A","B","C","D","E","F","G","H","I","J","K","L","M","N","O","P",
        "Q","R","S","T","U","V","W","X","Y","Z","AA","AB","AC","AD","AE"
    ];

    public static int WriteToFile(IEnumerable<WinCcHmiTag> tags, string outputFilePath, string tiaVersion = "1.7")
    {
        var dir = Path.GetDirectoryName(outputFilePath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        using var fs = new FileStream(outputFilePath, FileMode.Create, FileAccess.Write, FileShare.None);
        return WriteToStream(tags, fs, tiaVersion);
    }

    public static int WriteToStream(IEnumerable<WinCcHmiTag> tags, Stream outputStream, string tiaVersion = "1.7")
    {
        ArgumentNullException.ThrowIfNull(tags);
        ArgumentNullException.ThrowIfNull(outputStream);

        var rows = tags.ToList();
        var sst = new SharedStringTable();
        var sheet1 = BuildHmiTagsSheetXml(rows, sst);
        var sheet2 = BuildSubstituteValueUsageSheetXml(sst);
        var sharedStringsXml = sst.ToXml();

        using var zip = new ZipArchive(outputStream, ZipArchiveMode.Create, leaveOpen: true, Encoding.UTF8);
        WriteEntry(zip, "[Content_Types].xml", BuildContentTypesXml());
        WriteEntry(zip, "_rels/.rels", BuildRootRelsXml());
        WriteEntry(zip, "docProps/core.xml", BuildCorePropsXml());
        WriteEntry(zip, "docProps/app.xml", BuildAppPropsXml());
        WriteEntry(zip, "docProps/custom.xml", BuildCustomPropsXml(tiaVersion));
        WriteEntry(zip, "xl/workbook.xml", BuildWorkbookXml());
        WriteEntry(zip, "xl/_rels/workbook.xml.rels", BuildWorkbookRelsXml());
        WriteEntry(zip, "xl/styles.xml", BuildStylesXml());
        WriteEntry(zip, "xl/sharedStrings.xml", sharedStringsXml);
        WriteEntry(zip, "xl/worksheets/sheet1.xml", sheet1);
        WriteEntry(zip, "xl/worksheets/sheet2.xml", sheet2);

        return rows.Count;
    }

    private static (string HmiType, int ByteLength, string Coding) MapDataType(string plcType) => plcType.ToLowerInvariant() switch
    {
        "bool" => ("Bool", 1, "Binary"),
        "byte" or "usint" => ("Byte", 1, "Binary"),
        "sint" => ("SInt", 1, "Binary"),
        "int" => ("Int", 2, "Binary"),
        "uint" => ("UInt", 2, "Binary"),
        "word" => ("Word", 2, "Binary"),
        "dint" => ("DInt", 4, "Binary"),
        "udint" => ("UDInt", 4, "Binary"),
        "dword" => ("DWord", 4, "Binary"),
        "real" => ("Real", 4, "IEEE754"),
        "lreal" => ("LReal", 8, "IEEE754"),
        "string" => ("WString", 254, "Unicode"),
        _ => (plcType, 2, "Binary")
    };

    private static void WriteEntry(ZipArchive zip, string path, string content)
    {
        var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
        using var stream = entry.Open();
        using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        writer.Write(content);
    }

    private static string BuildHmiTagsSheetXml(List<WinCcHmiTag> rows, SharedStringTable sst)
    {
        int lastRow = rows.Count + 1;
        var sb = new StringBuilder(Math.Max(4096, lastRow * 520));
        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
        sb.Append("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">");
        sb.Append($"<dimension ref=\"A1:AE{lastRow.ToString(CultureInfo.InvariantCulture)}\"/>");
        sb.Append("<sheetViews><sheetView tabSelected=\"1\" workbookViewId=\"0\"/></sheetViews>");
        sb.Append("<sheetFormatPr defaultRowHeight=\"15\"/>");
        sb.Append("<cols><col min=\"1\" max=\"1\" width=\"20\" customWidth=\"1\"/><col min=\"2\" max=\"2\" width=\"18\" customWidth=\"1\"/><col min=\"3\" max=\"3\" width=\"20\" customWidth=\"1\"/><col min=\"4\" max=\"4\" width=\"30\" customWidth=\"1\"/></cols>");
        sb.Append("<sheetData>");

        sb.Append("<row r=\"1\" spans=\"1:31\">");
        for (int c = 0; c < HmiTagHeaders.Count; c++)
            AppendStringCell(sb, ColLetters[c], 1, sst.Add(HmiTagHeaders[c]));
        sb.Append("</row>");

        for (int i = 0; i < rows.Count; i++)
        {
            int r = i + 2;
            var tag = rows[i];
            var (hmiType, byteLen, coding) = MapDataType(tag.DataType);

            sb.Append($"<row r=\"{r.ToString(CultureInfo.InvariantCulture)}\" spans=\"1:31\">");
            AppendStringCell(sb, "A", r, sst.Add(tag.Name));
            AppendStringCell(sb, "B", r, sst.Add(tag.Path));
            AppendStringCell(sb, "C", r, sst.Add(tag.Connection));
            AppendStringCell(sb, "D", r, sst.Add(tag.PlcTag));
            AppendStringCell(sb, "E", r, sst.Add(tag.DataType));
            AppendStringCell(sb, "F", r, sst.Add(hmiType));
            AppendNumericCell(sb, "G", r, byteLen.ToString(CultureInfo.InvariantCulture));
            AppendStringCell(sb, "H", r, sst.Add(coding));
            AppendStringCell(sb, "I", r, sst.Add(tag.AccessMethod));
            AppendStringCell(sb, "J", r, sst.Add("<No Value>"));
            AppendStringCell(sb, "K", r, sst.Add("<No Value>"));
            AppendStringCell(sb, "L", r, sst.Add("False"));
            AppendStringCell(sb, "M", r, sst.Add("False"));
            AppendStringCell(sb, "N", r, sst.Add("<No Value>"));
            AppendStringCell(sb, "O", r, sst.Add("<No Value>"));
            AppendStringCell(sb, "P", r, sst.Add(tag.UpdateMode));
            AppendStringCell(sb, "Q", r, sst.Add(string.IsNullOrWhiteSpace(tag.Comment) ? "<No Value>" : tag.Comment));
            AppendStringCell(sb, "R", r, sst.Add("None"));
            AppendStringCell(sb, "S", r, sst.Add("<No Value>"));
            AppendStringCell(sb, "T", r, sst.Add("None"));
            AppendStringCell(sb, "U", r, sst.Add("<No Value>"));
            AppendStringCell(sb, "V", r, sst.Add("False"));
            AppendNumericCell(sb, "W", r, "10");
            AppendNumericCell(sb, "X", r, "0");
            AppendNumericCell(sb, "Y", r, "100");
            AppendNumericCell(sb, "Z", r, "0");
            AppendStringCell(sb, "AA", r, sst.Add("False"));
            AppendStringCell(sb, "AB", r, sst.Add("False"));
            AppendStringCell(sb, "AC", r, sst.Add("False"));
            AppendStringCell(sb, "AD", r, sst.Add("<No Value>"));
            AppendStringCell(sb, "AE", r, sst.Add("<No Value>"));
            sb.Append("</row>");
        }

        sb.Append("</sheetData><pageMargins left=\"0.7\" right=\"0.7\" top=\"0.75\" bottom=\"0.75\" header=\"0.3\" footer=\"0.3\"/></worksheet>");
        return sb.ToString();
    }

    private static string BuildSubstituteValueUsageSheetXml(SharedStringTable sst)
    {
        int a1 = sst.Add("HMI Tag name");
        int b1 = sst.Add("Substitute Value Usage");
        var sb = new StringBuilder();
        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
        sb.Append("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">");
        sb.Append("<dimension ref=\"A1:B1\"/><sheetViews><sheetView workbookViewId=\"0\"/></sheetViews><sheetFormatPr defaultRowHeight=\"15\"/><sheetData><row r=\"1\" spans=\"1:2\">");
        AppendStringCell(sb, "A", 1, a1);
        AppendStringCell(sb, "B", 1, b1);
        sb.Append("</row></sheetData><pageMargins left=\"0.7\" right=\"0.7\" top=\"0.75\" bottom=\"0.75\" header=\"0.3\" footer=\"0.3\"/></worksheet>");
        return sb.ToString();
    }

    private static void AppendStringCell(StringBuilder sb, string col, int row, int sstIndex) =>
        sb.Append($"<c r=\"{col}{row.ToString(CultureInfo.InvariantCulture)}\" t=\"s\"><v>{sstIndex.ToString(CultureInfo.InvariantCulture)}</v></c>");

    private static void AppendNumericCell(StringBuilder sb, string col, int row, string num) =>
        sb.Append($"<c r=\"{col}{row.ToString(CultureInfo.InvariantCulture)}\"><v>{num}</v></c>");

    private static string BuildContentTypesXml() =>
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
        "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
        "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
        "<Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
        "<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>" +
        "<Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>" +
        "<Override PartName=\"/xl/worksheets/sheet2.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>" +
        "<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>" +
        "<Override PartName=\"/xl/sharedStrings.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sharedStrings+xml\"/>" +
        "<Override PartName=\"/docProps/core.xml\" ContentType=\"application/vnd.openxmlformats-package.core-properties+xml\"/>" +
        "<Override PartName=\"/docProps/app.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.extended-properties+xml\"/>" +
        "<Override PartName=\"/docProps/custom.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.custom-properties+xml\"/>" +
        "</Types>";

    private static string BuildRootRelsXml() =>
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
        "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
        "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/>" +
        "<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties\" Target=\"docProps/core.xml\"/>" +
        "<Relationship Id=\"rId3\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/extended-properties\" Target=\"docProps/app.xml\"/>" +
        "<Relationship Id=\"rId4\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/custom-properties\" Target=\"docProps/custom.xml\"/>" +
        "</Relationships>";

    private static string BuildWorkbookXml() =>
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
        "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">" +
        "<fileVersion appName=\"xl\" lastEdited=\"5\" lowestEdited=\"4\" rupBuild=\"9302\"/>" +
        "<workbookPr defaultThemeVersion=\"124226\"/>" +
        "<sheets>" +
        "<sheet name=\"Hmi Tags\" sheetId=\"1\" r:id=\"rId1\"/>" +
        "<sheet name=\"Substitute Value Usage\" sheetId=\"2\" r:id=\"rId2\"/>" +
        "</sheets><calcPr calcId=\"0\"/></workbook>";

    private static string BuildWorkbookRelsXml() =>
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
        "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
        "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/>" +
        "<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet2.xml\"/>" +
        "<Relationship Id=\"rId3\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/>" +
        "<Relationship Id=\"rId4\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/sharedStrings\" Target=\"sharedStrings.xml\"/>" +
        "</Relationships>";

    private static string BuildStylesXml() =>
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
        "<styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
        "<fonts count=\"1\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font></fonts>" +
        "<fills count=\"2\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill></fills>" +
        "<borders count=\"1\"><border><left/><right/><top/><bottom/><diagonal/></border></borders>" +
        "<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>" +
        "<cellXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/></cellXfs>" +
        "<cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles></styleSheet>";

    private static string BuildCorePropsXml()
    {
        var now = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        return "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
               "<cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\" xmlns:dcterms=\"http://purl.org/dc/terms/\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\">" +
               "<dc:creator>SimaticMl.Toolkit</dc:creator>" +
               "<cp:lastModifiedBy>SimaticMl.Toolkit</cp:lastModifiedBy>" +
               $"<dcterms:created xsi:type=\"dcterms:W3CDTF\">{now}</dcterms:created>" +
               $"<dcterms:modified xsi:type=\"dcterms:W3CDTF\">{now}</dcterms:modified>" +
               "</cp:coreProperties>";
    }

    private static string BuildAppPropsXml() =>
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
        "<Properties xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/extended-properties\" xmlns:vt=\"http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes\">" +
        "<Application>Microsoft Excel</Application><DocSecurity>0</DocSecurity><ScaleCrop>false</ScaleCrop>" +
        "<HeadingPairs><vt:vector size=\"2\" baseType=\"variant\"><vt:variant><vt:lpstr>Worksheets</vt:lpstr></vt:variant><vt:variant><vt:i4>2</vt:i4></vt:variant></vt:vector></HeadingPairs>" +
        "<TitlesOfParts><vt:vector size=\"2\" baseType=\"lpstr\"><vt:lpstr>Hmi Tags</vt:lpstr><vt:lpstr>Substitute Value Usage</vt:lpstr></vt:vector></TitlesOfParts>" +
        "<LinksUpToDate>false</LinksUpToDate><SharedDoc>false</SharedDoc><HyperlinksChanged>false</HyperlinksChanged><AppVersion>14.0300</AppVersion></Properties>";

    private static string BuildCustomPropsXml(string tiaVersion) =>
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
        "<Properties xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/custom-properties\" xmlns:vt=\"http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes\">" +
        $"<property fmtid=\"{{D5CDD505-2E9C-101B-9397-08002B2CF9AE}}\" pid=\"2\" name=\"TIA_Version\"><vt:lpwstr>{XmlEscaper.Escape(tiaVersion)}</vt:lpwstr></property>" +
        "</Properties>";

    private sealed class SharedStringTable
    {
        private readonly Dictionary<string, int> _index = new(StringComparer.Ordinal);
        private readonly List<string> _values = [];
        private int _totalCount;

        public int Add(string value)
        {
            var safe = value ?? string.Empty;
            _totalCount++;
            if (_index.TryGetValue(safe, out var existing))
                return existing;
            int idx = _values.Count;
            _index[safe] = idx;
            _values.Add(safe);
            return idx;
        }

        public string ToXml()
        {
            var sb = new StringBuilder(Math.Max(1024, _values.Count * 32));
            sb.Append($"<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><sst xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" count=\"{_totalCount}\" uniqueCount=\"{_values.Count}\">");
            foreach (var v in _values)
            {
                var esc = XmlEscaper.Escape(v);
                bool preserve = esc.Length > 0 && (char.IsWhiteSpace(esc[0]) || char.IsWhiteSpace(esc[^1]));
                sb.Append(preserve ? $"<si><t xml:space=\"preserve\">{esc}</t></si>" : $"<si><t>{esc}</t></si>");
            }
            sb.Append("</sst>");
            return sb.ToString();
        }
    }
}

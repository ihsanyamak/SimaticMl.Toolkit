using System;
using System.Collections.Generic;
using System.Text;

namespace SimaticMl.Toolkit.PlcTags;

public sealed record SimaticPlcTag(
    string Name,
    string DataType,
    string LogicalAddress,
    string? Comment = null,
    string TableName = "Default_Tags");

/// <summary>
/// Sequential address allocator for Siemens S7 process image (%I/%Q) and marker memory (%M/%MW/%MD).
/// Automatically advances bit indices (0..7) and aligns word/dword offsets.
/// </summary>
public sealed class PlcAddressAllocator
{
    private int _inByte, _inBit;
    private int _outByte, _outBit;
    private int _iwByte;
    private int _qwByte;
    private int _mByte, _mBit;
    private int _mwByte;
    private int _mdByte;

    public PlcAddressAllocator(
        int startInputByte = 0,
        int startOutputByte = 0,
        int startMarkerBitByte = 100,
        int startMarkerWordByte = 500,
        int startMarkerDWordByte = 2000,
        int startInputWordByte = 64,
        int startOutputWordByte = 64)
    {
        _inByte = startInputByte;
        _outByte = startOutputByte;
        _iwByte = startInputWordByte;
        _qwByte = startOutputWordByte;
        _mByte = startMarkerBitByte;
        _mwByte = startMarkerWordByte;
        _mdByte = startMarkerDWordByte;
    }

    public string NextInputBit() => AllocBit("I", ref _inByte, ref _inBit);
    public string NextOutputBit() => AllocBit("Q", ref _outByte, ref _outBit);
    public string NextMarkerBit() => AllocBit("M", ref _mByte, ref _mBit);

    public string NextInputWord()
    {
        if (_iwByte % 2 != 0) _iwByte++;
        var addr = $"%IW{_iwByte}";
        _iwByte += 2;
        return addr;
    }

    public string NextOutputWord()
    {
        if (_qwByte % 2 != 0) _qwByte++;
        var addr = $"%QW{_qwByte}";
        _qwByte += 2;
        return addr;
    }

    public string NextMarkerWord()
    {
        if (_mwByte % 2 != 0) _mwByte++;
        var addr = $"%MW{_mwByte}";
        _mwByte += 2;
        return addr;
    }

    public string NextMarkerDWord()
    {
        if (_mdByte % 2 != 0) _mdByte++;
        var addr = $"%MD{_mdByte}";
        _mdByte += 4;
        return addr;
    }

    private static string AllocBit(string area, ref int byteIdx, ref int bitIdx)
    {
        var addr = $"%{area}{byteIdx}.{bitIdx}";
        if (++bitIdx > 7) { bitIdx = 0; byteIdx++; }
        return addr;
    }
}

/// <summary>
/// Generates Siemens TIA Portal PLC Tag Tables in both SimaticML XML (<c>SW.Tags.PlcTagTable</c>)
/// and TIA Portal semicolon-delimited CSV formats.
/// </summary>
public static class PlcTagTableWriter
{
    public static string WriteSimaticMlXml(
        string tableName,
        IEnumerable<SimaticPlcTag> tags,
        string engineeringVersion = "V20",
        string culture = "en-US")
    {
        ArgumentNullException.ThrowIfNull(tags);
        var sb = new StringBuilder();
        sb.AppendLine(@"<?xml version=""1.0"" encoding=""utf-8""?>");
        sb.AppendLine(@"<Document>");
        sb.AppendLine($@"  <Engineering version=""{XmlEscaper.Escape(engineeringVersion)}"" />");
        sb.AppendLine(@"  <SW.Tags.PlcTagTable ID=""0"">");
        sb.AppendLine(@"    <AttributeList>");
        sb.AppendLine($@"      <Name>{XmlEscaper.Escape(tableName)}</Name>");
        sb.AppendLine(@"    </AttributeList>");
        sb.AppendLine(@"    <ObjectList>");

        int id = 1;
        foreach (var tag in tags)
        {
            sb.AppendLine($@"      <SW.Tags.PlcTag ID=""{id++}"" CompositionName=""Tags"">");
            sb.AppendLine(@"        <AttributeList>");
            sb.AppendLine($@"          <DataTypeName>{XmlEscaper.Escape(tag.DataType)}</DataTypeName>");
            sb.AppendLine($@"          <LogicalAddress>{XmlEscaper.Escape(tag.LogicalAddress)}</LogicalAddress>");
            sb.AppendLine($@"          <Name>{XmlEscaper.Escape(tag.Name)}</Name>");
            sb.AppendLine(@"        </AttributeList>");

            if (!string.IsNullOrWhiteSpace(tag.Comment))
            {
                sb.AppendLine(@"        <ObjectList>");
                sb.AppendLine($@"          <MultilingualText ID=""{id++}"" CompositionName=""Comment"">");
                sb.AppendLine(@"            <ObjectList>");
                sb.AppendLine($@"              <MultilingualTextItem ID=""{id++}"" CompositionName=""Items"">");
                sb.AppendLine(@"                <AttributeList>");
                sb.AppendLine($@"                  <Culture>{XmlEscaper.Escape(culture)}</Culture>");
                sb.AppendLine($@"                  <Text>{XmlEscaper.Escape(tag.Comment)}</Text>");
                sb.AppendLine(@"                </AttributeList>");
                sb.AppendLine(@"              </MultilingualTextItem>");
                sb.AppendLine(@"            </ObjectList>");
                sb.AppendLine(@"          </MultilingualText>");
                sb.AppendLine(@"        </ObjectList>");
            }

            sb.AppendLine(@"      </SW.Tags.PlcTag>");
        }

        sb.AppendLine(@"    </ObjectList>");
        sb.AppendLine(@"  </SW.Tags.PlcTagTable>");
        sb.AppendLine(@"</Document>");
        return sb.ToString();
    }

    public static string WriteTiaPortalCsv(IEnumerable<SimaticPlcTag> tags)
    {
        ArgumentNullException.ThrowIfNull(tags);
        var sb = new StringBuilder();
        sb.AppendLine("Name;Path;Data Type;Logical Address;Comment;Hmi Visible;Hmi Accessible;Hmi Writeable;Type");
        foreach (var t in tags)
        {
            var comment = (t.Comment ?? string.Empty).Replace(';', ',').Replace('"', '\'');
            sb.AppendLine($"{t.Name};{t.TableName};{t.DataType};{t.LogicalAddress};{comment};True;True;True;");
        }
        return sb.ToString();
    }
}

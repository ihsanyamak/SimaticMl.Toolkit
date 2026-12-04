using System;
using System.Collections.Generic;
using System.Text;

namespace SimaticMl.Toolkit.WatchTables;

public sealed record SimaticWatchEntry(
    string Operand,
    string DisplayFormat = "Bool",
    string? ModifyValue = null,
    string? Comment = null);

/// <summary>
/// Generates Siemens TIA Portal Watch Tables in SimaticML XML (<c>SW.WatchAndForceTables.PlcWatchTable</c>)
/// and TIA Portal semicolon-delimited CSV formats.
/// </summary>
public static class WatchTableWriter
{
    public static string WriteSimaticMlXml(
        string tableName,
        IEnumerable<SimaticWatchEntry> entries,
        string engineeringVersion = "V20",
        string culture = "en-US")
    {
        ArgumentNullException.ThrowIfNull(entries);
        var sb = new StringBuilder();
        sb.AppendLine(@"<?xml version=""1.0"" encoding=""utf-8""?>");
        sb.AppendLine(@"<Document>");
        sb.AppendLine($@"  <Engineering version=""{XmlEscaper.Escape(engineeringVersion)}"" />");
        sb.AppendLine(@"  <SW.WatchAndForceTables.PlcWatchTable ID=""0"">");
        sb.AppendLine(@"    <AttributeList>");
        sb.AppendLine($@"      <Name>{XmlEscaper.Escape(tableName)}</Name>");
        sb.AppendLine(@"    </AttributeList>");
        sb.AppendLine(@"    <ObjectList>");

        int id = 1;
        foreach (var entry in entries)
        {
            sb.AppendLine($@"      <SW.WatchAndForceTables.PlcWatchTableEntry ID=""{id++}"" CompositionName=""Entries"">");
            sb.AppendLine(@"        <AttributeList>");
            if (!string.IsNullOrWhiteSpace(entry.DisplayFormat))
                sb.AppendLine($@"          <DisplayFormat>{XmlEscaper.Escape(entry.DisplayFormat)}</DisplayFormat>");
            sb.AppendLine($@"          <Name>{XmlEscaper.Escape(entry.Operand)}</Name>");
            sb.AppendLine(@"        </AttributeList>");

            if (!string.IsNullOrWhiteSpace(entry.Comment))
            {
                sb.AppendLine(@"        <ObjectList>");
                sb.AppendLine($@"          <MultilingualText ID=""{id++}"" CompositionName=""Comment"">");
                sb.AppendLine(@"            <ObjectList>");
                sb.AppendLine($@"              <MultilingualTextItem ID=""{id++}"" CompositionName=""Items"">");
                sb.AppendLine(@"                <AttributeList>");
                sb.AppendLine($@"                  <Culture>{XmlEscaper.Escape(culture)}</Culture>");
                sb.AppendLine($@"                  <Text>{XmlEscaper.Escape(entry.Comment)}</Text>");
                sb.AppendLine(@"                </AttributeList>");
                sb.AppendLine(@"              </MultilingualTextItem>");
                sb.AppendLine(@"            </ObjectList>");
                sb.AppendLine(@"          </MultilingualText>");
                sb.AppendLine(@"        </ObjectList>");
            }

            sb.AppendLine(@"      </SW.WatchAndForceTables.PlcWatchTableEntry>");
        }

        sb.AppendLine(@"    </ObjectList>");
        sb.AppendLine(@"  </SW.WatchAndForceTables.PlcWatchTable>");
        sb.AppendLine(@"</Document>");
        return sb.ToString();
    }

    public static string WriteTiaPortalCsv(IEnumerable<SimaticWatchEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var sb = new StringBuilder();
        sb.AppendLine("Operand;Display format;Modify value;Comment");
        foreach (var e in entries)
        {
            var comment = (e.Comment ?? string.Empty).Replace(';', ',');
            sb.AppendLine($"{e.Operand};{e.DisplayFormat};{e.ModifyValue ?? string.Empty};{comment}");
        }
        return sb.ToString();
    }
}

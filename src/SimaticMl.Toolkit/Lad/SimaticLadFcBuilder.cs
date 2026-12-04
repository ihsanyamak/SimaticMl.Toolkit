using System;
using System.Collections.Generic;
using System.Text;

namespace SimaticMl.Toolkit.Lad;

public enum SimaticCoilKind
{
    Coil,
    SCoil,
    RCoil
}

public sealed record LadContact(string Tag, bool Negated = false);
public sealed record LadCoil(string Tag, SimaticCoilKind Kind = SimaticCoilKind.Coil);

/// <summary>
/// Fluent generator for Siemens TIA Portal V17-V20 SimaticML LAD Function (<c>SW.Blocks.FC</c>)
/// XML documents (<c>Interface/v5</c> + <c>FlgNet/v5</c>). Supports series contacts, parallel OR
/// seal-in branches, multi-coil outputs, DB-qualified tags, and bit-slice modifiers (<c>.%X0</c>).
/// </summary>
public sealed class SimaticLadFcBuilder
{
    private readonly string _blockName;
    private string _engineeringVersion = "V20";
    private string _author = "SimaticMl";
    private string _family = "Automation";
    private string _headerVersion = "1.0";
    private string _memoryLayout = "Optimized";
    private string _blockComment = string.Empty;
    private string _culture = "en-US";

    private readonly List<(string Title, string Comment, string Parts, string Wires)> _networks = [];
    private int _uidCounter = 10;

    public SimaticLadFcBuilder(string blockName)
    {
        if (string.IsNullOrWhiteSpace(blockName))
            throw new ArgumentException("Block name cannot be empty.", nameof(blockName));
        _blockName = blockName.Trim();
    }

    public SimaticLadFcBuilder WithEngineeringVersion(string version) { _engineeringVersion = version; return this; }
    public SimaticLadFcBuilder WithAuthor(string author) { _author = author; return this; }
    public SimaticLadFcBuilder WithFamily(string family) { _family = family; return this; }
    public SimaticLadFcBuilder WithVersion(string version) { _headerVersion = version; return this; }
    public SimaticLadFcBuilder WithMemoryLayout(string layout) { _memoryLayout = layout; return this; }
    public SimaticLadFcBuilder WithComment(string comment) { _blockComment = comment; return this; }
    public SimaticLadFcBuilder WithCulture(string culture) { _culture = culture; return this; }

    /// <summary>Adds a series LAD network: Powerrail -> Contact1 -> Contact2 -> ... -> Coil(s).</summary>
    public SimaticLadFcBuilder AddSeriesNetwork(
        string title,
        IReadOnlyList<LadContact> contacts,
        IReadOnlyList<LadCoil> coils,
        string comment = "")
    {
        var (parts, wires) = BuildSeries(contacts, coils);
        _networks.Add((title, comment, parts, wires));
        return this;
    }

    /// <summary>
    /// Adds a parallel OR branch network followed by optional series contacts and coils
    /// (ideal for Start/Stop motor seal-in latches and multi-condition interlocks).
    /// </summary>
    public SimaticLadFcBuilder AddParallelThenSeriesNetwork(
        string title,
        IReadOnlyList<IReadOnlyList<LadContact>> parallelBranches,
        IReadOnlyList<LadContact>? seriesContacts,
        IReadOnlyList<LadCoil> coils,
        string comment = "")
    {
        var (parts, wires) = BuildParallelThenSeries(parallelBranches, seriesContacts ?? [], coils);
        _networks.Add((title, comment, parts, wires));
        return this;
    }

    public string BuildXml()
    {
        int objId = 1;
        var sb = new StringBuilder();
        sb.AppendLine(@"<?xml version=""1.0"" encoding=""utf-8""?>");
        sb.AppendLine(@"<Document>");
        sb.AppendLine($@"  <Engineering version=""{XmlEscaper.Escape(_engineeringVersion)}"" />");
        sb.AppendLine(@"  <SW.Blocks.FC ID=""0"">");
        sb.AppendLine(@"    <AttributeList>");
        sb.AppendLine(@"      <AutoNumber>true</AutoNumber>");
        sb.AppendLine($@"      <HeaderAuthor>{XmlEscaper.Escape(_author)}</HeaderAuthor>");
        sb.AppendLine($@"      <HeaderFamily>{XmlEscaper.Escape(_family)}</HeaderFamily>");
        sb.AppendLine($@"      <HeaderName>{XmlEscaper.Escape(_blockName)}</HeaderName>");
        sb.AppendLine($@"      <HeaderVersion>{XmlEscaper.Escape(_headerVersion)}</HeaderVersion>");
        sb.AppendLine(@"      <Interface>");
        sb.AppendLine(@"        <Sections xmlns=""http://www.siemens.com/automation/Openness/SW/Interface/v5"">");
        sb.AppendLine(@"          <Section Name=""Input"" />");
        sb.AppendLine(@"          <Section Name=""Output"" />");
        sb.AppendLine(@"          <Section Name=""InOut"" />");
        sb.AppendLine(@"          <Section Name=""Temp"" />");
        sb.AppendLine(@"          <Section Name=""Constant"" />");
        sb.AppendLine(@"          <Section Name=""Return""><Member Name=""Ret_Val"" Datatype=""Void"" /></Section>");
        sb.AppendLine(@"        </Sections>");
        sb.AppendLine(@"      </Interface>");
        sb.AppendLine($@"      <MemoryLayout>{XmlEscaper.Escape(_memoryLayout)}</MemoryLayout>");
        sb.AppendLine($@"      <Name>{XmlEscaper.Escape(_blockName)}</Name>");
        sb.AppendLine(@"      <Namespace />");
        sb.AppendLine(@"      <ProgrammingLanguage>LAD</ProgrammingLanguage>");
        sb.AppendLine(@"    </AttributeList>");
        sb.AppendLine(@"    <ObjectList>");

        AppendMultilingualText(sb, ref objId, "Comment", _blockComment);

        foreach (var net in _networks)
        {
            sb.AppendLine($@"      <SW.Blocks.CompileUnit ID=""{objId++}"" CompositionName=""CompileUnits"">");
            sb.AppendLine(@"        <AttributeList>");
            sb.AppendLine(@"          <NetworkSource><FlgNet xmlns=""http://www.siemens.com/automation/Openness/SW/NetworkSource/FlgNet/v5"">");
            sb.AppendLine(@"            <Parts>");
            sb.Append(net.Parts);
            sb.AppendLine(@"            </Parts>");
            sb.AppendLine(@"            <Wires>");
            sb.Append(net.Wires);
            sb.AppendLine(@"            </Wires>");
            sb.AppendLine(@"          </FlgNet></NetworkSource>");
            sb.AppendLine(@"          <ProgrammingLanguage>LAD</ProgrammingLanguage>");
            sb.AppendLine(@"        </AttributeList>");
            sb.AppendLine(@"        <ObjectList>");
            AppendMultilingualText(sb, ref objId, "Comment", net.Comment, indent: "          ");
            AppendMultilingualText(sb, ref objId, "Title", net.Title, indent: "          ");
            sb.AppendLine(@"        </ObjectList>");
            sb.AppendLine(@"      </SW.Blocks.CompileUnit>");
        }

        AppendMultilingualText(sb, ref objId, "Title", _blockName);
        sb.AppendLine(@"    </ObjectList>");
        sb.AppendLine(@"  </SW.Blocks.FC>");
        sb.AppendLine(@"</Document>");
        return sb.ToString();
    }

    private int NextUid() => ++_uidCounter;

    private (string Parts, string Wires) BuildSeries(IReadOnlyList<LadContact> contacts, IReadOnlyList<LadCoil> coils)
    {
        var pSb = new StringBuilder();
        var wSb = new StringBuilder();
        int prevOutUid = -1;

        for (int i = 0; i < contacts.Count; i++)
        {
            int tagUid = NextUid();
            int contactUid = NextUid();
            AppendAccess(pSb, tagUid, contacts[i].Tag);
            AppendContactPart(pSb, contactUid, contacts[i].Negated);

            if (i == 0)
                wSb.AppendLine($@"              <Wire UId=""{NextUid()}""><Powerrail /><NameCon UId=""{contactUid}"" Name=""in"" /></Wire>");
            else
                wSb.AppendLine($@"              <Wire UId=""{NextUid()}""><NameCon UId=""{prevOutUid}"" Name=""out"" /><NameCon UId=""{contactUid}"" Name=""in"" /></Wire>");

            wSb.AppendLine($@"              <Wire UId=""{NextUid()}""><IdentCon UId=""{tagUid}"" /><NameCon UId=""{contactUid}"" Name=""operand"" /></Wire>");
            prevOutUid = contactUid;
        }

        AppendCoils(pSb, wSb, prevOutUid, coils);
        return (pSb.ToString(), wSb.ToString());
    }

    private (string Parts, string Wires) BuildParallelThenSeries(
        IReadOnlyList<IReadOnlyList<LadContact>> branches,
        IReadOnlyList<LadContact> seriesContacts,
        IReadOnlyList<LadCoil> coils)
    {
        var nonEmpty = new List<IReadOnlyList<LadContact>>(branches.Count);
        foreach (var b in branches)
            if (b.Count > 0) nonEmpty.Add(b);

        if (nonEmpty.Count == 0)
            return BuildSeries(seriesContacts, coils);

        branches = nonEmpty;

        var pSb = new StringBuilder();
        var wSb = new StringBuilder();
        var branchUids = new List<int[]>(branches.Count);

        foreach (var branch in branches)
        {
            var uids = new int[branch.Count];
            for (int c = 0; c < branch.Count; c++)
            {
                int tagUid = NextUid();
                int contactUid = NextUid();
                uids[c] = contactUid;
                AppendAccess(pSb, tagUid, branch[c].Tag);
                AppendContactPart(pSb, contactUid, branch[c].Negated);
                wSb.AppendLine($@"              <Wire UId=""{NextUid()}""><IdentCon UId=""{tagUid}"" /><NameCon UId=""{contactUid}"" Name=""operand"" /></Wire>");
            }
            branchUids.Add(uids);
        }

        int lastOutUid;
        if (branches.Count == 1)
        {
            var single = branchUids[0];
            wSb.AppendLine($@"              <Wire UId=""{NextUid()}""><Powerrail /><NameCon UId=""{single[0]}"" Name=""in"" /></Wire>");
            for (int c = 0; c < single.Length - 1; c++)
                wSb.AppendLine($@"              <Wire UId=""{NextUid()}""><NameCon UId=""{single[c]}"" Name=""out"" /><NameCon UId=""{single[c + 1]}"" Name=""in"" /></Wire>");
            lastOutUid = single[^1];
        }
        else
        {
            int oPartUid = NextUid();
            pSb.AppendLine($@"              <Part Name=""O"" UId=""{oPartUid}""><TemplateValue Name=""Card"" Type=""Cardinality"">{branches.Count}</TemplateValue></Part>");

            // Powerrail feeds first contact of every branch
            var pw = new StringBuilder($@"              <Wire UId=""{NextUid()}""><Powerrail />");
            foreach (var uids in branchUids)
                pw.Append($@"<NameCon UId=""{uids[0]}"" Name=""in"" />");
            pw.Append("</Wire>");
            wSb.AppendLine(pw.ToString());

            for (int b = 0; b < branchUids.Count; b++)
            {
                var uids = branchUids[b];
                for (int c = 0; c < uids.Length - 1; c++)
                    wSb.AppendLine($@"              <Wire UId=""{NextUid()}""><NameCon UId=""{uids[c]}"" Name=""out"" /><NameCon UId=""{uids[c + 1]}"" Name=""in"" /></Wire>");

                wSb.AppendLine($@"              <Wire UId=""{NextUid()}""><NameCon UId=""{uids[^1]}"" Name=""out"" /><NameCon UId=""{oPartUid}"" Name=""in{b + 1}"" /></Wire>");
            }

            lastOutUid = oPartUid;
        }

        // Optional series contacts after the OR junction
        foreach (var sc in seriesContacts)
        {
            int tagUid = NextUid();
            int contactUid = NextUid();
            AppendAccess(pSb, tagUid, sc.Tag);
            AppendContactPart(pSb, contactUid, sc.Negated);
            wSb.AppendLine($@"              <Wire UId=""{NextUid()}""><NameCon UId=""{lastOutUid}"" Name=""out"" /><NameCon UId=""{contactUid}"" Name=""in"" /></Wire>");
            wSb.AppendLine($@"              <Wire UId=""{NextUid()}""><IdentCon UId=""{tagUid}"" /><NameCon UId=""{contactUid}"" Name=""operand"" /></Wire>");
            lastOutUid = contactUid;
        }

        AppendCoils(pSb, wSb, lastOutUid, coils);
        return (pSb.ToString(), wSb.ToString());
    }

    private void AppendCoils(StringBuilder pSb, StringBuilder wSb, int prevOutUid, IReadOnlyList<LadCoil> coils)
    {
        if (coils.Count == 0) return;

        var inWire = new StringBuilder($@"              <Wire UId=""{NextUid()}"">");
        inWire.Append(prevOutUid == -1
            ? "<Powerrail />"
            : $@"<NameCon UId=""{prevOutUid}"" Name=""out"" />");

        foreach (var coil in coils)
        {
            int tagUid = NextUid();
            int coilUid = NextUid();
            AppendAccess(pSb, tagUid, coil.Tag);
            pSb.AppendLine($@"              <Part Name=""{coil.Kind}"" UId=""{coilUid}"" />");
            inWire.Append($@"<NameCon UId=""{coilUid}"" Name=""in"" />");
            wSb.AppendLine($@"              <Wire UId=""{NextUid()}""><IdentCon UId=""{tagUid}"" /><NameCon UId=""{coilUid}"" Name=""operand"" /></Wire>");
        }

        inWire.Append("</Wire>");
        wSb.AppendLine(inWire.ToString());
    }

    private static void AppendContactPart(StringBuilder pSb, int uid, bool negated)
    {
        if (negated)
            pSb.AppendLine($@"              <Part Name=""Contact"" UId=""{uid}""><Negated Name=""operand"" /></Part>");
        else
            pSb.AppendLine($@"              <Part Name=""Contact"" UId=""{uid}"" />");
    }

    /// <summary>
    /// Emits SimaticML <c>&lt;Access Scope="GlobalVariable"&gt;</c> supporting global tags (<c>Start_PB</c>),
    /// DB-qualified tags (<c>"DB_Process".MotorRun</c>), and bit-slice modifiers (<c>"DB_Process".StatusWord.%X0</c>).
    /// </summary>
    private static void AppendAccess(StringBuilder pSb, int uid, string rawTag)
    {
        var clean = rawTag.Trim();
        string? slice = null;
        int sliceIdx = clean.IndexOf(".%", StringComparison.Ordinal);
        if (sliceIdx > 0)
        {
            slice = clean[(sliceIdx + 2)..].Trim('"').ToLowerInvariant();
            clean = clean[..sliceIdx];
        }

        var segments = clean.Split('.', StringSplitOptions.RemoveEmptyEntries);
        pSb.AppendLine($@"              <Access Scope=""GlobalVariable"" UId=""{uid}"">");
        pSb.AppendLine(@"                <Symbol>");
        for (int i = 0; i < segments.Length; i++)
        {
            var segName = XmlEscaper.Escape(segments[i].Trim('"'));
            if (i == segments.Length - 1 && !string.IsNullOrEmpty(slice))
                pSb.AppendLine($@"                  <Component Name=""{segName}"" SliceAccessModifier=""{XmlEscaper.Escape(slice)}"" />");
            else
                pSb.AppendLine($@"                  <Component Name=""{segName}"" />");
        }
        pSb.AppendLine(@"                </Symbol>");
        pSb.AppendLine(@"              </Access>");
    }

    private void AppendMultilingualText(StringBuilder sb, ref int id, string compositionName, string text, string indent = "      ")
    {
        sb.AppendLine($@"{indent}<MultilingualText ID=""{id++}"" CompositionName=""{compositionName}"">");
        sb.AppendLine($@"{indent}  <ObjectList>");
        sb.AppendLine($@"{indent}    <MultilingualTextItem ID=""{id++}"" CompositionName=""Items"">");
        sb.AppendLine($@"{indent}      <AttributeList>");
        sb.AppendLine($@"{indent}        <Culture>{XmlEscaper.Escape(_culture)}</Culture>");
        if (string.IsNullOrEmpty(text))
            sb.AppendLine($@"{indent}        <Text />");
        else
            sb.AppendLine($@"{indent}        <Text>{XmlEscaper.Escape(text)}</Text>");
        sb.AppendLine($@"{indent}      </AttributeList>");
        sb.AppendLine($@"{indent}    </MultilingualTextItem>");
        sb.AppendLine($@"{indent}  </ObjectList>");
        sb.AppendLine($@"{indent}</MultilingualText>");
    }
}

# SimaticMl.Toolkit

[![Build & Test](https://github.com/ihsanyamak/SimaticMl.Toolkit/actions/workflows/ci.yml/badge.svg)](https://github.com/ihsanyamak/SimaticMl.Toolkit/actions/workflows/ci.yml)
[![.NET 8](https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)

Zero-dependency **.NET 8** SDK for programmatically generating **Siemens TIA Portal V17–V20** artifacts — **SimaticML XML** (`SW.Blocks.FC` LAD `FlgNet/v5`, PLC Tag Tables, Watch Tables), **SCL Data Blocks (`.db`)**, and **Excel-COM-free WinCC RT Professional HMI Tag `.xlsx`** workbooks (`TIA_Version=1.7`).

Built for automation engineers who want to generate hundreds of PLC tags, commissioning watch tables, motor interlock LAD networks, and WinCC HMI tag imports directly from an I/O list CSV — without launching Excel or relying on heavyweight COM dependencies.

## Features

| Module | Output Format | What It Generates |
|---|---|---|
| `SimaticLadFcBuilder` | SimaticML XML (`SW.Blocks.FC`) | `Interface/v5` + `FlgNet/v5` LAD functions with NO/NC contacts, parallel OR seal-in branches (`<Part Name="O">`), `Coil`/`SCoil`/`RCoil`, DB-qualified tags, and bit-slice access (`.%X0`). |
| `PlcTagTableWriter` & `PlcAddressAllocator` | SimaticML XML (`SW.Tags.PlcTagTable`) & TIA CSV | Sequential `%I`, `%Q`, `%M`, `%MW`, `%MD` bit/word address allocation with automatic bit rollover and word alignment. |
| `WatchTableWriter` | SimaticML XML (`SW.WatchAndForceTables.PlcWatchTable`) & TIA CSV | Commissioning watch tables ready for TIA Portal Openness or manual import. |
| `WinCcHmiTagXlsxWriter` | Native OpenXML `.xlsx` (`ZipArchive` only) | Complete 11-part OpenXML package with the exact 31-column `Hmi Tags` sheet, `Substitute Value Usage` sheet, `sharedStrings.xml`, IEEE754/Binary/Unicode data-type mapping, and `docProps/custom.xml` (`TIA_Version=1.7`). Zero Excel COM / EPPlus / ClosedXML dependencies. |
| `SclDataBlockWriter` | TIA Portal SCL Source (`.db`) | Standard (Non-Optimized) or Optimized Data Block `.db` sources ready for *External source files -> Generate blocks from source*. |

## Quick Start

### 1. Generate a SimaticML LAD Function (`SW.Blocks.FC`)

```csharp
using SimaticMl.Toolkit.Lad;

string fcXml = new SimaticLadFcBuilder("FC_PlantControl")
    .WithEngineeringVersion("V20")
    .WithAuthor("AutomationTeam")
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
            new LadContact("Emergency_Stop_OK"),
            new LadContact("\"DB_Process\".StatusWord.%X0", Negated: true)
        ],
        coils: [new LadCoil("Conveyor_01_Run_Cmd")])
    .BuildXml();
```

Generated `<FlgNet>` excerpt (TIA Portal Openness `FlgNet/v5`):

```xml
<FlgNet xmlns="http://www.siemens.com/automation/Openness/SW/NetworkSource/FlgNet/v5">
  <Parts>
    <Access Scope="GlobalVariable" UId="11">
      <Symbol><Component Name="Conveyor_01_Start_PB" /></Symbol>
    </Access>
    <Part Name="Contact" UId="12" />
    ...
    <Part Name="O" UId="17"><TemplateValue Name="Card" Type="Cardinality">2</TemplateValue></Part>
    <Access Scope="GlobalVariable" UId="22">
      <Symbol>
        <Component Name="DB_Process" />
        <Component Name="StatusWord" SliceAccessModifier="x0" />
      </Symbol>
    </Access>
    <Part Name="Contact" UId="23"><Negated Name="operand" /></Part>
  </Parts>
  <Wires>...</Wires>
</FlgNet>
```

### 2. Export WinCC RT Professional HMI Tags to `.xlsx` (No Excel Required)

```csharp
using SimaticMl.Toolkit.WinCc;

var hmiTags = new[]
{
    new WinCcHmiTag("HMI_Conveyor_01_Run", "Conveyor_01_Run_Cmd", "Bool", "Plant/Line_A"),
    new WinCcHmiTag("HMI_Tank_Level_Pct", "\"DB_Process\".TankLevelPct", "Real", "Plant/Process")
};

WinCcHmiTagXlsxWriter.WriteToFile(hmiTags, "WinCC_HmiTags.xlsx", tiaVersion: "1.7");
```

### 3. Run the Included CSV-to-TIA CLI Sample

```bash
dotnet run --project samples/SimaticMl.Cli -- samples/SimaticMl.Cli/sample-io.csv ./output
```

This reads `sample-io.csv` and produces a ready-to-import bundle (`PLC_Tags.xml`, `PLC_Tags.csv`, `WatchTable_Commissioning.xml`, `WatchTable_Commissioning.csv`, `WinCC_HmiTags.xlsx`, `FC_PlantControl.xml`, and `DB_Process.db`).

## Build & Test

```bash
dotnet build --configuration Release
dotnet test --configuration Release --no-build --verbosity normal
```

The test suite verifies XML schema compliance (`Interface/v5`, `FlgNet/v5`), checks wiring graph referential integrity across every `<IdentCon>` and `<NameCon>` `UId`, and validates all 11 parts of the generated WinCC `.xlsx` OpenXML archive (including `TIA_Version=1.7` and all 31 header columns).

## Author

Built by **[İhsan Yamak](https://github.com/ihsanyamak)** — Automation & Industrial Software Engineer.

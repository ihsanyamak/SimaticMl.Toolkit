using System;
using System.Collections.Generic;
using System.Text;

namespace SimaticMl.Toolkit.Scl;

public sealed record SclVariable(
    string Name,
    string DataType,
    string? InitialValue = null,
    string? Comment = null);

/// <summary>
/// Generates Siemens TIA Portal SCL Data Block (<c>.db</c>) source files
/// in either Standard (Non-Optimized) or Optimized memory layout.
/// </summary>
public sealed class SclDataBlockWriter
{
    private readonly string _blockName;
    private readonly List<SclVariable> _variables = [];
    private bool _optimizedAccess = false;
    private string _version = "0.1";

    public SclDataBlockWriter(string blockName)
    {
        if (string.IsNullOrWhiteSpace(blockName))
            throw new ArgumentException("Block name cannot be empty.", nameof(blockName));
        _blockName = blockName.Trim();
    }

    public SclDataBlockWriter WithOptimizedAccess(bool optimized) { _optimizedAccess = optimized; return this; }
    public SclDataBlockWriter WithVersion(string version) { _version = version; return this; }

    public SclDataBlockWriter AddVariable(string name, string dataType, string? initialValue = null, string? comment = null)
    {
        _variables.Add(new SclVariable(name, dataType, initialValue, comment));
        return this;
    }

    public string BuildSource()
    {
        var sb = new StringBuilder();
        sb.AppendLine($@"DATA_BLOCK ""{_blockName}""");
        sb.AppendLine($@"{{ S7_Optimized_Access := '{(_optimizedAccess ? "TRUE" : "FALSE")}' }}");
        sb.AppendLine($"VERSION : {_version}");
        sb.AppendLine("NON_RETAIN");
        sb.AppendLine("   VAR");

        foreach (var v in _variables)
        {
            var init = string.IsNullOrWhiteSpace(v.InitialValue) ? string.Empty : $" := {v.InitialValue}";
            var comment = string.IsNullOrWhiteSpace(v.Comment) ? string.Empty : $"   // {v.Comment}";
            sb.AppendLine($"      {v.Name} : {v.DataType}{init};{comment}");
        }

        sb.AppendLine("   END_VAR");
        sb.AppendLine();
        sb.AppendLine("BEGIN");
        sb.AppendLine("END_DATA_BLOCK");
        return sb.ToString();
    }
}

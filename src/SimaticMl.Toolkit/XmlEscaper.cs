using System.Text;

namespace SimaticMl.Toolkit;

internal static class XmlEscaper
{
    public static string Escape(string? input)
    {
        if (string.IsNullOrEmpty(input)) return string.Empty;
        var sb = new StringBuilder(input.Length + 8);
        foreach (char ch in input)
        {
            switch (ch)
            {
                case '&': sb.Append("&amp;"); break;
                case '<': sb.Append("&lt;"); break;
                case '>': sb.Append("&gt;"); break;
                case '"': sb.Append("&quot;"); break;
                case '\'': sb.Append("&apos;"); break;
                default:
                    if (ch is '\t' or '\n' or '\r' || ch >= 0x20)
                        sb.Append(ch);
                    break;
            }
        }
        return sb.ToString();
    }
}

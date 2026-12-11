using System.Text;

namespace SerialLink.Core.Parsing;

public static class TextEncodings
{
    public const string Utf8 = "UTF-8";
    public const string Gbk = "GBK";
    public const string Ascii = "ASCII";

    public static readonly string[] All = [Utf8, Gbk, Ascii];

    private static readonly Encoding Utf8Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
    private static readonly Encoding GbkEncoding;

    static TextEncodings()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        GbkEncoding = Encoding.GetEncoding(Gbk);
    }

    public static Encoding Resolve(string? name) => name switch
    {
        Gbk => GbkEncoding,
        Ascii => Encoding.ASCII,
        _ => Utf8Encoding
    };
}

public static class Payload
{
    public static readonly string[] SendModes = ["HEX", "文本"];
    public static readonly string[] Endings = ["无", "CR", "LF", "CRLF"];

    public static byte[] Parse(string text, string mode, string ending, string encodingName = TextEncodings.Utf8)
    {
        byte[] bytes;
        if (mode == "HEX")
        {
            for (int i = 0; i < text.Length; i++)
            {
                if (!char.IsWhiteSpace(text[i]) && !Uri.IsHexDigit(text[i]))
                    throw new FormatException($"第 {i + 1} 个字符不是 HEX");
            }
            var compact = string.Concat(text.Where(c => !char.IsWhiteSpace(c)));
            if (compact.Length % 2 != 0)
                throw new FormatException("HEX 位数必须为偶数");
            bytes = Convert.FromHexString(compact);
        }
        else
        {
            bytes = TextEncodings.Resolve(encodingName).GetBytes(text);
        }

        if (bytes.Length == 0)
            throw new FormatException("请输入发送内容");

        var suffix = ending switch
        {
            "CR" => "\r",
            "LF" => "\n",
            "CRLF" => "\r\n",
            _ => ""
        };
        return suffix.Length == 0 ? bytes : [.. bytes, .. Encoding.ASCII.GetBytes(suffix)];
    }

    public static bool TryValidate(string text, string mode, string ending, string encodingName, out string error)
    {
        try
        {
            _ = Parse(text, mode, ending, encodingName);
            error = "";
            return true;
        }
        catch (FormatException ex)
        {
            error = ex.Message;
            return false;
        }
    }
}

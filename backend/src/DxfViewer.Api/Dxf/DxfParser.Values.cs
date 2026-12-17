using System.Globalization;

namespace DxfViewer.Api.Dxf;

public static partial class DxfParser
{
    private static string? StringValue(List<(int Code, string Value)> fields, int code)
    {
        foreach (var c in fields)
        {
            if (c.Code == code)
            {
                return c.Value;
            }
        }

        return null;
    }

    private static double DoubleValue(List<(int Code, string Value)> fields, int code) =>
        StringValue(fields, code) is { } s ? ParseDouble(s) : 0;

    private static double? DoubleValueOrNull(List<(int Code, string Value)> fields, int code) =>
        StringValue(fields, code) is { } s ? ParseDouble(s) : null;

    private static int? IntValueOrNull(List<(int Code, string Value)> fields, int code) =>
        StringValue(fields, code) is { } s ? ParseInt(s) : null;

    /// <summary>Kaydın gerçek rengi (420, 0xRRGGBB; üst baytı yok sayılır) renk değeri olarak; yoksa null.</summary>
    private static int? TrueColorOrNull(List<(int Code, string Value)> fields) =>
        StringValue(fields, 420) is { } s
        && long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var rgb)
            ? DxfColor.FromRgb((int)(rgb & 0xFFFFFF))
            : null;

    private static double ParseDouble(string s) =>
        double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;

    private static int ParseInt(string s) =>
        int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;
}

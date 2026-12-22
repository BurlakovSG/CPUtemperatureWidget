using System.Text;

namespace CPUtemperature.Widget;

public static class WidgetIcons
{
    private const string FanSvg =
        "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"16\" height=\"16\" viewBox=\"0 0 16 16\">" +
        "<circle cx=\"8\" cy=\"8\" r=\"7\" fill=\"none\" stroke=\"#8A8A8A\" stroke-opacity=\"0.35\" stroke-width=\"1\"/>" +
        "<g fill=\"#8A8A8A\">" +
        "<ellipse cx=\"8\" cy=\"4.1\" rx=\"2.05\" ry=\"3.1\"/>" +
        "<ellipse cx=\"8\" cy=\"4.1\" rx=\"2.05\" ry=\"3.1\" transform=\"rotate(120 8 8)\"/>" +
        "<ellipse cx=\"8\" cy=\"4.1\" rx=\"2.05\" ry=\"3.1\" transform=\"rotate(240 8 8)\"/>" +
        "<circle cx=\"8\" cy=\"8\" r=\"1.7\" fill=\"#C8C8C8\"/>" +
        "</g>" +
        "</svg>";

    public static string FanDataUri { get; } =
        "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(FanSvg));

    public static string TransparentPixelDataUri { get; } =
        "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAJcEhZcwAADsMAAA7DAcdvqGQAAAALSURBVBhXY2AAAgAABQABqtXIUQAAAABJRU5ErkJggg==";
}

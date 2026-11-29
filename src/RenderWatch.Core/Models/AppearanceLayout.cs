namespace RenderWatch.Core.Models;

public class AppearanceLayout
{
    public WindowPlacement? Main { get; set; }
    public bool IsMainMaximized { get; set; }
    public WindowPlacement? Compact { get; set; }
    public WindowPlacement? Micro { get; set; }
    public NotchPlacement? Notch { get; set; }
}

public enum NotchEdge { Top, Left, Right }

public sealed record NotchPlacement(NotchEdge Edge, double Offset, int MonitorX, int MonitorY);

public class WindowPlacement
{
    public double Left { get; set; }
    public double Top { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
}

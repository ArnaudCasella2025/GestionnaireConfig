using System.Windows;

namespace GestionnaireConfig.App;

/// <summary>Garde une fenêtre entièrement visible : taille limitée à l'écran et position recadrée.</summary>
public static class WindowFit
{
    public static void Attach(Window w)
    {
        Shrink(w);
        w.Loaded += (_, _) => Clamp(w);
    }

    private static void Shrink(Window w)
    {
        var wa = SystemParameters.WorkArea;
        if (w.Width > wa.Width) w.Width = wa.Width;
        if (w.Height > wa.Height) w.Height = wa.Height;
        if (w.MinWidth > wa.Width) w.MinWidth = wa.Width;
        if (w.MinHeight > wa.Height) w.MinHeight = wa.Height;
    }

    private static void Clamp(Window w)
    {
        if (w.WindowState != WindowState.Normal) return;
        var wa = SystemParameters.WorkArea;
        if (w.Left + w.ActualWidth > wa.Right) w.Left = wa.Right - w.ActualWidth;
        if (w.Top + w.ActualHeight > wa.Bottom) w.Top = wa.Bottom - w.ActualHeight;
        if (w.Left < wa.Left) w.Left = wa.Left;
        if (w.Top < wa.Top) w.Top = wa.Top;
    }
}

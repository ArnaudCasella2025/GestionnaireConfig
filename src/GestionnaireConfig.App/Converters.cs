using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;
using GestionnaireConfig.Core.Models;
using GestionnaireConfig.Core.Services;

namespace GestionnaireConfig.App;

public sealed class StepStatusToBrushConverter : IValueConverter
{
    private static SolidColorBrush B(string hex) { var b = (SolidColorBrush)new BrushConverter().ConvertFrom(hex)!; b.Freeze(); return b; }
    private static readonly SolidColorBrush Green = B("#2E9B48"), Red = B("#D13438"), Orange = B("#CA7A00"),
        Blue = B("#2B5797"), Grey = B("#9A9A9A"), Text = B("#222222");

    public object Convert(object value, Type targetType, object? parameter, CultureInfo culture)
    {
        var s = value is StepStatus st ? st : StepStatus.Pending;
        var forText = parameter as string == "text";
        return s switch
        {
            StepStatus.Success => Green,
            StepStatus.Error => Red,
            StepStatus.Warning => Orange,
            StepStatus.Running => Blue,
            _ => forText ? Text : Grey
        };
    }
    public object ConvertBack(object value, Type t, object? p, CultureInfo c) => throw new NotSupportedException();
}

public sealed class StepStatusToIconConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        StepStatus.Success => "✓",
        StepStatus.Error => "✕",
        StepStatus.Warning => "!",
        StepStatus.Running => "…",
        StepStatus.Skipped => "»",
        _ => ""
    };
    public object ConvertBack(object value, Type t, object? p, CultureInfo c) => throw new NotSupportedException();
}

/// <summary>Libellés français des énumérations.</summary>
public sealed class EnumLabelConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        ComponentKind k => k.Label(),
        VersionOperator o => o.Symbol(),
        _ => value?.ToString() ?? ""
    };
    public object ConvertBack(object value, Type t, object? p, CultureInfo c) => throw new NotSupportedException();
}

/// <summary>True si le composant est Build (l'expérience n'a de sens que pour lui).</summary>
public sealed class IsBuildConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object? parameter, CultureInfo culture) => value is ComponentKind.Build;
    public object ConvertBack(object value, Type t, object? p, CultureInfo c) => throw new NotSupportedException();
}
